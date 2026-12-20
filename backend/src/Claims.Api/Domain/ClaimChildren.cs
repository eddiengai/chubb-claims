namespace Claims.Api.Domain;

/// <summary>Audit trail: one row per status change. Also drives the claimant's "track my claim" timeline.</summary>
public class ClaimStatusHistory
{
    public Guid Id { get; set; }
    public Guid ClaimId { get; set; }
    public ClaimStatus? FromStatus { get; set; }
    public ClaimStatus ToStatus { get; set; }
    public string ChangedBy { get; set; } = "";
    public string? Note { get; set; }
    public DateTime ChangedAt { get; set; }
}

/// <summary>A question from the assigned officer to the claimant, and the claimant's answer.</summary>
public class InfoRequest
{
    public Guid Id { get; set; }
    public Guid ClaimId { get; set; }
    public string Question { get; set; } = "";
    public string? Response { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? RespondedAt { get; set; }

    public bool IsOpen => Response is null;
}
