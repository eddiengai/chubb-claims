using Claims.Api.Auth;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Claims.Api.Infrastructure;

/// <summary>
/// Declares the mock X-User-Id header as an API-key scheme in openapi.json, so Swagger UI shows an
/// "Authorize" button where a demo user id can be pasted.
/// </summary>
public class UserHeaderSecurityTransformer : IOpenApiDocumentTransformer
{
    private const string SchemeId = "DemoUser";

    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken ct)
    {
        document.Info.Title = "Claims API";
        document.Info.Description =
            "Claims platform REST API. Authentication is mocked: call GET /api/v1/users, then authorise with a user id.";

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[SchemeId] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Header,
            Name = CurrentUser.HeaderName,
            Description = "Demo user id (mock authentication).",
        };

        document.Security ??= [];
        document.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(SchemeId, document)] = [],
        });
        return Task.CompletedTask;
    }
}
