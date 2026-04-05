namespace TheTechIdea.Beep.StreamandEvents.Admin;

/// <summary>
/// Uniform return envelope for every IStreamingAdminService method.
/// Endpoints never surface raw exceptions to HTTP callers — all outcomes travel as OperationResult.
/// </summary>
public sealed record OperationResult<T>
{
    public bool    IsSuccess    { get; init; }
    public T?      Value        { get; init; }
    public string? ErrorMessage { get; init; }
    public int     StatusCode   { get; init; }

    public static OperationResult<T> Ok(T value)
        => new() { IsSuccess = true, Value = value, StatusCode = 200 };

    public static OperationResult<T> Fail(string msg, int code = 500)
        => new() { IsSuccess = false, ErrorMessage = msg, StatusCode = code };

    public static OperationResult<T> NotFound(string msg)
        => new() { IsSuccess = false, ErrorMessage = msg, StatusCode = 404 };
}
