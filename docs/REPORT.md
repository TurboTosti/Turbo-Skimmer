# Turbo Skimmer: final report

Version 0.2.4, final review on 2026-12-11 (branch `development`, commit 5da0873). Earlier final reviews: 0.1.0
on 2026-11-14, 0.2.2 on 2026-11-15 and 0.2.3 on 2026-11-16. Brief: `docs/brief/bold-reader-prompt.md`. Plan:
`docs/PLAN.md`. User guide: `README.md`.

## What was built

Turbo Skimmer is a Windows tray app (Windows 10 2004 or newer, Windows 11, x64).

- A global hotkey (default Ctrl+Alt+B) captures the monitor under the mouse, or only the active window.
- Windows OCR (`Windows.Media.Ocr`, offline) finds the words.
- A topmost, click-through layered overlay covers each word with its background colour. It then draws the
  word again at the same place, size and colour, with the first part in bold.
- Esc, the hotkey, a click, a scroll, any other key or a window switch closes the overlay.
- Live mode is a saved switch (`liveMode`). Ctrl+Alt+Shift+B, the tray item **Live mode** or the settings
  window turns it on and off. While it is on, the overlay stays up to date while the user reads, scrolls,
  clicks and types. Ctrl+Alt+B or Esc closes the live overlay, and the switch stays on.
- Extras: an option that fades the rest of each word, a dim option, a settings window, start with Windows,
  `--uninstall`, `--self-test`, app and tray icons.
- The option **Bold whole syllables** (off by default) ends each bold part at the syllable break closest to the
  bold ratio. It uses US English or Dutch hyphenation patterns, chosen by the OCR language of the text. Other
  languages keep the letter rule (R10).
- Privacy: at each normal start, the app excludes `TurboSkimmer.exe` from Windows Error Reporting for the
  user's account. The settings window has three optional Windows privacy options for the whole account (off by
  default, HKCU only, with a backup for undo).
- When live mode stops, `%AppData%\TurboSkimmer\errors.log` gets one "Live mode summary" line with counts and
  times only.
- `scripts/release/package.ps1` makes two zips: a portable build (one self-contained `TurboSkimmer.exe`) and a
  smaller build that needs the .NET 10 Desktop Runtime x64.

The code has two parts:

- `src/TurboSkimmer.Core`: pure logic without Windows APIs (bolding rule, syllable breaks from the embedded
  hyphenation patterns, settings, hotkey text, pixel geometry, colour sampling, word fade, OCR tiling, overlay
  layout, dim mask, live-mode change tracking and session counts, the privacy option values).
- `src/TurboSkimmer.App`: the WinExe (capture, OCR service, WPF measurer and renderer, overlay window, hooks,
  hotkeys, tray, settings window, autostart, privacy registry writes, self-test).

### Releases

| Version | Date | Tasks | What it brought |
|---------|------|-------|-----------------|
| 0.1.0 | 2026-11-14 | T1–T13 | The first release: every requirement R1–R25. |
| 0.2.0 | 2026-11-15 | T14–T16 | Live mode shows the overlay on real pages (pages with a countdown, a log or a video). The "Live mode summary" line. The option "Fade the rest of each word". |
| 0.2.1 | 2026-11-15 | T17–T18 | Live mode is a switch that stays on. The first live overlay shows in about 0.5–0.7 s. |
| 0.2.2 | 2026-11-15 | T19–T21 | The tooltip shows "hotkey in use" before "live mode on". The settings window follows switch changes from the hotkey and the tray. A small change hides only the words on the changed tiles, so the overlay stays on busy pages. |
| 0.2.3 | 2026-11-16 | T22–T26 | Crash reports of Turbo Skimmer stay on the PC. Three optional Windows privacy options for the account. Two zips: portable and requires-dotnet10. A damaged privacy backup file is handled. The README troubleshooting text is fixed. Stable Windows tests (T26). |
| 0.2.4 | 2026-12-11 | T27–T29 | The option "Bold whole syllables" for English and Dutch text (R31), also in live mode. The settings window shows it in the preview and says when the OCR language has no syllable rules. The README has a "Credits" section with the pattern licences. |

## Final checks (2026-12-11, fresh clone of commit 5da0873)

| Command | Result |
|---------|--------|
| `bash scripts/ci/check.sh` on Windows | Passed in 81 s. Core.Tests 1076/1076, Windows.Tests 569/569, 0 warnings. The Windows session was locked, so `CaptureExclusionTests` printed one SKIPPED line ("is the display off?"). |
| `bash scripts/ci/check-in-docker.sh` (Linux, offline, user 1000, copy without `bin` and `obj`) | Passed. Core.Tests 1076/1076, 0 warnings. Windows.Tests SKIPPED (needs Windows). |
| Agent Manager host build #34 (`package.ps1` at 1b57b36, the T28 merge) | Passed. Core 1076/1076, Windows 569/569, no SKIPPED line in the TRX: `CaptureExclusionTests` ran its assertions with the session unlocked. Both builds passed 3 self-tests each. |
| Manager run of both 0.2.4 exes from the T29 zips (`--version`, `--self-test --report`) | Both print `0.2.4` and exit 0 with `Result: PASS`. Product version `0.2.4`. Each zip holds only `TurboSkimmer.exe` and `README.md`. The zipped README has the same text as the repository file at 5da0873 (LF line endings). |

- From 1b57b36 to 5da0873, T29 changed only `Directory.Build.props` (the version), `README.md` and
  `docs/MANUAL-TESTS.md`. So the unlocked run of build #34 covers the 0.2.4 code. Agent Manager's host builds
  after the merge make the release zips; the dashboard keeps their files in `.manager/builds/<build id>/`.
- The repository has no stray files. `git status --ignored` lists only ignored build output (`bin`, `obj`,
  `TestResults`, `release-artifacts`) and Agent Manager's folders. The manager deleted the T20–T29 scratch
  logs and folders that workers left in `%TEMP%` (118 MiB) and the T29 folder `%TEMP%\t29-failure-a94d`.

## Measured numbers

| What | Value | Source |
|------|-------|--------|
| OCR + layout + render, dense 2560x1440 page (3617 words) | 588 ms portable, 649 ms requires-dotnet10 (medians of 3; limit 2000 ms) | host build #34 (`package.ps1`, 0.2.4 code) |
| First pipeline of the published exe | 363 ms portable, 231 ms requires-dotnet10 (medians of 3) | host build #34 |
| Syllable breaks, 5000 mixed words | 7.1 ms English, 9.4 ms Dutch (medians; R10 only: 4.4 and 1.7 ms; limit 200 ms). Pattern parse 1.9 ms (4938 patterns) and 5.7 ms (12724 patterns) | `SyllableSplitPerformanceTests`, final check on Windows |
| Hotkey to overlay, 1440p page, without capture | 894 ms first press, then 616 to 639 ms | T7 review |
| First live overlay after the switch turns on | about 0.5 to 0.7 s | T17 |
| Alignment, 12 synthetic pages (100% and 150%, light and dark) | 98.8% to 100% of the words read again; offset median 0 px, 95th percentile at most 1 px | self-test |
| Text colour | 100% of the words within 40 per channel; 95th percentile 10 to 16 | self-test |
| Cover colour | largest difference from the page background 0 per channel | self-test |
| Overlay layout, 1500 words at 1440p | about 14 ms | T5 |
| Live-mode tile signature, 1440p frame | 0.15 ms | T13 |
| Portable zip / exe | 89.5 MiB / 248.5 MiB | host build #34 |
| requires-dotnet10 zip / exe | 6.6 MiB / 26.5 MiB | host build #34 |
| Windows test run time after T26 | about 53 to 55 s per run (10 runs, 0 failures) | T26 |

## Requirements and implementation

| ID | Requirement | Implementation | Tests |
|----|-------------|----------------|-------|
| R1 | Global hotkey Ctrl+Alt+B (`RegisterHotKey`) | `App/Hotkeys/HotkeyService.cs`, `Core/Hotkeys/HotkeyGesture.cs` | `HotkeyServiceTests`, `HotkeyGestureTests` |
| R2 | Monitor under the mouse, or the active window | `Core/Layout/CaptureRegion.cs`, `App/Capture/ScreenCapture.cs` | `CaptureRegionTests`, `ScreenCaptureTests` |
| R3 | Offline OCR with `Windows.Media.Ocr` | `App/Ocr/OcrService.cs`, `Core/Ocr/OcrTiling.cs` | `OcrServiceTests`, `OcrTilingTests` |
| R4 | Borderless, topmost overlay on that monitor | `App/Overlay/OverlayWindow.cs` (`UpdateLayeredWindow`) | `OverlayWindowTests` |
| R5 | Cover in the background colour (median around the box) | `Core/Imaging/ColorSampler.cs`, `Core/Layout/OverlayLayout.cs` | `ColorSamplerTests`, `OverlayLayoutTests` |
| R6 | Same place and size, original text colour | `Core/Layout/OverlayLayout.cs`, `App/Overlay/WpfTextMeasurer.cs`, `App/Overlay/OverlayRenderer.cs` | `OverlayLayoutTests`, `OverlayRendererTests`, `SelfTestTests` |
| R7 | Bold first part, rest normal | `Core/Bolding/BoldSplitter.cs`, `App/Overlay/WordGlyphs.cs` | `BoldSplitterTests`, `OverlayRendererTests` |
| R8 | Hotkey again or Esc closes | `App/Overlay/DismissRules.cs`, `DismissWatcher.cs`, `OverlayController.cs` | `DismissRulesTests`, `OverlayControllerTests` |
| R9 | Click, scroll or window switch closes | `App/Overlay/DismissWatcher.cs` (LL hooks, WinEvent) | `DismissWatcherTests`, `DismissRulesTests` |
| R10 | Bolding rule (letters only; 1/1/1/2/ceil(n × ratio)) | `Core/Bolding/BoldSplitter.cs` | `BoldSplitterTests` |
| R11 | Ratio 0.5, configurable | `Core/Settings/AppSettings.cs`, `App/Settings/SettingsWindow.xaml` | `AppSettingsTests`, `SettingsWindowTests` |
| R12 | C# / .NET 10, WPF, one self-contained exe | `Directory.Build.props`, `scripts/release/package.ps1` (the portable build) | `package.ps1` checks the publish folder and the host trace |
| R13 | Per-monitor DPI v2 | `App/app.manifest`, `App/Interop/DpiScope.cs` | `ScreenCaptureTests`, self-test at 100% and 150% |
| R14 | Clear message if the hotkey is in use | `App/Hotkeys/HotkeyMessages.cs`, `App/Tray/TrayIcon.cs`, `App/Tray/TrayText.cs` | `HotkeyMessagesTests`, `SettingsHotkeyTests`, `TrayTextTests` |
| R15 | Segoe UI by default, configurable | `Core/Settings/AppSettings.cs`, `Core/Layout/LayoutOptions.cs` | `AppSettingsTests`, `LayoutOptionsTests` |
| R16 | Under 1 s on 1440p | Warm-up at start, one engine per language, glyph and metric caches | `HotkeyToOverlaySpeedTests`, self-test speed line |
| R17 | 100% local, no screenshots on disk | No networking APIs; images in memory only; no screen text in logs | `PrivacyGuardTests`, `ErrorLogTests` |
| R18 | Tray menu: Enable/Disable, Settings, Exit | `App/Tray/TrayIcon.cs` (also Live mode) | `TrayIconTests` |
| R19 | JSON settings in `%AppData%` | `Core/Settings/SettingsStore.cs`, `App/Settings/SettingsService.cs` | `SettingsStoreTests`, `SettingsServiceTests` |
| R20 | Live mode; click-through; excluded from capture | `App/Overlay/LiveModeLoop.cs`, `Core/Imaging/TileSignature.cs`, `LiveChangeTracker.cs`, `OverlayWindow.cs` | `LiveModeLoopTests`, `LiveModeLoopChangeTests`, `LiveChangeTrackerTests`, `CaptureExclusionTests` |
| R21 | Dim option | `Core/Layout/DimMask.cs`, `OverlayRenderer.DrawDimLayer` | `DimMaskTests`, `DimLayerTests` |
| R22 | Lines up within a few pixels at 100% and 150% | `App/Diagnostics/SelfTest.cs` | `SelfTestTests`; measured median 0 px, 95th percentile at most 1 px |
| R23 | Dark and light mode in the correct colours | `ColorSampler`, `WordColors`, `OverlayLayout` | self-test colour lines (light and dark) |
| R24 | Esc, a click or the hotkey closes at once | `DismissWatcher`, `OverlayController` | `DismissWatcherTests`, `OverlayControllerTests` |
| R25 | README: build, run, change the hotkey, uninstall | `README.md` | review |
| R26 | Live mode works on real pages (T14, T20); one summary line in `errors.log` when it stops | `App/Overlay/LiveModeLoop.cs`, `Core/Imaging/LiveChangeTracker.cs`, `Core/Imaging/LiveSessionStats.cs` | `LiveModeLoopBusyPageTests`, `LiveModeLoopSmallChangeTests`, `LiveModeLoopSummaryTests`, `LiveChangeTrackerTests`, `LiveSessionStatsTests` |
| R27 | "Fade the rest of each word", with a strength, off by default (T15) | `Core/Imaging/WordFade.cs`, `Core/Settings/AppSettings.cs`, `App/Overlay/OverlayRenderer.cs`, settings window | `WordFadeTests` (Core and Windows), `AppSettingsTests`, `SettingsWindowTests` |
| R28 | Live mode is a saved switch; the first live overlay is as fast as the normal one (T17, T19) | `App/Overlay/OverlayController.cs`, `App/Overlay/LiveModeLoop.cs`, `App/Tray/TrayIcon.cs`, `App/Tray/TrayText.cs`, settings window | `OverlayControllerLiveSwitchTests`, `LiveModeLoopStartTests`, `TrayIconTests`, `TrayTextTests`, `SettingsWindowTests` |
| R29 | Crash reports stay on the PC; three account-wide Windows privacy options, off by default, with a warning (T22, T25) | `App/Privacy/CrashReportPrivacy.cs`, `App/Privacy/PrivacyRegistry.cs`, `App/Privacy/PrivacySession.cs`, `App/Privacy/PrivacyBackupStore.cs`, `Core/Privacy/PrivacyOptions.cs`, settings window, `--uninstall` | `PrivacyOptionsTests`, `PrivacyRegistryTests`, `PrivacySessionTests`, `PrivacyWindowTests`, `PrivacyGuardTests` |
| R30 | Two release zips: portable and requires-dotnet10; both pass `--version` and `--self-test` (T24, T23) | `scripts/release/package.ps1`, `README.md` ("What you need", "Install and start") | `scripts/release/package.Tests.ps1`; `package.ps1` checks each publish folder, host trace, version and self-test |
| R31 | "Bold whole syllables": the bold part ends at the syllable break closest to the R10 count (tie: the earlier break; no break: R10). Off by default. English and Dutch, chosen by the OCR language (T27, T28) | `Core/Bolding/Hyphenator.cs`, `Core/Bolding/TexPatternFile.cs`, `Core/Bolding/SyllableLanguage.cs`, `Core/Bolding/Patterns/*.tex` (embedded), `Core/Bolding/BoldSplitter.cs`, `Core/Layout/LayoutOptions.cs`, `Core/Settings/AppSettings.cs` (`boldSyllables`), `App/Ocr/OcrService.cs` (`OcrPage.LanguageTag`), `App/Ocr/IOcrLanguages.cs`, `App/Overlay/LiveModeLoop.cs`, settings window, `README.md` ("Credits") | `HyphenatorTests`, `SyllableLanguageTests`, `SyllableSplitTests`, `SyllableSplitPerformanceTests`, `OverlayLayoutSyllableTests`, `LayoutOptionsTests`, `SettingsStoreTests`, `OcrServiceTests`, `SyllableOverlayTests`, `SyllableLanguageFlowTests`, `SettingsWindowTests`, `AppHostTests` |

Five requirements have less automated coverage than their text:

- **R16 (under 1 s).** The automated limit is 2000 ms (`SelfTest.MaxPipelineMs`), so that a busy PC does not
  fail the tests. Above 1000 ms the self-test gives a warning. Measured: 588 to 649 ms (self-test of 0.2.4), 616
  to 894 ms (hotkey to overlay). A manual item in `docs/MANUAL-TESTS.md` (Final review) checks the 1 s target.
- **R13 (125% scale, multi-monitor).** The self-test checks 100% and 150% only. Because the overlay uses
  physical pixels 1:1 (D3), alignment does not depend on the scale. Manual items check 125% and multi-monitor.
- **R26 and R28 (behaviour on the user's real pages).** The automated tests use simulated frames (countdown,
  log, video, tooltip, scroll). Only the manual items of T14, T17, T20 and T21 check real pages. The summary
  line gives the numbers if a page fails.
- **R29 (the effect inside Windows).** The tests write the same values under a test key
  (`HKCU\Software\TurboSkimmer.Tests\<guid>`), never under the real Windows keys. Manual items of T22, T23 and
  T25 check the real values in Registry Editor.
- **R31 (Dutch with the real Windows OCR).** The build PC has only the en-US and en-GB OCR languages. The Dutch
  flow (OCR tag `nl-NL` to the Dutch patterns) is tested with a fake OCR language list and a fake OCR page. The
  Dutch item of T28 in `docs/MANUAL-TESTS.md` checks it with the real Dutch OCR language.

## Decisions that changed the brief

- .NET 10 LTS instead of .NET 8 (D11, the user's decision): .NET 8 support ended on 2026-11-10.
- Name "Turbo Skimmer", code name `TurboSkimmer` (D12, the user's decision).
- No code signing for now (D13, the user's decision on 2026-11-14).
- Privacy options (D14, the user's decision on 2026-11-15): HKCU values only, no administrator rights, no
  services stopped. The crash report exclusion is always on. The WER exclusion is `REG_DWORD` 1, because
  `WerAddExcludedApplication` writes that type on Windows 11 (Microsoft Learn says REG_SZ).
- Two release zips (R30, the user's request on 2026-11-15). The README makes no speed claim about the two
  builds: the measurements do not support one (T23 review).
- The overlay closes on any non-modifier key too, because typing changes the content (D4). In live mode,
  clicks, typing and window switches do not close it.
- Live mode is a switch that stays on (R28, the user's request on 2026-11-15). The brief had a second hotkey
  that started one live session.
- Bold whole syllables (R31, the user's request on 2026-12-10). The syllable breaks come from Liang hyphenation
  patterns (`hyph-en-us.tex` and `hyph-nl.tex` from hyph-utf8), embedded unchanged in `TurboSkimmer.Core`
  with their licence notices in `README.md` and `THIRD-PARTY-NOTICES.md` (D15). No NuGet package, no network,
  no Windows API. English and Dutch only; Japanese is out of scope (the user's decision).
- Words without letters, and words with unreliable colours, are not redrawn (D5).
- Two test exceptions to "no screen capture, no windows" (AGENTS.md safety rules): a 64x64 in-memory capture
  test, and a 32x32 pattern window for less than 300 ms that proves the capture exclusion.

## Known limitations

The user-facing items are also in `README.md` ("Known limits", "Install and start", "Privacy").

- Windows OCR is documented as supported only for apps with package identity. The unpackaged exe works on
  Windows 10 and 11 today. A later Windows update can block it. The app then shows a clear message.
- Live mode: parts that keep changing (a video, a log that scrolls by itself, a clock with seconds) get no bold
  text. If a changing area is larger than a quarter of the capture area, all the bold text disappears for a
  moment at each change, until live mode marks the area as animated. The "big changes" count in the summary
  line shows this cause.
- Live mode can show old words for a moment where a small area changes back and forth quickly.
- While the page moves (scroll), live mode hides the overlay. It redraws about 1 s after a short scroll and
  about 2 s after a long scroll, because a redraw takes about 0.6 s and would show words at old places.
- Programs that run as administrator do not send their keys and clicks to the app (Windows UIPI rule).
- Exclusive full-screen games, protected windows, rotated text, and very small or blurry text are not read.
- The exe is not code-signed (D13). SmartScreen shows "Windows protected your PC" at the first start;
  More info > Run anyway starts it.
- The portable exe is about 250 MB, because it is self-contained and WPF does not support trimming. The
  requires-dotnet10 build is small, but it needs the .NET 10 Desktop Runtime x64.
- The privacy options change Windows settings for the whole Windows account, not only for Turbo Skimmer. The
  settings window and the README say this.
- With **Start with Windows** on, each start writes the path of the exe that runs. If the user starts the
  other build once, Windows starts that build at the next sign-in.
- Bold whole syllables: a hyphenation break is not always the spoken syllable break (D15). Only English and
  Dutch have rules. Dutch text needs the Dutch OCR language in Windows: with an English OCR language, Dutch
  words get the English rules (the user accepts this).
- `CaptureExclusionTests` prints SKIPPED when the Windows session is locked or the display is off. Run the
  Windows tests with the session unlocked before a release. A skip shows only in the TRX StdOut: search it
  for `SKIPPED` (incident I4).

## What the user still does

- Run `docs/MANUAL-TESTS.md`: the sections T28 and T29 for the 0.2.4 features, and "Final review" at the end.
  If not done yet, also run T22 to T25 (0.2.3). The automated tests do not show the overlay on the real screen
  and do not press real keys.
- Install 0.2.4 (README, "Update to a new version"): `TurboSkimmer-0.2.4-win-x64-portable.zip` (the default)
  or `TurboSkimmer-0.2.4-win-x64-requires-dotnet10.zip`. Take them from the newest passed build of
  `development` in Agent Manager (Builds). The T29 zips in
  `projects/turbobionica/agents/outsource-chatgpt/release-artifacts/` contain the same code.
- If live mode does not show the bold text on a page, send the last "Live mode summary" line from `errors.log`
  (README, "Live mode does not show the bold text").
