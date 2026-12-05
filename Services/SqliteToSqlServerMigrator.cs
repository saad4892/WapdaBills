using Microsoft.EntityFrameworkCore;
using WapdaBill.Data;
using WapdaBill.Models.Cms;

namespace WapdaBill.Services;

/// <summary>
/// One-shot copy of all CMS/app tables from a local SQLite file into the current SQL Server context.
/// Preserves IDs via IDENTITY_INSERT. Safe to re-run only when destination tables are empty.
/// </summary>
public static class SqliteToSqlServerMigrator
{
    private const string Schema = "wapdabill";

    private static string Qualified(string table) => $"[{Schema}].[{table}]";

    private static Task IdentityOnAsync(AppDbContext db, string table, CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync($"SET IDENTITY_INSERT {Qualified(table)} ON", ct);

    private static Task IdentityOffAsync(AppDbContext db, string table, CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync($"SET IDENTITY_INSERT {Qualified(table)} OFF", ct);

    public static async Task<string> MigrateAsync(
        AppDbContext sqlServer,
        string sqlitePath,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(sqlitePath))
        {
            return $"SQLite source not found: {sqlitePath}";
        }

        // Skip if destination already has content (avoid duplicates).
        if (await sqlServer.Discos.AsNoTracking().AnyAsync(cancellationToken)
            || await sqlServer.ContentPages.AsNoTracking().AnyAsync(cancellationToken)
            || await sqlServer.AdminUsers.AsNoTracking().AnyAsync(cancellationToken))
        {
            return "SQL Server already has data; SQLite copy skipped.";
        }

        var sqliteOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={sqlitePath}")
            .Options;

        await using var sqlite = new AppDbContext(sqliteOptions);

        await using var tx = await sqlServer.Database.BeginTransactionAsync(cancellationToken);

        async Task CopyAsync<TEntity>(
            string tableName,
            Func<AppDbContext, DbSet<TEntity>> set,
            bool identityInsert)
            where TEntity : class
        {
            var rows = await set(sqlite).AsNoTracking().ToListAsync(cancellationToken);
            if (rows.Count == 0)
            {
                logger.LogInformation("Copy {Table}: 0 rows", tableName);
                return;
            }

            if (identityInsert)
            {
                await IdentityOnAsync(sqlServer, tableName, cancellationToken);
            }

            try
            {
                set(sqlServer).AddRange(rows);
                await sqlServer.SaveChangesAsync(cancellationToken);
                // Detach so subsequent sets don't track leftovers.
                foreach (var entry in sqlServer.ChangeTracker.Entries().ToList())
                {
                    entry.State = EntityState.Detached;
                }
            }
            finally
            {
                if (identityInsert)
                {
                    await IdentityOffAsync(sqlServer, tableName, cancellationToken);
                }
            }

            logger.LogInformation("Copy {Table}: {Count} rows", tableName, rows.Count);
        }

        // FK-safe order. Clear nav collections that would confuse EF insert graphs.
        await CopyAsync("MediaAssets", db => db.MediaAssets, identityInsert: true);

        {
            var settings = await sqlite.SiteSettings.AsNoTracking().ToListAsync(cancellationToken);
            foreach (var s in settings)
            {
                s.LogoMedia = null;
                s.FaviconMedia = null;
                s.DefaultOgImageMedia = null;
            }

            if (settings.Count > 0)
            {
                await IdentityOnAsync(sqlServer, "SiteSettings", cancellationToken);
                try
                {
                    sqlServer.SiteSettings.AddRange(settings);
                    await sqlServer.SaveChangesAsync(cancellationToken);
                    foreach (var entry in sqlServer.ChangeTracker.Entries().ToList())
                    {
                        entry.State = EntityState.Detached;
                    }
                }
                finally
                {
                    await IdentityOffAsync(sqlServer, "SiteSettings", cancellationToken);
                }

                logger.LogInformation("Copy SiteSettings: {Count} rows", settings.Count);
            }
        }

        await CopyAsync("AdminUsers", db => db.AdminUsers, identityInsert: true);

        {
            var menus = await sqlite.NavMenus.AsNoTracking().ToListAsync(cancellationToken);
            foreach (var m in menus)
            {
                m.Items = new List<NavItem>();
            }

            if (menus.Count > 0)
            {
                await IdentityOnAsync(sqlServer, "NavMenus", cancellationToken);
                try
                {
                    sqlServer.NavMenus.AddRange(menus);
                    await sqlServer.SaveChangesAsync(cancellationToken);
                    foreach (var entry in sqlServer.ChangeTracker.Entries().ToList())
                    {
                        entry.State = EntityState.Detached;
                    }
                }
                finally
                {
                    await IdentityOffAsync(sqlServer, "NavMenus", cancellationToken);
                }

                logger.LogInformation("Copy NavMenus: {Count} rows", menus.Count);
            }
        }

        // NavItems: strip nav refs
        {
            var items = await sqlite.NavItems.AsNoTracking().ToListAsync(cancellationToken);
            foreach (var i in items)
            {
                i.NavMenu = null;
                i.Parent = null;
                i.Children = new List<NavItem>();
            }

            if (items.Count > 0)
            {
                await IdentityOnAsync(sqlServer, "NavItems", cancellationToken);
                try
                {
                    sqlServer.NavItems.AddRange(items);
                    await sqlServer.SaveChangesAsync(cancellationToken);
                    foreach (var entry in sqlServer.ChangeTracker.Entries().ToList())
                    {
                        entry.State = EntityState.Detached;
                    }
                }
                finally
                {
                    await IdentityOffAsync(sqlServer, "NavItems", cancellationToken);
                }

                logger.LogInformation("Copy NavItems: {Count} rows", items.Count);
            }
        }

        {
            var cols = await sqlite.FooterColumns.AsNoTracking().ToListAsync(cancellationToken);
            foreach (var c in cols)
            {
                c.Links = new List<FooterLinkEntity>();
            }

            if (cols.Count > 0)
            {
                await IdentityOnAsync(sqlServer, "FooterColumns", cancellationToken);
                try
                {
                    sqlServer.FooterColumns.AddRange(cols);
                    await sqlServer.SaveChangesAsync(cancellationToken);
                    foreach (var entry in sqlServer.ChangeTracker.Entries().ToList())
                    {
                        entry.State = EntityState.Detached;
                    }
                }
                finally
                {
                    await IdentityOffAsync(sqlServer, "FooterColumns", cancellationToken);
                }

                logger.LogInformation("Copy FooterColumns: {Count} rows", cols.Count);
            }
        }
        {
            var links = await sqlite.FooterLinks.AsNoTracking().ToListAsync(cancellationToken);
            foreach (var l in links)
            {
                l.FooterColumn = null;
            }

            if (links.Count > 0)
            {
                await IdentityOnAsync(sqlServer, "FooterLinks", cancellationToken);
                try
                {
                    sqlServer.FooterLinks.AddRange(links);
                    await sqlServer.SaveChangesAsync(cancellationToken);
                    foreach (var entry in sqlServer.ChangeTracker.Entries().ToList())
                    {
                        entry.State = EntityState.Detached;
                    }
                }
                finally
                {
                    await IdentityOffAsync(sqlServer, "FooterLinks", cancellationToken);
                }

                logger.LogInformation("Copy FooterLinks: {Count} rows", links.Count);
            }
        }

        await CopyAsync("SocialLinks", db => db.SocialLinks, identityInsert: true);
        await CopyAsync("FooterCopies", db => db.FooterCopies, identityInsert: true);
        {
            var pages = await sqlite.ContentPages.AsNoTracking().ToListAsync(cancellationToken);
            foreach (var p in pages)
            {
                p.OgImageMedia = null;
            }

            if (pages.Count > 0)
            {
                await IdentityOnAsync(sqlServer, "ContentPages", cancellationToken);
                try
                {
                    sqlServer.ContentPages.AddRange(pages);
                    await sqlServer.SaveChangesAsync(cancellationToken);
                    foreach (var entry in sqlServer.ChangeTracker.Entries().ToList())
                    {
                        entry.State = EntityState.Detached;
                    }
                }
                finally
                {
                    await IdentityOffAsync(sqlServer, "ContentPages", cancellationToken);
                }

                logger.LogInformation("Copy ContentPages: {Count} rows", pages.Count);
            }
        }

        {
            var discos = await sqlite.Discos.AsNoTracking().ToListAsync(cancellationToken);
            foreach (var d in discos)
            {
                d.LogoMedia = null;
            }

            if (discos.Count > 0)
            {
                await IdentityOnAsync(sqlServer, "Discos", cancellationToken);
                try
                {
                    sqlServer.Discos.AddRange(discos);
                    await sqlServer.SaveChangesAsync(cancellationToken);
                    foreach (var entry in sqlServer.ChangeTracker.Entries().ToList())
                    {
                        entry.State = EntityState.Detached;
                    }
                }
                finally
                {
                    await IdentityOffAsync(sqlServer, "Discos", cancellationToken);
                }

                logger.LogInformation("Copy Discos: {Count} rows", discos.Count);
            }
        }

        await CopyAsync("RegionHubs", db => db.RegionHubs, identityInsert: true);

        {
            var sections = await sqlite.HomepageSections.AsNoTracking().ToListAsync(cancellationToken);
            foreach (var s in sections)
            {
                s.Items = new List<HomepageItem>();
            }

            if (sections.Count > 0)
            {
                await IdentityOnAsync(sqlServer, "HomepageSections", cancellationToken);
                try
                {
                    sqlServer.HomepageSections.AddRange(sections);
                    await sqlServer.SaveChangesAsync(cancellationToken);
                    foreach (var entry in sqlServer.ChangeTracker.Entries().ToList())
                    {
                        entry.State = EntityState.Detached;
                    }
                }
                finally
                {
                    await IdentityOffAsync(sqlServer, "HomepageSections", cancellationToken);
                }

                logger.LogInformation("Copy HomepageSections: {Count} rows", sections.Count);
            }
        }
        {
            var items = await sqlite.HomepageItems.AsNoTracking().ToListAsync(cancellationToken);
            foreach (var i in items)
            {
                i.HomepageSection = null;
            }

            if (items.Count > 0)
            {
                await IdentityOnAsync(sqlServer, "HomepageItems", cancellationToken);
                try
                {
                    sqlServer.HomepageItems.AddRange(items);
                    await sqlServer.SaveChangesAsync(cancellationToken);
                    foreach (var entry in sqlServer.ChangeTracker.Entries().ToList())
                    {
                        entry.State = EntityState.Detached;
                    }
                }
                finally
                {
                    await IdentityOffAsync(sqlServer, "HomepageItems", cancellationToken);
                }

                logger.LogInformation("Copy HomepageItems: {Count} rows", items.Count);
            }
        }

        await CopyAsync("Faqs", db => db.Faqs, identityInsert: true);
        await CopyAsync("BlogPosts", db => db.BlogPosts, identityInsert: true);
        {
            var faqs = await sqlite.GuideFaqs.AsNoTracking().ToListAsync(cancellationToken);
            foreach (var f in faqs)
            {
                f.BlogPost = null;
            }

            if (faqs.Count > 0)
            {
                await IdentityOnAsync(sqlServer, "GuideFaqs", cancellationToken);
                try
                {
                    sqlServer.GuideFaqs.AddRange(faqs);
                    await sqlServer.SaveChangesAsync(cancellationToken);
                    foreach (var entry in sqlServer.ChangeTracker.Entries().ToList())
                    {
                        entry.State = EntityState.Detached;
                    }
                }
                finally
                {
                    await IdentityOffAsync(sqlServer, "GuideFaqs", cancellationToken);
                }

                logger.LogInformation("Copy GuideFaqs: {Count} rows", faqs.Count);
            }
        }

        await CopyAsync("RedirectRules", db => db.RedirectRules, identityInsert: true);
        await CopyAsync("ContactMessages", db => db.ContactMessages, identityInsert: true);
        await CopyAsync("AuditLogs", db => db.AuditLogs, identityInsert: true);
        await CopyAsync("NotFoundLogs", db => db.NotFoundLogs, identityInsert: true);
        await CopyAsync("JobListings", db => db.JobListings, identityInsert: true);

        await tx.CommitAsync(cancellationToken);
        return "SQLite → SQL Server data copy completed.";
    }
}

