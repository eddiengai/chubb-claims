using Claims.Contracts;
using Claims.Worker.Reporting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Claims.Worker.Tests;

/// <summary>
/// Tests the consumer's logic by handing it events directly (no Kafka), against an in-memory SQLite DB.
/// </summary>
public sealed class ClaimEventProcessorTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ReportingDbContext _db;
    private readonly ClaimEventProcessor _processor;
    private static readonly DateTime T0 = new(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);

    private static readonly Guid Claimant = Guid.NewGuid();
    private static readonly Guid Officer = Guid.NewGuid();

    public ClaimEventProcessorTests()
    {
        _connection.Open();
        _db = new ReportingDbContext(new DbContextOptionsBuilder<ReportingDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _processor = new ClaimEventProcessor(_db, TimeProvider.System, NullLogger<ClaimEventProcessor>.Instance);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static ClaimEvent Event(Guid claimId, string type, string status, decimal reserve, DateTime at,
        string market = "Malaysia", string currency = "MYR", string? previous = null, string? message = null) =>
        new(Guid.NewGuid(), type, claimId, $"CLM-{claimId.ToString()[..4]}", Claimant, Officer, "Motor",
            market, currency, previous, status, IsOpen: status is not ("Settled" or "Rejected"), reserve, message, at);

    private async Task<OutstandingReserveByMarket> Market(string market) =>
        await _db.OutstandingReserves.AsNoTracking().SingleAsync(r => r.Market == market);

    [Fact]
    public async Task Submitted_claims_add_to_market_outstanding_reserve()
    {
        await _processor.ProcessAsync(Event(Guid.NewGuid(), ClaimEventTypes.ClaimSubmitted, "Submitted", 8_000m, T0));
        await _processor.ProcessAsync(Event(Guid.NewGuid(), ClaimEventTypes.ClaimSubmitted, "Submitted", 20_000m, T0));

        var my = await Market("Malaysia");
        Assert.Equal(2, my.OpenClaimCount);
        Assert.Equal(28_000m, my.TotalOutstandingReserve);
    }

    [Fact]
    public async Task Closing_a_claim_removes_it_from_outstanding_reserve()
    {
        var claimId = Guid.NewGuid();
        await _processor.ProcessAsync(Event(claimId, ClaimEventTypes.ClaimSubmitted, "Submitted", 8_000m, T0));
        await _processor.ProcessAsync(Event(claimId, ClaimEventTypes.ClaimStatusChanged, "Rejected", 8_000m, T0.AddHours(1), previous: "UnderReview"));

        var my = await Market("Malaysia");
        Assert.Equal(0, my.OpenClaimCount);
        Assert.Equal(0m, my.TotalOutstandingReserve);
    }

    [Fact]
    public async Task Reserve_adjustment_updates_total()
    {
        var claimId = Guid.NewGuid();
        await _processor.ProcessAsync(Event(claimId, ClaimEventTypes.ClaimSubmitted, "Submitted", 8_000m, T0));
        await _processor.ProcessAsync(Event(claimId, ClaimEventTypes.ReserveAdjusted, "UnderReview", 12_500m, T0.AddHours(1)));

        Assert.Equal(12_500m, (await Market("Malaysia")).TotalOutstandingReserve);
    }

    [Fact]
    public async Task Duplicate_event_is_applied_only_once()
    {
        var evt = Event(Guid.NewGuid(), ClaimEventTypes.ClaimSubmitted, "Submitted", 8_000m, T0);

        Assert.True(await _processor.ProcessAsync(evt));
        Assert.False(await _processor.ProcessAsync(evt)); // redelivered by Kafka / outbox retry

        var my = await Market("Malaysia");
        Assert.Equal(1, my.OpenClaimCount);
        Assert.Equal(8_000m, my.TotalOutstandingReserve);
        Assert.Equal(1, await _db.Notifications.CountAsync());
    }

    [Fact]
    public async Task Older_event_does_not_overwrite_newer_state()
    {
        var claimId = Guid.NewGuid();
        await _processor.ProcessAsync(Event(claimId, ClaimEventTypes.ClaimStatusChanged, "Settled", 5_000m, T0.AddHours(2)));
        await _processor.ProcessAsync(Event(claimId, ClaimEventTypes.ClaimSubmitted, "Submitted", 8_000m, T0)); // arrives late

        var claim = await _db.TrackedClaims.AsNoTracking().SingleAsync(c => c.ClaimId == claimId);
        Assert.Equal("Settled", claim.Status);
        Assert.Equal(0, (await Market("Malaysia")).OpenClaimCount);
    }

    [Fact]
    public async Task Markets_are_totalled_separately_in_their_own_currency()
    {
        await _processor.ProcessAsync(Event(Guid.NewGuid(), ClaimEventTypes.ClaimSubmitted, "Submitted", 8_000m, T0));
        await _processor.ProcessAsync(Event(Guid.NewGuid(), ClaimEventTypes.ClaimSubmitted, "Submitted", 5_000m, T0, "Singapore", "SGD"));

        Assert.Equal(8_000m, (await Market("Malaysia")).TotalOutstandingReserve);
        var sg = await Market("Singapore");
        Assert.Equal(5_000m, sg.TotalOutstandingReserve);
        Assert.Equal("SGD", sg.Currency);
    }

    [Theory]
    [InlineData(ClaimEventTypes.ClaimStatusChanged, "UnderReview", "InfoRequested", true)]
    [InlineData(ClaimEventTypes.ClaimStatusChanged, "InfoRequested", "UnderReview", false)] // goes to the officer
    [InlineData(ClaimEventTypes.ReserveAdjusted, "UnderReview", "UnderReview", null)]        // internal: nobody notified
    public void Notifications_go_to_the_right_person(string type, string previous, string status, bool? toClaimant)
    {
        var evt = Event(Guid.NewGuid(), type, status, 1_000m, T0, previous: previous, message: "Send photos");
        var (recipient, message) = ClaimEventProcessor.NotificationFor(evt);

        if (toClaimant is null)
        {
            Assert.Null(recipient);
            return;
        }
        Assert.Equal(toClaimant.Value ? Claimant : Officer, recipient);
        Assert.False(string.IsNullOrWhiteSpace(message));
    }
}
