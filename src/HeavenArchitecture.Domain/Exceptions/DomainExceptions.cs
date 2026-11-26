namespace HeavenArchitecture.Domain.Exceptions;

/// <summary>Base for exceptions that map to a well-known API error code.</summary>
public abstract class DomainException : Exception
{
    protected DomainException(string code, string message) : base(message) => Code = code;
    public string Code { get; }
}

public sealed class NotFoundException : DomainException
{
    public NotFoundException(string entity, object key)
        : base("NOT_FOUND", $"{entity} '{key}' was not found.") { }

    public NotFoundException(string message) : base("NOT_FOUND", message) { }
}

public sealed class ConflictException : DomainException
{
    public ConflictException(string message, string code = "CONFLICT") : base(code, message) { }

    public static ConflictException Duplicate(string message) => new(message, "DUPLICATE_RECORD");
}

public sealed class BusinessRuleException : DomainException
{
    public BusinessRuleException(string message) : base("BUSINESS_RULE_VIOLATION", message) { }
}

/// <summary>An action is not allowed from the record's current status (maps to 409 INVALID_STATE).</summary>
public sealed class InvalidStateException : DomainException
{
    public InvalidStateException(string message) : base("INVALID_STATE", message) { }
}

/// <summary>A posting targeted a closed project (maps to 409 PROJECT_CLOSED).</summary>
public sealed class ProjectClosedException : DomainException
{
    public ProjectClosedException(string projectName)
        : base("PROJECT_CLOSED", $"Project '{projectName}' is closed. Reopen it before posting new records.") { }
}

public sealed class ForbiddenException : DomainException
{
    public ForbiddenException(string message = "You do not have permission to perform this action.")
        : base("FORBIDDEN", message) { }
}

public sealed class UnauthenticatedException : DomainException
{
    public UnauthenticatedException(string message = "Authentication is required.")
        : base("UNAUTHENTICATED", message) { }
}

public sealed class FileUploadException : DomainException
{
    public FileUploadException(string message) : base("FILE_UPLOAD_FAILED", message) { }
}

public sealed class ProcessingException : DomainException
{
    public ProcessingException(string message) : base("PROCESSING_FAILED", message) { }
}

/// <summary>Field-level validation failure raised from application services.</summary>
public sealed class ValidationException : DomainException
{
    public ValidationException(IDictionary<string, string[]> fields, string message = "One or more fields are invalid.")
        : base("VALIDATION_ERROR", message) => Fields = fields;

    public ValidationException(string field, string error)
        : this(new Dictionary<string, string[]> { [field] = new[] { error } }) { }

    public IDictionary<string, string[]> Fields { get; }
}
