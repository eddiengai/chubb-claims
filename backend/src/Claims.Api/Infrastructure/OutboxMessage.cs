namespace Claims.Api.Infrastructure;

/// <summary>An event waiting to be published to Kafka (transactional outbox pattern).</summary>
public class OutboxMessage
{
    /// <summary>Same as the event's EventId, so consumers can de-duplicate on it.</summary>
    public Guid Id { get; set; }
    public string Type { get; set; } = "";
    /// <summary>Kafka message key (the ClaimId), which keeps one claim's events ordered.</summary>
    public string Key { get; set; } = "";
    public string Payload { get; set; } = "";
    public DateTime OccurredAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}
