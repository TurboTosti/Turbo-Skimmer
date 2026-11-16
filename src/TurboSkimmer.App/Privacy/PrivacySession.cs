using System.IO;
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
            List<(PrivacyOption Option, string ErrorType)> invalidBackups = [];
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
                else old = LoadBackup(option, invalidBackups);

                foreach (PrivacyWrite write in PrivacyOptions.Plan(option, _initial[i], selected[i], old))
                    transaction.Write(write);
            }
            transaction.Commit();
            _initial = selected.ToArray();
            foreach ((PrivacyOption option, string errorType) in invalidBackups) RemoveInvalidBackup(option, errorType);
            return null;
        }
        catch (Exception error)
        {
            log.Write("Could not save Windows privacy options.", error);
            return SaveError;
        }
    }

    /// <summary>
    /// A bad backup file counts as no backup, so clearing the box deletes the option's values. The file stays
    /// until the commit, so a failed save leaves everything as it was.
    /// </summary>
    private PrivacyValue?[]? LoadBackup(PrivacyOption option, List<(PrivacyOption, string)> invalidBackups)
    {
        try
        {
            return backup.Load(option);
        }
        catch (InvalidPrivacyBackupException error)
        {
            invalidBackups.Add((option, error.ErrorType));
            return null;
        }
    }

    /// <summary>Runs after the commit, so it never fails the save. The log line has no file content (R17).</summary>
    private void RemoveInvalidBackup(PrivacyOption option, string errorType)
    {
        string result = "deleted the file";
        try
        {
            backup.Delete(option);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            result = "could not delete the file (" + error.GetType().Name + ")";
        }

        log.Write($"The privacy backup of option {option.Id} was not valid ({errorType}). " +
            $"Turbo Skimmer removed the option's values without it and {result}.");
    }
}
