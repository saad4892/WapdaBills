using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace WapdaBill.Services;

/// <summary>
/// Dogzora-style admin users/roles/tracking (Saad 2026-12-17), file-based so
/// the live SQLite DB and front site stay untouched. Main admin = existing
/// Admin:Username/Password config account: full access, never frozen/deleted.
/// Sub-profiles live in App_Data/admin-users.json (deploy excludes App_Data),
/// passwords PBKDF2-hashed, profile images in App_Data/profile-images.
/// </summary>
public class AdminUsers
{
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _config;
    private static readonly object Gate = new();

    public AdminUsers(IWebHostEnvironment env, IConfiguration config)
    {
        _env = env;
        _config = config;
    }

    public class AdminUser
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
        public string PasswordHash { get; set; } = "";
        public string Role { get; set; } = "Editor";
        public List<string> Sections { get; set; } = new();
        public bool IsFrozen { get; set; }
        public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("o");
        public string CreatedBy { get; set; } = "";
        public string? LastLoginAt { get; set; }
        public string? UpdatedAt { get; set; }
    }

    private class Store
    {
        public string MainAdminName { get; set; } = "";
        public List<AdminUser> Users { get; set; } = new();
    }

    // ---- Sections (key, label, icon, path prefixes) ----
    public record Section(string Key, string Label, string Icon, string[] Paths);

    public static readonly Section[] AllSections =
    {
        new("dashboard", "Dashboard", "fa-gauge-high", new[] { "/admin" }),
        new("pages", "CMS Pages & FAQs", "fa-file-lines", new[] { "/admin/pages", "/admin/faqs" }),
        new("guides", "Guides / Blog", "fa-newspaper", new[] { "/admin/guides" }),
        new("tools", "Tools Management", "fa-toolbox", new[] { "/admin/tools" }),
        new("media", "Media / Images", "fa-images", new[] { "/admin/media", "/admin/editor-image" }),
        new("messages", "Contact Messages", "fa-envelope", new[] { "/admin/messages" }),
        new("reminders", "Bill Reminders", "fa-bell", new[] { "/admin/reminders" }),
        new("brand", "Header / Footer / Brand", "fa-window-maximize", new[] { "/admin/content" }),
        new("seo", "SEO Settings", "fa-magnifying-glass-chart", new[] { "/admin/seo" }),
        new("redirects", "SEO Redirects", "fa-signs-post", new[] { "/admin/redirects" }),
        new("notifications", "Notifications", "fa-bell", new[] { "/admin/notifications" }),
        new("undo", "Undo / History", "fa-clock-rotate-left", new[] { "/admin/undo-center", "/admin/undo" }),
        new("activity", "Activity Tracking", "fa-list-check", new[] { "/admin/activity" }),
    };

    public static readonly string[] Roles =
        { "Editor", "Content Manager", "SEO Manager", "Support", "Viewer", "Custom" };

    public static string[] RolePreset(string role) => role switch
    {
        "Content Manager" => new[] { "dashboard", "pages", "guides", "tools", "media", "reminders", "notifications", "undo" },
        "Editor" => new[] { "dashboard", "pages", "guides", "media", "notifications" },
        "SEO Manager" => new[] { "dashboard", "pages", "guides", "seo", "redirects", "notifications", "activity" },
        "Support" => new[] { "dashboard", "messages", "reminders", "notifications" },
        "Viewer" => new[] { "dashboard", "notifications" },
        _ => new[] { "dashboard" }
    };

    /// <summary>Section key for an /admin path, or null when always allowed.</summary>
    public static string? SectionForPath(string path)
    {
        path = path.TrimEnd('/');
        if (path.Length == 0) path = "/admin";
        if (path is "/admin/login" or "/admin/logout" or "/admin/profile"
            or "/admin/access-denied" || path.StartsWith("/admin/avatar", StringComparison.OrdinalIgnoreCase))
            return null;
        if (path.Equals("/admin", StringComparison.OrdinalIgnoreCase)) return "dashboard";
        // Longest prefix wins so /admin/undo-center beats /admin/undo etc.
        return AllSections
            .SelectMany(s => s.Paths.Select(p => (s.Key, Path: p)))
            .Where(x => path.Equals(x.Path, StringComparison.OrdinalIgnoreCase)
                        || path.StartsWith(x.Path + "/", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.Path.Length)
            .Select(x => x.Key)
            .FirstOrDefault() ?? "dashboard";
    }

    // ---- Main admin ----
    public string MainAdminUsername => (_config["Admin:Username"] ?? "").Trim();
    public bool IsMainAdminLogin(string? login) =>
        MainAdminUsername.Length > 0 &&
        string.Equals(login?.Trim(), MainAdminUsername, StringComparison.OrdinalIgnoreCase);

    public string MainAdminName
    {
        get
        {
            var stored = Load().MainAdminName;
            if (!string.IsNullOrWhiteSpace(stored)) return stored;
            var cfg = _config["Admin:Name"];
            return string.IsNullOrWhiteSpace(cfg) ? "Muhammad Saad" : cfg.Trim();
        }
    }

    public void SetMainAdminName(string name)
    {
        lock (Gate)
        {
            var store = Load();
            store.MainAdminName = name.Trim();
            Save(store);
        }
    }

    public static bool IsMainAdmin(ClaimsPrincipal user) => user.HasClaim("isMainAdmin", "true");
    public static string DisplayName(ClaimsPrincipal user) => user.Identity?.Name ?? "Admin";
    public static string RoleOf(ClaimsPrincipal user) =>
        IsMainAdmin(user) ? "Main Admin" : user.FindFirstValue(ClaimTypes.Role) ?? "Editor";
    public static bool CanSee(ClaimsPrincipal user, string sectionKey) =>
        IsMainAdmin(user) || user.HasClaim("section", sectionKey);
    public static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "A";
        return string.Concat(parts.Take(2).Select(p => char.ToUpperInvariant(p[0])));
    }

    // ---- Store IO (App_Data — excluded from deploy packages) ----
    public string DataDir => Path.Combine(_env.ContentRootPath, "App_Data");
    private string StoreFile => Path.Combine(DataDir, "admin-users.json");

    private Store Load()
    {
        try
        {
            if (!File.Exists(StoreFile)) return new Store();
            return JsonSerializer.Deserialize<Store>(File.ReadAllText(StoreFile)) ?? new Store();
        }
        catch { return new Store(); }
    }

    private void Save(Store store)
    {
        Directory.CreateDirectory(DataDir);
        var tmp = StoreFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(store, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, StoreFile, overwrite: true);
    }

    // ---- Password hashing (PBKDF2-SHA256) ----
    public static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 120_000, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2$120000${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool VerifyPassword(string password, string stored)
    {
        try
        {
            var parts = stored.Split('$');
            if (parts.Length != 4 || parts[0] != "pbkdf2") return false;
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, int.Parse(parts[1]),
                HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch { return false; }
    }

    // ---- CRUD ----
    public List<AdminUser> GetAll() => Load().Users.OrderBy(u => u.Name).ToList();
    public AdminUser? FindByEmail(string? email) => Load().Users.FirstOrDefault(u =>
        string.Equals(u.Email, email?.Trim(), StringComparison.OrdinalIgnoreCase));
    public AdminUser? FindById(string id) => Load().Users.FirstOrDefault(u => u.Id == id);

    public (bool Ok, string Error, string Id) Create(string name, string email, string password,
        string role, List<string> sections, string createdBy)
    {
        email = email.Trim().ToLowerInvariant();
        if (IsMainAdminLogin(email)) return (false, "This is the main admin login. A profile cannot be created with it.", "");
        lock (Gate)
        {
            var store = Load();
            if (store.Users.Any(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)))
                return (false, "A profile with this email already exists.", "");
            var user = new AdminUser
            {
                Name = name.Trim(), Email = email, PasswordHash = HashPassword(password),
                Role = role, Sections = CleanSections(sections), CreatedBy = createdBy
            };
            store.Users.Add(user);
            Save(store);
            return (true, "", user.Id);
        }
    }

    public (bool Ok, string Error) Update(string id, string name, string email, string role, List<string> sections)
    {
        email = email.Trim().ToLowerInvariant();
        if (IsMainAdminLogin(email)) return (false, "This is the main admin login.");
        lock (Gate)
        {
            var store = Load();
            var user = store.Users.FirstOrDefault(u => u.Id == id);
            if (user == null) return (false, "User not found.");
            if (store.Users.Any(u => u.Id != id && string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)))
                return (false, "A profile with this email already exists.");
            user.Name = name.Trim(); user.Email = email; user.Role = role;
            user.Sections = CleanSections(sections);
            user.UpdatedAt = DateTime.UtcNow.ToString("o");
            Save(store);
            return (true, "");
        }
    }

    public bool SetFrozen(string id, bool frozen) => Mutate(id, u => u.IsFrozen = frozen);
    public bool ResetPassword(string id, string newPassword) =>
        Mutate(id, u => u.PasswordHash = HashPassword(newPassword));

    public bool Delete(string id)
    {
        lock (Gate)
        {
            var store = Load();
            var removed = store.Users.RemoveAll(u => u.Id == id) > 0;
            if (removed) { Save(store); RemoveAvatar(id); }
            return removed;
        }
    }

    public bool ChangeOwnPassword(string email, string current, string newPassword)
    {
        lock (Gate)
        {
            var store = Load();
            var user = store.Users.FirstOrDefault(u =>
                string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase));
            if (user == null || !VerifyPassword(current, user.PasswordHash)) return false;
            user.PasswordHash = HashPassword(newPassword);
            user.UpdatedAt = DateTime.UtcNow.ToString("o");
            Save(store);
            return true;
        }
    }

    public bool UpdateOwnName(string email, string name) =>
        Mutate(FindByEmail(email)?.Id ?? "", u => u.Name = name.Trim());

    public void RecordLogin(string email) =>
        Mutate(FindByEmail(email)?.Id ?? "", u => u.LastLoginAt = DateTime.UtcNow.ToString("o"));

    private bool Mutate(string id, Action<AdminUser> change)
    {
        if (string.IsNullOrEmpty(id)) return false;
        lock (Gate)
        {
            var store = Load();
            var user = store.Users.FirstOrDefault(u => u.Id == id);
            if (user == null) return false;
            change(user);
            user.UpdatedAt = DateTime.UtcNow.ToString("o");
            Save(store);
            return true;
        }
    }

    private static List<string> CleanSections(List<string> sections)
    {
        var valid = AllSections.Select(s => s.Key).ToHashSet();
        var clean = sections.Where(valid.Contains).Distinct().ToList();
        if (!clean.Contains("dashboard")) clean.Insert(0, "dashboard");
        return clean;
    }

    // ---- Profile images (App_Data/profile-images/<id>.<ext>, CSS square-crops) ----
    public const string MainAdminId = "main";
    private string AvatarDir => Path.Combine(DataDir, "profile-images");

    public string? AvatarFile(string id)
    {
        var safe = string.Concat(id.Where(char.IsLetterOrDigit));
        foreach (var ext in new[] { ".jpg", ".png", ".webp" })
        {
            var path = Path.Combine(AvatarDir, safe + ext);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    public string AvatarUrl(string id)
    {
        var file = AvatarFile(id);
        return file == null ? "" : $"/admin/avatar/{id}?v={File.GetLastWriteTimeUtc(file).Ticks}";
    }

    public string CurrentAvatarUrl(ClaimsPrincipal user)
    {
        if (IsMainAdmin(user)) return AvatarUrl(MainAdminId);
        var id = user.FindFirstValue("uid");
        return string.IsNullOrEmpty(id) ? "" : AvatarUrl(id);
    }

    public (bool Ok, string Error) SaveAvatar(string id, IFormFile? file)
    {
        if (file == null || file.Length == 0) return (true, "");
        if (file.Length > 5 * 1024 * 1024) return (false, "Profile image must be 5 MB or smaller.");
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext == ".jpeg") ext = ".jpg";
        if (ext is not (".jpg" or ".png" or ".webp"))
            return (false, "Profile image must be JPG, PNG or WebP.");
        try
        {
            Directory.CreateDirectory(AvatarDir);
            RemoveAvatar(id);
            var safe = string.Concat(id.Where(char.IsLetterOrDigit));
            using var stream = new FileStream(Path.Combine(AvatarDir, safe + ext), FileMode.Create);
            file.CopyTo(stream);
            return (true, "");
        }
        catch { return (false, "The image could not be saved. Please try another image."); }
    }

    public void RemoveAvatar(string id)
    {
        var file = AvatarFile(id);
        try { if (file != null) File.Delete(file); } catch { }
    }

    // ---- Activity + login history (jsonl in App_Data) ----
    public record ActivityEvent(string At, string Name, string Email, string Action, string Detail, string Section);
    public record LoginEvent(string At, string Name, string Email, string Result, string Ip);

    public void LogActivity(string name, string email, string action, string detail, string section) =>
        AppendJsonl("admin-activity.jsonl", new
        {
            at = DateTime.UtcNow.ToString("o"), name, email, action, detail, section
        });

    public void LogLogin(string name, string email, string result, string ip) =>
        AppendJsonl("admin-logins.jsonl", new
        {
            at = DateTime.UtcNow.ToString("o"), name, email, result, ip
        });

    private void AppendJsonl(string fileName, object entry)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(DataDir);
                File.AppendAllText(Path.Combine(DataDir, fileName),
                    JsonSerializer.Serialize(entry) + Environment.NewLine);
            }
        }
        catch { /* tracking must never break admin work */ }
    }

    public List<ActivityEvent> Activity(int limit = 500) =>
        ReadJsonl("admin-activity.jsonl", r => new ActivityEvent(
            G(r, "at"), G(r, "name"), G(r, "email"), G(r, "action"), G(r, "detail"), G(r, "section")), limit);

    public List<LoginEvent> LoginHistory(int limit = 200) =>
        ReadJsonl("admin-logins.jsonl", r => new LoginEvent(
            G(r, "at"), G(r, "name"), G(r, "email"), G(r, "result"), G(r, "ip")), limit);

    private static string G(JsonElement r, string n) =>
        r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private List<T> ReadJsonl<T>(string fileName, Func<JsonElement, T> map, int limit)
    {
        var items = new List<T>();
        try
        {
            var file = Path.Combine(DataDir, fileName);
            if (!File.Exists(file)) return items;
            foreach (var line in File.ReadAllLines(file))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    items.Add(map(doc.RootElement));
                }
                catch { }
            }
        }
        catch { }
        items.Reverse();
        return items.Take(limit).ToList();
    }
}

/// <summary>
/// Server-side section access + freeze enforcement on every /admin request,
/// checked fresh against the store so changes apply immediately.
/// </summary>
public class AdminAccessFilter : IAsyncActionFilter
{
    private readonly AdminUsers _users;
    private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;
    public AdminAccessFilter(AdminUsers users, Microsoft.Extensions.Caching.Memory.IMemoryCache? cache = null)
    {
        _users = users;
        _cache = cache;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var path = http.Request.Path.Value ?? "";
        if (!path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase)
            || http.User.Identity?.IsAuthenticated != true)
        {
            await next();
            return;
        }

        // Fresh check: deleted/frozen profiles lose access at once.
        if (!AdminUsers.IsMainAdmin(http.User))
        {
            var profile = _users.FindByEmail(http.User.FindFirstValue(ClaimTypes.Email));
            if (profile == null || profile.IsFrozen)
            {
                await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                context.Result = new RedirectResult("/admin/login?frozen=1");
                return;
            }
            // Refresh section claims from the store for this request.
            var identity = (ClaimsIdentity)http.User.Identity!;
            foreach (var claim in identity.FindAll("section").ToList()) identity.RemoveClaim(claim);
            foreach (var section in profile.Sections) identity.AddClaim(new Claim("section", section));
        }

        var needed = AdminUsers.SectionForPath(path);
        var isUsersArea = path.StartsWith("/admin/users", StringComparison.OrdinalIgnoreCase);
        if ((isUsersArea && !AdminUsers.IsMainAdmin(http.User))
            || (needed != null && !AdminUsers.CanSee(http.User, needed)))
        {
            context.Result = new RedirectResult("/admin/access-denied");
            return;
        }

        var executed = await next();

        // AB-11: any successful admin POST may have changed CMS content;
        // drop the cached ContentSettings snapshot so the front end shows
        // the edit immediately (30s TTL is only a backstop).
        if (HttpMethods.IsPost(http.Request.Method) && executed.Exception == null)
        {
            _cache?.Remove(ContentSettingsService.SnapshotCacheKey);
        }

        // Activity tracking: successful admin POSTs (login/logout/profile
        // handled with their own messages; notification reads are noise).
        if (HttpMethods.IsPost(http.Request.Method)
            && executed.Exception == null
            && !path.Contains("/login") && !path.Contains("/logout")
            && !path.Contains("/notifications/read") && !path.Contains("/notifications/clear"))
        {
            var status = executed.Result switch
            {
                RedirectResult => 302,
                RedirectToActionResult => 302,
                StatusCodeResult s => s.StatusCode,
                _ => 200
            };
            if (status < 400)
            {
                var action =
                    path.Contains("delete") ? "Deleted" :
                    path.Contains("create") || path.Contains("/add") || path.Contains("upload") ? "Created" :
                    path.Contains("freeze") ? "Account frozen" :
                    path.Contains("unfreeze") ? "Account opened" :
                    path.Contains("reset-password") ? "Password reset" :
                    "Updated";
                var section = needed == null ? "profile"
                    : AdminUsers.AllSections.FirstOrDefault(s => s.Key == needed)?.Label ?? needed;
                _users.LogActivity(AdminUsers.DisplayName(http.User),
                    http.User.FindFirstValue(ClaimTypes.Email) ?? AdminUsers.RoleOf(http.User),
                    action, FriendlyDetail(path), section);
            }
        }
    }

    private static string FriendlyDetail(string path)
    {
        var clean = path.Trim('/').Replace("admin/", "", StringComparison.OrdinalIgnoreCase);
        return clean.Length == 0 ? "Dashboard" : clean.Replace('/', ' ').Replace('-', ' ');
    }
}
