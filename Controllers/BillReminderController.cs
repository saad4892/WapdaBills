using System.Collections.Concurrent;
using Microsoft.AspNetCore.Mvc;
using WapdaBill.Data;
using WapdaBill.Models;
using WapdaBill.Services;

namespace WapdaBill.Controllers;

/// <summary>Public Bill Reminder popup signup endpoint (rate limited).</summary>
public class BillReminderController : Controller
{
    private readonly BillReminders _reminders;
    private readonly AppDbContext _db;
    private static readonly ConcurrentDictionary<string, List<DateTime>> Hits = new();

    public BillReminderController(BillReminders reminders, AppDbContext db)
    {
        _reminders = reminders;
        _db = db;
    }

    public record SignupRequest(string? Email, string? Reference, string? Source);

    [HttpPost("/api/bill-reminder")]
    public async Task<IActionResult> Signup([FromBody] SignupRequest request)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var now = DateTime.UtcNow;
        var list = Hits.GetOrAdd(ip, _ => new List<DateTime>());
        lock (list)
        {
            list.RemoveAll(t => t < now.AddMinutes(-10));
            if (list.Count >= 5)
                return StatusCode(429, new { ok = false, error = "Too many requests. Please try again in a few minutes." });
            list.Add(now);
        }

        var (ok, duplicate, error) = _reminders.Add(request.Email, request.Reference, request.Source);
        if (!ok) return BadRequest(new { ok = false, error });

        if (!duplicate)
        {
            try
            {
                _db.AdminNotifications.Add(new AdminNotification
                {
                    Action = "Created",
                    Title = $"New bill reminder signup: {(request.Email ?? "").Trim().ToLowerInvariant()}",
                    Url = "/admin/reminders",
                    IsRead = false,
                    CreatedAt = DateTime.UtcNow,
                });
                await _db.SaveChangesAsync();
            }
            catch { /* notification must never break signup */ }
        }
        return Json(new { ok = true, duplicate });
    }
}
