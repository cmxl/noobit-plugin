using Microsoft.UI.Dispatching;

namespace MyApp.Infrastructure;

/// <summary>
/// Replaces WinUI's DispatcherQueueSynchronizationContext. Without it, an exception escaping an
/// async void method (async event handlers, [RelayCommand] async methods) kills the process with
/// 0xC000027B and no handler runs (verified on Windows App SDK 2.7.0). This routes it to
/// Application.UnhandledException instead.
/// </summary>
internal sealed class ExceptionRoutingSynchronizationContext(DispatcherQueue queue) : SynchronizationContext
{
    public override void Post(SendOrPostCallback d, object? state)
    {
        ArgumentNullException.ThrowIfNull(d);
        _ = queue.TryEnqueue(() => Invoke(d, state));   // false only while the queue shuts down, like the built-in context
    }

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (!queue.HasThreadAccess)
        {
            throw new NotSupportedException("Send is not supported across threads; use Post.");
        }

        d(state);   // synchronous caller: let its exception propagate to it
    }

    public override SynchronizationContext CreateCopy() => new ExceptionRoutingSynchronizationContext(queue);

    private static void Invoke(SendOrPostCallback d, object? state)
    {
        try
        {
            d(state);
        }
        catch (Exception ex)
        {
            WinRT.ExceptionHelpers.ReportUnhandledError(ex);   // raises Application.UnhandledException
        }
    }
}

internal static class DispatcherQueueExtensions
{
    /// <summary>TryEnqueue whose callback exceptions reach Application.UnhandledException instead of fail-fasting.</summary>
    public static bool TryEnqueueSafe(this DispatcherQueue queue, Action action) =>
        queue.TryEnqueue(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                WinRT.ExceptionHelpers.ReportUnhandledError(ex);
            }
        });
}
