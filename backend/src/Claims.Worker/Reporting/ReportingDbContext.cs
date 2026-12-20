using Microsoft.EntityFrameworkCore;

namespace Claims.Worker.Reporting;

/// <summary>
/// The worker's own database (claims-reporting.db). It is a read model built ONLY from Kafka events.
/// The worker never reads Claims.Api's tables. Because it is derived data, it can be deleted
/// and rebuilt by replaying the topic from the beginning.
/// </summary>
public class ReportingDbContext(DbContextOptions<ReportingDbContext> options) : DbContext(options)
{
    public DbSet<TrackedClaim> TrackedClaims => Set<TrackedClaim>();
    public DbSet<OutstandingReserveByMarket> OutstandingReserves => Set<OutstandingReserveByMarket>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<TrackedClaim>().HasKey(c => c.ClaimId);
        b.Entity<TrackedClaim>().HasIndex(c => c.Market);
        b.Entity<OutstandingReserveByMarket>().HasKey(r => r.Market);
        b.Entity<Notification>().HasIndex(n => n.RecipientId);
        b.Entity<ProcessedEvent>().HasKey(e => e.EventId);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder cb) =>
        cb.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
}

/// <summary>The worker's latest known state of each claim (from the last event it saw).</summary>
public class TrackedClaim
{
    public Guid ClaimId { get; set; }
    public string ClaimNumber { get; set; } = "";
    public string Market { get; set; } = "";
    public string Currency { get; set; } = "";
    public string Status { get; set; } = "";
    public bool IsOpen { get; set; }
    public decimal ReserveAmount { get; set; }
    public DateTime LastEventAt { get; set; }
}

/// <summary>
/// Outstanding liability per market: the sum of case reserves on claims that are still open.
/// Per market because each market has its own currency; amounts are never added across currencies.
/// </summary>
public class OutstandingReserveByMarket
{
    public string Market { get; set; } = "";
    public string Currency { get; set; } = "";
    public int OpenClaimCount { get; set; }
    public decimal TotalOutstandingReserve { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Simulated outbound message (stands in for email/SMS).</summary>
public class Notification
{
    public Guid Id { get; set; }
    public Guid RecipientId { get; set; }
    public Guid ClaimId { get; set; }
    public string ClaimNumber { get; set; } = "";
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

/// <summary>Idempotency record: events already applied. Delivery is at-least-once, so duplicates are skipped.</summary>
public class ProcessedEvent
{
    public Guid EventId { get; set; }
    public string EventType { get; set; } = "";
    public DateTime ProcessedAt { get; set; }
}
