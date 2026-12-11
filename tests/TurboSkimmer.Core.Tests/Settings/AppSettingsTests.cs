using System.Globalization;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Core.Tests.Settings;

public sealed class AppSettingsTests
{
    [Fact]
    public void Defaults_NewSettings_MatchThePlan()
    {
        var settings = new AppSettings();

        Assert.Equal(1, settings.Version);
        Assert.True(settings.Enabled);
        Assert.Equal("Ctrl+Alt+B", settings.Hotkey);
        Assert.Equal("Ctrl+Alt+Shift+B", settings.LiveHotkey);
        Assert.Equal(0.5, settings.BoldRatio);
        Assert.False(settings.BoldSyllables);
        Assert.Equal("Segoe UI", settings.FontFamily);
        Assert.Equal("auto", settings.OcrLanguage);
        Assert.Equal(CaptureScope.MonitorUnderMouse, settings.Scope);
        Assert.False(settings.StartWithWindows);
        Assert.False(settings.DimEnabled);
        Assert.Equal(0.25, settings.DimOpacity);
        Assert.False(settings.FadeRestEnabled);
        Assert.Equal(0.4, settings.FadeRestStrength);
        Assert.Equal(500, settings.LiveIntervalMs);
        Assert.False(settings.LiveMode);
    }

    [Fact]
    public void Validate_Defaults_GiveNoWarningsAndNoChange()
    {
        var settings = new AppSettings();

        AppSettings valid = settings.Validate(out IReadOnlyList<string> warnings);

        Assert.Empty(warnings);
        Assert.Equal(settings, valid);
    }

    [Theory]
    [InlineData(0.05, 0.1, true)]
    [InlineData(0.95, 0.9, true)]
    [InlineData(double.NaN, 0.5, true)]
    [InlineData(double.NegativeInfinity, 0.1, true)]
    [InlineData(double.PositiveInfinity, 0.9, true)]
    [InlineData(0.1, 0.1, false)]
    [InlineData(0.9, 0.9, false)]
    [InlineData(0.65, 0.65, false)]
    public void Validate_BoldRatio_IsClampedWithWarning(double value, double expected, bool warns)
    {
        AppSettings valid = new AppSettings { BoldRatio = value }.Validate(out IReadOnlyList<string> warnings);

        Assert.Equal(expected, valid.BoldRatio);
        AssertWarnings(warnings, warns ? 1 : 0, "bold ratio");
    }

    [Theory]
    [InlineData(0.0, 0.05, true)]
    [InlineData(1.0, 0.6, true)]
    [InlineData(double.NaN, 0.25, true)]
    [InlineData(0.05, 0.05, false)]
    [InlineData(0.6, 0.6, false)]
    public void Validate_DimOpacity_IsClampedWithWarning(double value, double expected, bool warns)
    {
        AppSettings valid = new AppSettings { DimOpacity = value }.Validate(out IReadOnlyList<string> warnings);

        Assert.Equal(expected, valid.DimOpacity);
        AssertWarnings(warnings, warns ? 1 : 0, "dim strength");
    }

    [Theory]
    [InlineData(0, 0.1, true)]
    [InlineData(1, 0.8, true)]
    [InlineData(double.NaN, 0.4, true)]
    [InlineData(double.NegativeInfinity, 0.1, true)]
    [InlineData(double.PositiveInfinity, 0.8, true)]
    [InlineData(0.1, 0.1, false)]
    [InlineData(0.8, 0.8, false)]
    [InlineData(0.4, 0.4, false)]
    public void Validate_FadeRestStrength_IsClampedWithWarning(double value, double expected, bool warns)
    {
        AppSettings valid = new AppSettings { FadeRestStrength = value }.Validate(out IReadOnlyList<string> warnings);
        Assert.Equal(expected, valid.FadeRestStrength);
        AssertWarnings(warnings, warns ? 1 : 0, "fade strength");
    }

    [Theory]
    [InlineData(100, 250, true)]
    [InlineData(-1, 250, true)]
    [InlineData(5000, 2000, true)]
    [InlineData(250, 250, false)]
    [InlineData(2000, 2000, false)]
    [InlineData(750, 750, false)]
    public void Validate_LiveInterval_IsClampedWithWarning(int value, int expected, bool warns)
    {
        AppSettings valid = new AppSettings { LiveIntervalMs = value }.Validate(out IReadOnlyList<string> warnings);

        Assert.Equal(expected, valid.LiveIntervalMs);
        AssertWarnings(warnings, warns ? 1 : 0, "live mode interval");
    }

    [Theory]
    [InlineData("Shift+B", "Ctrl+Alt+Shift+B", "Ctrl+Alt+B", "Ctrl+Alt+Shift+B", 1)]
    [InlineData("", "Ctrl+Alt+Shift+B", "Ctrl+Alt+B", "Ctrl+Alt+Shift+B", 1)]
    [InlineData(null, "Ctrl+Alt+Shift+B", "Ctrl+Alt+B", "Ctrl+Alt+Shift+B", 1)]
    [InlineData("Ctrl+Alt+B", "Ctrl+Alt", "Ctrl+Alt+B", "Ctrl+Alt+Shift+B", 1)]
    [InlineData("control + alt + k", "alt+shift+win+f9", "Ctrl+Alt+K", "Alt+Shift+Win+F9", 0)]
    [InlineData("Ctrl+Alt+K", "control+alt+k", "Ctrl+Alt+K", "Ctrl+Alt+Shift+B", 1)]
    [InlineData("Ctrl+Alt+Shift+B", "Ctrl+Alt+Shift+B", "Ctrl+Alt+B", "Ctrl+Alt+Shift+B", 1)]
    [InlineData("B", "Ctrl+Alt+B", "Ctrl+Alt+B", "Ctrl+Alt+Shift+B", 2)]
    public void Validate_Hotkeys_InvalidOrEqualGoBackToDefaults(
        string? hotkey, string liveHotkey, string expectedHotkey, string expectedLive, int warningCount)
    {
        AppSettings valid = new AppSettings { Hotkey = hotkey!, LiveHotkey = liveHotkey }.Validate(out IReadOnlyList<string> warnings);

        Assert.Equal(expectedHotkey, valid.Hotkey);
        Assert.Equal(expectedLive, valid.LiveHotkey);
        AssertWarnings(warnings, warningCount, "hotkey");
    }

    [Fact]
    public void Validate_InvalidHotkey_WarningSaysWhyAndWhatIsUsed()
    {
        new AppSettings { Hotkey = "Shift+B" }.Validate(out IReadOnlyList<string> warnings);

        string warning = Assert.Single(warnings);
        Assert.Contains("\"Shift+B\"", warning, StringComparison.Ordinal);
        Assert.Contains("Ctrl, Alt or Win", warning, StringComparison.Ordinal);
        Assert.EndsWith("Turbo Skimmer uses Ctrl+Alt+B.", warning, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "Segoe UI", 1)]
    [InlineData("   ", "Segoe UI", 1)]
    [InlineData(null, "Segoe UI", 1)]
    [InlineData(" Consolas ", "Consolas", 0)]
    [InlineData("Segoe UI", "Segoe UI", 0)]
    public void Validate_FontFamily_EmptyGoesBackToDefault(string? font, string expected, int warningCount)
    {
        AppSettings valid = new AppSettings { FontFamily = font! }.Validate(out IReadOnlyList<string> warnings);

        Assert.Equal(expected, valid.FontFamily);
        AssertWarnings(warnings, warningCount, "font");
    }

    [Theory]
    [InlineData("auto", "auto", 0)]
    [InlineData("AUTO", "auto", 0)]
    [InlineData(" en-US ", "en-US", 0)]
    [InlineData("de", "de", 0)]
    [InlineData("zh-Hans-CN", "zh-Hans-CN", 0)]
    [InlineData("", "auto", 1)]
    [InlineData("   ", "auto", 1)]
    [InlineData(null, "auto", 1)]
    [InlineData("english!", "auto", 1)]
    [InlineData("e", "auto", 1)]
    [InlineData("en_US", "auto", 1)]
    public void Validate_OcrLanguage_InvalidOrEmptyGoesBackToAuto(string? language, string expected, int warningCount)
    {
        AppSettings valid = new AppSettings { OcrLanguage = language! }.Validate(out IReadOnlyList<string> warnings);

        Assert.Equal(expected, valid.OcrLanguage);
        AssertWarnings(warnings, warningCount, "language");
    }

    [Fact]
    public void Validate_UnknownScope_GoesBackToMonitorUnderMouse()
    {
        AppSettings valid = new AppSettings { Scope = (CaptureScope)7 }.Validate(out IReadOnlyList<string> warnings);

        Assert.Equal(CaptureScope.MonitorUnderMouse, valid.Scope);
        AssertWarnings(warnings, 1, "capture area");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Validate_OtherVersion_BecomesCurrentWithWarning(int version)
    {
        AppSettings valid = new AppSettings { Version = version }.Validate(out IReadOnlyList<string> warnings);

        Assert.Equal(AppSettings.CurrentVersion, valid.Version);
        AssertWarnings(warnings, 1, "version");
    }

    [Fact]
    public void Validate_ManyProblems_GivesOneWarningEachAndKeepsTheOriginal()
    {
        var messy = new AppSettings
        {
            BoldRatio = 3,
            DimOpacity = -1,
            LiveIntervalMs = 1,
            FontFamily = "",
            OcrLanguage = "??",
            Hotkey = "B",
            LiveHotkey = "Shift+X",
        };

        AppSettings valid = messy.Validate(out IReadOnlyList<string> warnings);

        Assert.Equal(7, warnings.Count);
        Assert.All(warnings, AssertSentence);
        Assert.Equal(3, messy.BoldRatio);
        valid.Validate(out IReadOnlyList<string> second);
        Assert.Empty(second);
    }

    [Fact]
    public void Validate_CommaDecimalCulture_WarningsUseDots()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            new AppSettings { BoldRatio = 0.95 }.Validate(out IReadOnlyList<string> warnings);

            Assert.Contains("0.95", Assert.Single(warnings), StringComparison.Ordinal);
            Assert.Contains("0.9.", warnings[0], StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static void AssertWarnings(IReadOnlyList<string> warnings, int count, string topic)
    {
        Assert.Equal(count, warnings.Count);
        foreach (string warning in warnings)
        {
            AssertSentence(warning);
            Assert.Contains(topic, warning, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static void AssertSentence(string text)
    {
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.True(char.IsUpper(text[0]) || text[0] == '"', $"'{text}' does not start like a sentence.");
        Assert.EndsWith(".", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", text, StringComparison.Ordinal);
    }
}
