namespace Timetable.Api.Common.Errors;

/// <summary>Thrown by services; ApiExceptionHandler turns it into a ProblemDetails response with a "code".</summary>
public abstract class ApiException(int status, string code, string title, string detail) : Exception(detail)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string Title { get; } = title;
}

public sealed class NotFoundException(string entity, Guid id)
    : ApiException(StatusCodes.Status404NotFound, "NOT_FOUND", $"{entity} not found", $"{entity} {id} does not exist.");

/// <summary>404 NOT_FOUND for records without a Guid id, e.g. user accounts.</summary>
public sealed class RecordNotFoundException(string title, string detail)
    : ApiException(StatusCodes.Status404NotFound, "NOT_FOUND", title, detail);

public sealed class ConflictException(string code, string title, string detail)
    : ApiException(StatusCodes.Status409Conflict, code, title, detail);

/// <summary>503: a service the API depends on (e.g. Keycloak) did not answer.</summary>
public sealed class ServiceUnavailableException(string code, string title, string detail)
    : ApiException(StatusCodes.Status503ServiceUnavailable, code, title, detail);

public sealed class ForbiddenException(string code, string title, string detail)
    : ApiException(StatusCodes.Status403Forbidden, code, title, detail);

/// <summary>409 IN_USE: a record cannot be deleted while other records depend on it.</summary>
public sealed class InUseException(string detail)
    : ApiException(StatusCodes.Status409Conflict, "IN_USE", "Record is in use", detail);
