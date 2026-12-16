namespace WapdaBill.Models;

/// <summary>Admin notification (Saad 2026-12-16): every add / update /
/// delete in the admin panel lands here; the topbar bell shows the
/// unread count and /admin/notifications lists them.</summary>
public class AdminNotification
{
    public int Id { get; set; }
    public string Action { get; set; } = "Updated"; // Added / Updated / Deleted
    public string Title { get; set; } = "";
    public string? Url { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
