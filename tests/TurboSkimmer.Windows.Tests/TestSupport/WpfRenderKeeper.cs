using System.Runtime.ExceptionServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>
/// Keeps WPF's render system running while the <see cref="XamlCollection"/> tests run. It holds one message-only
/// <see cref="HwndSource"/> on its own STA thread. A message-only window is never visible.
/// Why: WPF starts its render system for the first HwndSource in the process and stops it when the last one closes.
/// On the test PC, a start takes about 600 ms. Each test in the collection makes and closes a HwndSource (for example
/// in <c>HotkeyService</c>). When no other test runs at the same time, every test waits for a new start
/// (T26 measurement: about 0.63 s per test without this object, about 0.02 s with it).
/// </summary>
public sealed class WpfRenderKeeper : IDisposable
{
    /// <summary>HWND_MESSAGE: the parent of a message-only window.</summary>
    private static readonly nint MessageOnlyParent = -3;

    private readonly Thread _thread;
    private readonly Dispatcher _dispatcher;
    private readonly HwndSource _source;

    /// <summary>Starts the STA thread and makes the window on it. An error on that thread is thrown again here.</summary>
    public WpfRenderKeeper()
    {
        Dispatcher? dispatcher = null;
        HwndSource? source = null;
        ExceptionDispatchInfo? error = null;
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            try
            {
                source = new HwndSource(new HwndSourceParameters("Turbo Skimmer tests: WPF render keeper")
                {
                    ParentWindow = MessageOnlyParent,
                    WindowStyle = 0,
                    Width = 0,
                    Height = 0,
                });
                dispatcher = Dispatcher.CurrentDispatcher;
            }
            catch (Exception exception)
            {
                error = ExceptionDispatchInfo.Capture(exception);
                Dispatcher.CurrentDispatcher.InvokeShutdown();
                return;
            }
            finally
            {
                ready.Set();
            }

            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "WPF render keeper",
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
        if (error is not null)
        {
            _thread.Join();
            error.Throw();
        }

        _dispatcher = dispatcher!;
        _source = source!;
    }

    /// <summary>Closes the window on its thread, stops the dispatcher and waits for the thread.</summary>
    public void Dispose()
    {
        _dispatcher.Invoke(_source.Dispose);
        _dispatcher.InvokeShutdown();
        _thread.Join();
    }
}
