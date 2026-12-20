using Claims.Api.Auth;
using Claims.Api.Contracts;
using Claims.Api.Domain;
using Claims.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Controllers;

/// <summary>Demo users for the mock "Sign in as…" screen. Public; would not exist with real auth.</summary>
[ApiController]
[Route("api/v1")]
public class UsersController(ClaimsDbContext db, CurrentUser user) : ControllerBase
{
    [HttpGet("users")]
    public async Task<IReadOnlyList<DemoUserDto>> DemoUsers()
    {
        var claimants = await db.Claimants.AsNoTracking().OrderBy(c => c.Name).ToListAsync();
        var staff = (await db.Officers.AsNoTracking().ToListAsync()).OrderBy(o => o.Role).ThenBy(o => o.Name).ToList();

        return claimants.Select(c => new DemoUserDto(c.Id, c.Name, UserRole.Claimant, $"Claimant · {Markets.DisplayName(c.Market)}"))
            .Concat(staff.Select(o => o.Role == StaffRole.ClaimsManager
                ? new DemoUserDto(o.Id, o.Name, UserRole.Manager, $"Claims manager · {o.Team}")
                : new DemoUserDto(o.Id, o.Name, UserRole.Officer, $"Claims officer · {o.Team}")))
            .ToList();
    }

    [HttpGet("me")]
    public MeDto Me() => new(user.Id, user.Name, user.Role);
}

[ApiController]
[Route("api/v1/policies")]
public class PoliciesController(ClaimsDbContext db, CurrentUser user) : ControllerBase
{
    /// <summary>The signed-in claimant's policies (used when reporting an incident).</summary>
    [HttpGet("mine")]
    public async Task<IReadOnlyList<PolicyDto>> Mine()
    {
        var claimant = user.RequireClaimant();
        var policies = await db.Policies.AsNoTracking()
            .Where(p => p.ClaimantId == claimant.Id)
            .ToListAsync();
        return policies.OrderBy(p => p.PolicyNumber).Select(p => p.ToDto()).ToList();
    }
}

/// <summary>
/// Team workload is operational data that lives in this service's own database, so it is
/// answered synchronously here. Financial reporting (outstanding reserves) is built by Claims.Worker.
/// </summary>
[ApiController]
[Route("api/v1/team")]
public class TeamController(ClaimsDbContext db, CurrentUser user, TimeProvider time) : ControllerBase
{
    [HttpGet("workload")]
    public async Task<TeamWorkloadDto> Workload()
    {
        user.RequireStaff();
        var now = time.GetUtcNow().UtcDateTime;

        var officers = await db.Officers.AsNoTracking()
            .Where(o => o.Role == StaffRole.ClaimsOfficer)
            .OrderBy(o => o.Name)
            .ToListAsync();
        var claims = await db.Claims.AsNoTracking().Include(c => c.History).AsSplitQuery().ToListAsync();

        var rows = officers.Select(o =>
        {
            var mine = claims.Where(c => c.AssignedOfficerId == o.Id).ToList();
            var decided = mine
                .Select(c => new
                {
                    Claim = c,
                    DecidedAt = c.History
                        .Where(h => h.ToStatus is ClaimStatus.Approved or ClaimStatus.Rejected)
                        .Select(h => (DateTime?)h.ChangedAt).FirstOrDefault(),
                })
                .Where(x => x.DecidedAt is not null)
                .ToList();

            return new OfficerWorkloadDto(
                o.Id, o.Name,
                UnderReview: mine.Count(c => c.Status == ClaimStatus.UnderReview),
                InfoRequested: mine.Count(c => c.Status == ClaimStatus.InfoRequested),
                AwaitingSettlement: mine.Count(c => c.Status == ClaimStatus.Approved),
                OpenTotal: mine.Count(c => c.IsOpen),
                ClosedLast30Days: mine.Count(c => !c.IsOpen && c.UpdatedAt >= now.AddDays(-30)),
                AvgDaysToDecision: decided.Count == 0
                    ? null
                    : Math.Round(decided.Average(x => (x.DecidedAt!.Value - x.Claim.CreatedAt).TotalDays), 1));
        }).ToList();

        return new TeamWorkloadDto(
            UnassignedCount: claims.Count(c => c.Status == ClaimStatus.Submitted),
            OpenTotal: claims.Count(c => c.IsOpen),
            Officers: rows);
    }
}
