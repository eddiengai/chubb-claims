using Claims.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Infrastructure;

/// <summary>
/// Demo data. Ids are fixed so the frontend, tests and README can refer to them.
/// Sample claims are created through the real domain methods, so they also produce
/// history rows and outbox events, and the worker's reports are populated on first run.
/// </summary>
public static class SeedData
{
    public static readonly Guid AishaId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid DanielId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    public static readonly Guid PriyaId = Guid.Parse("10000000-0000-0000-0000-000000000003");
    public static readonly Guid WeiId = Guid.Parse("10000000-0000-0000-0000-000000000004");

    public static readonly Guid RajId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    public static readonly Guid MeiLingId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    public static readonly Guid SarahId = Guid.Parse("20000000-0000-0000-0000-000000000003");

    public static readonly Guid AishaMotorPolicyId = Guid.Parse("30000000-0000-0000-0000-000000000001");
    public static readonly Guid AishaPropertyPolicyId = Guid.Parse("30000000-0000-0000-0000-000000000002");
    public static readonly Guid DanielMotorPolicyId = Guid.Parse("30000000-0000-0000-0000-000000000003");
    public static readonly Guid DanielPropertyPolicyId = Guid.Parse("30000000-0000-0000-0000-000000000004");
    public static readonly Guid PriyaMotorPolicyId = Guid.Parse("30000000-0000-0000-0000-000000000005");
    public static readonly Guid WeiPropertyPolicyId = Guid.Parse("30000000-0000-0000-0000-000000000006");
    public static readonly Guid AishaExpiredPolicyId = Guid.Parse("30000000-0000-0000-0000-000000000007");

    public static async Task EnsureSeededAsync(ClaimsDbContext db, DateTime now, bool includeSampleClaims = true)
    {
        if (await db.Claimants.AnyAsync()) return;

        var today = DateOnly.FromDateTime(now);
        var yearStart = today.AddMonths(-6);
        var yearEnd = today.AddMonths(6);

        Claimant aisha = new() { Id = AishaId, Name = "Aisha Tan", Email = "aisha.tan@example.com", Market = Market.Malaysia };
        Claimant daniel = new() { Id = DanielId, Name = "Daniel Lim", Email = "daniel.lim@example.com", Market = Market.Singapore };
        Claimant priya = new() { Id = PriyaId, Name = "Priya Nair", Email = "priya.nair@example.com", Market = Market.Malaysia };
        Claimant wei = new() { Id = WeiId, Name = "Wei Chen", Email = "wei.chen@example.com", Market = Market.HongKong };
        db.Claimants.AddRange(aisha, daniel, priya, wei);

        Officer raj = new() { Id = RajId, Name = "Raj Kumar", Email = "raj.kumar@example.com", Team = "APAC Motor & Property", Role = StaffRole.ClaimsOfficer };
        Officer meiLing = new() { Id = MeiLingId, Name = "Mei Ling Ong", Email = "meiling.ong@example.com", Team = "APAC Motor & Property", Role = StaffRole.ClaimsOfficer };
        Officer sarah = new() { Id = SarahId, Name = "Sarah Wong", Email = "sarah.wong@example.com", Team = "APAC Motor & Property", Role = StaffRole.ClaimsManager };
        db.Officers.AddRange(raj, meiLing, sarah);

        Policy P(Guid id, string number, Claimant owner, ClaimType type, Market market, decimal limit, DateOnly? start = null, DateOnly? end = null) => new()
        {
            Id = id, PolicyNumber = number, ClaimantId = owner.Id, Claimant = owner, Type = type, Market = market,
            Currency = Markets.CurrencyOf(market), CoverageLimit = limit,
            StartDate = start ?? yearStart, EndDate = end ?? yearEnd,
        };

        var aishaMotor = P(AishaMotorPolicyId, "MY-MOT-100231", aisha, ClaimType.Motor, Market.Malaysia, 50_000m);
        var aishaHome = P(AishaPropertyPolicyId, "MY-PRP-200114", aisha, ClaimType.Property, Market.Malaysia, 300_000m);
        var danielMotor = P(DanielMotorPolicyId, "SG-MOT-100877", daniel, ClaimType.Motor, Market.Singapore, 40_000m);
        var danielHome = P(DanielPropertyPolicyId, "SG-PRP-200560", daniel, ClaimType.Property, Market.Singapore, 250_000m);
        var priyaMotor = P(PriyaMotorPolicyId, "MY-MOT-100542", priya, ClaimType.Motor, Market.Malaysia, 60_000m);
        var weiHome = P(WeiPropertyPolicyId, "HK-PRP-200093", wei, ClaimType.Property, Market.HongKong, 800_000m);
        var aishaOld = P(AishaExpiredPolicyId, "MY-MOT-099870", aisha, ClaimType.Motor, Market.Malaysia, 50_000m,
            today.AddYears(-2), today.AddYears(-1)); // expired: useful to demo cover validation
        db.Policies.AddRange(aishaMotor, aishaHome, danielMotor, danielHome, priyaMotor, weiHome, aishaOld);

        if (includeSampleClaims)
        {
            DateTime At(int daysAgo, int hour = 10) => now.Date.AddDays(-daysAgo).AddHours(hour);

            // 1. New and unassigned
            Claim.Submit(aishaMotor, aisha, today.AddDays(-2), "Rear-ended at a traffic light on Jalan Ampang. Bumper and boot damaged.", 6_800m, At(1))
                .Also(db);

            // 2. Under review
            var c2 = Claim.Submit(danielHome, daniel, today.AddDays(-9), "Burst pipe in the kitchen flooded the living room; flooring and cabinets damaged.", 18_500m, At(8));
            c2.PickUp(raj, At(7));
            c2.Also(db);

            // 3. Waiting for the claimant
            var c3 = Claim.Submit(priyaMotor, priya, today.AddDays(-6), "Side mirror and door scraped by a motorcycle in a car park.", 2_400m, At(5));
            c3.PickUp(meiLing, At(4));
            c3.RequestInfo(meiLing, "Please upload photos of the damage and the workshop repair quotation.", At(4, 15));
            c3.Also(db);

            // 4. Approved, awaiting settlement
            var c4 = Claim.Submit(weiHome, wei, today.AddDays(-20), "Typhoon damage: broken windows and water damage to the bedroom.", 95_000m, At(19));
            c4.PickUp(raj, At(18));
            c4.Approve(raj, 82_000m, "Window replacement covered; furniture partially depreciated.", At(12));
            c4.Also(db);

            // 5. Settled
            var c5 = Claim.Submit(aishaHome, aisha, today.AddDays(-40), "Electrical fire damaged the kitchen ceiling.", 24_000m, At(38));
            c5.PickUp(meiLing, At(37));
            c5.Approve(meiLing, 21_500m, null, At(30));
            c5.Settle(meiLing, At(25));
            c5.Also(db);

            // 6. Rejected
            var c6 = Claim.Submit(danielMotor, daniel, today.AddDays(-15), "Engine failure on the expressway.", 9_000m, At(14));
            c6.PickUp(raj, At(13));
            c6.Reject(raj, "Mechanical breakdown is excluded under the motor policy (wear and tear).", At(10));
            c6.Also(db);
        }

        await db.SaveChangesAsync();
    }

    private static void Also(this Claim claim, ClaimsDbContext db) => db.Claims.Add(claim);
}
