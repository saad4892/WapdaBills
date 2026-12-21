using System.Text.Json;
using System.Text.RegularExpressions;

namespace WapdaBill.Services;

/// <summary>
/// Bill Reminder popup signups + settings (Saad 2026-12-17, Sample 1).
/// File-based in App_Data (deploy excludes App_Data) so the live DB and
/// front data stay untouched. Email SENDING is not set up yet — signups
/// are collected and shown in admin; sending needs an email service.
/// </summary>
public class BillReminders
{
    private readonly IWebHostEnvironment _env;
    private static readonly object Gate = new();

    public BillReminders(IWebHostEnvironment env) => _env = env;

    public class Settings
    {
        public bool Enabled { get; set; } = true;
        public int DelaySeconds { get; set; } = 28;
        public int ScrollPercent { get; set; } = 50;
        public int SuppressDays { get; set; } = 14;
        public string Heading { get; set; } = "Never Miss a Bill Due Date";
        public string SubText { get; set; } =
            "Get a free email reminder 2–3 days before your due date every month — with your bill amount, so you never pay a late surcharge again.";
        public string ButtonText { get; set; } = "Remind Me";
    }

    public class Signup
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Email { get; set; } = "";
        public string Reference { get; set; } = "";
        public string Source { get; set; } = "";
        public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("o");
    }

    private class Store
    {
        public Settings Settings { get; set; } = new();
        public List<Signup> Signups { get; set; } = new();
    }

    private string DataDir => Path.Combine(_env.ContentRootPath, "App_Data");
    private string StoreFile => Path.Combine(DataDir, "bill-reminders.json");

    // AB-11: settings are read on every public page; cache the parsed
    // store keyed by file timestamp (same pattern as SeoRedirects) so
    // the JSON file is only re-read after an admin save/signup.
    private Store? _cached;
    private DateTime _cachedStamp;

    private Store Load()
    {
        try
        {
            if (!File.Exists(StoreFile)) return new Store();
            var stamp = File.GetLastWriteTimeUtc(StoreFile);
            lock (Gate)
            {
                if (_cached is not null && stamp == _cachedStamp) return _cached;
            }

            var store = JsonSerializer.Deserialize<Store>(File.ReadAllText(StoreFile)) ?? new Store();
            lock (Gate)
            {
                _cached = store;
                _cachedStamp = stamp;
            }

            return store;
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

    public Settings GetSettings() => Load().Settings;

    public void SaveSettings(Settings settings)
    {
        settings.DelaySeconds = Math.Clamp(settings.DelaySeconds, 0, 600);
        settings.ScrollPercent = Math.Clamp(settings.ScrollPercent, 0, 100);
        settings.SuppressDays = Math.Clamp(settings.SuppressDays, 0, 365);
        if (string.IsNullOrWhiteSpace(settings.Heading)) settings.Heading = "Never Miss a Bill Due Date";
        if (string.IsNullOrWhiteSpace(settings.ButtonText)) settings.ButtonText = "Remind Me";
        lock (Gate)
        {
            var store = Load();
            store.Settings = settings;
            Save(store);
        }
    }

    public List<Signup> GetAll() =>
        Load().Signups.OrderByDescending(s => s.CreatedAt).ToList();

    private static readonly Regex EmailRx =
        new(@"^[^@\s]+@[^@\s]+\.[^@\s]{2,}$", RegexOptions.Compiled);

    /// <returns>(ok, alreadySubscribed, error)</returns>
    public (bool Ok, bool Duplicate, string Error) Add(string? email, string? reference, string? source)
    {
        email = (email ?? "").Trim().ToLowerInvariant();
        if (email.Length > 254 || !EmailRx.IsMatch(email))
            return (false, false, "Please enter a valid email address.");
        reference = Regex.Replace(reference ?? "", @"[^\d]", "");
        if (reference.Length > 0 && reference.Length is < 10 or > 20)
            return (false, false, "Reference number looks incorrect. Leave it empty if you are not sure.");
        source = (source ?? "").Trim();
        if (source.Length > 200) source = source[..200];
        lock (Gate)
        {
            var store = Load();
            if (store.Signups.Any(s => s.Email == email &&
                    (reference.Length == 0 || s.Reference == reference)))
                return (true, true, "");
            store.Signups.Add(new Signup { Email = email, Reference = reference, Source = source });
            Save(store);
            return (true, false, "");
        }
    }

    public bool Delete(string id)
    {
        lock (Gate)
        {
            var store = Load();
            var removed = store.Signups.RemoveAll(s => s.Id == id) > 0;
            if (removed) Save(store);
            return removed;
        }
    }
}
