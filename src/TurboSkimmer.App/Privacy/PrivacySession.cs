using TurboSkimmer.Diagnostics;

namespace TurboSkimmer.Privacy;

/// <summary>A settings-window draft. Only Save writes; defaults and Cancel do not call this service.</summary>
internal sealed class PrivacySession(IPrivacyRegistry registry, IPrivacyBackupStore backup, IErrorLog log)
{
    private bool[]? _initial;
    public const string SaveError = "Windows could not save the privacy options. No privacy options were changed. Check access to your Windows settings and try Save again.";

    public bool[] Load()
    {
        _initial = PrivacyOptions.All.Select(option => PrivacyOptions.IsSelected(option,
            option.Settings.Select(registry.Read).ToArray())).ToArray();
        return (bool[])_initial.Clone();
    }

    public string? Save(IReadOnlyList<bool> selected)
    {
        try
        {
            if (_initial is null || selected.Count != PrivacyOptions.All.Count)
                throw new InvalidOperationException("Read the privacy options before saving them.");
            if (_initial.SequenceEqual(selected)) return null;

            using IPrivacyTransaction transaction = registry.BeginTransaction();
            for (int i = 0; i < selected.Count; i++)
            {
                if (_initial[i] == selected[i]) continue;
                PrivacyOption option = PrivacyOptions.All[i];
                PrivacyValue?[]? old;
                if (selected[i])
                {
                    old = option.Settings.Select(transaction.Read).ToArray();
                    backup.Save(option, old);
                }
                else old = backup.Load(option);

                foreach (PrivacyWrite write in PrivacyOptions.Plan(option, _initial[i], selected[i], old))
                    transaction.Write(write);
            }
            transaction.Commit();
            _initial = selected.ToArray();
            return null;
        }
        catch (Exception error)
        {
            log.Write("Could not save Windows privacy options.", error);
            return SaveError;
        }
    }
}
