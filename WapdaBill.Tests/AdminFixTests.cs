using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WapdaBill.Data;
using WapdaBill.Models;
using WapdaBill.Services;

namespace WapdaBill.Tests;

/// <summary>
/// Admin UX fix list (Saad 2026-12-12): guide bodies render in both the old
/// plain-text format and editor HTML (issue 0/2), undo snapshots round-trip
/// (issue 9), duplicate Site content fields are hidden (issues 1/15), and
/// the dummy test guide is unpublished at startup (issue 11).
/// </summary>
public sealed class AdminFixTests
{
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
    public void GuideBody_OldPlainText_StillRendersThroughConverter()
    {
        var body = "First paragraph.\n\n## A heading\n\n- one\n- two\n\nUse **bold** and [a link](/lesco-bill).";
        Assert.False(GuideBody.IsHtml(body));
        var html = GuideBody.Render(body);
        Assert.Contains("<h2>A heading</h2>", html);
        Assert.Contains("<li>one</li>", html);
        Assert.Contains("<strong>bold</strong>", html);
        Assert.Contains("<a href=\"/lesco-bill\">a link</a>", html);
    }

    [Fact]
    public void GuideBody_EditorHtml_RendersAsIs()
    {
        var body = "<h2>Heading</h2><p>Text with <strong>bold</strong> and " +
                   "<a href=\"/lesco-bill\">internal link</a>.</p>" +
                   "<table><tbody><tr><td>Cell</td></tr></tbody></table>" +
                   "<p><img src=\"/media/x.jpg\" alt=\"Bill photo\"></p>";
        Assert.True(GuideBody.IsHtml(body));
        Assert.Equal(body, GuideBody.Render(body));
        Assert.Equal(body, GuideBody.ToEditorHtml(body));
    }

    [Fact]
    public void GuideBody_PlainText_LoadsIntoEditorAsHtml()
    {
        var editorHtml = GuideBody.ToEditorHtml("Intro.\n\n## Steps\n\n1. First\n2. Second");
        Assert.Contains("<h2>Steps</h2>", editorHtml);
        Assert.Contains("<ol>", editorHtml);
        Assert.DoesNotContain("##", editorHtml);
    }


    [Fact]
    public void GuideBody_ExtractFaqs_PlainText_MovesToStandardFaqBlock()
    {
        var body = "Intro.\n\n## Frequently asked questions\n\n" +
                   "**Why is my bill high?**\n\nBecause of [fuel adjustment](/unit-rates-tariff).\n\n" +
                   "**What is FPA?**\n\nFuel price adjustment.";
        var (stripped, faqs) = GuideBody.ExtractFaqs(body);
        Assert.DoesNotContain("Frequently asked questions", stripped);
        Assert.Equal(2, faqs.Count);
        Assert.Equal("Why is my bill high?", faqs[0].Question);
        Assert.Equal("Because of fuel adjustment.", faqs[0].Answer);
    }

    [Fact]
    public void GuideBody_ExtractFaqs_Html_MovesToStandardFaqBlock()
    {
        var body = "<p>Intro.</p><h2>Frequently asked questions</h2>" +
                   "<p><strong>Why is my bill high?</strong></p><p>Fuel adjustment.</p>" +
                   "<h3>What is FPA?</h3><p>Fuel price adjustment.</p>";
        var (stripped, faqs) = GuideBody.ExtractFaqs(body);
        Assert.DoesNotContain("Frequently asked questions", stripped);
        Assert.Equal(2, faqs.Count);
        Assert.Equal("What is FPA?", faqs[1].Question);
    }

    [Fact]
    public void UndoSnapshot_JsonRoundTrips_IncludingDeletedRows()
    {
        var snapshot = new UndoSnapshot("LESCO page", new DateTime(2026, 12, 12, 16, 0, 0, DateTimeKind.Utc),
        [
            new UndoEntry("providers", "disco.lesco.body", "<p>old</p>"),
            new UndoEntry("providers", "disco.lesco.hero", null),
        ]);
        var parsed = UndoSnapshot.FromJson(snapshot.ToJson());
        Assert.NotNull(parsed);
        Assert.Equal("LESCO page", parsed!.Label);
        Assert.Equal(2, parsed.Entries.Count);
        Assert.Equal("<p>old</p>", parsed.Entries[0].Value);
        Assert.Null(parsed.Entries[1].Value);
        Assert.Null(UndoSnapshot.FromJson(""));
        Assert.Null(UndoSnapshot.FromJson("not json"));
    }

    [Fact]
    public void HiddenFields_DuplicatesAndLockedMenu_AreHidden()
    {
        // Issue 15: admin menu labels locked.
        Assert.True(AdminHelp.IsHiddenField("brand", "adminstrip.desk"));
        Assert.True(AdminHelp.IsHiddenField("brand", "adminstrip.logout"));
        Assert.False(AdminHelp.IsHiddenField("brand", "name"));
        // Issue 1: DISCO article + page name canonical in Pages.
        Assert.True(AdminHelp.IsHiddenField("providers", "disco.lesco.body"));
        Assert.True(AdminHelp.IsHiddenField("providers", "nav.disco.lesco.title"));
        Assert.False(AdminHelp.IsHiddenField("providers", "disco.lesco.coverage"));
        Assert.False(AdminHelp.IsHiddenField("providers", "disco.ajk.body")); // intro paragraph
        Assert.False(AdminHelp.IsHiddenField("providers", "nav.disco.lesco.description"));
        // Issue 1: tool title/meta/name/body/FAQs canonical in Pages.
        Assert.True(AdminHelp.IsHiddenField("tools.meter", "body"));
        Assert.True(AdminHelp.IsHiddenField("tools.meter", "seo.title"));
        Assert.True(AdminHelp.IsHiddenField("tools.meter", "faq.1.q"));
        Assert.False(AdminHelp.IsHiddenField("tools.meter", "lead"));
        // Tools hub has no Pages form — its fields stay editable here.
        Assert.False(AdminHelp.IsHiddenField("tools.hub", "seo.title"));
        Assert.False(AdminHelp.IsHiddenField("tools.hub", "title"));
        // Issue 1: homepage FAQs canonical in Pages → Homepage.
        Assert.True(AdminHelp.IsHiddenField("sections", "homefaq.1.q"));
        Assert.False(AdminHelp.IsHiddenField("faqs", "faq.1.q")); // /faqs page, only place
    }

    [Fact]
    public void RichText_OnlyBodyArticleFields()
    {
        Assert.True(AdminHelp.IsRichTextField("providers", "disco.lesco.body"));
        Assert.True(AdminHelp.IsRichTextField("tools.bill", "body"));
        Assert.False(AdminHelp.IsRichTextField("providers", "disco.ajk.body"));
        Assert.False(AdminHelp.IsRichTextField("legal", "legal.privacy.s1.p1"));
    }

    [Fact]
    public async Task DummyGuide_IsUnpublished_RealGuidesUntouched()
    {
        await using var db = CreateDb();
        db.BlogPosts.AddRange(
            new BlogPost { Title = "Test Page - Dummy Content", Slug = "test-page-dummy-content", Body = "x", IsPublished = true },
            new BlogPost { Title = "How to check your bill", Slug = "how-to-check-bill", Body = "y", IsPublished = true },
            new BlogPost { Title = "Test Page - Dummy Content", Slug = "already-hidden", Body = "z", IsPublished = false });
        await db.SaveChangesAsync();

        await ContentSeeder.UnpublishDummyGuideAsync(db);

        var posts = await db.BlogPosts.AsNoTracking().OrderBy(p => p.Slug).ToListAsync();
        Assert.False(posts.Single(p => p.Slug == "test-page-dummy-content").IsPublished);
        Assert.True(posts.Single(p => p.Slug == "how-to-check-bill").IsPublished);
        Assert.Equal(3, posts.Count); // row kept, never deleted
    }

    [Fact]
    public void CharLimits_Title60_Description150()
    {
        Assert.Equal(60, AdminHelp.CharLimit("tools.meter", "seo.title"));
        Assert.Equal(150, AdminHelp.CharLimit("tools.meter", "description"));
        Assert.Null(AdminHelp.CharLimit("tools.meter", "lead"));
    }
}
