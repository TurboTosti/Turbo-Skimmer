namespace TurboSkimmer.Startup;

/// <summary>
/// One Turbo Skimmer per Windows session: a named mutex that the first instance owns until it ends.
/// </summary>
/// <remarks>Create and dispose the instance on the same thread (in the app: the main thread), because a mutex
/// belongs to the thread that owns it.</remarks>
internal sealed class SingleInstance : IDisposable
{
    /// <summary>The mutex name of the app. "Local\": one instance per signed-in user session.</summary>
    public const string AppMutexName = @"Local\TurboSkimmer.SingleInstance";

    /// <summary>The message for a second normal start.</summary>
    public const string AlreadyRunningMessage = "Turbo Skimmer is already running. Find it in the tray, next to the clock.";

    private readonly Mutex _mutex;
    private bool _disposed;

    private SingleInstance(Mutex mutex)
    {
        _mutex = mutex;
    }

    /// <summary>Takes the mutex.</summary>
    /// <param name="mutexName">The mutex name: <see cref="AppMutexName"/>, or a test name.</param>
    /// <returns>The owner of the mutex, or null when another instance owns it.</returns>
    public static SingleInstance? TryAcquire(string mutexName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mutexName);
        var mutex = new Mutex(initiallyOwned: true, mutexName, out bool createdNew);
        if (createdNew)
        {
            return new SingleInstance(mutex);
        }

        mutex.Dispose();
        return null;
    }

    /// <summary>The message for a second start, or null for none.</summary>
    /// <param name="autostart">True when Windows started the app at sign-in (<c>--autostart</c>): a second
    /// instance then ends without a message.</param>
    public static string? SecondStartMessage(bool autostart) => autostart ? null : AlreadyRunningMessage;

    /// <summary>Releases the mutex, so a new instance can start.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
