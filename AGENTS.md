# AGENTS.md: rules for every worker on Turbo Skimmer

Turbo Skimmer is a Windows 11 tray app. A global hotkey captures the screen, runs Windows OCR, and shows an
overlay that redraws every word with a bold start. Plan, requirements and decisions: `docs/PLAN.md`.
Brief: `docs/brief/bold-reader-prompt.md`.
Before you start a task, read "Notes for later tasks" at the end of `docs/PLAN.md`. Notes there add to task texts.

## Name

- Display name: **Turbo Skimmer**. Use it in UI text, messages, tooltips and the README.
- Code name: `TurboSkimmer`. Use it for the solution, projects, namespaces, `TurboSkimmer.exe`, icon files,
  `%AppData%\TurboSkimmer`, the Run value `TurboSkimmer` and the test key `HKCU\Software\TurboSkimmer.Tests`.
- The old name was TurboBionica. Task texts written before the rename still use it: read it as TurboSkimmer.
  The Gitea repository and the project folder keep the id `turbobionica`; do not rename them.
- .NET version: **.NET 10** (the user's decision, 2026-11-12). Task texts written before it may say net8.0,
  SDK 8, `sdk:8.0` or `8.0.100`: use net10.0, SDK 10, `sdk:10.0` and `10.0.100` (docs/PLAN.md D11).

## Build and test: one command

```
bash scripts/ci/check.sh
```

- This is THE build-and-test command. It restores and builds `TurboSkimmer.sln` (Release, warnings are errors)
  and runs every automated test. Each step prints its command. Any failure gives a non-zero exit code.
- It reads the test counts from a TRX file per test project. A test project that runs zero tests fails the
  check (`dotnet test` itself exits 0 when it finds no tests).
- Agent Manager runs it in a Linux container (`docker/check.Dockerfile`): as user 1000, in `/work`, on a fresh
  copy of the source without `.git`, with no network. There it builds all four projects and runs
  `TurboSkimmer.Core.Tests`. It cannot run `TurboSkimmer.Windows.Tests`, so it prints
  `SKIPPED: TurboSkimmer.Windows.Tests needs Windows`.
- On Windows (Git Bash) the same command also runs `TurboSkimmer.Windows.Tests`. If you change
  `src/TurboSkimmer.App` or `tests/TurboSkimmer.Windows.Tests`, run it on Windows before you hand in.
- To repeat Agent Manager's Linux check on this PC: `bash scripts/ci/check-in-docker.sh`. It builds the image
  (tag `turboskimmer-check:local`), copies the source without `.git`, `bin` and `obj` to a temp folder, and runs
  `check.sh` there with `--network none --user 1000:1000`.
- Test results go to `TestResults/<project>/<project>.trx` (git-ignored).
- A skipped Windows test passes, and its SKIPPED line shows only in the TRX StdOut (incident I4). Before you
  report, search the TRX: `grep -o "SKIPPED[^<&]*" TestResults/TurboSkimmer.Windows.Tests/TurboSkimmer.Windows.Tests.trx`.
  `CaptureExclusionTests` skips when the Windows session is locked (`LogonUI.exe` runs) or the display is off.
- After each merge, Agent Manager runs `package.ps1` on this PC outside any sandbox (a host build). Its history
  is in `projects/turbobionica/repo/.manager/builds/history.json`, its TRX files in
  `projects/turbobionica/builds/development/TestResults/`. A task that changes no `src/` or `tests/` file can
  use that TRX as Windows evidence: match its `<Times>` to the build start, and search it for SKIPPED.
- Run from source: `dotnet run --project src/TurboSkimmer.App`.
- Version: `TurboSkimmer.exe --version` prints the version (from `Directory.Build.props`) and exits 0.
- Self-test (no window, no screen capture, T6): `dotnet run --project src/TurboSkimmer.App -- --self-test`.
- Release zips (Windows only, from cmd or PowerShell in the repository root):
  `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release\package.ps1`.
  - It runs both test projects (Release, a TRX counter check like `check.sh`). It publishes two win-x64 single-file builds.
  - Each publish folder must contain only `TurboSkimmer.exe`. Host traces must show self-contained mode for portable,
    and framework-dependent mode with Microsoft.WindowsDesktop.App 10.x for requires-dotnet10.
  - Each exe must print the version with `--version`. Each `--self-test --report` must exit 0 and end with `Result: PASS`.
    Each process has a timeout of 180 s. Three self-tests per build give timing medians, each with fresh extraction.
  - Output: `release-artifacts/TurboSkimmer-<version>-win-x64-portable.zip` and
    `release-artifacts/TurboSkimmer-<version>-win-x64-requires-dotnet10.zip`. Each contains only `TurboSkimmer.exe` and `README.md`.
  - Reports: `release-artifacts/TurboSkimmer-<version>-portable-self-test.txt` and
    `release-artifacts/TurboSkimmer-<version>-requires-dotnet10-self-test.txt`. `release-artifacts/` is git-ignored.
  - Before tests, it removes these four files for the current version, plus the old single zip and report names.
  - Any failure gives exit code 1. The version comes from `Directory.Build.props`.
  - The first run needs the network: it downloads the win-x64 runtime packs and the ReadyToRun compiler.
    The build PC also needs the .NET 10 Desktop Runtime x64 to test the requires-dotnet10 build.
  - Test release-script failure handling: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release\package.Tests.ps1`.
- Namespaces: the root namespace of Core and App is `TurboSkimmer`, so a folder gives `TurboSkimmer.<Folder>`
  (for example `TurboSkimmer.Overlay`). The WPF application class is `TurboSkimmer.App`.

## Code map

| Path | What | Runs in Agent Manager's check |
|------|------|------|
| `src/TurboSkimmer.Core/` | Pure logic: bolding rule, settings, hotkey text, `PixelRect`, `PixelBuffer`, colour sampling, OCR models and tiling, overlay layout, dim mask, frame signature. No Windows APIs. | built + tested |
| `src/TurboSkimmer.App/` | WinExe `TurboSkimmer.exe`: Win32 interop, capture, OCR service, WPF measurer and renderer, overlay window, hooks, hotkeys, tray, settings window, autostart, self-test. | built only |
| `tests/TurboSkimmer.Core.Tests/` | xunit tests for Core. | built + tested |
| `tests/TurboSkimmer.Windows.Tests/` | xunit tests for App code (OCR, capture, renderer, hotkeys, registry). | built only |
| `docker/`, `scripts/ci/`, `scripts/release/` | Check image, check scripts, release script. | – |

Put logic in Core whenever it does not need Windows: only Core tests run in Agent Manager's check.

## Conventions

- C# 14 on .NET 10, nullable on, warnings are errors, file-scoped namespaces (`TurboSkimmer.<Folder>`).
- `sealed` classes by default; `record` / `readonly record struct` for data. Short methods. Comments say why.
- Core is pure and deterministic: no Windows, WPF, WinForms, System.Drawing or file I/O except
  `SettingsStore` (which takes its path as a parameter).
- Coordinates are physical pixels: `PixelRect` (int X, Y, Width, Height; Right and Bottom are exclusive).
  Use DIPs only inside WPF windows (settings window).
- `PixelBuffer` is BGRA, 8 bits per channel, top-down, with an explicit stride.
- P/Invoke: one partial class `Native` in `src/TurboSkimmer.App/Interop/`, one file per area:
  `Native.Capture.cs` (T4), `Native.Window.cs` (T6), `Native.Input.cs` (T7). Add to your area's file.
  Use `DllImport` with `SetLastError = true` where you read the error.
- Async: no `async void` except event handlers, and those catch and log every exception.
- UI text: plain English for a non-technical user. Every setting has a hint that says what it does.
- Tests: xunit 2, names `Method_Condition_Result`, table tests with `[Theory]` where it fits.
- Do not add NuGet packages. The check has no network, so every package must be in the check image.
  If you need one, explain why in your report; the manager plans a devops task.
- Keep the TFMs in `Directory.Build.props` properties. Never write `net10.0` in a project file.

## Safety rules for your work on this PC

- You work on the user's PC while the user uses it. Do not show windows or overlays on the screen, do not
  capture the user's screen, and do not take common hotkeys. Verify with offscreen rendering
  (`RenderTargetBitmap`), the self-test and the Windows tests. The user runs `docs/MANUAL-TESTS.md`.
- One exception (manager decision, T11 review): a Windows test may read at most a 64x64 screen area into memory
  to test `BitBlt`. It checks only the size and the alpha. It never saves, logs or reads the content.
  If the capture fails with "Access is denied" (a sandbox), the test passes and prints
  `SKIPPED: screen capture is not accessible`.
- A second exception (manager decision, T10 review): `CaptureExclusionTests` (T10) may show one 32x32 window
  with its own test pattern for less than 300 ms. It captures only that window's area and compares it with
  the pattern, to prove that the overlay is excluded from capture. Keep this test. Do not add other tests
  that show windows. If the display is off, the test prints SKIPPED.
- Tests that register a hotkey use an unusual combination (for example Ctrl+Alt+Shift+F23) and unregister it.
  - Free on the user's PC: Ctrl+Alt+Shift+F13..F23, Ctrl+Alt+Win+F13..F22, Ctrl+Shift+Win+F13..F20.
  - Never use Ctrl+Alt+Shift+Win (the Office key) or Win+Shift+F23 (the Copilot key).
  - Another program holds Ctrl+Shift+Win+F21 and F22 (error 1409).
- Tests never write the real `%AppData%\TurboSkimmer` folder or the real `HKCU\...\Run` key: inject a temp
  folder and a test registry key (`HKCU\Software\TurboSkimmer.Tests\<guid>`), and delete them afterwards.
- Privacy (R17): no networking APIs, no image files written (not even in tests), no recognised text in logs
  or exceptions. `PrivacyGuardTests` (T2) scans `src/` and fails on forbidden APIs.
- Never print or commit tokens or keys.

## Pitfalls

- **Line endings.** This PC has `core.autocrlf=true`. `.gitattributes` keeps `*.sh` at LF. A CRLF shell
  script fails in the Linux check.
- **Offline check.** NuGet audit needs the network: `NuGetAudit` is off in `Directory.Build.props`. Every
  package version is pinned; the image pre-loads exactly those versions.
- **WPF on Linux (T1 finding).** WPF XAML compiles on Linux with `EnableWindowsTargeting`: the check builds
  `App.xaml` with SDK 10.0.203 without warnings. `.xaml` files are allowed. The Linux restore downloads the
  WindowsDesktop and Windows SDK targeting packs; the check image pre-loads them.
- **Apphost on Linux (T1 finding).** The Linux build shows no NETSDK1074 and no other warning. It does not make
  `TurboSkimmer.exe` (only `TurboSkimmer.dll`). Build and run the exe on Windows only. Do not publish with a
  `win-x64` RuntimeIdentifier in the check: that makes the SDK customise a Windows apphost on Linux.
- **New package or SDK = new image.** The check image pre-loads exactly the versions in
  `Directory.Packages.props`, with SDK `10.0.203`. A new or changed package fails the offline restore until the
  devops task updates `docker/check.Dockerfile` and the user approves the new image.
- **WFO0003.** With `UseWindowsForms`, the WinForms analyzer wants the DPI mode in `ApplicationHighDpiMode`
  instead of `app.manifest`. WPF reads the manifest, so the App project suppresses only WFO0003.
- **Exe main.** `Program.Main` is the entry point (`StartupObject`). `App.xaml` is an ApplicationDefinition,
  so WPF also generates a `Main`; it is not used. Call `app.InitializeComponent()` before `app.Run()`.
- **App versus namespace.** In a namespace outside `TurboSkimmer` (for example `TurboSkimmer.Windows.Tests`),
  write `TurboSkimmer.App` for the application class.
- **WPF and WinForms together.** Names clash (`Application`, `MessageBox`, `Color`, `Point`, `Brush`). The
  App project removes the WinForms and System.Drawing global usings. Use aliases where you need both.
- **DPI.** The process is PerMonitorV2 (`app.manifest`). `GetCursorPos`, `GetMonitorInfo`, DWM frame bounds,
  `BitBlt`, OCR boxes and `UpdateLayeredWindow` all use physical pixels. Never convert overlay coordinates
  to DIPs. Monitors can have negative coordinates.
- **Native callbacks.** Keep every delegate that native code calls (WndProc, LL hooks, WinEvent) in a field.
  If the GC collects it, the app crashes. LL hook callbacks must return fast: post work to the dispatcher.
- **WPF threads.** WPF objects belong to their thread. Text measurement and `RenderTargetBitmap` need an STA
  thread. Freeze brushes, geometries and bitmaps that another thread uses. Use `TextFormattingMode.Ideal`
  for measurement and rendering, so both give the same widths.
- **Bold ratio.** `ceil(10 × 0.3)` is 4 in floating point. Round the product (for example to 9 decimals)
  before `Math.Ceiling`.
- **GUI exe from PowerShell.** PowerShell does not wait for a WinExe. Use `Start-Process -Wait -PassThru` and
  read `ExitCode`. A WinExe has no console: `--version` and `--self-test` use `AttachConsole` and `--report`.
- **Elevated windows.** Hooks and hotkeys of a normal process do not see input in elevated (admin) windows.
  This is a Windows rule (UIPI), not a bug. The README explains it.
- **Hotkey capture box.** Registered global hotkeys never reach the settings window. Suspend the hotkeys while
  the hotkey box has focus.
- **Test hotkeys in parallel (T12 finding).** xunit runs test classes in parallel. Two classes that register the
  same hotkey make each other fail. Give each class its own keys, or put the classes in one collection
  (`HotkeyCollection` holds the classes that use Ctrl+Alt+Win+F13..F22).
- **XAML in tests (T26 finding).** WPF loads every XAML file through one shared `PackagePart`. It is not safe for
  parallel loads from many STA threads. One parallel load breaks it, and then every later XAML load in the test
  process fails (`NullReferenceException` in `PackagePart.IsStreamClosed`).
  - Put every test class that creates `SettingsWindow`, `AppHost` or another XAML class in `XamlCollection`
    (`tests/TurboSkimmer.Windows.Tests/TestSupport/`, `DisableParallelization = true`).
  - `XamlCollectionTests` scans the test source and fails if a class is missing from the collection.
  - `WpfRenderKeeper` keeps one message-only `HwndSource` alive for the collection. Without it, each new
    `HwndSource` waits about 600 ms for WPF's render system to start again.
- **Release publish settings (T12, T24 measurements).** Both builds use `PublishReadyToRun=true` and
  `EnableCompressionInSingleFile=false`. T24 measured the dependent first pipeline at 396 ms with ReadyToRun,
  versus 430 ms without it (medians of three fresh processes). T12 found that compression slows starts.
  `TurboSkimmer-<version>-win-x64-portable.zip` is about 89.3 MiB; its exe is about 248.1 MiB.
  `TurboSkimmer-<version>-win-x64-requires-dotnet10.zip` is about 6.5 MiB; its exe is about 26.3 MiB.
  These sizes are from version 0.2.2. Do not trim: WPF does not support trimming.
- **Publish settings stay in the script (T12).** Keep every publish setting in `package.ps1`, in one place. Do
  not put `RuntimeIdentifier` or `SelfContained` in a project file: a RuntimeIdentifier makes the offline Linux
  check restore win-x64 runtime packs that the image does not have. `package.ps1` uses `--artifacts-path` in a
  temp folder, so the publish build does not touch `bin/` and `obj/` of the source tree.
- **Framework-dependent publish (T24, SDK 10.0.203).** With `PublishSingleFile=true`, `--self-contained false`
  alone still produced a self-contained exe here. Set `SelfContained` and `PublishSelfContained` explicitly in `package.ps1`.
  Check the real host trace; the publish command alone does not prove the runtime mode.
- **Single-file extraction (T12, T24).** With `IncludeNativeLibrariesForSelfExtract`, the portable exe unpacks the WPF native
  DLLs (about 8 MB) to `%TEMP%\.net\TurboSkimmer\<hash>` at the first start of each build. `package.ps1` sets
  `DOTNET_BUNDLE_EXTRACT_BASE_DIR` to a fresh temp subfolder for each measured run. It does not clear the OS file cache.
  The requires-dotnet10 build uses WPF from the installed Desktop Runtime.
- **Windows PowerShell 5.1 in scripts (T12).** With `$ErrorActionPreference = 'Stop'`, one stderr line of a
  native command can stop the script when the output is redirected: run native commands through
  `Invoke-Native` (it checks `$LASTEXITCODE`). `Start-Process -ArgumentList` does not quote arguments with
  spaces. Read `$process.Handle` after `Start-Process -PassThru`, or `ExitCode` can be empty.

## Shared files: one task at a time

| File | Who may change it, in this order |
|------|----------------------------------|
| `Directory.Build.props`, `Directory.Packages.props`, `global.json`, `nuget.config`, `.gitattributes`, `.gitignore`, `docker/check.Dockerfile`, `scripts/ci/*` | T1, then T12, then T16 (version 0.2.0), then T18 (version 0.2.1), then T21 (version 0.2.2), then T23 (version 0.2.3), then T29 (version 0.2.4). Others: report the need. |
| `TurboSkimmer.sln`, all `*.csproj` | T1 creates them. T9 adds the icon to the App project. T12 may add publish settings. T27 may add the embedded pattern files to the Core project. SDK-style projects include new `.cs` files by themselves. |
| `src/TurboSkimmer.Core/Settings/AppSettings.cs` | T2 (it defines every field, also for T8, T10, T11), then T15 (the fade fields), then T17 (the live mode switch), then T22 (only if it keeps the privacy backup there), then T28 (the syllable switch). |
| `src/TurboSkimmer.Core/Layout/OverlayLayout.cs`, `OverlayScene.cs` | T5, then T6 (calibration), then T27 (the syllable option in `OverlayLayout.cs`). |
| `src/TurboSkimmer.App/Program.cs` | T1 → T6 (`--self-test`) → T7 (app start) → T8 (`--uninstall`) → T22 (the uninstall line about the privacy options, only if needed). |
| `src/TurboSkimmer.App/Tray/TrayIcon.cs` | T7 creates it. T8, T9, T10 each add their part in their own method; T17 changes the Live mode item. Do not reformat the file. |
| `src/TurboSkimmer.App/Overlay/OverlayController.cs` | T7, then T10, then T13, then T14, then T17, then T20. |
| `src/TurboSkimmer.App/Overlay/OverlayRenderer.cs` | T6, then T11, then T15. |
| `README.md` | T1 (skeleton), T12 (full text). T14, T15, T17, T20 and T22 each change only the parts about their feature. T16, T18, T21 and T23: version and zip names, the update steps. T24: the two zips ("What you need", "Install and start", "Update to a new version", "Build from source"). T25: only the T22 privacy and uninstall lines (wrap, source wording; docs/PLAN.md notes). T27: only a new "Credits" section. T28: only the parts about the syllable option. T29: version and zip names, the update steps. Others: put README notes in the hand-in report. |
| `docs/MANUAL-TESTS.md` | Every task, only in its own section. |
| `AGENTS.md`, `docs/PLAN.md` | The manager. T1 and T12 may edit "Build and test" and "Pitfalls". T24 may edit the release-zip bullets in "Build and test" and the release bullets in "Pitfalls". |

## Definition of done

1. `bash scripts/ci/check.sh` passes. If you changed App code or Windows tests, it passes on Windows too.
2. New behaviour has automated tests: Core code in `TurboSkimmer.Core.Tests`, Windows code in
   `TurboSkimmer.Windows.Tests`.
3. `docs/MANUAL-TESTS.md` has an item for every feature the user can see, in your task's section. Each item
   starts with the task ID (no numbers: tasks run in parallel), then says what to do and what the user sees.
   Example: `- T7: Open Notepad with some text. Press Ctrl+Alt+B. The text gets bold word starts in under a second.`
4. You changed no shared file outside your row in the table above, and added no NuGet package.
5. Your report lists what you changed, the test results, measured numbers (timings, alignment), and any
   problem you found outside your task.
