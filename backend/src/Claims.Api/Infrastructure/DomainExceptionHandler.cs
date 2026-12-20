using Claims.Api.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Claims.Api.Infrastructure;

/// <summary>Maps business-rule exceptions to RFC 9457 ProblemDetails, so every error has the same shape.</summary>
public class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        if (exception is not DomainException domain) return false;

        var (status, title) = domain switch
        {
            DomainValidationException => (StatusCodes.Status400BadRequest, "Business rule violated"),
            InvalidClaimTransitionException => (StatusCodes.Status409Conflict, "Invalid claim transition"),
            ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden"),
            NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
            _ => (StatusCodes.Status400BadRequest, "Bad request"),
        };

        context.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = domain.Message },
        });
    }
}
