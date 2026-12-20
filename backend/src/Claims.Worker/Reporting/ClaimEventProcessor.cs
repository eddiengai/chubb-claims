using Claims.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Claims.Worker.Reporting;

/// <summary>
/// Applies one claim event to the reporting read model. It has no Kafka code, so it can be
/// unit-tested by handing it events directly.
///
/// Guarantees:
///  - Idempotent: an EventId that was already processed is skipped (at-least-once delivery from the outbox).
///  - Out-of-order safe: an older event never overwrites newer claim state.
///  - Atomic: claim state, market totals, notification and the idempotency record are saved together.
/// </summary>
public class ClaimEventProcessor(ReportingDbContext db, TimeProvider time, ILogger<ClaimEventProcessor> logger)
{
    /// <returns>true if applied, false if it was a duplicate.</returns>
    public async Task<bool> ProcessAsync(ClaimEvent evt, CancellationToken ct = default)
    {
        if (await db.ProcessedEvents.AnyAsync(e => e.EventId == evt.EventId, ct))
        {
            logger.LogInformation("Skipping duplicate event {EventId} ({Type})", evt.EventId, evt.EventType);
            return false;
        }

        var now = time.GetUtcNow().UtcDateTime;
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await UpsertClaimAsync(evt, ct);
        AddNotification(evt);
        db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType, ProcessedAt = now });
        await db.SaveChangesAsync(ct);

        await RecalculateMarketAsync(evt.Market, evt.Currency, now, ct);
        await db.SaveChangesAsync(ct);

        await tx.CommitAsync(ct);
        logger.LogInformation("Processed {Type} for {ClaimNumber} ({Status}, reserve {Reserve} {Currency})",
            evt.EventType, evt.ClaimNumber, evt.Status, evt.ReserveAmount, evt.Currency);
        return true;
    }

    private async Task UpsertClaimAsync(ClaimEvent evt, CancellationToken ct)
    {
        var claim = await db.TrackedClaims.FindAsync([evt.ClaimId], ct);
        if (claim is null)
        {
            claim = new TrackedClaim { ClaimId = evt.ClaimId };
            db.TrackedClaims.Add(claim);
        }
        else if (evt.OccurredAt < claim.LastEventAt)
        {
            return; // stale event: we already hold newer state for this claim
        }

        claim.ClaimNumber = evt.ClaimNumber;
        claim.Market = evt.Market;
        claim.Currency = evt.Currency;
        claim.Status = evt.Status;
        claim.IsOpen = evt.IsOpen;
        claim.ReserveAmount = evt.ReserveAmount;
        claim.LastEventAt = evt.OccurredAt;
    }

    /// <summary>
    /// Recomputes the market total from tracked claims rather than adding/subtracting deltas, so the
    /// figure can't drift if an event is missed or replayed. (Summed in memory: SQLite cannot SUM decimals.)
    /// </summary>
    private async Task RecalculateMarketAsync(string market, string currency, DateTime now, CancellationToken ct)
    {
        var open = await db.TrackedClaims.Where(c => c.Market == market && c.IsOpen).ToListAsync(ct);

        var row = await db.OutstandingReserves.FindAsync([market], ct);
        if (row is null)
        {
            row = new OutstandingReserveByMarket { Market = market, Currency = currency };
            db.OutstandingReserves.Add(row);
        }

        row.OpenClaimCount = open.Count;
        row.TotalOutstandingReserve = open.Sum(c => c.ReserveAmount);
        row.UpdatedAt = now;
    }

    private void AddNotification(ClaimEvent evt)
    {
        var (recipient, message) = NotificationFor(evt);
        if (recipient is null || message is null) return;

        db.Notifications.Add(new Notification
        {
            Id = Guid.NewGuid(),
            RecipientId = recipient.Value,
            ClaimId = evt.ClaimId,
            ClaimNumber = evt.ClaimNumber,
            Message = message,
            CreatedAt = evt.OccurredAt, // when it happened, not when we processed it
        });
    }

    /// <summary>Who should hear about this event, and what we would tell them by email/SMS.</summary>
    public static (Guid? Recipient, string? Message) NotificationFor(ClaimEvent evt) =>
        (evt.EventType, evt.PreviousStatus, evt.Status) switch
        {
            (ClaimEventTypes.ClaimSubmitted, _, _) =>
                (evt.ClaimantId, $"We've received your claim {evt.ClaimNumber}. We'll let you know when an officer picks it up."),
            (ClaimEventTypes.ClaimStatusChanged, "Submitted", "UnderReview") =>
                (evt.ClaimantId, $"Your claim {evt.ClaimNumber} is now being reviewed by a claims officer."),
            (ClaimEventTypes.ClaimStatusChanged, _, "InfoRequested") =>
                (evt.ClaimantId, $"We need more information on claim {evt.ClaimNumber}: {evt.Message}"),
            (ClaimEventTypes.ClaimStatusChanged, "InfoRequested", "UnderReview") when evt.AssignedOfficerId is not null =>
                (evt.AssignedOfficerId, $"The claimant has responded on claim {evt.ClaimNumber}."),
            (ClaimEventTypes.ClaimStatusChanged, _, "Approved") =>
                (evt.ClaimantId, $"Good news: claim {evt.ClaimNumber} has been approved. {evt.Message}"),
            (ClaimEventTypes.ClaimStatusChanged, _, "Rejected") =>
                (evt.ClaimantId, $"Claim {evt.ClaimNumber} was not approved. Reason: {evt.Message}"),
            (ClaimEventTypes.ClaimStatusChanged, _, "Settled") =>
                (evt.ClaimantId, $"Payment for claim {evt.ClaimNumber} has been made. This claim is now closed."),
            _ => (null, null),
        };
}
