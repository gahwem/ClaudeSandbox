namespace AnnualReview.Api.Endpoints;

/// <summary>Business errors carry the status code and a message meant for the user (in French).</summary>
public abstract class AppException(int status, string message, object? details = null) : Exception(message)
{
    public int Status { get; } = status;
    public object? Details { get; } = details;
}

public sealed class UnauthorizedException() : AppException(StatusCodes.Status401Unauthorized, "Authentification requise.");
public sealed class ForbiddenException(string message = "Vous n'avez pas accès à cette ressource.") : AppException(StatusCodes.Status403Forbidden, message);
public sealed class NotFoundException(string message = "Introuvable.") : AppException(StatusCodes.Status404NotFound, message);
/// <summary>The request is valid but not allowed in the current state (e.g. editing a submitted form).</summary>
public sealed class ConflictException(string message) : AppException(StatusCodes.Status409Conflict, message);
public sealed class ValidationException(string message, object? details = null) : AppException(StatusCodes.Status400BadRequest, message, details);
