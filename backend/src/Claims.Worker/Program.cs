using Claims.Worker.Messaging;
using Claims.Worker.Reporting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<ReportingDbContext>(o =>
    o.UseSqlite(builder.Configuration.GetConnectionString("Reporting")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ClaimEventProcessor>();
builder.Services.Configure<KafkaOptions>(builder.Configuration.GetSection("Kafka"));
if (builder.Configuration.GetValue("Kafka:ConsumerEnabled", true))
    builder.Services.AddHostedService<ClaimEventsConsumer>();

var app = builder.Build();

// The reporting DB is a disposable projection of the Kafka topic, so EnsureCreated is enough here.
// To rebuild it: delete claims-reporting.db and reset the consumer group's offsets to the beginning.
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<ReportingDbContext>().Database.EnsureCreatedAsync();
}

// Read-only reporting endpoints (REST). Data is eventually consistent with Claims.Api.
var reporting = app.MapGroup("/api/v1/reporting");

reporting.MapGet("/outstanding-reserves", async (ReportingDbContext db, TimeProvider time) =>
{
    var rows = await db.OutstandingReserves.AsNoTracking().ToListAsync();
    var lastEvent = await db.ProcessedEvents.AsNoTracking()
        .OrderByDescending(e => e.ProcessedAt).Select(e => (DateTime?)e.ProcessedAt).FirstOrDefaultAsync();

    return new
    {
        asOf = time.GetUtcNow().UtcDateTime,
        lastEventProcessedAt = lastEvent,
        markets = rows.OrderBy(r => r.Market).Select(r => new
        {
            r.Market, r.Currency, r.OpenClaimCount, r.TotalOutstandingReserve, r.UpdatedAt,
        }),
    };
});

// Mock auth, as in Claims.Api: the recipient is taken from X-User-Id.
// In production both services would validate the same JWT.
reporting.MapGet("/notifications", async (HttpRequest request, ReportingDbContext db) =>
{
    if (!Guid.TryParse(request.Headers["X-User-Id"], out var userId))
        return Results.Problem(statusCode: 401, title: "Unauthorized", detail: "Send a demo user id in X-User-Id.");

    var items = await db.Notifications.AsNoTracking()
        .Where(n => n.RecipientId == userId)
        .ToListAsync();
    return Results.Ok(items.OrderByDescending(n => n.CreatedAt).Take(50)
        .Select(n => new { n.Id, n.ClaimId, n.ClaimNumber, n.Message, n.CreatedAt }));
});

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();

public partial class Program;
