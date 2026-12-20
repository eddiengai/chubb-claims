using Claims.Api.Domain;
using Claims.Contracts;

namespace Claims.Api.Tests;

/// <summary>Unit tests for the claim state machine and business rules: no database, no web server.</summary>
public class ClaimLifecycleTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);

    private readonly Claimant _claimant = new() { Id = Guid.NewGuid(), Name = "Aisha Tan", Market = Market.Malaysia };
    private readonly Officer _officer = new() { Id = Guid.NewGuid(), Name = "Raj Kumar", Role = StaffRole.ClaimsOfficer };
    private readonly Officer _otherOfficer = new() { Id = Guid.NewGuid(), Name = "Mei Ling Ong", Role = StaffRole.ClaimsOfficer };
    private readonly Officer _manager = new() { Id = Guid.NewGuid(), Name = "Sarah Wong", Role = StaffRole.ClaimsManager };
    private readonly Policy _policy;

    public ClaimLifecycleTests()
    {
        _policy = new Policy
        {
            Id = Guid.NewGuid(), PolicyNumber = "MY-MOT-1", ClaimantId = _claimant.Id, Claimant = _claimant,
            Type = ClaimType.Motor, Market = Market.Malaysia, Currency = "MYR", CoverageLimit = 50_000m,
            StartDate = Today.AddMonths(-6), EndDate = Today.AddMonths(6),
        };
    }

    private Claim NewClaim(decimal amount = 8_000m) =>
        Claim.Submit(_policy, _claimant, Today.AddDays(-1), "Rear-ended at a junction", amount, Now);

    private Claim UnderReviewClaim()
    {
        var claim = NewClaim();
        claim.PickUp(_officer, Now);
        return claim;
    }

    // ------------------------------------------------------------ submission

    [Fact]
    public void Submit_creates_submitted_claim_with_reserve_history_and_event()
    {
        var claim = NewClaim(8_000m);

        Assert.Equal(ClaimStatus.Submitted, claim.Status);
        Assert.Equal(8_000m, claim.ReserveAmount);
        Assert.Equal("MYR", claim.Currency);
        Assert.Single(claim.History);
        var evt = Assert.Single(claim.PendingEvents);
        Assert.Equal(ClaimEventTypes.ClaimSubmitted, evt.EventType);
        Assert.True(evt.IsOpen);
    }

    [Fact]
    public void Initial_reserve_is_capped_at_coverage_limit()
    {
        var claim = NewClaim(80_000m);
        Assert.Equal(80_000m, claim.ClaimedAmount);
        Assert.Equal(50_000m, claim.ReserveAmount);
    }

    [Fact]
    public void Submit_rejects_incident_outside_policy_period()
    {
        var ex = Assert.Throws<DomainValidationException>(() =>
            Claim.Submit(_policy, _claimant, Today.AddYears(-2), "Old incident", 1_000m, Now));
        Assert.Contains("not active", ex.Message);
    }

    [Fact]
    public void Submit_rejects_future_incident_and_non_positive_amount()
    {
        Assert.Throws<DomainValidationException>(() => Claim.Submit(_policy, _claimant, Today.AddDays(1), "Future", 1_000m, Now));
        Assert.Throws<DomainValidationException>(() => Claim.Submit(_policy, _claimant, Today, "Zero", 0m, Now));
    }

    [Fact]
    public void Submit_rejects_someone_elses_policy()
    {
        var stranger = new Claimant { Id = Guid.NewGuid(), Name = "Stranger" };
        Assert.Throws<ForbiddenException>(() => Claim.Submit(_policy, stranger, Today, "Not mine", 1_000m, Now));
    }

    // ------------------------------------------------------------ happy path

    [Fact]
    public void Full_lifecycle_with_info_request_reaches_settled()
    {
        var claim = NewClaim();
        claim.PickUp(_officer, Now);
        var request = claim.RequestInfo(_officer, "Send photos", Now);
        claim.ProvideInfo(_claimant, request.Id, "Photos attached", Now);
        claim.Approve(_officer, 7_500m, "Quote verified", Now);
        claim.Settle(_officer, Now);

        Assert.Equal(ClaimStatus.Settled, claim.Status);
        Assert.False(claim.IsOpen);
        Assert.Equal(7_500m, claim.ApprovedAmount);
        Assert.Equal(_officer.Id, claim.AssignedOfficerId);
        Assert.Equal(
            [ClaimStatus.Submitted, ClaimStatus.UnderReview, ClaimStatus.InfoRequested, ClaimStatus.UnderReview, ClaimStatus.Approved, ClaimStatus.Settled],
            claim.History.Select(h => h.ToStatus));
        Assert.Equal(6, claim.PendingEvents.Count);
        Assert.False(claim.PendingEvents.Last().IsOpen);
    }

    [Fact]
    public void Approve_sets_reserve_to_approved_amount()
    {
        var claim = UnderReviewClaim();
        claim.Approve(_officer, 6_000m, null, Now);
        Assert.Equal(6_000m, claim.ReserveAmount);
    }

    // ------------------------------------------------------------ invalid transitions → 409

    [Fact]
    public void Cannot_settle_a_claim_that_was_not_approved()
    {
        var claim = NewClaim();
        Assert.Throws<InvalidClaimTransitionException>(() => claim.Settle(_officer, Now));
    }

    [Fact]
    public void Cannot_approve_while_waiting_for_information()
    {
        var claim = UnderReviewClaim();
        claim.RequestInfo(_officer, "Police report?", Now);
        Assert.Throws<InvalidClaimTransitionException>(() => claim.Approve(_officer, 1_000m, null, Now));
    }

    [Fact]
    public void Closed_claims_cannot_change()
    {
        var claim = UnderReviewClaim();
        claim.Reject(_officer, "Excluded peril", Now);

        Assert.Throws<InvalidClaimTransitionException>(() => claim.Approve(_officer, 1_000m, null, Now));
        Assert.Throws<InvalidClaimTransitionException>(() => claim.RequestInfo(_officer, "More?", Now));
        Assert.Throws<InvalidClaimTransitionException>(() => claim.AdjustReserve(_officer, 10m, "x", Now));
    }

    [Fact]
    public void Cannot_pick_up_a_claim_twice()
    {
        var claim = UnderReviewClaim();
        Assert.Throws<InvalidClaimTransitionException>(() => claim.PickUp(_otherOfficer, Now));
    }

    // ------------------------------------------------------------ business rules → 400

    [Fact]
    public void Cannot_approve_above_coverage_limit()
    {
        var claim = UnderReviewClaim();
        Assert.Throws<DomainValidationException>(() => claim.Approve(_officer, 50_000.01m, null, Now));
    }

    [Fact]
    public void Reject_requires_a_reason()
    {
        var claim = UnderReviewClaim();
        Assert.Throws<DomainValidationException>(() => claim.Reject(_officer, " ", Now));
    }

    [Fact]
    public void Adjust_reserve_raises_event_without_status_change()
    {
        var claim = UnderReviewClaim();
        claim.ClearPendingEvents();

        claim.AdjustReserve(_officer, 12_000m, "Workshop found hidden damage", Now);

        Assert.Equal(12_000m, claim.ReserveAmount);
        Assert.Equal(ClaimStatus.UnderReview, claim.Status);
        Assert.Equal(ClaimEventTypes.ReserveAdjusted, Assert.Single(claim.PendingEvents).EventType);
    }

    // ------------------------------------------------------------ authorisation → 403

    [Fact]
    public void Only_the_assigned_officer_can_decide()
    {
        var claim = UnderReviewClaim();
        Assert.Throws<ForbiddenException>(() => claim.Approve(_otherOfficer, 1_000m, null, Now));
        Assert.Throws<ForbiddenException>(() => claim.Reject(_otherOfficer, "No", Now));
    }

    [Fact]
    public void Managers_cannot_work_claims()
    {
        var claim = NewClaim();
        Assert.Throws<ForbiddenException>(() => claim.PickUp(_manager, Now));
    }

    [Fact]
    public void Only_the_claimant_can_answer_an_info_request()
    {
        var claim = UnderReviewClaim();
        var request = claim.RequestInfo(_officer, "Photos?", Now);
        var stranger = new Claimant { Id = Guid.NewGuid(), Name = "Stranger" };
        Assert.Throws<ForbiddenException>(() => claim.ProvideInfo(stranger, request.Id, "Hi", Now));
    }

    // ------------------------------------------------------------ allowed actions (drives the UI buttons)

    [Fact]
    public void Allowed_actions_reflect_role_assignment_and_status()
    {
        var claim = NewClaim();
        Assert.Equal(["pickup"], claim.AllowedActionsFor(UserRole.Officer, _officer.Id));
        Assert.Empty(claim.AllowedActionsFor(UserRole.Claimant, _claimant.Id));

        claim.PickUp(_officer, Now);
        Assert.Contains("approve", claim.AllowedActionsFor(UserRole.Officer, _officer.Id));
        Assert.Empty(claim.AllowedActionsFor(UserRole.Officer, _otherOfficer.Id));

        claim.RequestInfo(_officer, "Photos?", Now);
        Assert.Equal(["respond"], claim.AllowedActionsFor(UserRole.Claimant, _claimant.Id));
    }
}
