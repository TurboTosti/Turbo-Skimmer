using TurboSkimmer.Diagnostics;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Diagnostics;

/// <summary>The self-test: synthetic pages through OCR, layout, render and OCR again, in memory. No window, no
/// screen capture, no file. Needs an installed OCR language.</summary>
[Collection(OcrCollection.Name)]
public sealed class SelfTestTests(ITestOutputHelper output)
{
    [Fact]
    public void Run_OnStaThread_PassesEveryCheck()
    {
        SelfTestReport report = StaRunner.Run(SelfTest.Run);

        string text = report.ToText();
        output.WriteLine(text);
        Assert.True(report.Passed, "The self-test failed:" + Environment.NewLine + text);
        Assert.Equal(0, report.ExitCode);
        Assert.EndsWith("Result: PASS" + Environment.NewLine, text, StringComparison.Ordinal);
        foreach (string page in new[] { "light 100%", "light 150%", "dark 100%", "dark 150%" })
        {
            Assert.Contains(report.Measurements, line => line.StartsWith(page, StringComparison.Ordinal) && line.Contains(" ms, render ", StringComparison.Ordinal));
            Assert.Contains(report.Checks, check => check.Name.StartsWith("Alignment " + page, StringComparison.Ordinal));
            Assert.Contains(report.Checks, check => check.Name.StartsWith("Cover colour " + page, StringComparison.Ordinal));
            Assert.Contains(report.Checks, check => check.Name == "Text colour " + page);
        }

        Assert.Contains(report.Checks, check => check.Name == "Speed 2560x1440");
    }

    [Fact]
    public void Run_OnMtaThread_ThrowsInvalidOperation()
    {
        Assert.Throws<InvalidOperationException>(() => SelfTest.Run());
    }

    [Theory]
    [InlineData(SelfTestOutcome.Pass, 0, "Result: PASS")]
    [InlineData(SelfTestOutcome.Fail, 1, "Result: FAIL")]
    [InlineData(SelfTestOutcome.NoOcrLanguage, 2, "Result: NO OCR LANGUAGE")]
    public void Report_Outcome_GivesTheExitCodeAndTheLastLine(SelfTestOutcome outcome, int exitCode, string lastLine)
    {
        var report = new SelfTestReport(outcome, ["a measurement"], [new SelfTestCheck("Check", outcome == SelfTestOutcome.Pass, "detail")], ["a warning"]);

        string text = report.ToText();

        Assert.Equal(exitCode, report.ExitCode);
        Assert.EndsWith(lastLine + Environment.NewLine, text, StringComparison.Ordinal);
        Assert.Contains("a measurement", text, StringComparison.Ordinal);
        Assert.Contains("WARNING  a warning", text, StringComparison.Ordinal);
        Assert.Contains($"{(outcome == SelfTestOutcome.Pass ? "PASS" : "FAIL")}  Check: detail", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Stopped_NoOcrLanguage_HasOneFailedCheckWithTheReason()
    {
        SelfTestReport report = SelfTestReport.Stopped(SelfTestOutcome.NoOcrLanguage, [], "No OCR language.");

        Assert.Equal(2, report.ExitCode);
        Assert.False(report.Passed);
        SelfTestCheck check = Assert.Single(report.Checks);
        Assert.False(check.Passed);
        Assert.Equal("No OCR language.", check.Detail);
    }

    [Theory]
    [InlineData(new[] { "--self-test" }, true, null)]
    [InlineData(new[] { "--self-test", "--report", "report.txt" }, true, "report.txt")]
    [InlineData(new[] { "--self-test", "--report" }, false, null)]
    [InlineData(new[] { "--self-test", "--report", " " }, false, null)]
    [InlineData(new[] { "--self-test", "--verbose" }, false, null)]
    public void TryReadReportPath_Arguments_GiveTheReportFile(string[] args, bool valid, string? path)
    {
        bool result = Program.TryReadReportPath(args, out string? reportPath, out string? error);

        Assert.Equal(valid, result);
        Assert.Equal(path, reportPath);
        Assert.Equal(valid, error is null);
    }
}
