using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>
/// Runs async code on a new STA thread with a running WPF dispatcher, like the UI thread of the app: awaits come
/// back to that thread, and window messages and hook callbacks are pumped while the code waits.
/// </summary>
internal static class DispatcherThread
{
    /// <summary>Runs <paramref name="body"/> on the dispatcher thread until its task ends, and returns its result.
    /// An exception is thrown again here with its original stack trace.</summary>
    public static T Run<T>(Func<Task<T>> body, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        T result = default!;
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    result = await body();
                }
                catch (Exception exception)
                {
                    error = ExceptionDispatchInfo.Capture(exception);
                }
                finally
                {
                    dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
                }
            });
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(timeout ?? TimeSpan.FromMinutes(2)))
        {
            throw new TimeoutException("The dispatcher thread did not end in time.");
        }

        error?.Throw();
        return result;
    }

    /// <summary>Runs the queued dispatcher work of the current thread with a higher priority than Background
    /// (for example events that a hook callback posted).</summary>
    public static void DoEvents() =>
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
}
