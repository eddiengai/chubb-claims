using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Claims.Api.Contracts;
using Claims.Api.Domain;
using Claims.Api.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Claims.Api.Tests;

/// <summary>
/// Runs the real API in memory against a throwaway SQLite file (no Kafka: the outbox publisher is
/// disabled, and we assert on what was written to the outbox instead).
/// </summary>
public class ClaimsApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"claims-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Claims", $"Data Source={_dbPath};Pooling=False");
        builder.UseSetting("Outbox:Enabled", "false");
        builder.UseSetting("Seed:SampleClaims", "false");
    }

    public HttpClient ClientFor(Guid userId)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Id", userId.ToString());
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { File.Delete(_dbPath); } catch (IOException) { /* best effort */ }
    }
}

public class ClaimsApiTests(ClaimsApiFactory factory) : IClassFixture<ClaimsApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly DateOnly IncidentDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);

    private async Task<ClaimDetailDto> SubmitAsAishaAsync()
    {
        var aisha = factory.ClientFor(SeedData.AishaId);
        var response = await aisha.PostAsJsonAsync("/api/v1/claims",
            new SubmitClaimRequest(SeedData.AishaMotorPolicyId, IncidentDate, "Scraped in a car park", 3_200m), Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ClaimDetailDto>(Json))!;
    }

    [Fact]
    public async Task Submit_pickup_approve_settle_flow_writes_history_and_outbox_events()
    {
        var claim = await SubmitAsAishaAsync();
        var raj = factory.ClientFor(SeedData.RajId);

        (await raj.PostAsync($"/api/v1/claims/{claim.Id}/pickup", null)).EnsureSuccessStatusCode();
        (await raj.PostAsJsonAsync($"/api/v1/claims/{claim.Id}/approve", new ApproveClaimRequest(3_000m, "OK"), Json)).EnsureSuccessStatusCode();
        var settled = await (await raj.PostAsync($"/api/v1/claims/{claim.Id}/settle", null))
            .Content.ReadFromJsonAsync<ClaimDetailDto>(Json);

        Assert.Equal(ClaimStatus.Settled, settled!.Status);
        Assert.Equal(4, settled.History.Count);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        var outbox = await db.OutboxMessages.Where(m => m.Key == claim.Id.ToString()).ToListAsync();
        Assert.Equal(4, outbox.Count);                       // submitted + 3 status changes
        Assert.All(outbox, m => Assert.Null(m.ProcessedAt)); // waiting for the publisher
    }

    [Fact]
    public async Task Invalid_transition_returns_409_problem_details()
    {
        var claim = await SubmitAsAishaAsync();
        var raj = factory.ClientFor(SeedData.RajId);

        var response = await raj.PostAsync($"/api/v1/claims/{claim.Id}/settle", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Claimant_cannot_approve_their_own_claim()
    {
        var claim = await SubmitAsAishaAsync();
        var aisha = factory.ClientFor(SeedData.AishaId);

        var response = await aisha.PostAsJsonAsync($"/api/v1/claims/{claim.Id}/approve", new ApproveClaimRequest(100m, null), Json);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Claimants_cannot_see_other_claimants_claims()
    {
        var claim = await SubmitAsAishaAsync();
        var daniel = factory.ClientFor(SeedData.DanielId);

        Assert.Equal(HttpStatusCode.NotFound, (await daniel.GetAsync($"/api/v1/claims/{claim.Id}")).StatusCode);
        var list = await daniel.GetFromJsonAsync<List<ClaimSummaryDto>>("/api/v1/claims", Json);
        Assert.DoesNotContain(list!, c => c.Id == claim.Id);
    }

    [Fact]
    public async Task Requests_without_a_user_are_unauthorized()
    {
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/claims")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/api/v1/users")).StatusCode);
    }
}
