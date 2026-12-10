# Turbo Skimmer: project plan

## Goal

Turbo Skimmer is a small Windows 11 tray app. When the user presses a global hotkey (default **Ctrl+Alt+B**),
the app captures the monitor under the mouse, finds all words with the built-in Windows OCR, and shows a
topmost overlay. The overlay covers each word with its own background colour and draws the word again in the
same place, size and colour, with the first part of the word in **bold**. This helps the eyes jump from word to
word. It works in every app, because it works on screen pixels. Everything runs locally.

Source: `docs/brief/bold-reader-prompt.md`. Worker rules: `AGENTS.md`. Manual checks: `docs/MANUAL-TESTS.md`.

## Requirements checklist

| ID | Requirement (from the brief) | Tasks |
|----|------------------------------|-------|
| R1 | Global hotkey Ctrl+Alt+B (`RegisterHotKey`) works from any app. | T7 |
| R2 | Capture the monitor under the mouse, or only the active window (setting "scope"). | T4, T5, T7 |
| R3 | OCR with `Windows.Media.Ocr`, offline. | T4 |
| R4 | Borderless, topmost, full-screen overlay on that monitor. | T6 |
| R5 | Cover each word with a rectangle in its background colour: the median of the pixels around the word box. | T3, T5, T6 |
| R6 | Draw each word again at the same spot and size (from the OCR line height), in the original text colour (the pixels in the box that differ most from the background). | T3, T5, T6 |
| R7 | Bold the first part of each word; the rest stays at normal weight. | T2, T6 |
| R8 | The hotkey again, or Esc, closes the overlay. | T7 |
| R9 | A click, a scroll or a window switch closes the overlay. | T7 |
| R10 | Bolding rule: count letters only; leading punctuation and numbers stay unchanged; 1–3 letters: bold 1; 4 letters: bold 2; 5+ letters: bold `ceil(length × ratio)`. | T2 |
| R11 | `ratio` defaults to 0.5 and the user can change it in the settings. | T2, T8 |
| R12 | C# / .NET 10 (the user chose it instead of .NET 8, see D11), WPF, one self-contained `.exe` from `dotnet publish`. | T1, T12 |
| R13 | Per-monitor DPI awareness v2: the overlay lines up at 100%, 125%, 150% and higher, also on multi-monitor setups. | T1, T4, T6 |
| R14 | If another program uses the hotkey, show a clear message. | T7, T8 |
| R15 | Font: Segoe UI by default, configurable. | T2, T8 |
| R16 | Under 1 second from hotkey to overlay on a 1440p screen. | T4, T6, T7 |
| R17 | 100% local: no network calls, no telemetry, screenshots never saved to disk. | T2 (guard test), all |
| R18 | Tray menu: Enable/Disable, Settings, Exit. | T7, T8 |
| R19 | Settings as JSON in `%AppData%`: hotkey, bold ratio, font, OCR language, scope, start with Windows. | T2, T8 |
| R20 | Nice to have: live mode. A second hotkey re-captures and redraws about every 500 ms. The overlay is click-through (`WS_EX_TRANSPARENT`) and excluded from capture (`WDA_EXCLUDEFROMCAPTURE`). | T10 |
| R21 | Nice to have: a dim/"focus" option that darkens the parts of the screen without text. | T11 |
| R22 | Done when: the overlay lines up with the original text within a few pixels at 100% and 150%. | T6 (self-test), manual |
| R23 | Done when: dark-mode and light-mode text both render in the correct colours. | T3, T5, T6 |
| R24 | Done when: Esc, a click or the hotkey closes the overlay at once. | T7 |
| R25 | Done when: a README explains how to build, run, change the hotkey and uninstall. | T12 |
| R26 | Live mode works on the user's PC: the overlay shows on a normal page within about 2 s, also when a part of the screen keeps changing (the user's report, 2026-11-14). When live mode stops, `errors.log` gets one summary line with counts only. | T14 |
| R27 | Option "Fade the rest of each word": the part after the bold start is drawn closer to the background colour, with a strength setting. Off by default (the user's request, 2026-11-14). | T15 |
| R28 | Live mode is a switch that stays on: Ctrl+Alt+Shift+B (or the tray item) turns it on and off. While it is on, Ctrl+Alt+B or Esc closes the overlay, and the next Ctrl+Alt+B starts live mode again. The first live overlay shows as fast as the normal one (the user, 2026-11-15). | T17 |
| R29 | Privacy options (the user, 2026-11-15): Turbo Skimmer keeps its own crash reports on the PC. The settings window offers the telemetry options of O&O ShutUp10++ and Win11Debloat that relate to this tool, off by default, with a warning that they apply to the whole Windows account. | T22 |
| R30 | Two release zips (the user, 2026-11-15): a portable build (one self-contained file with .NET 10, as in 0.2.2) and a smaller framework-dependent build for PCs with the .NET 10 Desktop Runtime. Clear zip names; the README says which one needs what. Both builds pass `--version` and `--self-test`. | T24 |
| R31 | Option "Bold whole syllables" (the user, 2026-12-10): when it is on, the bold part of a word ends at the syllable break closest to the bold amount. Off by default. English and Dutch, chosen by the OCR language; other languages keep the letter rule. The setting's hint says that Dutch text needs the Dutch OCR language in Windows. Japanese is out of scope. | T27, T28 |

## Decisions

- **D1 Stack.** C# 14, WPF, `net10.0` for the platform-neutral core and `net10.0-windows10.0.19041.0` for the
  app (this TFM gives the WinRT projection for `Windows.Media.Ocr`). The TFMs live only in
  `Directory.Build.props`, so a change of .NET version is one edit there.
- **D2 Core and app split.** All logic that does not need Windows lives in `TurboSkimmer.Core` (bolding rule,
  settings, hotkey text, pixel geometry, colour sampling, OCR tiling, layout fitting). Agent Manager's check
  runs in a Linux container, so only Core tests run there. The app and its Windows tests compile there too
  (`EnableWindowsTargeting`), and run on Windows.
- **D3 Physical pixels everywhere.** The process is PerMonitorV2-aware. Cursor, monitor, window, capture, OCR
  boxes and the overlay window all use physical pixels. The overlay is rendered into a bitmap at physical size
  and shown 1:1 in a layered Win32 popup (`UpdateLayeredWindow`). This removes WPF DIP scaling from the
  overlay path, so alignment does not depend on the scale factor.
- **D4 One overlay window type.** The overlay is always topmost, non-activating, click-through and excluded
  from capture. Low-level mouse and keyboard hooks and a foreground WinEvent hook detect the close triggers.
  A click or a scroll closes the overlay and still reaches the app below; Esc closes it and is swallowed.
  Any other non-modifier key also closes it, because typing or arrow keys change the content.
- **D5 Font fit.** Per OCR line: one font size and one baseline, fitted from the OCR word boxes and the ink
  metrics of the recognised text in the chosen font. Per word: a horizontal scale so the redrawn (bold) word
  fills its original box. Words without letters (numbers, punctuation) and words with unreliable colours are
  not redrawn, so the original stays visible.
- **D6 OCR speed.** One OCR engine per language, created and warmed up at startup. Images larger than
  `OcrEngine.MaxImageDimension` are split into overlapping tiles and merged. Each stage is timed; the tray
  tooltip shows the last total time.
- **D7 Tray icon.** WinForms `NotifyIcon` inside the WPF app (no extra NuGet package).
- **D8 Packages.** The only NuGet packages are the test packages (xunit, xunit.runner.visualstudio,
  Microsoft.NET.Test.Sdk), pinned in `Directory.Packages.props`. The check image pre-loads them, because the
  check has no network. A new package needs a new image, so it needs the manager's approval.
- **D9 Release.** `scripts/release/package.ps1` runs on Windows with the .NET SDK on the PC (SDK 10.0.203). It runs the tests, publishes one self-contained single-file `TurboSkimmer.exe`
  (win-x64), runs `TurboSkimmer.exe --self-test`, and zips it into `release-artifacts/`.
- **D10 Settings.** `%AppData%\TurboSkimmer\settings.json`, camelCase, enums as strings. Live hotkey default:
  Ctrl+Alt+Shift+B. Errors (never screen text) go to `%AppData%\TurboSkimmer\errors.log` (max 256 KB).

- **D11 .NET 10 (decided by the user, 2026-11-12).** The brief asked for .NET 8, but Microsoft support for
  .NET 8 ended on 2026-11-10. The user chose .NET 10 LTS (support until November 2028); its SDK 10.0.203 is
  on the PC. `global.json`: sdk 10.0.100, rollForward latestFeature. Check image: a pinned
  `mcr.microsoft.com/dotnet/sdk:10.0.<patch>` tag. AnalysisLevel 10.0. LangVersion 14.
- **D12 Name (decided by the user, 2026-11-12).** Display name "Turbo Skimmer", code name `TurboSkimmer`.
  The old name was TurboBionica. The Gitea repository and the project folder keep the id `turbobionica`.
- **D13 No code signing for now (decided by the user, 2026-11-14).** `TurboSkimmer.exe` is not signed. The
  README tells the user to click More info > Run anyway when SmartScreen shows "Windows protected your PC".
  If the app gets a wider audience, plan a devops task that signs the exe in `package.ps1`.
- **D14 Privacy options (decided by the user, 2026-11-15).** Turbo Skimmer excludes itself from Windows Error
  Reporting (a crash dump can hold screen pixels or recognised text). The settings window offers account-wide
  telemetry options: HKCU values only, no administrator rights, off by default, with a warning. Machine-wide
  settings (optional diagnostic data, the telemetry service) stay out of the app, because they need
  administrator rights and change every account. The app opens the Windows page for them instead.
- **D15 Syllables from hyphenation patterns (the manager, 2026-12-10; R31).** Syllable breaks come from Liang
  hyphenation patterns (the TeX and LibreOffice kind) for US English and Dutch. The pattern files are embedded
  in `TurboSkimmer.Core` as resources, unchanged, with their licence notices. No NuGet package, no network,
  no Windows API. Hyphenation points are close to syllables, but not the same in every word; the user accepts
  this. Japanese is out of scope (the user, 2026-12-10).

## Architecture

```
Ctrl+Alt+B ─► HotkeyService (WM_HOTKEY) ─► OverlayController.Toggle()
   1. CaptureRegion.Choose(scope, monitor under cursor, foreground window)      [Core]
   2. ScreenCapture.Capture(rect)  → PixelBuffer (BGRA, physical px, memory only) [App]
   3. OcrService.RecognizeAsync    → OcrPage (lines → words → PixelRect)          [App, Core tiling]
   4. OverlayLayout.Build(page, pixels, options, WpfTextMeasurer) → OverlayScene  [Core]
        BoldSplitter (R10) · ColorSampler (R5, R6) · font size/baseline fit (D5)
   5. OverlayRenderer.Render(scene, style) → Pbgra32 bitmap at physical size     [App, WPF]
   6. OverlayWindow.Show(rect, bitmap): layered, topmost, click-through, no-activate,
        WDA_EXCLUDEFROMCAPTURE                                                    [App]
   7. DismissWatcher: LL mouse/keyboard hooks + foreground WinEvent → close       [App]
Live mode (T10): LiveModeLoop repeats 2–6 about every 500 ms; FrameSignature skips unchanged frames.
```

- **Threads.** The WPF dispatcher thread owns the hotkey window, the hooks, the tray icon and the overlay
  window. OCR runs on WinRT async calls. Layout is pure and can run on any thread. Text measurement and
  rendering use WPF objects: they run on an STA thread, and shared Freezables are frozen.
- **Tray and settings.** `TrayIcon` (Enable/Disable, Settings…, Live mode, Exit). `SettingsWindow` edits
  `AppSettings`, saves through `SettingsStore` and applies the hotkeys and the autostart entry.
- **Command line.** No argument: tray app. `--autostart`: tray app, quiet. `--version`. `--self-test
  [--report <file>]`: synthetic pages through the full pipeline, no window, no capture, exit code 0 on pass.
  `--uninstall`: removes the autostart entry and the settings folder.

## Tech stack

- .NET 10 SDK: a pinned 10.0 image for the Docker check, SDK 10.0.203 on this PC. C# 14.
- WPF for text measurement, rendering and the settings window; WinForms only for `NotifyIcon`.
- Win32 through P/Invoke: `RegisterHotKey`, `SetWindowsHookEx` (LL hooks), `SetWinEventHook`, `BitBlt`,
  `UpdateLayeredWindow`, `SetWindowDisplayAffinity`, `GetDpiForMonitor`, `DwmGetWindowAttribute`.
- `Windows.Media.Ocr` and `Windows.Graphics.Imaging.SoftwareBitmap` through the CsWinRT projection.
- System.Text.Json for settings. xunit 2 for tests.
- Docker (Linux, `mcr.microsoft.com/dotnet/sdk`) for Agent Manager's offline check.

## Directory layout

```
TurboSkimmer.sln  global.json  Directory.Build.props  Directory.Packages.props  nuget.config
.gitattributes  .gitignore  AGENTS.md  CLAUDE.md  README.md
docker/check.Dockerfile                 check image (tools only, no source)
scripts/ci/check.sh                     THE build-and-test command
scripts/ci/check-in-docker.sh           runs check.sh in the check image, offline, as user 1000
scripts/release/package.ps1             release zip → release-artifacts/ (git-ignored)
scripts/tools/make-icons.ps1            icon-source.png → .ico files
src/TurboSkimmer.Core/                  net10.0, no Windows APIs
  Bolding/   BoldSplitter, WordSplit
  Hotkeys/   HotkeyGesture
  Settings/  AppSettings, CaptureScope, SettingsStore
  Geometry/  PixelRect
  Imaging/   Rgb, PixelBuffer, ColorSampler, FrameSignature
  Ocr/       OcrWordBox, OcrLineBox, OcrPage, OcrTiling
  Layout/    ITextMeasurer, InkMetrics, LayoutOptions, OverlayLayout, OverlayScene, CaptureRegion, DimMask
src/TurboSkimmer.App/                   WinExe TurboSkimmer.exe, net10.0-windows10.0.19041.0
  Program.cs  App.xaml(.cs)  app.manifest
  Interop/      Native.Capture.cs, Native.Window.cs, Native.Input.cs (one partial class per area)
  Capture/      ScreenCapture, MonitorInfo
  Ocr/          OcrService
  Overlay/      WpfTextMeasurer, OverlayStyle, OverlayRenderer, OverlayWindow, DismissWatcher,
                OverlayController, LiveModeLoop
  Hotkeys/      HotkeyService
  Tray/         TrayIcon
  Settings/     SettingsWindow
  Startup/      SingleInstance, AutoStart, Uninstaller
  Diagnostics/  SyntheticPage, SelfTest, ErrorLog
  Assets/       TurboSkimmer.ico, TurboSkimmer-disabled.ico, icon-source.png
tests/TurboSkimmer.Core.Tests/          net10.0 xunit: runs everywhere, also in Agent Manager's check
tests/TurboSkimmer.Windows.Tests/       Windows TFM xunit: runs on Windows only
docs/PLAN.md  docs/MANUAL-TESTS.md  docs/brief/
```

## Coding conventions (summary; details in AGENTS.md)

- File-scoped namespaces `TurboSkimmer.<Folder>`; nullable on; warnings are errors; `sealed` classes and
  `record` types for data; short methods; comments say why.
- Core is pure and deterministic. It has no Windows, WPF or System.Drawing references.
- Coordinates are physical pixels (`PixelRect`, int, right/bottom exclusive). DIPs only inside WPF windows.
- User-facing text is plain English for a non-technical user.
- No networking APIs, no image files written, no recognised text in logs.

## Commands

| What | Command |
|------|---------|
| Install | Windows: .NET SDK 10 (the PC has 10.0.203) and Git Bash. Docker only for `check-in-docker.sh`. |
| Build and test (THE command) | `bash scripts/ci/check.sh` |
| Same check as Agent Manager (Linux, offline) | `bash scripts/ci/check-in-docker.sh` |
| Run from source | `dotnet run --project src/TurboSkimmer.App` |
| Self-test | `dotnet run --project src/TurboSkimmer.App -- --self-test` |
| Release zip | `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release\package.ps1` |

## Tasks

| ID | Title | Role | Team | Depends on |
|----|-------|------|------|------------|
| T1 | Check setup and solution scaffold | devops | claude | – |
| T2 | Bolding rule, hotkey text, settings store, privacy guard | core | chatgpt | T1 |
| T3 | Pixel geometry, colour sampling, OCR tiling | core | claude | T1 |
| T4 | Screen capture and Windows OCR service | desktop | chatgpt | T3 |
| T5 | Overlay layout: font fit, colours, covers, capture region | core | claude | T2, T3 |
| T6 | Overlay renderer, overlay window, self-test | desktop | claude | T4, T5 |
| T7 | Hotkeys, overlay controller, close triggers, tray: working v1 | desktop | claude | T2, T6 |
| T8 | Settings window, start with Windows, uninstall | desktop | chatgpt | T7 |
| T9 | App icon and tray icons | desktop | chatgpt | T8 |
| T10 | Live mode | desktop | claude | T7 |
| T11 | Dim/focus option | desktop | chatgpt | T6 |
| T12 | Release package and README | devops | claude | T8, T9, T10, T11 |

## Notes for later tasks

Reviews find risks that later tasks must handle. These notes add to the task texts. If a note and a task
text do not agree, do what the note says.

- **T4: words at tile edges (T3 review).** Windows OCR can give a slightly different box for the same word in
  two tiles. A word whose centre is within about 1 px of a tile's Core edge can then appear two times or not
  at all.
  - Keep a word from a tile when its centre is inside the Core grown by 2 px. Then remove duplicates: two
    words with the same text and boxes with IoU > 0.5 are one word.
  - Put this logic in Core (`TurboSkimmer.Ocr`, next to `OcrTiling.Merge`), with Core tests for a word on a
    Core edge, 1 px inside and 1 px outside.
  - Use an overlap that is wider than the widest expected word. 512 px still gives 2 tiles on a 4K screen.
  - Add a Windows test: a `SyntheticPage` that needs 2 tiles and has words across the tile edge. Each word
    must appear exactly one time.
- **T6: text colour of thin text (T3 review).** If the strokes are 1 to 1.5 px wide at sub-pixel positions,
  no pixel has the full text colour. T3 measured errors up to 110 per channel with `ColorSampler`
  (mean of the farthest 15%). Strokes of 2 px or more give at most 5.
  - Add a colour check to the self-test. Render real WPF text at 100% and 150% scale, dark on light and light
    on dark, and sample each word with `ColorSampler`.
  - Target: for at least 95% of the words, the text colour error is at most 40 per channel. Report the
    measured errors per scale.
  - If the target fails, tune `ColorSampler.ForegroundPercent`, or use the peak of the far distance bins. Keep
    the T3 Core tests green and add Core tests for the change.
- **All tasks: the bolding rule (T2 review).** R10 and the brief have priority over examples in task texts.
  The T2 task text gives `'e-mail' -> 'e-m'|'ail'`. This is wrong. 'e-mail' has 5 letters, so the default
  ratio 0.5 gives `ceil(2.5)` = 3 letters: `'e-ma'|'il'`. Use `BoldSplitter` from T2. Do not write a second rule.
- **T7, T8: do not save over settings that Load could not read (T2 review).** If `settings.json` is locked for
  a moment (for example by antivirus), Load gives the defaults, and the `.bad` copy can also fail. A later Save
  then replaces the user's settings with the defaults.
  - T7 (`SettingsService`): if Load cannot open the file, try again one time after about 250 ms.
  - If it still fails, use the defaults in memory, log the error, and do not save over the file in this session.
    Save again only after a Load reads the file, or after Load moved a corrupt file to `.bad`.
  - If `SettingsStore` does not tell the caller what happened, add a load result in Core (for example
    `Loaded`, `Missing`, `Recovered`, `Unreadable`), with Core tests for each case.
  - T8 (settings window): if the settings were unreadable at start, tell the user in plain English before a
    save replaces them, and let the user cancel.
- **Risk: Windows OCR without package identity (T4 review).** Microsoft Learn (`Windows.Media.Ocr`, Remarks)
  says that these APIs are supported only for desktop apps with package identity. D9 ships an unpackaged exe.
  T4 ran OCR without identity on Windows 11 26200, and it works. A later Windows update can change this.
  - T7: if OCR throws anything other than `OcrUnavailableException` (for example `UnauthorizedAccessException`
    or `COMException`), show one plain-English tray message ("Windows text recognition is not available"),
    log the error type and HRESULT, and keep the app running.
  - T12: `package.ps1` runs `--self-test` on the published exe, so it tests OCR without identity. The README
    states the risk in one short paragraph under "Known limits". If Windows blocks it later, a sparse package
    (identity with an external location) is the fallback. That is a separate decision for the user.
- **T6, T7: OCR boxes are tight (T4 review).** Each edge of a Windows OCR word box is within 1 px of the ink,
  with no padding. Calibrate `LayoutOptions.BoxPaddingPx` in T6 from this (T5 measured about 0.5 px).
- **T10: a cancelled OCR call still blocks (T4 review).** After you cancel `RecognizeAsync`, the next call
  waits until the running engine call ends. Live mode keeps at most one OCR call in flight. Do not cancel and
  start again for each new frame: skip frames while a call runs, and drop a result whose frame is old.
- **T5, T6: font size fit with whole-pixel boxes (T5 review).** The T5 limit "font size within 0.5 px" holds only
  for boxes exactly on the ink edges. With whole-pixel OCR boxes, the size can be up to about 1 px off (T5
  measured 0.97 px). The baseline stays within 0.4 px and the redrawn ink edges within 0.56 px. These visible
  numbers count, so the manager accepts this limit. Do not add a sub-pixel fit now.
  - T6: calibrate the box padding with the self-test. T4 measured OCR box minus ink as: left 0..+1, top 0..+1,
    right -1..+1, bottom -1..0. Start with `BoxPaddingPx` about 0.5.
  - If one side has a bias above 0.3 px after calibration, T6 may change `OverlayLayout` to use a padding per
    side. Keep the T5 Core tests green and add Core tests for the change.
  - The self-test limits do not change: at least 90% of the words matched, median offset at most 1.5 px,
    95th percentile at most 3 px. Report the measured size, baseline and edge errors.
- **T11: two cleanups from the T6 review.** T11 uses `DimEnabled` and `DimOpacity` from `OverlayStyle.From(AppSettings)`.
  - Add a Windows test for `OverlayStyle.From`. Invalid values (an empty font, a `DimOpacity` out of range)
    must become their defaults.
  - In `src/TurboSkimmer.App/Diagnostics/SelfTest.cs`, the summary and remarks of `OverlayPixels.CoverError`
    are above `StrongestInk`. Move them to `CoverError`, so each member has one summary. If T11 does not
    change `SelfTest.cs`, T12 does this.
- **T12: cleanups from the T6 and T11 reviews.** Do these in T12 (no new task):
  - `ScreenCaptureTests.Capture_64x64AtPrimaryTopLeft`: if the capture fails with "Access is denied", return
    early and print `SKIPPED: screen capture is not accessible` (AGENTS.md, safety rules). Do not add a package.
  - `OverlayRenderer.cs`: change the `DrawDimLayer` summary ("T11 adds the drawing; until then it draws
    nothing") and remove the old "T11 fills this method" banner.
  - Move `tests/TurboSkimmer.Core.Tests/DimMaskTests.cs` to `tests/TurboSkimmer.Core.Tests/Layout/`.
  - `SelfTest.cs`: move the `OverlayPixels.CoverError` doc comments from `StrongestInk` to `CoverError`.
- **Codex workers: known Windows failures in the sandbox (T11 and T8 reviews).** The Codex sandbox denies these:
  - `ScreenCaptureTests.Capture_64x64AtPrimaryTopLeft` fails with "Access is denied". T12 changes this test.
  - The 4 registry tests from T8 (`AutoStartTests` x2, `UninstallerTests` x2) fail with access denied to
    `HKCU\Software\TurboSkimmer.Tests\<guid>`. Do not add a skip to these tests: outside a sandbox, access
    denied to the user's own HKCU is a real failure.
  - Report these failures and do not change the tests. A reviewer accepts a task with only these failures.
- **T12: Windows evidence for T8 AC6 (T8 review).** No run has passed the 4 T8 registry tests yet. T12 runs
  `bash scripts/ci/check.sh` on Windows outside the sandbox, before `package.ps1`. List the results of these
  4 tests and of the capture test in the report. If one fails, report it; the manager plans a repair task.
- **T12: live mode limits (T10 review).** T13 makes live mode ignore small animated areas and report repeated
  capture failures. If T13 is not merged when T12 writes the README, put this limit under "Known limits":
  "Live mode can keep the overlay hidden on a page with a video, an animation or a blinking cursor."
  Remove the sentence when T13 is merged.
  - After T13 (T13 review), two limits stay. Put both under "Known limits", in plain English:
    "Live mode does not show the overlay while a large video or animation plays (more than a quarter of the
    capture area)." and "If a small area changes back and forth quickly (a tooltip shown twice, a Play/Pause
    button), live mode can show old words there until the next change." Add how the user refreshes it, if the app has a way.
  - The manager accepts the 3 T13 changes to its task text: the first return to a known state is a change,
    `Settled` runs OCR again, and words on animated tiles are not drawn.
- **T12: test hotkeys in SettingsHotkeyTests (T8 review).** `tests/TurboSkimmer.Windows.Tests/Settings/SettingsHotkeyTests.cs`
  uses Ctrl+Alt+Shift+Win+F13..F16, which includes the Office key. Change these to Ctrl+Alt+Win+F13..F16
  (AGENTS.md, safety rules).
- **T14, T15, T16: work after release 0.1.0 (the user's requests, 2026-11-14).**
  - T14: on the user's PC, live mode seems not to work. The running build is 0.1.0 with T13, and `errors.log` is
    empty. So the loop runs, but the overlay does not show. Agents may not capture the user's screen: reproduce
    with synthetic frames in `LoopRig` and Core tests. The summary line in `errors.log` lets the user report
    what happens on the real screen.
  - T15: the fade colour is `Rgb.Lerp(Foreground, Background, strength)` or the same blend. The bold part keeps
    the original text colour, so the self-test colour checks do not change.
  - T16: version 0.2.0 after T14 and T15. Then run the full release check.
- **T17, T18: the live mode switch (the user, 2026-11-15).** The user says that live mode works, but (1) the
  first overlay comes late, and (2) Ctrl+Alt+B stops live mode, so the next Ctrl+Alt+B is not live again.
  - T17 makes live mode a switch, saved in `settings.json`. The switch decides what Ctrl+Alt+B shows. Closing
    the overlay never turns the switch off; only Ctrl+Alt+Shift+B, the tray item or the settings window do.
  - T17: the first cycle of a live session shows its first OCR result at once, without the check capture and
    without waiting for the change tracker. Target: the same time as the normal overlay (under 1 s on 1440p).
  - T16 can release 0.2.0 before T17 is merged. T18 then releases 0.2.1 with T17.
- **T17: live mode starts inconsistently (the user, 2026-11-15).** Sometimes the first live overlay comes
  late or not at all. T17 finds and fixes each cause, with a LoopRig or OverlayController test per start path:
  - the hotkey Ctrl+Alt+Shift+B, the tray item (the tray menu can still be in the first frame), and Ctrl+Alt+B
    with the switch on;
  - a start while the OCR call of the session before still runs (`RunAsync` waits for it);
  - a start right after a still overlay closed, and a start while the hotkey keys are still down;
  - the mouse on another monitor than the active window ("monitor under the mouse" is fixed at the start).
  - In each path, the first live overlay shows within 1 s on the dense 1440p synthetic page, or the report
    says why it cannot.
  - Add the time to the first frame, and why a first result was dropped, to the "Live mode summary" line (T14).
- **T16: Windows evidence for T15 (T15 review).** T15 ran its Windows tests only in the Codex sandbox. Agent
  Manager's check does not run Windows tests or `--self-test`. T16 gives the evidence outside the sandbox:
  - Run `bash scripts/ci/check.sh` on Windows before `package.ps1`. In the report, list the results of
    `WordFadeTests`, the T15 `SettingsWindowTests` cases, the 4 registry tests and the capture test.
  - Run `--self-test` with the fade off (the default). The `package.ps1` self-test report is sufficient.
  - If a T15 test fails, report it and do not fix it. The manager plans a repair task.
  - No first-overlay measurement with the fade on is necessary: the fade changes only one brush colour per word.
- **T18: version text (T17 review).** Change `README.md` lines that name 0.2.0 (the download step and the
  version line near the end) to 0.2.1. Do not change the T16 section of `docs/MANUAL-TESTS.md`: it describes
  the 0.2.0 release. T18 releases 0.2.1 without T19 and T20; T21 releases them as 0.2.2.
- **T19, T20, T21: follow-ups after T17 (T17 review, 2026-11-15).**
  - T19: two small fixes (the tray tooltip, and the settings window that saves an old live mode value).
  - T20: on a busy page, the first live frame shows after one OCR call, but the next small change conceals it.
    The user sees a flash, and the stable overlay comes after about 3 s. Tests show it:
    `LiveModeLoopChangeTests` (show, conceal, show) and
    `LiveModeLoopStartTests.FirstCycle_OnAPageWithABigAreaThatChangesInEachCapture`. A small change makes only
    the words on the changed tiles old. So T20 conceals only those words. A big change (the 25% rule) still
    conceals the full overlay.
  - The "first frame after N ms" value in the summary line counts the flash. T20 adds the time to the first
    frame that stays.
  - T21: version 0.2.2 after T18, T19 and T20.
- **T21: two text fixes (T18 review).** This note overrides "do not change older release sections". T21
  changes these lines before it runs `package.ps1`, so the zip has the correct README:
  - `ErrorLog.Format` writes the date and time before each message. So the summary line does not start with
    `Live mode summary:`. In `README.md` ("Find the last line that starts with", near line 305) and in the
    T14, T16, T17, T18 and T20 sections of `docs/MANUAL-TESTS.md` (also the T20 intro), write "has
    `Live mode summary:` after the date and time" (or the same words in the sentence). Find every place with
    `grep -n "starts with \`Live mode summary" README.md docs/MANUAL-TESTS.md`.
  - The first T18 item tells the user to write down the fade settings. After an update from 0.1.0, these
    settings do not exist yet: they get their defaults (fade off, 40%). Add this to the T18 item, and say
    the same in the T21 section.
- **T21: more text fixes (T19 review).**
  - `README.md` line 121 says that the tooltip shows "Turbo Skimmer – live mode on" while live mode is on.
    Add "unless the hotkey is in use" (T19 shows "hotkey in use" first).
  - `docs/MANUAL-TESTS.md`: the sections must be in task order (T18, T19, T20, then T21), each with one blank
    line before its `##` heading. Remove exact duplicate lines from the merges, and keep every distinct item.
    T20 changed the T17 "Busy page" item on purpose: keep the T20 text of that item.
- **T20: accepted deviation (T20 review).** `Moving` at the cycle capture shows the last overlay again without
  the words of the moving tiles. It does not conceal the full overlay. The manager accepts this: the T20
  acceptance needs it, although the task text said "Moving keeps its T14 rules".
- **T22, T23: privacy options (the user, 2026-11-15; R29, D14).** The user wants people to feel safe. Turbo
  Skimmer itself sends nothing (R17). The options are an extra step, and the UI text must say so.
  - T22 writes only HKCU values. Never write HKLM, never ask for administrator rights, never stop a service.
  - The warning must say that the options apply to the whole Windows account on this PC, not only to Turbo
    Skimmer, and that the screen and its text always stay on the PC with or without the options.
  - The privacy boxes show the Windows state, not a saved Turbo Skimmer setting. Restore defaults does not
    change them.
  - `docs/MANUAL-TESTS.md`: the T22 and T23 sections go after T21 and before "## Final review (manager)".
    "Final review (manager)" stays the last section.
  - T23: version 0.2.3 after T22. The zip also gets the README fix from the final review ("press **Esc** to
    close the bold text").
- **T24, T23: two release zips (the user, 2026-11-15; R30).**
  - T24 changes `scripts/release/package.ps1`. It makes two zips from one run:
    `TurboSkimmer-<version>-win-x64-portable.zip` (self-contained, as before) and
    `TurboSkimmer-<version>-win-x64-requires-dotnet10.zip` (framework-dependent, needs the .NET 10 Desktop
    Runtime x64). Each build gets its own self-test report and the same checks.
  - The manager paused T23 until T24 is merged, so that 0.2.3 has both zips.
  - T23: the acceptance name `TurboSkimmer-0.2.3-win-x64.zip` means the two T24 zips. Both self-test reports
    must end with `Result: PASS`. The T23 update steps use the portable zip. Add one T23 item that starts the
    requires-dotnet10 exe on a PC with the .NET 10 Desktop Runtime.
- **T22, T25, T23: manager decisions (T22 review, 2026-11-16).**
  - The WER exclusion stays `REG_DWORD` 1. On this PC (Windows 11, build 26200),
    `WerAddExcludedApplication(name, FALSE)` writes `REG_DWORD` 1. The manager tested it with a probe name
    and removed the probe. Microsoft Learn says REG_SZ, but the API writes a DWORD.
  - The Codex sandbox denies every write under HKCU. This also makes the 4 T8 registry tests fail there.
  - Windows evidence for T22 (AC6): the manager ran `bash scripts/ci/check.sh` on Windows outside the sandbox
    at f7594e9 (attempt 1). Result: exit 0, Core 829/829, Windows 503/503, no SKIPPED line. All 18
    PrivacyRegistryTests cases, the 4 T8 registry tests and `Capture_64x64AtPrimaryTopLeft` passed.
    Attempt 2 (4d41e3f) changed only `docs/MANUAL-TESTS.md`, so this run covers its code.
  - T22 attempt 3: do not change `src/` or `tests/`. Wrap the new README lines at about 110 characters.
    In the report, give this manager run as the Windows evidence. The reviewer accepts AC6 with this run if
    `src/` and `tests/` are the same as at f7594e9.
  - T25 (a Claude worker) does the other review cleanups: the HKCU handle, the corrupt backup file, and a
    SKIPPED path for registry tests in a sandbox.
  - T25 also fixes the T22 text in `README.md` (T22 attempt 3 did not do it; T22 review, 2026-11-16):
    - Wrap the new T22 lines (the Privacy section and the uninstall lines) at about 110 characters, like the
      rest of the file. Do not wrap table rows or long links.
    - User text must not quote task wording. Replace "T22 explicitly requires `TurboSkimmer.exe` as
      `REG_DWORD 1`" with the tested fact: Windows' own `WerAddExcludedApplication` writes `REG_DWORD` 1.
      Replace "T22's specified mappings are used" with a plain statement of the values that Turbo Skimmer
      writes.
    - Change no other README part.
  - T23 starts after T24 and T25 are merged. In the Codex sandbox, the registry tests print
    `SKIPPED: the registry is not accessible`; that is correct there. The manager's final review runs the
    Windows tests outside the sandbox and accepts no such SKIPPED line.
- **T24 evidence (manager, 2026-11-16).** The T24 commit 7c31110 merges into `development` (b287bdb) without
  a conflict. On that merge, the manager ran `package.ps1` outside the sandbox: exit 0 in 3.4 min. Tests:
  Core 816/816, Windows 472/472. Both self-test reports end with `Result: PASS`.

  | Build | Zip | Exe | Host mode | First pipeline | Speed total (3 runs) |
  |-------|-----|-----|-----------|----------------|----------------------|
  | portable | 89.34 MiB | 248.1 MiB | self-contained | 375 ms | 820 ms (median) |
  | requires-dotnet10 | 6.51 MiB | 26.34 MiB | framework-dependent | 517 ms | 1041 ms (median; 939–1092) |

  - In this run, the requires-dotnet10 build was slower. One run gave the self-test warning (above 1000 ms).
    The T23 review replaced the speed sentence for the README: see "T23 review decisions" below.
- **T23: a Claude worker (the user, Q3, 2026-11-16).** T23 moved from Codex to worker-devops. The Codex attempt
  is dropped. The worker runs `check.sh` and `package.ps1` on Windows outside a sandbox.
  - The T23 report gives the Windows test counts and both self-test results.
  - The reviewer accepts no `SKIPPED: the registry is not accessible` line and no `SKIPPED: screen capture` line.
  - The README Esc fix and the last "Final review (manager)" section are already in `development`. Keep them.
- **T23 review decisions (manager, 2026-11-16).**
  - Speed: `README.md` makes no speed claim about the two zips. This replaces the old T24 note "say in the
    README that the portable zip starts faster".
    - On an idle PC, 10 fresh runs per build gave first-pipeline medians of 231 ms (requires-dotnet10) and
      306 ms (portable). These numbers exclude the process start, the capture and the display.
    - The T24 run was under load from other agents. The data does not support a claim either way.
    - The T23 README has no speed sentence. Keep it so. `package.ps1` needs no new run for this.
  - CaptureExclusionTests: the Windows session was locked during the T23 runs. The test printed
    "SKIPPED: one capture took N ms, so Windows composes almost no new frames now (is the display off?)".
    - The reviewer accepts this line for T23 only if T23 changes no file in `src/` or `tests/`.
    - The capture exclusion code is the same as in 0.2.2, where this test ran its assertions.
    - The manager runs CaptureExclusionTests at the final review, with the session unlocked.
  - The 17 Windows test failures in one T23 run (`PackagePart.IsStreamClosed` in `SettingsWindow.xaml`) are not
    a T23 problem. T26 fixes this test race. T23 does not wait for T26.
- **T27, T28, T29: bold whole syllables (the user, 2026-12-10; R31, D15).** The task texts are complete. These
  notes repeat their main rules.
  - The rule: keep the R10 letter count as the target. Find the syllable breaks in the first run of letters.
    Bold up to the break closest to the target; on a tie, use the earlier break. Without a break, use R10.
  - Languages: an OCR language tag `en-*` uses the US English patterns, `nl-*` uses the Dutch patterns. Other
    languages, or the option off, give the R10 result. Japanese is out of scope.
  - The settings hint says that Dutch text needs the Dutch OCR language in Windows. The user accepts weaker
    Dutch results with English OCR.
  - Licences: the pattern licences must allow redistribution inside `TurboSkimmer.exe`. `README.md` ships in
    the zip, so its "Credits" section carries every notice that the licences require.
  - `docs/MANUAL-TESTS.md`: the T28 and T29 sections go before "## Final review (manager)".
