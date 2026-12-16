using Microsoft.EntityFrameworkCore;
using WapdaBill.Models;

namespace WapdaBill.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<BlogPost> BlogPosts => Set<BlogPost>();

    public DbSet<SiteSetting> SiteSettings => Set<SiteSetting>();

    public DbSet<ContentSetting> ContentSettings => Set<ContentSetting>();

    public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();

    public DbSet<CmsCustomPage> CmsCustomPages => Set<CmsCustomPage>();

    public DbSet<AdminNotification> AdminNotifications => Set<AdminNotification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ContentSetting>().HasIndex(setting => new { setting.Group, setting.Key }).IsUnique();
        modelBuilder.Entity<ContentSetting>().Property(setting => setting.Group).HasMaxLength(60);
        modelBuilder.Entity<ContentSetting>().Property(setting => setting.Key).HasMaxLength(120);
        modelBuilder.Entity<BlogPost>().HasIndex(post => post.Slug).IsUnique();
        modelBuilder.Entity<CmsCustomPage>().HasIndex(page => page.Slug).IsUnique();
        modelBuilder.Entity<ContactMessage>(entity =>
        {
            entity.Property(m => m.Name).HasMaxLength(80);
            entity.Property(m => m.Email).HasMaxLength(160);
            entity.Property(m => m.Message).HasMaxLength(2000);
            entity.Property(m => m.UserAgent).HasMaxLength(300);
        });
    }
}
