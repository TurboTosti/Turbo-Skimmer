# Turbo Skimmer: final report

Version 0.2.2, final review on 2026-11-15 (branch `development`). The first final review (version 0.1.0) was
on 2026-11-14. Brief: `docs/brief/bold-reader-prompt.md`. Plan: `docs/PLAN.md`. User guide: `README.md`.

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
- When live mode stops, `%AppData%\TurboSkimmer\errors.log` gets one "Live mode summary" line with counts and
  times only.
- The release is one self-contained `TurboSkimmer.exe` in a zip, made by `scripts/release/package.ps1`.

The code has two parts:

- `src/TurboSkimmer.Core`: pure logic without Windows APIs (bolding rule, settings, hotkey text, pixel
  geometry, colour sampling, word fade, OCR tiling, overlay layout, dim mask, live-mode change tracking and
  session counts).
- `src/TurboSkimmer.App`: the WinExe (capture, OCR service, WPF measurer and renderer, overlay window, hooks,
  hotkeys, tray, settings window, autostart, self-test).

### Releases

| Version | Date | Tasks | What it brought |
|---------|------|-------|-----------------|
| 0.1.0 | 2026-11-14 | T1–T13 | The first release: every requirement R1–R25. |
| 0.2.0 | 2026-11-15 | T14–T16 | Live mode shows the overlay on real pages (pages with a countdown, a log or a video). The "Live mode summary" line. The option "Fade the rest of each word". |
| 0.2.1 | 2026-11-15 | T17–T18 | Live mode is a switch that stays on. The first live overlay shows in about 0.5–0.7 s. |
| 0.2.2 | 2026-11-15 | T19–T21 | The tooltip shows "hotkey in use" before "live mode on". The settings window follows switch changes from the hotkey and the tray. A small change hides only the words on the changed tiles, so the overlay stays on busy pages. |

## Final checks (2026-11-15, clean tree, commit bc4f109)

| Command | Result |
|---------|--------|
| `bash scripts/ci/check-in-docker.sh` (Linux, offline, user 1000, copy without `bin` and `obj`) | Passed. Core.Tests 816/816. Windows.Tests SKIPPED (needs Windows). |
| `bash scripts/ci/check.sh` on Windows | Passed. Core.Tests 816/816, Windows.Tests 472/472. |
| `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release\package.ps1` (T21, commit c2c81a1) | Passed. `TurboSkimmer-0.2.2-win-x64.zip` (89.3 MB, `TurboSkimmer.exe` and `README.md`). `--version` prints `0.2.2`. `--self-test` exit code 0, `Result: PASS`. |

- The merge commit bc4f109 changes no code after c2c81a1. It adds only manager notes in `docs/PLAN.md`.
- The repository has no stray files. `git clean -ndx` lists only ignored build output (`bin`, `obj`,
  `TestResults`, `release-artifacts`) and Agent Manager's folders.

## Measured numbers

| What | Value | Source |
|------|-------|--------|
| OCR + layout + render, dense 2560x1440 page (3617 words) | 532 ms (limit 2000 ms): OCR 409, layout 68, render 55 | self-test of 0.2.2 in `package.ps1` |
| Hotkey to overlay, 1440p page, without capture | 894 ms first press, then 616 to 639 ms | T7 review |
| First pipeline of the published exe | 323 ms | T12 measurement |
| First live overlay after the switch turns on | about 0.5 to 0.7 s | T17 |
| Alignment, 12 synthetic pages (100% and 150%, light and dark) | 98.8% to 100% of the words read again; offset median 0 px, 95th percentile at most 1 px | self-test of 0.2.2 |
| Text colour | 100% of the words within 40 per channel; 95th percentile 10 to 16 | self-test |
| Cover colour | largest difference from the page background 0 per channel | self-test of 0.2.2 |
| Overlay layout, 1500 words at 1440p | about 14 ms | T5 |
| Live-mode tile signature, 1440p frame | 0.15 ms | T13 |
| Release exe / zip | about 250 MB / 89.3 MB | `package.ps1` |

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
| R12 | C# / .NET 10, WPF, one self-contained exe | `Directory.Build.props`, `scripts/release/package.ps1` | `package.ps1` checks the publish folder and the host trace |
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

Three requirements have less automated coverage than their text:

- **R16 (under 1 s).** The automated limit is 2000 ms (`SelfTest.MaxPipelineMs`), so that a busy PC does not
  fail the tests. Above 1000 ms the self-test gives a warning. Measured: 532 ms (self-test of 0.2.2), 616 to
  894 ms (hotkey to overlay). A manual item in `docs/MANUAL-TESTS.md` (Final review) checks the 1 s target.
- **R13 (125% scale, multi-monitor).** The self-test checks 100% and 150% only. Because the overlay uses
  physical pixels 1:1 (D3), alignment does not depend on the scale. Manual items check 125% and multi-monitor.
- **R26 and R28 (behaviour on the user's real pages).** The automated tests use simulated frames (countdown,
  log, video, tooltip, scroll). Only the manual items of T14, T17, T20 and T21 check real pages. The summary
  line gives the numbers if a page fails.

## Decisions that changed the brief

- .NET 10 LTS instead of .NET 8 (D11, the user's decision): .NET 8 support ended on 2026-11-10.
- Name "Turbo Skimmer", code name `TurboSkimmer` (D12, the user's decision).
- No code signing for now (D13, the user's decision on 2026-11-14).
- The overlay closes on any non-modifier key too, because typing changes the content (D4). In live mode,
  clicks, typing and window switches do not close it.
- Live mode is a switch that stays on (R28, the user's request on 2026-11-15). The brief had a second hotkey
  that started one live session.
- Words without letters, and words with unreliable colours, are not redrawn (D5).
- Two test exceptions to "no screen capture, no windows" (AGENTS.md safety rules): a 64x64 in-memory capture
  test, and a 32x32 pattern window for less than 300 ms that proves the capture exclusion.

## Known limitations

These are also in `README.md`, "Known limits".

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
- The exe is about 250 MB, because it is self-contained and WPF does not support trimming.
- The `README.md` in the 0.2.2 zip says "press **Esc** to stop live mode" in the troubleshooting steps. The
  repository text now says "press **Esc** to close the bold text". The next release zip gets the new text.

## What the user still does

- Run `docs/MANUAL-TESTS.md`: the sections T14 to T21 for the 0.2.x features, and "Final review" at the end.
  The automated tests do not show the overlay on the real screen and do not press real keys.
- Install 0.2.2 from `TurboSkimmer-0.2.2-win-x64.zip` (README, "Update to a new version").
- If live mode does not show the bold text on a page, send the last "Live mode summary" line from `errors.log`
  (README, "Live mode does not show the bold text").
