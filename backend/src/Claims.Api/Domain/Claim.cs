using Claims.Contracts;

namespace Claims.Api.Domain;

/// <summary>
/// The claim aggregate. All lifecycle rules live here (not in controllers or the UI), so they are
/// enforced for every caller and can be unit-tested without a database or web server.
///
/// Every state change:
///   1. is checked against the allowed-transition table,
///   2. appends a <see cref="ClaimStatusHistory"/> row (audit trail),
///   3. raises a <see cref="ClaimEvent"/>, which the DbContext writes to the outbox in the same transaction.
/// </summary>
public class Claim
{
    /// <summary>The state machine. Anything not listed here is rejected with 409 Conflict.</summary>
    private static readonly Dictionary<ClaimStatus, ClaimStatus[]> AllowedTransitions = new()
    {
        [ClaimStatus.Submitted] = [ClaimStatus.UnderReview],
        [ClaimStatus.UnderReview] = [ClaimStatus.InfoRequested, ClaimStatus.Approved, ClaimStatus.Rejected],
        [ClaimStatus.InfoRequested] = [ClaimStatus.UnderReview],
        [ClaimStatus.Approved] = [ClaimStatus.Settled],
        [ClaimStatus.Rejected] = [],
        [ClaimStatus.Settled] = [],
    };

    private readonly List<ClaimStatusHistory> _history = [];
    private readonly List<InfoRequest> _infoRequests = [];
    private readonly List<ClaimEvent> _pendingEvents = [];

    public Guid Id { get; private set; }
    public string ClaimNumber { get; private set; } = "";
    public Guid PolicyId { get; private set; }
    public Policy Policy { get; private set; } = null!;
    public Guid ClaimantId { get; private set; }
    public Claimant Claimant { get; private set; } = null!;
    public ClaimType Type { get; private set; }
    public Market Market { get; private set; }
    public string Currency { get; private set; } = "";
    public DateOnly IncidentDate { get; private set; }
    public string Description { get; private set; } = "";

    /// <summary>What the claimant asks for.</summary>
    public decimal ClaimedAmount { get; private set; }

    /// <summary>Case reserve: the insurer's current estimate of what this claim will cost. Drives outstanding liability.</summary>
    public decimal ReserveAmount { get; private set; }

    public decimal? ApprovedAmount { get; private set; }
    public ClaimStatus Status { get; private set; }
    public Guid? AssignedOfficerId { get; private set; }
    public Officer? AssignedOfficer { get; private set; }
    public string? DecisionReason { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public IReadOnlyCollection<ClaimStatusHistory> History => _history;
    public IReadOnlyCollection<InfoRequest> InfoRequests => _infoRequests;

    /// <summary>Events raised since the last save; drained into the outbox by ClaimsDbContext.</summary>
    public IReadOnlyCollection<ClaimEvent> PendingEvents => _pendingEvents;

    public bool IsOpen => Status is not (ClaimStatus.Settled or ClaimStatus.Rejected);

    private Claim() { } // EF Core

    // ---------------------------------------------------------------- claimant actions

    /// <summary>First notice of loss: the claimant reports an incident against one of their policies.</summary>
    public static Claim Submit(Policy policy, Claimant claimant, DateOnly incidentDate, string description,
        decimal claimedAmount, DateTime now)
    {
        if (policy.ClaimantId != claimant.Id)
            throw new ForbiddenException("This policy does not belong to you.");
        if (string.IsNullOrWhiteSpace(description))
            throw new DomainValidationException("Please describe what happened.");
        if (claimedAmount <= 0)
            throw new DomainValidationException("Claimed amount must be greater than zero.");
        if (incidentDate > DateOnly.FromDateTime(now))
            throw new DomainValidationException("Incident date cannot be in the future.");
        if (!policy.IsActiveOn(incidentDate))
            throw new DomainValidationException(
                $"Policy {policy.PolicyNumber} was not active on {incidentDate:yyyy-MM-dd} " +
                $"(cover {policy.StartDate:yyyy-MM-dd} to {policy.EndDate:yyyy-MM-dd}).");

        var id = Guid.NewGuid();
        var claim = new Claim
        {
            Id = id,
            ClaimNumber = $"CLM-{now:yyMMdd}-{id.ToString("N")[..5].ToUpperInvariant()}",
            PolicyId = policy.Id,
            Policy = policy,
            ClaimantId = claimant.Id,
            Claimant = claimant,
            Type = policy.Type,
            Market = policy.Market,
            Currency = policy.Currency,
            IncidentDate = incidentDate,
            Description = description.Trim(),
            ClaimedAmount = claimedAmount,
            // Initial case reserve = amount claimed, capped at what the policy can ever pay.
            ReserveAmount = Math.Min(claimedAmount, policy.CoverageLimit),
            Status = ClaimStatus.Submitted,
            CreatedAt = now,
            UpdatedAt = now,
        };

        claim.AddHistory(null, ClaimStatus.Submitted, claimant.Name, "Incident reported", now);
        claim.Raise(ClaimEventTypes.ClaimSubmitted, null, "Claim submitted", now);
        return claim;
    }

    /// <summary>The claimant answers the officer's open question; the claim goes back to review.</summary>
    public void ProvideInfo(Claimant claimant, Guid infoRequestId, string response, DateTime now)
    {
        if (claimant.Id != ClaimantId)
            throw new ForbiddenException("You can only respond on your own claims.");
        EnsureCanMoveTo(ClaimStatus.UnderReview);
        if (Status != ClaimStatus.InfoRequested)
            throw new InvalidClaimTransitionException("This claim is not waiting for information.");
        if (string.IsNullOrWhiteSpace(response))
            throw new DomainValidationException("Response is required.");

        var request = _infoRequests.FirstOrDefault(r => r.Id == infoRequestId)
                      ?? throw new NotFoundException("Information request not found.");
        if (!request.IsOpen)
            throw new InvalidClaimTransitionException("This information request has already been answered.");

        request.Response = response.Trim();
        request.RespondedAt = now;
        MoveTo(ClaimStatus.UnderReview, claimant.Name, "Claimant provided information", now);
    }

    // ---------------------------------------------------------------- officer actions

    /// <summary>An officer takes ownership of a new claim and starts reviewing it.</summary>
    public void PickUp(Officer officer, DateTime now)
    {
        EnsureIsOfficer(officer);
        EnsureCanMoveTo(ClaimStatus.UnderReview);
        if (Status != ClaimStatus.Submitted)
            throw new InvalidClaimTransitionException("Only newly submitted claims can be picked up.");

        AssignedOfficerId = officer.Id;
        AssignedOfficer = officer;
        MoveTo(ClaimStatus.UnderReview, officer.Name, $"Picked up by {officer.Name}", now);
    }

    public InfoRequest RequestInfo(Officer officer, string question, DateTime now)
    {
        EnsureCanMoveTo(ClaimStatus.InfoRequested);
        EnsureAssignedTo(officer);
        if (string.IsNullOrWhiteSpace(question))
            throw new DomainValidationException("Question is required.");

        var request = new InfoRequest
        {
            Id = Guid.NewGuid(),
            ClaimId = Id,
            Question = question.Trim(),
            RequestedAt = now,
        };
        _infoRequests.Add(request);
        MoveTo(ClaimStatus.InfoRequested, officer.Name, request.Question, now);
        return request;
    }

    public void Approve(Officer officer, decimal approvedAmount, string? note, DateTime now)
    {
        EnsureCanMoveTo(ClaimStatus.Approved);
        EnsureAssignedTo(officer);
        if (approvedAmount <= 0)
            throw new DomainValidationException("Approved amount must be greater than zero.");
        if (approvedAmount > Policy.CoverageLimit)
            throw new DomainValidationException(
                $"Approved amount {approvedAmount:N2} exceeds the policy coverage limit of {Policy.CoverageLimit:N2} {Currency}.");

        ApprovedAmount = approvedAmount;
        ReserveAmount = approvedAmount; // the reserve now reflects the agreed payout
        DecisionReason = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        MoveTo(ClaimStatus.Approved, officer.Name,
            $"Approved for {approvedAmount:N2} {Currency}" + (DecisionReason is null ? "" : $": {DecisionReason}"), now);
    }

    public void Reject(Officer officer, string reason, DateTime now)
    {
        EnsureCanMoveTo(ClaimStatus.Rejected);
        EnsureAssignedTo(officer);
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainValidationException("A reason is required to reject a claim.");

        DecisionReason = reason.Trim();
        MoveTo(ClaimStatus.Rejected, officer.Name, DecisionReason, now);
    }

    public void Settle(Officer officer, DateTime now)
    {
        EnsureCanMoveTo(ClaimStatus.Settled);
        EnsureAssignedTo(officer);
        MoveTo(ClaimStatus.Settled, officer.Name, $"Settled: {ApprovedAmount:N2} {Currency} paid", now);
    }

    /// <summary>The officer revises the case reserve as they learn more about the claim.</summary>
    public void AdjustReserve(Officer officer, decimal newReserve, string reason, DateTime now)
    {
        EnsureAssignedTo(officer);
        if (Status is not (ClaimStatus.UnderReview or ClaimStatus.InfoRequested))
            throw new InvalidClaimTransitionException("The reserve can only be adjusted while the claim is under review.");
        if (newReserve < 0)
            throw new DomainValidationException("Reserve cannot be negative.");
        if (newReserve > Policy.CoverageLimit)
            throw new DomainValidationException(
                $"Reserve cannot exceed the policy coverage limit of {Policy.CoverageLimit:N2} {Currency}.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainValidationException("A reason is required to adjust the reserve.");

        var old = ReserveAmount;
        ReserveAmount = newReserve;
        UpdatedAt = now;
        Raise(ClaimEventTypes.ReserveAdjusted, Status,
            $"Reserve changed from {old:N2} to {newReserve:N2} {Currency}: {reason.Trim()}", now);
    }

    // ---------------------------------------------------------------- queries

    public bool CanMoveTo(ClaimStatus target) => AllowedTransitions[Status].Contains(target);

    /// <summary>Actions this user may take right now. The UI uses it to show buttons; the API still enforces every rule.</summary>
    public IReadOnlyList<string> AllowedActionsFor(UserRole role, Guid userId)
    {
        var actions = new List<string>();
        switch (role)
        {
            case UserRole.Claimant when userId == ClaimantId && Status == ClaimStatus.InfoRequested:
                actions.Add("respond");
                break;
            case UserRole.Officer when Status == ClaimStatus.Submitted:
                actions.Add("pickup");
                break;
            case UserRole.Officer when AssignedOfficerId == userId:
                if (Status == ClaimStatus.UnderReview) actions.AddRange(["requestInfo", "approve", "reject", "adjustReserve"]);
                if (Status == ClaimStatus.InfoRequested) actions.Add("adjustReserve");
                if (Status == ClaimStatus.Approved) actions.Add("settle");
                break;
        }
        return actions;
    }

    public void ClearPendingEvents() => _pendingEvents.Clear();

    // ---------------------------------------------------------------- internals

    private void EnsureCanMoveTo(ClaimStatus target)
    {
        if (!CanMoveTo(target))
            throw new InvalidClaimTransitionException($"Cannot move claim {ClaimNumber} from {Status} to {target}.");
    }

    private static void EnsureIsOfficer(Officer officer)
    {
        if (officer.Role != StaffRole.ClaimsOfficer)
            throw new ForbiddenException("Only claims officers can work on claims.");
    }

    private void EnsureAssignedTo(Officer officer)
    {
        EnsureIsOfficer(officer);
        if (AssignedOfficerId != officer.Id)
            throw new ForbiddenException("Only the officer assigned to this claim can do this.");
    }

    private void MoveTo(ClaimStatus target, string changedBy, string? note, DateTime now)
    {
        EnsureCanMoveTo(target);
        var previous = Status;
        Status = target;
        UpdatedAt = now;
        AddHistory(previous, target, changedBy, note, now);
        Raise(ClaimEventTypes.ClaimStatusChanged, previous, note, now);
    }

    private void AddHistory(ClaimStatus? from, ClaimStatus to, string changedBy, string? note, DateTime now) =>
        _history.Add(new ClaimStatusHistory
        {
            Id = Guid.NewGuid(),
            ClaimId = Id,
            FromStatus = from,
            ToStatus = to,
            ChangedBy = changedBy,
            Note = note,
            ChangedAt = now,
        });

    private void Raise(string eventType, ClaimStatus? previous, string? message, DateTime now) =>
        _pendingEvents.Add(new ClaimEvent(
            EventId: Guid.NewGuid(),
            EventType: eventType,
            ClaimId: Id,
            ClaimNumber: ClaimNumber,
            ClaimantId: ClaimantId,
            AssignedOfficerId: AssignedOfficerId,
            ClaimType: Type.ToString(),
            Market: Market.ToString(),
            Currency: Currency,
            PreviousStatus: previous?.ToString(),
            Status: Status.ToString(),
            IsOpen: IsOpen,
            ReserveAmount: ReserveAmount,
            Message: message,
            OccurredAt: now));
}
