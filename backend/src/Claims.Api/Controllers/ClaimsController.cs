using Claims.Api.Auth;
using Claims.Api.Contracts;
using Claims.Api.Domain;
using Claims.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Controllers;

/// <summary>
/// Claims endpoints. Controllers stay thin: load the claim, check who is asking, call the domain
/// method, save. Business rules live in <see cref="Claim"/>. Each action is its own endpoint
/// (pickup / approve / reject ...) rather than a generic "update status", because each has its own
/// rules and inputs.
/// </summary>
[ApiController]
[Route("api/v1/claims")]
[Produces("application/json")]
public class ClaimsController(ClaimsDbContext db, CurrentUser user, TimeProvider time) : ControllerBase
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    /// <summary>Report an incident (first notice of loss). Claimants only.</summary>
    [HttpPost]
    [ProducesResponseType<ClaimDetailDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ClaimDetailDto>> Submit(SubmitClaimRequest request)
    {
        var claimant = user.RequireClaimant();
        var policy = await db.Policies.FirstOrDefaultAsync(p => p.Id == request.PolicyId)
                     ?? throw new NotFoundException("Policy not found.");
        var me = await db.Claimants.FirstAsync(c => c.Id == claimant.Id);

        var claim = Claim.Submit(policy, me, request.IncidentDate, request.Description, request.ClaimedAmount, Now);
        db.Claims.Add(claim);
        await db.SaveChangesAsync();

        return CreatedAtAction(nameof(Get), new { id = claim.Id }, claim.ToDetail(user.Role, user.Id));
    }

    /// <summary>
    /// List claims. Claimants see only their own. Staff see the team queue, optionally filtered
    /// by status and assignee ("me", "unassigned" or an officer id).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ClaimSummaryDto>>> List(
        [FromQuery] ClaimStatus? status, [FromQuery] string? assignee, [FromQuery] bool openOnly = false)
    {
        var query = db.Claims.AsNoTracking()
            .Include(c => c.Claimant)
            .Include(c => c.AssignedOfficer)
            .AsQueryable();

        if (user.Role == UserRole.Claimant)
        {
            query = query.Where(c => c.ClaimantId == user.Id);
        }
        else
        {
            query = assignee switch
            {
                null or "" or "all" => query,
                "me" => query.Where(c => c.AssignedOfficerId == user.Id),
                "unassigned" => query.Where(c => c.AssignedOfficerId == null),
                _ when Guid.TryParse(assignee, out var officerId) => query.Where(c => c.AssignedOfficerId == officerId),
                _ => throw new DomainValidationException("assignee must be 'me', 'unassigned', 'all' or an officer id."),
            };
        }

        if (status is not null) query = query.Where(c => c.Status == status);
        if (openOnly) query = query.Where(c => c.Status != ClaimStatus.Settled && c.Status != ClaimStatus.Rejected);

        var claims = await query.ToListAsync();
        return claims.OrderByDescending(c => c.UpdatedAt).Select(c => c.ToSummary()).ToList();
    }

    /// <summary>Claim detail with timeline, info requests and the actions this user may take.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ClaimDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClaimDetailDto>> Get(Guid id)
    {
        var claim = await LoadAsync(id);
        return claim.ToDetail(user.Role, user.Id);
    }

    /// <summary>Officer takes ownership of a submitted claim → UnderReview.</summary>
    [HttpPost("{id:guid}/pickup")]
    public Task<ActionResult<ClaimDetailDto>> PickUp(Guid id) =>
        Act(id, claim => claim.PickUp(user.RequireOfficer(), Now));

    /// <summary>Assigned officer asks the claimant a question → InfoRequested.</summary>
    [HttpPost("{id:guid}/info-requests")]
    public Task<ActionResult<ClaimDetailDto>> RequestInfo(Guid id, RequestInfoRequest request) =>
        Act(id, claim => claim.RequestInfo(user.RequireOfficer(), request.Question, Now));

    /// <summary>Claimant answers an open info request → back to UnderReview.</summary>
    [HttpPost("{id:guid}/info-requests/{requestId:guid}/response")]
    public Task<ActionResult<ClaimDetailDto>> ProvideInfo(Guid id, Guid requestId, ProvideInfoRequest request) =>
        Act(id, claim => claim.ProvideInfo(user.RequireClaimant(), requestId, request.Response, Now));

    /// <summary>Assigned officer approves (amount capped at the policy coverage limit) → Approved.</summary>
    [HttpPost("{id:guid}/approve")]
    public Task<ActionResult<ClaimDetailDto>> Approve(Guid id, ApproveClaimRequest request) =>
        Act(id, claim => claim.Approve(user.RequireOfficer(), request.ApprovedAmount, request.Note, Now));

    /// <summary>Assigned officer rejects with a reason → Rejected (closed).</summary>
    [HttpPost("{id:guid}/reject")]
    public Task<ActionResult<ClaimDetailDto>> Reject(Guid id, RejectClaimRequest request) =>
        Act(id, claim => claim.Reject(user.RequireOfficer(), request.Reason, Now));

    /// <summary>Assigned officer records the payout → Settled (closed).</summary>
    [HttpPost("{id:guid}/settle")]
    public Task<ActionResult<ClaimDetailDto>> Settle(Guid id) =>
        Act(id, claim => claim.Settle(user.RequireOfficer(), Now));

    /// <summary>Assigned officer revises the case reserve while the claim is under review.</summary>
    [HttpPatch("{id:guid}/reserve")]
    public Task<ActionResult<ClaimDetailDto>> AdjustReserve(Guid id, AdjustReserveRequest request) =>
        Act(id, claim => claim.AdjustReserve(user.RequireOfficer(), request.ReserveAmount, request.Reason, Now));

    // ------------------------------------------------------------------

    private async Task<ActionResult<ClaimDetailDto>> Act(Guid id, Action<Claim> action)
    {
        var claim = await LoadAsync(id);
        action(claim);
        await db.SaveChangesAsync(); // state change + history + outbox event in one transaction
        return claim.ToDetail(user.Role, user.Id);
    }

    private async Task<Claim> LoadAsync(Guid id)
    {
        var claim = await db.Claims
            .Include(c => c.Policy)
            .Include(c => c.Claimant)
            .Include(c => c.AssignedOfficer)
            .Include(c => c.History)
            .Include(c => c.InfoRequests)
            .AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == id);

        // Claimants get 404 (not 403) for other people's claims, so ids can't be probed.
        if (claim is null || (user.Role == UserRole.Claimant && claim.ClaimantId != user.Id))
            throw new NotFoundException("Claim not found.");
        return claim;
    }
}
