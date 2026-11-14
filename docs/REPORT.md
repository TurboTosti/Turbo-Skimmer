# Turbo Skimmer: final report

Version 0.1.0, final review on 2026-11-14 (branch `development`).
Brief: `docs/brief/bold-reader-prompt.md`. Plan: `docs/PLAN.md`. User guide: `README.md`.

## What was built

Turbo Skimmer is a Windows tray app (Windows 10 2004 or newer, Windows 11, x64).

- A global hotkey (default Ctrl+Alt+B) captures the monitor under the mouse, or only the active window.
- Windows OCR (`Windows.Media.Ocr`, offline) finds the words.
- A topmost, click-through layered overlay covers each word with its background colour. It then draws the
  word again at the same place, size and colour, with the first part in bold.
- Esc, the hotkey, a click, a scroll, any other key or a window switch closes the overlay.
- Extras: live mode (second hotkey, default Ctrl+Alt+Shift+B), a dim option, a settings window, start with
  Windows, `--uninstall`, `--self-test`, app and tray icons.
- The release is one self-contained `TurboSkimmer.exe` in a zip, made by `scripts/release/package.ps1`.

The code has two parts:

- `src/TurboSkimmer.Core`: pure logic without Windows APIs (bolding rule, settings, hotkey text, pixel
  geometry, colour sampling, OCR tiling, overlay layout, dim mask, live-mode change tracking).
- `src/TurboSkimmer.App`: the WinExe (capture, OCR service, WPF measurer and renderer, overlay window, hooks,
  hotkeys, tray, settings window, autostart, self-test).

## Final checks (2026-11-14, clean tree)

| Command | Result |
|---------|--------|
| `bash scripts/ci/check.sh` on Windows | Passed. Core.Tests 752/752, Windows.Tests 397/397. |
| `bash scripts/ci/check-in-docker.sh` (Linux, offline, user 1000) | Passed. Core.Tests 752/752. Windows.Tests SKIPPED (needs Windows). |
| `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release\package.ps1` | Passed. `release-artifacts/TurboSkimmer-0.1.0-win-x64.zip` (89.3 MB). `--version` prints `0.1.0`. `--self-test` exit code 0. |

- The 4 registry tests of T8 (`AutoStartTests` x2, `UninstallerTests` x2) passed outside the Codex sandbox.
  This is the evidence for T8 AC6.
- `ScreenCaptureTests.Capture_64x64AtPrimaryTopLeft` and `CaptureExclusionTests` passed (display on).

## Measured numbers

| What | Value | Source |
|------|-------|--------|
| OCR + layout + render, dense 2560x1440 page | 633 ms (limit 2000 ms) | self-test in `package.ps1` |
| Hotkey to overlay, 1440p page, without capture | 894 ms first press, then 616 to 639 ms | T7 review |
| First pipeline of the published exe | 323 ms | T12 measurement |
| Alignment, 12 synthetic pages (100% and 150%, light and dark) | 100% of the words read again; offset median 0 px, 95th percentile 1 px | self-test |
| Text colour | 100% of the words within 40 per channel; 95th percentile 10 to 16 | self-test |
| Cover colour | largest difference from the page background 0 per channel | self-test |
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
| R14 | Clear message if the hotkey is in use | `App/Hotkeys/HotkeyMessages.cs`, `App/Tray/TrayIcon.cs` | `HotkeyMessagesTests`, `SettingsHotkeyTests` |
| R15 | Segoe UI by default, configurable | `Core/Settings/AppSettings.cs`, `Core/Layout/LayoutOptions.cs` | `AppSettingsTests`, `LayoutOptionsTests` |
| R16 | Under 1 s on 1440p | Warm-up at start, one engine per language, glyph and metric caches | `HotkeyToOverlaySpeedTests`, self-test speed line |
| R17 | 100% local, no screenshots on disk | No networking APIs; images in memory only; no screen text in logs | `PrivacyGuardTests`, `ErrorLogTests` |
| R18 | Tray menu: Enable/Disable, Settings, Exit | `App/Tray/TrayIcon.cs` (also Live mode) | `TrayIconTests` |
| R19 | JSON settings in `%AppData%` | `Core/Settings/SettingsStore.cs`, `App/Settings/SettingsService.cs` | `SettingsStoreTests`, `SettingsServiceTests` |
| R20 | Live mode; click-through; excluded from capture | `App/Overlay/LiveModeLoop.cs`, `Core/Imaging/TileSignature.cs`, `LiveChangeTracker.cs`, `OverlayWindow.cs` | `LiveModeLoopTests`, `LiveModeLoopChangeTests`, `LiveChangeTrackerTests`, `CaptureExclusionTests` |
| R21 | Dim option | `Core/Layout/DimMask.cs`, `OverlayRenderer.DrawDimLayer` | `DimMaskTests`, `DimLayerTests` |
| R22 | Lines up within a few pixels at 100% and 150% | `App/Diagnostics/SelfTest.cs` | `SelfTestTests`; measured median 0 px, 95th percentile 1 px |
| R23 | Dark and light mode in the correct colours | `ColorSampler`, `WordColors`, `OverlayLayout` | self-test colour lines (light and dark) |
| R24 | Esc, a click or the hotkey closes at once | `DismissWatcher`, `OverlayController` | `DismissWatcherTests`, `OverlayControllerTests` |
| R25 | README: build, run, change the hotkey, uninstall | `README.md` | review |

A read-only audit on 2026-11-14 found every requirement and decision implemented, and every note in
`docs/PLAN.md` "Notes for later tasks" done. Three requirements have less automated coverage than their text:

- **R16 (under 1 s).** The automated limit is 2000 ms (`SelfTest.MaxPipelineMs`), so that a busy PC does not
  fail the tests. Above 1000 ms the self-test gives a warning. Measured: 633 ms (self-test), 616 to 894 ms
  (hotkey to overlay). A manual item in `docs/MANUAL-TESTS.md` (Final review) checks the 1 s target.
- **R13 (125% scale, multi-monitor).** The self-test checks 100% and 150% only. Because the overlay uses
  physical pixels 1:1 (D3), alignment does not depend on the scale. Manual items check 125% and multi-monitor.
- **R20 (live mode "about every 500 ms while I scroll").** Live mode captures every 500 ms. While the page
  moves, it hides the overlay, because a redraw takes about 600 ms and would show words at old places. It
  redraws when the page stops. The README describes this.

## Decisions that changed the brief

- .NET 10 LTS instead of .NET 8 (D11, the user's decision): .NET 8 support ended on 2026-11-10.
- Name "Turbo Skimmer", code name `TurboSkimmer` (D12, the user's decision).
- The overlay closes on any non-modifier key too, because typing changes the content (D4).
- Words without letters, and words with unreliable colours, are not redrawn (D5).
- Two test exceptions to "no screen capture, no windows" (AGENTS.md safety rules): a 64x64 in-memory capture
  test, and a 32x32 pattern window for less than 300 ms that proves the capture exclusion.

## Known limitations

These are also in `README.md`, "Known limits".

- Windows OCR is documented as supported only for apps with package identity. The unpackaged exe works on
  Windows 10 and 11 today. A later Windows update can block it. The app then shows a clear message.
- Live mode does not show the overlay while a large video or animation plays (more than a quarter of the area).
- Live mode can show old words for a moment where a small area changes back and forth quickly.
- Programs that run as administrator do not send their keys and clicks to the app (Windows UIPI rule).
- Exclusive full-screen games, protected windows, rotated text, and very small or blurry text are not read.
- The exe is not code-signed. SmartScreen shows "Windows protected your PC" at the first start. The user
  decides about signing (open question in Agent Manager).
- The exe is about 250 MB, because it is self-contained and WPF does not support trimming.

## What the user still does

- Run `docs/MANUAL-TESTS.md` (sections T1 to T13 and "Final review"). The automated tests do not show the
  overlay on the real screen and do not press real keys.
- Answer the code-signing question.
