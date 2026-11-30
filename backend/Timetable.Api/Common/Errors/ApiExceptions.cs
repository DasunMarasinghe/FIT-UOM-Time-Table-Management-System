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

public sealed class ConflictException(string code, string title, string detail)
    : ApiException(StatusCodes.Status409Conflict, code, title, detail);

/// <summary>409 IN_USE: a record cannot be deleted while other records depend on it.</summary>
public sealed class InUseException(string detail)
    : ApiException(StatusCodes.Status409Conflict, "IN_USE", "Record is in use", detail);
