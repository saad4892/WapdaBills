using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WapdaBill.Data;
using WapdaBill.Models;

namespace WapdaBill.ViewComponents;

public class LatestContentViewComponent : ViewComponent
{
    private readonly AppDbContext _db;

    public LatestContentViewComponent(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        // Guides only (Saad 2026-12-08): the Careers column was removed
        // from the homepage section, so the component fetches the 6
        // latest published guides. Same ordering as before, so the 3
        // guides already shown stay first, followed by the next 3.
        // JobListings are untouched — careers pages/routes still work.
        var guides = await _db.BlogPosts
            .Where(post => post.IsPublished)
            .OrderByDescending(post => post.PublishedAt)
            .Take(6)
            .ToListAsync();
        return View(new LatestContentModel { Guides = guides });
    }
}

public sealed class LatestContentModel
{
    public required List<BlogPost> Guides { get; init; }
}
