using System.IO;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;
using TurboSkimmer.Windows.Tests.Privacy;
using TurboSkimmer.Windows.Tests.Startup;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>
/// Proves the sandbox rule for registry tests (T25): only a denied creation of the test key skips a test.
/// T23 runs package.ps1 in the Codex sandbox, which denies every write under HKCU.
/// </summary>
public sealed class TestRegistryKeyTests(ITestOutputHelper output)
{
    /// <summary>Every test class that writes HKCU\Software\TurboSkimmer.Tests. Add new ones here.</summary>
    private static readonly Type[] RegistryTestClasses =
        [typeof(PrivacyRegistryTests), typeof(AutoStartTests), typeof(UninstallerTests)];

    [Fact]
    public void TryCreate_CreationDenied_PrintsOneSkippedLineAndCreatesNothing()
    {
        var lines = new RecordingOutput();
        var key = new TestRegistryKey(_ => throw new UnauthorizedAccessException("Injected: HKCU is read-only."));

        Assert.False(key.TryCreate(lines));
        key.Dispose();

        Assert.Equal(TestRegistryKey.SkippedLine, Assert.Single(lines.Lines));
        Assert.Equal("SKIPPED: the registry is not accessible", TestRegistryKey.SkippedLine);
        using RegistryKey? created = Registry.CurrentUser.OpenSubKey(key.Path);
        Assert.Null(created);
    }

    [Fact]
    public void TryCreate_OtherCreationError_FailsAndPrintsNothing()
    {
        var lines = new RecordingOutput();
        using var key = new TestRegistryKey(_ => throw new IOException("Injected: another creation error."));

        Assert.Throws<IOException>(() => key.TryCreate(lines));

        Assert.Empty(lines.Lines);
    }

    [Fact]
    public void EveryRegistryTest_KeyCreationDenied_PassesAndPrintsSkipped()
    {
        int cases = 0;
        foreach (Type type in RegistryTestClasses)
        {
            var tests = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(method => method.GetCustomAttribute<FactAttribute>() is not null).ToArray();
            Assert.NotEmpty(tests);
            foreach (MethodInfo test in tests)
            {
                foreach (object[] arguments in Arguments(test))
                {
                    RunWithDeniedCreation(type, test, arguments);
                    cases++;
                }
            }
        }

        output.WriteLine($"{cases} registry test cases passed with a denied key creation.");
        Assert.True(cases >= 26, $"Only {cases} registry test cases ran.");
    }

    [Fact]
    public void RegistryTest_AccessDeniedAfterKeyCreation_FailsTheTest()
    {
        using var probe = new TestRegistryKey();
        if (!probe.TryCreate(output)) return;
        var lines = new RecordingOutput();
        var key = new TestRegistryKey(CreateReadOnly);
        var test = new PrivacyRegistryTests(lines, key);
        try
        {
            // The first write of the test (Seed) creates a subkey. The key rights deny it.
            Assert.Throws<UnauthorizedAccessException>(
                () => test.Save_EnableRestartAndClear_RestoresValuesAndPreservesOtherOptions(0));
        }
        finally
        {
            SetRights(key.Path, RegistryRights.FullControl);
            test.Dispose();
        }

        Assert.DoesNotContain(TestRegistryKey.SkippedLine, lines.Lines);
        using RegistryKey? left = Registry.CurrentUser.OpenSubKey(key.Path);
        Assert.Null(left);
    }

    private static void RunWithDeniedCreation(Type type, MethodInfo test, object[] arguments)
    {
        var lines = new RecordingOutput();
        var key = new TestRegistryKey(_ => throw new UnauthorizedAccessException("Injected: HKCU is read-only."));
        var instance = (IDisposable)Activator.CreateInstance(type, BindingFlags.NonPublic | BindingFlags.Instance,
            null, [lines, key], null)!;
        try
        {
            test.Invoke(instance, BindingFlags.DoNotWrapExceptions, null, arguments, null);
        }
        finally
        {
            instance.Dispose();
        }

        Assert.Equal(TestRegistryKey.SkippedLine, Assert.Single(lines.Lines));
    }

    private static object[][] Arguments(MethodInfo test)
    {
        if (test.GetParameters().Length == 0) return [[]];
        object[][] rows = test.GetCustomAttributes<DataAttribute>().SelectMany(data => data.GetData(test)).ToArray();
        Assert.NotEmpty(rows);
        return rows;
    }

    /// <summary>Creates the key, then lets the current user only read it, delete it and change its rights.</summary>
    private static void CreateReadOnly(string path)
    {
        using (Registry.CurrentUser.CreateSubKey(path)) { }
        SetRights(path, RegistryRights.ReadKey | RegistryRights.Delete | RegistryRights.ChangePermissions);
    }

    private static void SetRights(string path, RegistryRights rights)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree,
            RegistryRights.ChangePermissions | RegistryRights.ReadPermissions);
        if (key is null) return;
        var security = new RegistrySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new RegistryAccessRule(WindowsIdentity.GetCurrent().User!, rights,
            InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
        key.SetAccessControl(security);
    }
}
