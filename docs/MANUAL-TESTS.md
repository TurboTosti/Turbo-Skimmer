# Manual tests

The user runs these checks on Windows with the release build (or `dotnet run --project src/TurboSkimmer.App`).
Each task adds its items only in its own section. Each item starts with the task ID, then says what to do and
what you should see.

## T1 Check setup and solution scaffold
- T1: Run `bash scripts/ci/check.sh` in Git Bash. It ends with `==> Check passed`. You find `TurboSkimmer.exe` in `src\TurboSkimmer.App\bin\Release\net10.0-windows10.0.19041.0\`.
- T1: Run `TurboSkimmer.exe --version` in a command prompt. You see `0.1.0`. The command prompt does not wait for the app, so `0.1.0` can appear after the next prompt line.
- T1: Start `TurboSkimmer.exe` without arguments. A tray icon (the standard application icon) appears in the notification area. Its tooltip is "Turbo Skimmer". No window opens.
- T1: While it runs, start `TurboSkimmer.exe` a second time. No second tray icon appears, and Task Manager shows only one `TurboSkimmer.exe`.
- T1: Right-click the tray icon. A menu with one item, Exit, opens. Click Exit. The icon disappears and `TurboSkimmer.exe` is no longer in Task Manager.

## T2 Bolding rule, hotkey text, settings store
- T2: No manual check. T2 adds only Core logic (the bolding rule, hotkey text, the settings file and the privacy guard test) and no feature you can see yet. Automated tests in `TurboSkimmer.Core.Tests` cover it. You see its effect later in the overlay (T6, T7) and in the settings window (T8).

## T3 Pixel geometry, colour sampling, OCR tiling
- T3: No manual check. T3 adds only Core logic (pixel rectangles, pixel buffers, word colours, OCR tiles) and no feature you can see. Automated tests in `TurboSkimmer.Core.Tests` cover it. You see its effect later in the overlay colours (T5, T6).

## T4 Screen capture and Windows OCR service
- T4: No feature you can see yet. T4 adds the screen capture and the text recognition (OCR) that the overlay uses later (T6, T7). Automated tests in `TurboSkimmer.Windows.Tests` cover it on Windows. No window opens and no image file is saved.
- T4: Optional speed check. In Git Bash, run `dotnet test tests/TurboSkimmer.Windows.Tests --filter "FullyQualifiedName~Dense1440p" --logger "console;verbosity=detailed"`. The output shows a line that starts with `OCR of a dense 2560x1440 page`. Each of its times is under 1500 ms (about 450 ms on the development PC).
- T4: Optional language check. In Windows Settings > Time & language > Language & region, look at your languages. Turbo Skimmer can read text in a language from this list only if Windows has text recognition for it. Most languages include it. If Turbo Skimmer later says that it cannot read text, its message names the language and the command that adds it.

## T5 Overlay layout
- T5: No manual check. T5 adds only Core logic (the font size, baseline and width fit of each redrawn word, the cover rectangles, the word colours and the capture region) and no feature you can see yet. Automated tests in `TurboSkimmer.Core.Tests` cover it. You see its effect later when the overlay lines up with the text (T6, T7) and when the "active window only" scope captures only the window (T7, T8).

## T6 Overlay renderer, overlay window, self-test
- T6: Open a command prompt or PowerShell in the repository folder. Run `dotnet run --project src/TurboSkimmer.App -c Release -- --self-test`. After about 10 to 20 seconds it prints a report. The last line is `Result: PASS`. Under "Measurements" you see the OCR, layout and render times for light and dark pages at 100% and 150% sizes, and a "Speed" line for a 2560x1440 page with a total under 2000 ms (about 650 ms on the development PC). Under "Checks" every line starts with `PASS`. No window opens and no file is saved.
- T6: In PowerShell, run `(Start-Process -Wait -PassThru -FilePath src\TurboSkimmer.App\bin\Release\net10.0-windows10.0.19041.0\TurboSkimmer.exe -ArgumentList '--self-test','--report',"$env:TEMP\turbo-skimmer-self-test.txt").ExitCode`. It shows `0`. Open `%TEMP%\turbo-skimmer-self-test.txt`: it holds the same report, with `Result: PASS` at the end. Delete the file afterwards.
- T6: No overlay is visible yet. T6 adds the overlay window and the drawing; T7 connects them to the hotkey.

## T7 Hotkeys, overlay controller, close triggers, tray
(no items yet)

## T8 Settings window, start with Windows, uninstall
(no items yet)

## T9 App icon and tray icons
(no items yet)

## T10 Live mode
(no items yet)

## T11 Dim/focus option
- T11: Turn on 'Dim parts without text' in Settings, or set "dimEnabled": true in settings.json before starting Turbo Skimmer. Press the hotkey on a page with text. Areas without text get darker. Text areas stay bright.
- T11: Turn off 'Dim parts without text' and press the hotkey. Areas without text keep their original brightness.
- T11: With dim enabled, press the hotkey on a blank page without text. The page does not get darker.

## T12 Release package and README
(no items yet)
