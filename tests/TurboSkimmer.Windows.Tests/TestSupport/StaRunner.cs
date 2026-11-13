using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>
/// Runs code on a new STA thread and waits for it. WPF text measurement and <c>RenderTargetBitmap</c> need an
/// STA thread, and xunit runs tests on MTA thread-pool threads.
/// </summary>
internal static class StaRunner
{
    /// <summary>Runs <paramref name="func"/> on a new STA thread and returns its result. An exception in
    /// <paramref name="func"/> is thrown again here, with its original stack trace.</summary>
    public static T Run<T>(Func<T> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        T result = default!;
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = func();
            }
            catch (Exception exception)
            {
                error = ExceptionDispatchInfo.Capture(exception);
            }
            finally
            {
                // WPF made a dispatcher for this thread. Shut it down, so it frees its resources.
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        error?.Throw();
        return result;
    }

    /// <summary>Runs <paramref name="action"/> on a new STA thread and waits for it.</summary>
    public static void Run(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Run(() =>
        {
            action();
            return true;
        });
    }
}
