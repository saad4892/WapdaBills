using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WapdaBill.Data;

namespace WapdaBill.Controllers;

public class JobsController : Controller
{
    private readonly AppDbContext _db;

    public JobsController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet("/careers")]
    public async Task<IActionResult> Index()
    {
        // Careers pages stay live for readers of the fake-job-fee guide,
        // but they are off-topic for this site's search presence: noindex.
        ViewData["Robots"] = "noindex, nofollow";
        ViewData["NoCanonical"] = true;
        ViewData["Title"] = "Electricity careers in Pakistan";
        ViewData["Description"] = "Where LESCO, MEPCO, PESCO, HAZECO and PITC publish their own recruitment notices. These pages do not take applications or fees.";
        ViewData["Keywords"] = "LESCO jobs, MEPCO jobs, PESCO jobs, HAZECO jobs, PITC careers, WAPDA recruitment";
        var jobs = await _db.JobListings
            .Where(job => job.IsPublished)
            .OrderByDescending(job => job.PublishedAt)
            .ToListAsync();
        return View(jobs);
    }

    [HttpGet("/careers/{id:int}")]
    public async Task<IActionResult> Detail(int id)
    {
        var job = await _db.JobListings.FirstOrDefaultAsync(item => item.Id == id && item.IsPublished);
        if (job is null)
        {
            return NotFound();
        }

        ViewData["Title"] = job.Title;
        ViewData["Description"] = string.IsNullOrWhiteSpace(job.MetaDescription) ? job.Summary : job.MetaDescription;
        ViewData["Keywords"] = job.MetaKeywords;
        ViewData["Robots"] = "noindex, nofollow";
        ViewData["NoCanonical"] = true;
        return View(job);
    }
}
