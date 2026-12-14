namespace WinProvision.Contracts.Operations;

/// <summary>
/// Uniform result envelope returned by all specialist modules and providers.
/// </summary>
public record OperationResult(
    OperationStatus Status,
    OperationErrorCode ErrorCode = OperationErrorCode.None,
    string? Message = null,
    int? NativeExitCode = null)
{
    public bool IsSuccess => Status is OperationStatus.Success or OperationStatus.NeedsReboot or OperationStatus.PartialSuccess;

    public static OperationResult Ok(string? message = null) =>
        new(OperationStatus.Success, OperationErrorCode.None, message);

    public static OperationResult RebootRequired(string? message = null) =>
        new(OperationStatus.NeedsReboot, OperationErrorCode.None, message);

    public static OperationResult Fail(OperationErrorCode errorCode, string message, int? nativeExitCode = null) =>
        new(OperationStatus.Failed, errorCode, message, nativeExitCode);

    public static OperationResult ElevationRequired(string message) =>
        new(OperationStatus.RequiresElevation, OperationErrorCode.ElevationRequired, message);

    public static OperationResult CancelledResult(string? message = null) =>
        new(OperationStatus.Cancelled, OperationErrorCode.Cancelled, message);
}

/// <summary>
/// Uniform typed result envelope returned by query and lookup modules.
/// Factories live in <see cref="OperationResults"/> (non-generic static class) to keep the type free of static members.
/// </summary>
public sealed record OperationResult<T>(
    OperationStatus Status,
    T? Value,
    OperationErrorCode ErrorCode = OperationErrorCode.None,
    string? Message = null,
    int? NativeExitCode = null) : OperationResult(Status, ErrorCode, Message, NativeExitCode);

/// <summary>
/// Factory helpers for typed operation results.
/// </summary>
public static class OperationResults
{
    public static OperationResult<T> Ok<T>(T value, string? message = null) =>
        new(OperationStatus.Success, value, OperationErrorCode.None, message);

    public static OperationResult<T> Fail<T>(OperationErrorCode errorCode, string message, int? nativeExitCode = null) =>
        new(OperationStatus.Failed, default, errorCode, message, nativeExitCode);

    public static OperationResult<T> Cancelled<T>(string? message = null) =>
        new(OperationStatus.Cancelled, default, OperationErrorCode.Cancelled, message);
}
