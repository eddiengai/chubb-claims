namespace Claims.Contracts;

/// <summary>Kafka topic names shared by producer (Claims.Api) and consumers (Claims.Worker).</summary>
public static class Topics
{
    public const string ClaimEvents = "claim-events";
}

/// <summary>Event types published on <see cref="Topics.ClaimEvents"/>.</summary>
public static class ClaimEventTypes
{
    public const string ClaimSubmitted = "ClaimSubmitted";
    public const string ClaimStatusChanged = "ClaimStatusChanged";
    public const string ReserveAdjusted = "ReserveAdjusted";
}

/// <summary>
/// Integration event describing something that happened to a claim.
/// It carries the claim's current state (status, reserve, market), not just the delta
/// ("event-carried state transfer"), so consumers can build their own read models
/// without calling back into Claims.Api, and applying the same event twice is harmless.
/// Messages are keyed by ClaimId, so events for one claim stay ordered within a partition.
/// </summary>
public sealed record ClaimEvent(
    Guid EventId,
    string EventType,
    Guid ClaimId,
    string ClaimNumber,
    Guid ClaimantId,
    Guid? AssignedOfficerId,
    string ClaimType,
    string Market,
    string Currency,
    string? PreviousStatus,
    string Status,
    bool IsOpen,
    decimal ReserveAmount,
    string? Message,
    DateTime OccurredAt);
