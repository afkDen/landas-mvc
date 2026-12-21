namespace Landas.Web.Services;

/// <summary>Why a service said no. API controllers turn this into a status code.</summary>
public enum ServiceError
{
    None,

    /// <summary>The input is wrong (400).</summary>
    Invalid,

    /// <summary>There is no such row, or this person may not know it exists (404).</summary>
    NotFound,

    /// <summary>This person may not do that (403).</summary>
    Forbidden,

    /// <summary>Somebody else changed it first, or it is already done (409).</summary>
    Conflict
}

/// <summary>The outcome of a service call: it worked, or a text key that says plainly what to fix.</summary>
public class ServiceResult
{
    private static readonly IReadOnlyDictionary<string, string> NoFieldErrors = new Dictionary<string, string>();

    protected ServiceResult(ServiceError error, string? messageKey, IReadOnlyDictionary<string, string>? fieldErrors)
    {
        Error = error;
        MessageKey = messageKey;
        FieldErrors = fieldErrors ?? NoFieldErrors;
    }

    public ServiceError Error { get; }
    public bool Succeeded => Error == ServiceError.None;

    /// <summary>Key in Resources/en.json and fil.json. May be set on success too.</summary>
    public string? MessageKey { get; }

    /// <summary>Property name on the form class to text key.</summary>
    public IReadOnlyDictionary<string, string> FieldErrors { get; }

    public static ServiceResult Ok(string? messageKey = null) => new(ServiceError.None, messageKey, null);

    public static ServiceResult Fail(ServiceError error, string messageKey) => new(error, messageKey, null);

    public static ServiceResult Invalid(string field, string messageKey) =>
        new(ServiceError.Invalid, messageKey, new Dictionary<string, string> { [field] = messageKey });
}

/// <summary>A <see cref="ServiceResult"/> that carries a value when it worked.</summary>
public sealed class ServiceResult<T> : ServiceResult
{
    private readonly T? _value;

    private ServiceResult(T? value, ServiceError error, string? messageKey, IReadOnlyDictionary<string, string>? fieldErrors)
        : base(error, messageKey, fieldErrors) => _value = value;

    /// <summary>Read it only after checking <see cref="ServiceResult.Succeeded"/>.</summary>
    public T Value => Succeeded ? _value! : throw new InvalidOperationException("The call failed, so there is no value.");

    public static ServiceResult<T> Ok(T value, string? messageKey = null) => new(value, ServiceError.None, messageKey, null);

    public static new ServiceResult<T> Fail(ServiceError error, string messageKey) => new(default, error, messageKey, null);

    public static new ServiceResult<T> Invalid(string field, string messageKey) =>
        new(default, ServiceError.Invalid, messageKey, new Dictionary<string, string> { [field] = messageKey });

    /// <summary>Passes on why another call failed, with its message and the field it belongs to.</summary>
    public static ServiceResult<T> From(ServiceResult failed) => new(default, failed.Error, failed.MessageKey, failed.FieldErrors);
}
