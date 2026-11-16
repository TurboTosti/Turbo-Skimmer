using TurboSkimmer.Diagnostics;

namespace TurboSkimmer.Privacy;

internal sealed class CrashReportPrivacy(IPrivacyRegistry registry)
{
    public void EnsureExcluded(IErrorLog log)
    {
        try
        {
            PrivacySetting setting = PrivacyOptions.CrashExclusion;
            if (registry.Read(setting) == PrivacyValue.DWord(1)) return;
            using IPrivacyTransaction transaction = registry.BeginTransaction();
            transaction.Write(new(setting, PrivacyValue.DWord(1)));
            transaction.Commit();
        }
        catch (Exception error)
        {
            log.Write("Could not exclude Turbo Skimmer from Windows error reports.", error);
        }
    }

    public void RemoveExclusion()
    {
        using IPrivacyTransaction transaction = registry.BeginTransaction();
        transaction.Write(new(PrivacyOptions.CrashExclusion, null));
        transaction.Commit();
    }
}
