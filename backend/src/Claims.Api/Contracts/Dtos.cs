using System.ComponentModel.DataAnnotations;
using Claims.Api.Domain;

namespace Claims.Api.Contracts;

// Request/response shapes for the REST API. Kept separate from EF entities so that the
// database model can change without silently breaking the frontend contract (openapi.json).

// ---------- users ----------
public record DemoUserDto(Guid Id, string Name, UserRole Role, string Description);
public record MeDto(Guid Id, string Name, UserRole Role);

// ---------- policies ----------
public record PolicyDto(Guid Id, string PolicyNumber, ClaimType Type, Market Market, string Currency,
    decimal CoverageLimit, DateOnly StartDate, DateOnly EndDate);

// ---------- claims ----------
public record SubmitClaimRequest(
    [Required] Guid PolicyId,
    [Required] DateOnly IncidentDate,
    [Required, StringLength(2000, MinimumLength = 5)] string Description,
    [Range(0.01, 100_000_000)] decimal ClaimedAmount);

public record RequestInfoRequest([Required, StringLength(1000, MinimumLength = 3)] string Question);
public record ProvideInfoRequest([Required, StringLength(2000, MinimumLength = 1)] string Response);
public record ApproveClaimRequest([Range(0.01, 100_000_000)] decimal ApprovedAmount, string? Note);
public record RejectClaimRequest([Required, StringLength(1000, MinimumLength = 3)] string Reason);
public record AdjustReserveRequest(
    [Range(0, 100_000_000)] decimal ReserveAmount,
    [Required, StringLength(500, MinimumLength = 3)] string Reason);

public record ClaimSummaryDto(
    Guid Id, string ClaimNumber, ClaimType Type, Market Market, string Currency, ClaimStatus Status,
    decimal ClaimedAmount, decimal ReserveAmount, string ClaimantName, string? AssignedOfficerName,
    DateOnly IncidentDate, DateTime CreatedAt, DateTime UpdatedAt);

public record StatusHistoryDto(ClaimStatus? FromStatus, ClaimStatus ToStatus, string ChangedBy, string? Note, DateTime ChangedAt);
public record InfoRequestDto(Guid Id, string Question, string? Response, DateTime RequestedAt, DateTime? RespondedAt);

public record ClaimDetailDto(
    Guid Id, string ClaimNumber, ClaimType Type, Market Market, string Currency, ClaimStatus Status,
    string Description, DateOnly IncidentDate,
    decimal ClaimedAmount, decimal ReserveAmount, decimal? ApprovedAmount, string? DecisionReason,
    string PolicyNumber, decimal CoverageLimit,
    Guid ClaimantId, string ClaimantName, Guid? AssignedOfficerId, string? AssignedOfficerName,
    DateTime CreatedAt, DateTime UpdatedAt,
    IReadOnlyList<StatusHistoryDto> History,
    IReadOnlyList<InfoRequestDto> InfoRequests,
    IReadOnlyList<string> AllowedActions);

// ---------- team ----------
public record OfficerWorkloadDto(
    Guid OfficerId, string Name,
    int UnderReview, int InfoRequested, int AwaitingSettlement, int OpenTotal,
    int ClosedLast30Days, double? AvgDaysToDecision);

public record TeamWorkloadDto(int UnassignedCount, int OpenTotal, IReadOnlyList<OfficerWorkloadDto> Officers);

public static class DtoMapping
{
    public static PolicyDto ToDto(this Policy p) =>
        new(p.Id, p.PolicyNumber, p.Type, p.Market, p.Currency, p.CoverageLimit, p.StartDate, p.EndDate);

    public static ClaimSummaryDto ToSummary(this Claim c) =>
        new(c.Id, c.ClaimNumber, c.Type, c.Market, c.Currency, c.Status, c.ClaimedAmount, c.ReserveAmount,
            c.Claimant.Name, c.AssignedOfficer?.Name, c.IncidentDate, c.CreatedAt, c.UpdatedAt);

    public static ClaimDetailDto ToDetail(this Claim c, UserRole role, Guid userId) =>
        new(c.Id, c.ClaimNumber, c.Type, c.Market, c.Currency, c.Status, c.Description, c.IncidentDate,
            c.ClaimedAmount, c.ReserveAmount, c.ApprovedAmount, c.DecisionReason,
            c.Policy.PolicyNumber, c.Policy.CoverageLimit,
            c.ClaimantId, c.Claimant.Name, c.AssignedOfficerId, c.AssignedOfficer?.Name,
            c.CreatedAt, c.UpdatedAt,
            c.History.OrderBy(h => h.ChangedAt)
                .Select(h => new StatusHistoryDto(h.FromStatus, h.ToStatus, h.ChangedBy, h.Note, h.ChangedAt)).ToList(),
            c.InfoRequests.OrderBy(r => r.RequestedAt)
                .Select(r => new InfoRequestDto(r.Id, r.Question, r.Response, r.RequestedAt, r.RespondedAt)).ToList(),
            c.AllowedActionsFor(role, userId));
}
