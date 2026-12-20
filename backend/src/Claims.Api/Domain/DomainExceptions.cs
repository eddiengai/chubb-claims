namespace Claims.Api.Domain;

/// <summary>Base type for business-rule failures. Mapped to ProblemDetails responses by DomainExceptionHandler.</summary>
public abstract class DomainException(string message) : Exception(message);

/// <summary>Input breaks a business rule (e.g. amount above coverage limit). → 400</summary>
public sealed class DomainValidationException(string message) : DomainException(message);

/// <summary>The claim is not in a state that allows this action (e.g. settle a submitted claim). → 409</summary>
public sealed class InvalidClaimTransitionException(string message) : DomainException(message);

/// <summary>The user is not allowed to perform this action on this resource. → 403</summary>
public sealed class ForbiddenException(string message) : DomainException(message);

/// <summary>The resource does not exist (or is not visible to this user). → 404</summary>
public sealed class NotFoundException(string message) : DomainException(message);
