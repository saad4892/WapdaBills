using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WapdaBill.Data;
using WapdaBill.Models;
using WapdaBill.Services;

namespace WapdaBill.Tests;

/// <summary>
/// Region card images on /regions (Saad 2026-12-12): the slug mapping must
/// line up with SiteNav.RegionLandings, and the stored image path
/// (ContentSettings "regioncards", "{slug}.image") must fall back to the
/// shipped illustration when absent or blank — the same resolution the
/// Regions view and the Admin → Pages → Regions form rely on.
/// </summary>
public sealed class RegionCardTests
{
    /// <summary>In-memory connections must stay rooted or EF closes them.</summary>
    private static readonly List<SqliteConnection> OpenConnections = [];

    private static AppDbContext CreateDb()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        OpenConnections.Add(connection);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var db = new AppDbContext(options);
        db.Database.EnsureCreated();
        return db;
    }

    [Fact]
    public void Cards_MatchRegionLandings_InOrder()
    {
        Assert.Equal(
            SiteNav.RegionLandings.Select(link => link.Href),
            RegionCards.All.Select(card => card.Href));
        Assert.Equal(
            ["punjab", "sindh", "kpk", "balochistan", "kashmir-gb"],
            RegionCards.All.Select(card => card.Slug));
        foreach (var card in RegionCards.All)
        {
            Assert.Equal($"/uploads/regions-real/{card.Slug}.webp", card.DefaultImage);
            Assert.Equal(card.Slug + ".image", card.Key);
            Assert.False(string.IsNullOrWhiteSpace(card.Alt));
            Assert.Same(card, RegionCards.ForHref(card.Href));
        }
    }

    [Fact]
    public void Image_FallsBackToShippedDefault_WhenNoRowStored()
    {
        var content = new ContentSettingsService(CreateDb());
        foreach (var card in RegionCards.All)
        {
            Assert.Equal(card.DefaultImage, content.Get(RegionCards.Group, card.Key, card.DefaultImage));
        }
    }

    [Fact]
    public void Image_FallsBackToShippedDefault_WhenStoredValueBlank()
    {
        var db = CreateDb();
        db.ContentSettings.Add(new ContentSetting
        {
            Group = RegionCards.Group,
            Key = "punjab.image",
            Value = "  ",
            UpdatedAt = DateTime.UtcNow,
        });
        db.SaveChanges();

        var content = new ContentSettingsService(db);
        var punjab = RegionCards.All[0];
        Assert.Equal(punjab.DefaultImage, content.Get(RegionCards.Group, punjab.Key, punjab.DefaultImage));
    }

    [Fact]
    public void Image_UsesUploadedPath_WhenStored()
    {
        var db = CreateDb();
        db.ContentSettings.Add(new ContentSetting
        {
            Group = RegionCards.Group,
            Key = "sindh.image",
            Value = "/media/abc123.jpg",
            UpdatedAt = DateTime.UtcNow,
        });
        db.SaveChanges();

        var content = new ContentSettingsService(db);
        var sindh = RegionCards.All[1];
        Assert.Equal("/media/abc123.jpg", content.Get(RegionCards.Group, sindh.Key, sindh.DefaultImage));
    }
}
