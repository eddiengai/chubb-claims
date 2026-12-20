using System.Text.Json.Serialization;
using Claims.Api.Auth;
using Claims.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Enums as strings; numbers strictly numeric (so the contract says "number", not "number | string").
builder.Services
    .AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        o.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    });
// The OpenAPI generator reads the minimal-API JSON options, so mirror the settings there.
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddOpenApi(o => o.AddDocumentTransformer<UserHeaderSecurityTransformer>());

builder.Services.AddDbContext<ClaimsDbContext>(o =>
    o.UseSqlite(builder.Configuration.GetConnectionString("Claims")));
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.Configure<KafkaOptions>(builder.Configuration.GetSection("Kafka"));
if (builder.Configuration.GetValue("Outbox:Enabled", true))
    builder.Services.AddHostedService<OutboxPublisher>();

var app = builder.Build();

// Create/upgrade the schema and seed demo data on startup (fine for a local demo;
// in production migrations would run as a separate deployment step).
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
    await db.Database.MigrateAsync();
    var now = app.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
    await SeedData.EnsureSeededAsync(db, now, app.Configuration.GetValue("Seed:SampleClaims", true));
}

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi();                       // the contract: /openapi/v1.json
app.UseSwaggerUI(o =>                   // the viewer:   /swagger
{
    o.SwaggerEndpoint("/openapi/v1.json", "Claims API v1");
    o.DocumentTitle = "Claims API";
});

app.UseMiddleware<CurrentUserMiddleware>();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).ExcludeFromDescription();

app.Run();

public partial class Program; // for WebApplicationFactory in integration tests
