namespace Fetih.Web.Audit;

using System.ComponentModel.DataAnnotations.Schema;
using Fetih.Game.Database.Models;
using Microsoft.EntityFrameworkCore;

[Table("web_announcement")]
public class DbWebAnnouncement
{
    public uint ID { get; set; }
    public string Title { get; set; } = "";
    public string Channel { get; set; } = "Center";
    public string Message { get; set; } = "";
    public uint IntervalMinutes { get; set; }
    public bool Enabled { get; set; }
    public DateTime? StartAt { get; set; }
    public DateTime? EndAt { get; set; }
    public DateTime? LastSentAt { get; set; }
    public uint CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// Web-owned tables in the game schema (audit, scheduled announcements, queue, server settings).
public class WebDbContext(DbContextOptions<WebDbContext> options) : DbContext(options)
{
    public DbSet<DbWebAudit> Audit { get; set; }
    public DbSet<DbWebAnnouncement> Announcements { get; set; }
    public DbSet<DbBroadcast> Queue { get; set; }
    public DbSet<DbServerSettings> Settings { get; set; }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<ulong>().HaveConversion<long>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<DbWebAudit>(e => e.HasKey(x => x.ID));
        builder.Entity<DbWebAnnouncement>(e => e.HasKey(x => x.ID));
        builder.Entity<DbBroadcast>(e => e.HasKey(x => x.ID));
        builder.Entity<DbServerSettings>(e => e.HasKey(x => x.ID));
    }
}
