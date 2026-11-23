using WinProvision.Packages.Contracts;

namespace WinProvision.Store.Services;

// Progress can be called synchronously by a WinRT delegate on a worker's thread.
internal sealed class WinGetStoreFaultBoundary
{
    private Exception? _callbackFailure;

    public void Report(Action report)
    {
        try { report(); }
        catch (Exception exception) { Interlocked.CompareExchange(ref _callbackFailure, exception, null); }
    }

    public PackageOperationResult Complete(PackageOperationResult result, CancellationToken token)
    {
        if (Volatile.Read(ref _callbackFailure) is not { } exception)
            return result;
        return Classify(exception, token, result.OperationStarted) with
        {
            RebootRequired = result.RebootRequired,
            InstallerRawCode = result.InstallerRawCode,
            StandardOutput = result.StandardOutput,
            StandardError = $"Callback de progresso: {exception.Message}. Motor: {result.Category}, bruto={result.ExtendedRawCode ?? result.RawCode}.{Environment.NewLine}{result.StandardError}"
        };
    }

    public static PackageOperationResult Classify(Exception exception, CancellationToken token, PackageOperationStarted started) =>
        new(exception is OperationCanceledException && token.IsCancellationRequested
                ? PackageResultCategory.Cancelled : PackageResultCategory.InternalFailure,
            new RawResultCode(RawResultDomain.HResult, exception.HResult, exception.GetType().Name),
            StandardError: exception.Message, OperationStarted: started);
}