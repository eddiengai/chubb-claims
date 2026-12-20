using Claims.Api.Domain;
using Claims.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Auth;

/// <summary>
/// The signed-in user for this request.
///
/// AUTHENTICATION IS MOCKED: the frontend sends the chosen demo user's id in the X-User-Id header.
/// AUTHORISATION IS REAL: every endpoint checks role and ownership through this object.
/// In production, the header would be replaced by a validated JWT (e.g. Entra ID), and this
/// class would read the same id and role from its claims. Nothing else would change.
/// </summary>
public class CurrentUser
{
    public const string HeaderName = "X-User-Id";

    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    public UserRole Role { get; private set; }
    public Claimant? Claimant { get; private set; }
    public Officer? Officer { get; private set; }
    public bool IsAuthenticated { get; private set; }

    public void SetClaimant(Claimant claimant)
    {
        (Id, Name, Role, Claimant, IsAuthenticated) = (claimant.Id, claimant.Name, UserRole.Claimant, claimant, true);
    }

    public void SetOfficer(Officer officer)
    {
        var role = officer.Role == StaffRole.ClaimsManager ? UserRole.Manager : UserRole.Officer;
        (Id, Name, Role, Officer, IsAuthenticated) = (officer.Id, officer.Name, role, officer, true);
    }

    public Claimant RequireClaimant() =>
        Claimant ?? throw new ForbiddenException("Only claimants can do this.");

    public Officer RequireOfficer() =>
        Role == UserRole.Officer ? Officer! : throw new ForbiddenException("Only claims officers can do this.");

    public void RequireStaff()
    {
        if (Role is not (UserRole.Officer or UserRole.Manager))
            throw new ForbiddenException("Only claims staff can do this.");
    }
}

/// <summary>Resolves X-User-Id to a known user. Requests without a valid user get 401, except public endpoints.</summary>
public class CurrentUserMiddleware(RequestDelegate next)
{
    private static readonly string[] PublicPrefixes = ["/openapi", "/swagger", "/api/v1/users", "/health"];

    public async Task InvokeAsync(HttpContext context, CurrentUser user, ClaimsDbContext db)
    {
        var path = context.Request.Path.Value ?? "";
        var isPublic = !path.StartsWith("/api") || PublicPrefixes.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase));

        if (Guid.TryParse(context.Request.Headers[CurrentUser.HeaderName], out var id))
        {
            var claimant = await db.Claimants.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
            if (claimant is not null) user.SetClaimant(claimant);
            else
            {
                var officer = await db.Officers.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);
                if (officer is not null) user.SetOfficer(officer);
            }
        }

        if (!user.IsAuthenticated && !isPublic)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new
            {
                type = "https://tools.ietf.org/html/rfc9110#section-15.5.2",
                title = "Unauthorized",
                status = 401,
                detail = $"Send a valid demo user id in the {CurrentUser.HeaderName} header (see GET /api/v1/users).",
            }, options: null, contentType: "application/problem+json");
            return;
        }

        await next(context);
    }
}
