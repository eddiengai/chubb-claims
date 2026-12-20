namespace Claims.Api.Domain;

public enum ClaimStatus
{
    Submitted,
    UnderReview,
    InfoRequested,
    Approved,
    Rejected,
    Settled
}

public enum ClaimType
{
    Motor,
    Property
}

/// <summary>The six APAC markets. Each market reports in its own currency; amounts are never summed across markets.</summary>
public enum Market
{
    Malaysia,
    Singapore,
    HongKong,
    Australia,
    Thailand,
    Indonesia
}

public enum StaffRole
{
    ClaimsOfficer,
    ClaimsManager
}

/// <summary>Role of the signed-in (mock) user, as seen by the API.</summary>
public enum UserRole
{
    Claimant,
    Officer,
    Manager
}

public static class Markets
{
    /// <summary>Human-readable name, e.g. HongKong → "Hong Kong".</summary>
    public static string DisplayName(Market market) => market switch
    {
        Market.HongKong => "Hong Kong",
        _ => market.ToString(),
    };

    public static string CurrencyOf(Market market) => market switch
    {
        Market.Malaysia => "MYR",
        Market.Singapore => "SGD",
        Market.HongKong => "HKD",
        Market.Australia => "AUD",
        Market.Thailand => "THB",
        Market.Indonesia => "IDR",
        _ => throw new ArgumentOutOfRangeException(nameof(market))
    };
}
