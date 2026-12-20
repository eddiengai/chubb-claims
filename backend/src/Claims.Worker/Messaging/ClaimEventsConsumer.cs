using System.Text.Json;
using Claims.Contracts;
using Claims.Worker.Reporting;
using Confluent.Kafka;
using Microsoft.Extensions.Options;

namespace Claims.Worker.Messaging;

public class KafkaOptions
{
    public string BootstrapServers { get; set; } = "localhost:9092";
    public string GroupId { get; set; } = "claims-reporting";
}

/// <summary>
/// Kafka consumer for the claim-events topic (consumer group "claims-reporting").
///
/// The offset is committed manually, only AFTER the event has been saved. If the worker crashes
/// mid-way, Kafka redelivers the event on restart and the processor's idempotency check skips it
/// if it had in fact been applied. If the worker is down for a while, it resumes from its last
/// committed offset and catches up.
/// </summary>
public class ClaimEventsConsumer(
    IServiceScopeFactory scopeFactory,
    IOptions<KafkaOptions> options,
    ILogger<ClaimEventsConsumer> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        // Confluent's Consume() is blocking, so run the loop on its own thread.
        Task.Factory.StartNew(() => RunAsync(stoppingToken), stoppingToken,
            TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();

    private async Task RunAsync(CancellationToken stoppingToken)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = options.Value.BootstrapServers,
            GroupId = options.Value.GroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest, // a brand-new group reads the full history
            EnableAutoCommit = false,                   // commit only after a successful save
        };

        using var consumer = new ConsumerBuilder<string, string>(config)
            .SetErrorHandler((_, e) => logger.LogWarning("Kafka: {Reason}", e.Reason))
            .Build();
        consumer.Subscribe(Topics.ClaimEvents);
        logger.LogInformation("Subscribed to {Topic} as group {Group}", Topics.ClaimEvents, options.Value.GroupId);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string>? result;
                try
                {
                    result = consumer.Consume(stoppingToken);
                }
                catch (ConsumeException ex)
                {
                    // e.g. topic not created yet, broker restarting
                    logger.LogWarning("Consume failed: {Reason}. Retrying shortly.", ex.Error.Reason);
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                    continue;
                }

                if (result?.Message is null) continue;

                ClaimEvent? evt;
                try
                {
                    evt = JsonSerializer.Deserialize<ClaimEvent>(result.Message.Value);
                }
                catch (JsonException ex)
                {
                    // Poison message: log and skip so one bad message cannot block the partition.
                    // With more time: route it to a dead-letter topic instead.
                    logger.LogError("Skipping unreadable message at {Offset}: {Error}", result.TopicPartitionOffset, ex.Message);
                    consumer.Commit(result);
                    continue;
                }

                if (evt is not null)
                {
                    await ProcessWithRetryAsync(evt, stoppingToken);
                }
                consumer.Commit(result);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutting down
        }
        finally
        {
            consumer.Close(); // leave the group cleanly so partitions rebalance quickly
        }
    }

    /// <summary>Transient failures (e.g. DB locked) are retried; the offset is not committed until it succeeds.</summary>
    private async Task ProcessWithRetryAsync(ClaimEvent evt, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<ClaimEventProcessor>();
                await processor.ProcessAsync(evt, ct);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var delay = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, attempt)));
                logger.LogWarning("Failed to process {EventId} (attempt {Attempt}): {Error}. Retrying in {Delay}s.",
                    evt.EventId, attempt, ex.Message, delay.TotalSeconds);
                await Task.Delay(delay, ct);
            }
        }
    }
}
