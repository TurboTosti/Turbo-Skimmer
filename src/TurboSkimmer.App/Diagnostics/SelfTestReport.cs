using System.Text;

namespace TurboSkimmer.Diagnostics;

/// <summary>The overall result of the self-test. Public, because xunit theories take it as a parameter.</summary>
public enum SelfTestOutcome
{
    /// <summary>Every check passed. Exit code 0.</summary>
    Pass,

    /// <summary>A check failed or the self-test stopped with an error. Exit code 1.</summary>
    Fail,

    /// <summary>Windows has no OCR language, so the self-test could not run. Exit code 2.</summary>
    NoOcrLanguage,
}

/// <summary>One pass/fail check of the self-test.</summary>
/// <param name="Name">The short name, for example "Alignment light 100% 14 px".</param>
/// <param name="Passed">True when the measured values are within the limits.</param>
/// <param name="Detail">The measured values and the limits, in one line.</param>
internal sealed record SelfTestCheck(string Name, bool Passed, string Detail);

/// <summary>
/// The result of <see cref="SelfTest.Run"/>: the checks, the measured numbers and the warnings. It holds no
/// screen content: the self-test reads only synthetic pages (R17).
/// </summary>
/// <param name="Outcome">The overall result.</param>
/// <param name="Measurements">One line per page and per measured value, in the order of the run.</param>
/// <param name="Checks">The pass/fail checks.</param>
/// <param name="Warnings">Things that do not fail the self-test, but that the user should know.</param>
internal sealed record SelfTestReport(
    SelfTestOutcome Outcome,
    IReadOnlyList<string> Measurements,
    IReadOnlyList<SelfTestCheck> Checks,
    IReadOnlyList<string> Warnings)
{
    /// <summary>True when every check passed.</summary>
    public bool Passed => Outcome == SelfTestOutcome.Pass;

    /// <summary>The process exit code: 0 on pass, 1 on fail, 2 when no OCR language exists.</summary>
    public int ExitCode => Outcome switch
    {
        SelfTestOutcome.Pass => 0,
        SelfTestOutcome.NoOcrLanguage => 2,
        _ => 1,
    };

    /// <summary>A report for a self-test that stopped before its checks.</summary>
    public static SelfTestReport Stopped(SelfTestOutcome outcome, IReadOnlyList<string> measurements, string reason) =>
        new(outcome, measurements, [new SelfTestCheck("Run", false, reason)], []);

    /// <summary>The report as plain text for the console and the report file. The last line is
    /// "Result: PASS", "Result: FAIL" or "Result: NO OCR LANGUAGE".</summary>
    public string ToText()
    {
        var text = new StringBuilder();
        text.AppendLine($"{ProductInfo.DisplayName} self-test, version {ProductInfo.Version}");
        text.AppendLine();
        text.AppendLine("Measurements:");
        foreach (string line in Measurements)
        {
            text.AppendLine($"  {line}");
        }

        text.AppendLine();
        text.AppendLine("Checks:");
        foreach (SelfTestCheck check in Checks)
        {
            text.AppendLine($"  {(check.Passed ? "PASS" : "FAIL")}  {check.Name}: {check.Detail}");
        }

        if (Warnings.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("Warnings:");
            foreach (string warning in Warnings)
            {
                text.AppendLine($"  WARNING  {warning}");
            }
        }

        text.AppendLine();
        text.Append("Result: ").AppendLine(Outcome switch
        {
            SelfTestOutcome.Pass => "PASS",
            SelfTestOutcome.NoOcrLanguage => "NO OCR LANGUAGE",
            _ => "FAIL",
        });
        return text.ToString();
    }
}
