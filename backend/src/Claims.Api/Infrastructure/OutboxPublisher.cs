using Claims.Contracts;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Claims.Api.Infrastructure;

public class KafkaOptions
{
    public string BootstrapServers { get; set; } = "localhost:9092";
}

/// <summary>
/// Background loop that relays outbox rows to Kafka.
///
/// - Kafka down? Publishing fails, rows stay pending, we back off and retry. The REST API is unaffected.
/// - Delivery is at-least-once: if we crash after Kafka accepts a message but before marking the row
///   processed, it is sent again. The consumer de-duplicates on EventId.
/// - Messages are processed oldest-first and we stop at the first failure, so per-claim order is preserved.
/// </summary>
public class OutboxPublisher(
    IServiceScopeFactory scopeFactory,
    IOptions<KafkaOptions> kafkaOptions,
    TimeProvider time,
    ILogger<OutboxPublisher> logger) : BackgroundService
{
    private const int BatchSize = 50;
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var config = new ProducerConfig
        {
            BootstrapServers = kafkaOptions.Value.BootstrapServers,
            Acks = Acks.All,              // wait for the broker to persist the message
            EnableIdempotence = true,     // no duplicates from the producer's own internal retries
            MessageTimeoutMs = 5000,      // fail fast when Kafka is down; the outbox retries later
        };
        using var producer = new ProducerBuilder<string, string>(config).Build();

        await EnsureTopicExistsAsync();

        var backoff = IdleDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var published = await PublishPendingAsync(producer, stoppingToken);
                backoff = IdleDelay;
                if (published == 0) await Task.Delay(IdleDelay, time, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning("Outbox publish failed ({Error}). Retrying in {Delay}s; events stay queued.",
                    ex.Message, backoff.TotalSeconds);
                await Task.Delay(backoff, time, stoppingToken);
                backoff = TimeSpan.FromSeconds(Math.Min(backoff.TotalSeconds * 2, MaxBackoff.TotalSeconds));
            }
        }
    }

    private async Task<int> PublishPendingAsync(IProducer<string, string> producer, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();

        var pending = await db.OutboxMessages
            .Where(m => m.ProcessedAt == null)
            .OrderBy(m => m.OccurredAt)
            .Take(BatchSize)
            .ToListAsync(ct);

        foreach (var message in pending)
        {
            try
            {
                await producer.ProduceAsync(Topics.ClaimEvents,
                    new Message<string, string> { Key = message.Key, Value = message.Payload }, ct);
                message.ProcessedAt = time.GetUtcNow().UtcDateTime;
                message.LastError = null;
                logger.LogInformation("Published {Type} for claim {ClaimId}", message.Type, message.Key);
            }
            catch (ProduceException<string, string> ex)
            {
                message.Attempts++;
                message.LastError = ex.Error.Reason;
                await db.SaveChangesAsync(CancellationToken.None); // keep what was already published
                throw;
            }
        }

        await db.SaveChangesAsync(CancellationToken.None);
        return pending.Count;
    }

    /// <summary>Best effort: create the topic with 3 partitions. Brokers also auto-create it on first publish.</summary>
    private async Task EnsureTopicExistsAsync()
    {
        try
        {
            using var admin = new AdminClientBuilder(
                new AdminClientConfig { BootstrapServers = kafkaOptions.Value.BootstrapServers }).Build();
            await admin.CreateTopicsAsync(
                [new TopicSpecification { Name = Topics.ClaimEvents, NumPartitions = 3, ReplicationFactor = 1 }],
                new CreateTopicsOptions { RequestTimeout = TimeSpan.FromSeconds(5) });
            logger.LogInformation("Created Kafka topic {Topic}", Topics.ClaimEvents);
        }
        catch (CreateTopicsException ex) when (ex.Results.All(r => r.Error.Code == ErrorCode.TopicAlreadyExists))
        {
            // already there
        }
        catch (Exception ex)
        {
            logger.LogWarning("Could not ensure Kafka topic exists ({Error}); will rely on auto-create.", ex.Message);
        }
    }
}
