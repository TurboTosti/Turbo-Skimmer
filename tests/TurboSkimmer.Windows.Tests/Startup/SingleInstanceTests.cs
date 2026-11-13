using TurboSkimmer.Startup;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Startup;

/// <summary>One instance per session. The tests use their own mutex names, never the app's.</summary>
public sealed class SingleInstanceTests
{
    [Fact]
    public void TryAcquire_SecondTimeFromAnotherThread_GivesNullUntilTheFirstIsDisposed()
    {
        string name = $@"Local\TurboSkimmer.Tests.{Guid.NewGuid():N}";
        StaRunner.Run(() =>
        {
            SingleInstance? first = SingleInstance.TryAcquire(name);
            Assert.NotNull(first);

            // A mutex can be taken again by its own thread, so the second start runs on another thread.
            Assert.Null(StaRunner.Run(() => SingleInstance.TryAcquire(name)));

            first.Dispose();
            SingleInstance? again = StaRunner.Run(() =>
            {
                SingleInstance? instance = SingleInstance.TryAcquire(name);
                instance?.Dispose();
                return instance;
            });
            Assert.NotNull(again);
        });
    }

    [Theory]
    [InlineData(false, "Turbo Skimmer is already running. Find it in the tray, next to the clock.")]
    [InlineData(true, null)]
    public void SecondStartMessage_NormalOrAutostart_IsTheMessageOrNothing(bool autostart, string? expected)
    {
        Assert.Equal(expected, SingleInstance.SecondStartMessage(autostart));
    }

    [Theory]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "--autostart" }, true)]
    [InlineData(new[] { "--AUTOSTART" }, true)]
    [InlineData(new[] { "--other", "--autostart" }, true)]
    [InlineData(new[] { "autostart" }, false)]
    public void IsAutostart_Arguments_FindsTheAutostartArgument(string[] args, bool expected)
    {
        Assert.Equal(expected, Program.IsAutostart(args));
    }

    [Fact]
    public void AppMutexName_IsPerSession()
    {
        Assert.StartsWith(@"Local\", SingleInstance.AppMutexName, StringComparison.Ordinal);
    }
}
