namespace Claims.Api.Domain;

/// <summary>A customer who holds policies and reports claims.</summary>
public class Claimant
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public Market Market { get; set; }
}

/// <summary>Claims staff. Officers handle claims; managers see team workload and outstanding reserves.</summary>
public class Officer
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Team { get; set; } = "";
    public StaffRole Role { get; set; }
}

/// <summary>
/// Insurance policy. In a real landscape this is owned by a separate policy administration
/// system; here it is seeded so the claims service can validate cover.
/// </summary>
public class Policy
{
    public Guid Id { get; set; }
    public string PolicyNumber { get; set; } = "";
    public Guid ClaimantId { get; set; }
    public Claimant Claimant { get; set; } = null!;
    public ClaimType Type { get; set; }
    public Market Market { get; set; }
    public string Currency { get; set; } = "";
    public decimal CoverageLimit { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }

    public bool IsActiveOn(DateOnly date) => date >= StartDate && date <= EndDate;
}
