using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using TurboSkimmer.Interop;

namespace TurboSkimmer.Privacy;

internal interface IPrivacyRegistry
{
    PrivacyValue? Read(PrivacySetting setting);
    IPrivacyTransaction BeginTransaction();
}

internal interface IPrivacyTransaction : IDisposable
{
    PrivacyValue? Read(PrivacySetting setting);
    void Write(PrivacyWrite write);
    void Commit();
}

/// <summary>Only HKCU is accessible. Tests prefix every path with their private test key.</summary>
internal sealed class PrivacyRegistry(string basePath = "") : IPrivacyRegistry
{
    private string PathFor(PrivacySetting setting) => string.IsNullOrEmpty(basePath)
        ? setting.KeyPath : basePath.TrimEnd('\\') + "\\" + setting.KeyPath;

    public PrivacyValue? Read(PrivacySetting setting)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PathFor(setting));
        return ReadValue(key, setting.ValueName);
    }

    public IPrivacyTransaction BeginTransaction() => new Transaction(this);

    private static PrivacyValue? ReadValue(RegistryKey? key, string name)
    {
        object? value = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return value is null ? null : new((int)key!.GetValueKind(name), JsonSerializer.Serialize(value));
    }

    /// <summary>The registry object for a saved value. <see cref="PrivacyBackupStore"/> also uses it to check a backup.</summary>
    internal static object Decode(PrivacyValue value) => (RegistryValueKind)value.Kind switch
    {
        RegistryValueKind.DWord => JsonSerializer.Deserialize<int>(value.Data),
        RegistryValueKind.QWord => JsonSerializer.Deserialize<long>(value.Data),
        RegistryValueKind.String or RegistryValueKind.ExpandString => JsonSerializer.Deserialize<string>(value.Data)!,
        RegistryValueKind.MultiString => JsonSerializer.Deserialize<string[]>(value.Data)!,
        RegistryValueKind.Binary or RegistryValueKind.None => JsonSerializer.Deserialize<byte[]>(value.Data)!,
        _ => throw new InvalidOperationException("The saved registry value type is not supported."),
    };

    /// <summary>
    /// The predefined HKEY_CURRENT_USER handle for the transacted calls. Windows owns it, so this wrapper never
    /// closes it. One wrapper serves every call. Do not dispose <see cref="Registry.CurrentUser"/> for this.
    /// </summary>
    internal static SafeRegistryHandle CurrentUserHandle { get; } = new(unchecked((int)0x80000001), ownsHandle: false);

    private sealed class Transaction : IPrivacyTransaction
    {
        private readonly PrivacyRegistry _owner;
        private readonly SafeFileHandle _handle;

        public Transaction(PrivacyRegistry owner)
        {
            _owner = owner;
            _handle = Native.CreateTransaction(0, 0, 0, 0, 0, 0, "Turbo Skimmer privacy settings");
            if (_handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                _handle.Dispose();
                throw new Win32Exception(error);
            }
        }

        public PrivacyValue? Read(PrivacySetting setting)
        {
            using RegistryKey? key = Open(setting, create: false, writable: false);
            return ReadValue(key, setting.ValueName);
        }

        public void Write(PrivacyWrite write)
        {
            using RegistryKey? key = Open(write.Setting, create: write.Value is not null, writable: true);
            if (write.Value is null) key?.DeleteValue(write.Setting.ValueName, throwOnMissingValue: false);
            else key!.SetValue(write.Setting.ValueName, Decode(write.Value), (RegistryValueKind)write.Value.Kind);
        }

        private RegistryKey? Open(PrivacySetting setting, bool create, bool writable)
        {
            const int read = 0x20019;
            const int write = 0x20006;
            SafeRegistryHandle key;
            int error = create
                ? Native.RegCreateKeyTransacted(CurrentUserHandle, _owner.PathFor(setting), 0, null, 0,
                    read | write, 0, out key, out _, _handle, 0)
                : Native.RegOpenKeyTransacted(CurrentUserHandle, _owner.PathFor(setting), 0,
                    writable ? read | write : read, out key, _handle, 0);
            if (error != 0)
            {
                key.Dispose();
                if (!create && error == 2) return null;
                throw new Win32Exception(error);
            }
            return RegistryKey.FromHandle(key);
        }

        public void Commit()
        {
            if (!Native.CommitTransaction(_handle)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        // Closing an uncommitted transaction rolls back every staged registry write.
        public void Dispose() => _handle.Dispose();
    }
}
