
using Core;

using Microsoft.EntityFrameworkCore;

namespace HistoryService;

public class HistoryDbContext : DbContext
{
    public HistoryDbContext(DbContextOptions<HistoryDbContext> o) : base(o) { }
    public DbSet<AskedEventEntity> AskedEvents => Set<AskedEventEntity>();
    public DbSet<SessionState> Sessions => Set<SessionState>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<AskedEventEntity>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.SessionId, x.Day, x.Subject }).IsUnique();
        });

        mb.Entity<SessionState>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.LessonsJson).IsRequired().HasColumnType("jsonb");
        });
    }
}

public class AskedEventEntity
{
    public long Id { get; set; }
    public Guid SessionId { get; set; }
    public int Day { get; set; }
    public Subject Subject { get; set; }
    public bool Asked { get; set; }
}

public class SessionState
{
    public Guid Id { get; set; }
    public int CurrentDay { get; set; }
    public double Satisfaction { get; set; }
    public bool DroppedOut { get; set; }
    public bool Finished { get; set; }
    public string StrategyName { get; set; } = "";
    public int SemesterDays { get; set; }
    public string LessonsJson { get; set; } = "[]";
}