using System.Text.Json;
using Claims.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Infrastructure;

public class ClaimsDbContext(DbContextOptions<ClaimsDbContext> options) : DbContext(options)
{
    public DbSet<Claimant> Claimants => Set<Claimant>();
    public DbSet<Officer> Officers => Set<Officer>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<ClaimStatusHistory> ClaimStatusHistory => Set<ClaimStatusHistory>();
    public DbSet<InfoRequest> InfoRequests => Set<InfoRequest>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Claimant>().HasIndex(c => c.Email).IsUnique();
        b.Entity<Officer>().HasIndex(o => o.Email).IsUnique();

        b.Entity<Policy>(p =>
        {
            p.HasIndex(x => x.PolicyNumber).IsUnique();
            p.HasOne(x => x.Claimant).WithMany().HasForeignKey(x => x.ClaimantId);
        });

        b.Entity<Claim>(c =>
        {
            c.HasIndex(x => x.ClaimNumber).IsUnique();
            c.HasIndex(x => x.Status);
            c.HasIndex(x => x.AssignedOfficerId);
            c.HasOne(x => x.Policy).WithMany().HasForeignKey(x => x.PolicyId);
            c.HasOne(x => x.Claimant).WithMany().HasForeignKey(x => x.ClaimantId);
            c.HasOne(x => x.AssignedOfficer).WithMany().HasForeignKey(x => x.AssignedOfficerId);
            c.HasMany(x => x.History).WithOne().HasForeignKey(h => h.ClaimId);
            c.HasMany(x => x.InfoRequests).WithOne().HasForeignKey(r => r.ClaimId);
            c.Ignore(x => x.PendingEvents);
            c.Ignore(x => x.IsOpen);
        });

        // Child ids are generated in the domain (Guid.NewGuid). Telling EF they are never store-generated
        // makes it INSERT new children found on a tracked claim, instead of assuming they already exist.
        b.Entity<ClaimStatusHistory>().Property(h => h.Id).ValueGeneratedNever();
        b.Entity<InfoRequest>().Property(r => r.Id).ValueGeneratedNever();
        b.Entity<InfoRequest>().Ignore(r => r.IsOpen);
        b.Entity<OutboxMessage>().HasIndex(m => new { m.ProcessedAt, m.OccurredAt });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder cb)
    {
        // Store enums as readable strings rather than integers.
        cb.Properties<ClaimStatus>().HaveConversion<string>();
        cb.Properties<ClaimType>().HaveConversion<string>();
        cb.Properties<Market>().HaveConversion<string>();
        cb.Properties<StaffRole>().HaveConversion<string>();
        cb.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    /// <summary>
    /// Transactional outbox: domain events raised by claims are written to OutboxMessages in the
    /// SAME SaveChanges call (one SQLite transaction) as the state change itself. Either both are
    /// stored or neither is, so an event can never be lost or published for a change that was rolled back.
    /// </summary>
    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var claimsWithEvents = ChangeTracker.Entries<Claim>()
            .Select(e => e.Entity)
            .Where(c => c.PendingEvents.Count > 0)
            .ToList();

        foreach (var claim in claimsWithEvents)
        {
            foreach (var evt in claim.PendingEvents)
            {
                OutboxMessages.Add(new OutboxMessage
                {
                    Id = evt.EventId,
                    Type = evt.EventType,
                    Key = evt.ClaimId.ToString(),
                    Payload = JsonSerializer.Serialize(evt),
                    OccurredAt = evt.OccurredAt,
                });
            }
            claim.ClearPendingEvents();
        }

        return await base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges() =>
        throw new NotSupportedException("Use SaveChangesAsync so domain events reach the outbox.");
}
