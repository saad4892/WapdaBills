using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using WapdaBill.Models;
using WapdaBill.Services;

namespace WapdaBill.Controllers;

public class HomeController : Controller
{
    public IActionResult Index(string? company, string? region)
    {
        ViewData["Title"] = "Check Electricity Bill Online in Pakistan | WAPDA Bills";
        ViewData["Description"] =
            "Check your duplicate electricity bill online in Pakistan for LESCO, MEPCO, IESCO, K-Electric and all DISCOs. Free, fast, by reference number.";
        ViewData["Keywords"] =
            "check electricity bill online Pakistan, LESCO bill, MEPCO bill, IESCO bill, FESCO bill, K-Electric bill, duplicate bill, reference number";

        var form = new LookupForm();
        var disco = DiscoCatalog.Find(company);
        if (disco is not null)
        {
            form.Company = disco.Code;
            form.Region = !string.IsNullOrWhiteSpace(region) && disco.Regions.Contains(region)
                ? region
                : disco.Regions[0];
        }
        else if (!string.IsNullOrWhiteSpace(region)
                 && DiscoCatalog.Regions.Any(r => r.Key == region))
        {
            form.Region = region;
        }

        return View(form);
    }

    /// <summary>
    /// Branded 404 page (via UseStatusCodePagesWithReExecute). API paths keep
    /// their bare status code so /api/* never returns an HTML page.
    /// </summary>
    public new IActionResult NotFound()
    {
        var feature = HttpContext.Features.Get<IStatusCodeReExecuteFeature>();
        if (feature?.OriginalPath.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) == true)
        {
            // IStatusCodeReExecuteFeature carries no status code; during
            // re-execution Response.StatusCode is still the original one.
            return StatusCode(Response.StatusCode);
        }

        if (feature is null)
        {
            // Direct visit to /Home/NotFound — still a 404.
            Response.StatusCode = StatusCodes.Status404NotFound;
        }

        ViewData["Title"] = "Page not found | WAPDA Bills";
        ViewData["Description"] = "The page you asked for does not exist on iWAPDA Bills. Check your electricity bill or browse the guides.";
        ViewData["Robots"] = "noindex, nofollow";
        ViewData["NoCanonical"] = true;
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        ViewData["Title"] = "Something went wrong | WAPDA Bills";
        ViewData["Description"] = "An error occurred while processing your request. Please try again — if it keeps happening, come back in a few minutes.";
        ViewData["Robots"] = "noindex, nofollow";
        ViewData["NoCanonical"] = true;
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
