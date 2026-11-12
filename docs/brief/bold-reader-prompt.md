# Build: system-wide "bold-start" reading overlay for Windows

Build a small Windows 11 tray app that, when I press a global hotkey, redraws all
text visible on screen so that the first part of every word is **bold**
("Bionic Reading" style). This should help my eyes jump from word to word faster.
It has to work in every app (browser, PDF reader, Word, Discord, games with text,
etc.), not just in the browser.

## How it should work

1. Press **Ctrl + Alt + B**. The app takes a screenshot of the monitor the mouse is on.
2. Run OCR on the screenshot with the built-in **Windows.Media.Ocr** API. It works
   offline, so no cloud services.
3. Show a borderless, topmost, full-screen overlay on that monitor. For each word
   the OCR finds:
   - Cover the original word with a rectangle filled with the word's background
     color (sample the pixels around the word's bounding box and use the median).
   - Draw the word again in the same spot and at the same size (based on the OCR
     line height), using the original text color (the pixels inside the box that
     differ most from the background). Bold the first part of the word and leave
     the rest at normal weight.
4. Press the hotkey again, or **Esc**, to close the overlay. The overlay should
   also close when I click, scroll, or switch windows, because the content
   underneath will have changed.

## Bolding rule

- Count letters only. Leading punctuation and numbers stay unchanged.
- 1–3 letters: bold 1. 4 letters: bold 2. 5+ letters: bold `ceil(length × ratio)`.
- `ratio` defaults to 0.5 and can be changed in settings.

## Tech requirements

- C# / .NET 8, WPF. It must ship as one self-contained `.exe` (`dotnet publish`).
- Per-monitor DPI awareness (v2), so the overlay lines up exactly at 125%, 150%,
  and higher scaling, and on multi-monitor setups.
- Register the hotkey with `RegisterHotKey`. If something else already uses the
  combination, show a clear message.
- Font: Segoe UI by default, configurable.
- Speed target: under 1 second from pressing the hotkey to the overlay appearing
  on a 1440p screen.
- 100% local. No network calls, no telemetry, and screenshots are never saved to disk.

## Tray icon and settings

- Tray menu: Enable/Disable, Settings, Exit.
- Settings (saved as JSON in `%AppData%`): hotkey, bold ratio, font, OCR language,
  scope (*monitor under the mouse* or *active window only*), and "start with Windows".

## Nice to have (after v1 works)

- **Live mode:** a second hotkey that re-captures and redraws about every 500 ms
  while I scroll. The overlay must be click-through (`WS_EX_TRANSPARENT`) and must
  leave itself out of the capture (`SetWindowDisplayAffinity` with
  `WDA_EXCLUDEFROMCAPTURE`), so it doesn't OCR its own output.
- A dim/"focus" option that slightly darkens the parts of the screen that have no text.

## Done when

- [ ] The hotkey works from any app, and the overlay lines up with the original
      text to within a few pixels at 100% and 150% scaling.
- [ ] Dark mode and light mode text both render with correct colors.
- [ ] Esc, a click, or the hotkey closes the overlay right away.
- [ ] A README explains how to build, run, change the hotkey, and uninstall.

Ask me before choosing anything that goes against the requirements above.
