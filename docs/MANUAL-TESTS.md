# Manual tests

The user runs these checks on Windows with the release build (or `dotnet run --project src/TurboSkimmer.App`).
Each task adds its items only in its own section. Each item starts with the task ID, then says what to do and
what you should see.

## T1 Check setup and solution scaffold
- T1: Run `bash scripts/ci/check.sh` in Git Bash. It ends with `==> Check passed`. You find `TurboSkimmer.exe` in `src\TurboSkimmer.App\bin\Release\net10.0-windows10.0.19041.0\`.
- T1: Run `TurboSkimmer.exe --version` in a command prompt. You see the current version (for example `0.2.0`). The command prompt does not wait for the app, so the version can appear after the next prompt line.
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
- T7: Build the release (`bash scripts/ci/check.sh`) and start `src\TurboSkimmer.App\bin\Release\net10.0-windows10.0.19041.0\TurboSkimmer.exe`. A tray icon appears (still the standard application icon until T9). Point at it: the tooltip is "Turbo Skimmer – Ctrl+Alt+B". If `%AppData%\TurboSkimmer\settings.json` did not exist, it exists now.
- T7: Open Notepad with a few paragraphs of text. Press Ctrl+Alt+B. In under a second, every word gets a bold start, in the same place and size as the original text. Point at the tray icon: the tooltip has a second line, "Last overlay: N ms".
- T7: Do the same in a web browser (for example Firefox or Chrome), a PDF reader, Word, Discord and a game in borderless window mode. Each time, the bold words cover the original words exactly, and nothing else on the screen changes. In the game, the overlay shows one still frame; the game continues below it.
- T7: Speed. On a 2560x1440 monitor, open a page that fills the screen with text. Press Ctrl+Alt+B, close the overlay, and press Ctrl+Alt+B again. The tooltip line "Last overlay" shows less than 1000 ms (about 650 ms on the development PC; the first press after start can take about 900 ms).
- T7: Close triggers. Show the overlay, then press Esc. It closes at once. Repeat with each of these, and see the overlay close at once: a left click, a right click, a scroll with the mouse wheel, Alt+Tab, Ctrl+Alt+B again, and a letter key.
- T7: Only Esc is kept from the app below. In Notepad, press Ctrl+F (the Find box opens), then Ctrl+Alt+B, then Esc. The overlay closes and the Find box stays open. Show the overlay again and click a word in the text: the overlay closes and the text cursor moves to the click. Show it again and scroll: the overlay closes and the text scrolls. Show it again and type a letter: the overlay closes and the letter appears in Notepad.
- T7: Ctrl+Shift+Esc still opens Task Manager while the overlay is visible (the overlay closes too).
- T7: Press Ctrl+Alt+B and press Esc immediately, before the overlay appears. No overlay appears.
- T7: Alignment at 100% scaling. In Windows Settings > System > Display, set Scale to 100%. Show the overlay on text in Notepad and a browser. The bold words cover the original words with no visible offset.
- T7: Alignment at 150% scaling. Set Scale to 150% and repeat. The bold words still cover the original words with no visible offset.
- T7: Second monitor. If you have two monitors, move the mouse pointer to the second monitor and press Ctrl+Alt+B. The overlay appears on the monitor under the mouse pointer and lines up there. If the monitors have different scales (for example 100% and 150%), check both.
- T7: Dark mode and light mode. In Windows Settings > Personalization > Colors, choose Dark, and show the overlay on dark pages (for example a dark web page and a dark code editor). The covers have the page's background colour and the words keep their colour. Choose Light and repeat on light pages.
- T7: Active window only. Exit Turbo Skimmer. In `%AppData%\TurboSkimmer\settings.json`, set `"scope": "activeWindow"` and start Turbo Skimmer again. Show the overlay over a Notepad window that does not fill the screen: only the text inside the Notepad window gets bold starts. Set `"scope": "monitorUnderMouse"` again afterwards.
- T7: No text. Show the desktop with no windows and no icons with text in the middle of the screen, or use an empty black full-screen picture. Press Ctrl+Alt+B. A tray message says "Turbo Skimmer found no text to redraw on the screen."
- T7: Hotkey conflict. Exit Turbo Skimmer. In `%AppData%\TurboSkimmer\settings.json`, set `"hotkey": "Win+E"` and start Turbo Skimmer again. A message box says "Win+E is already used by another program, so Turbo Skimmer can't use it. Right-click the Turbo Skimmer icon in the tray and choose Settings to pick another hotkey." The tooltip is "Turbo Skimmer – hotkey in use". `%AppData%\TurboSkimmer\errors.log` has a line about the conflict and no text from the screen. Exit, set `"hotkey": "Ctrl+Alt+B"` again and start Turbo Skimmer.
- T7: Settings warnings. Exit Turbo Skimmer. In `settings.json`, set `"boldRatio": 5` and start Turbo Skimmer again. One tray message tells you that the bold ratio was changed to an allowed value. If the message ends with "Click here to read more.", click it to see the full text. `settings.json` still holds your value 5 until you save new settings.
- T7: Tray menu. Right-click the tray icon. The menu shows "Enabled" (checked), "Settings…" and "Exit".
- T7: Click "Enabled". It is not checked now, and the tooltip is "Turbo Skimmer – off". Ctrl+Alt+B does nothing. `settings.json` has `"enabled": false`. Exit and start Turbo Skimmer again: it is still off. Click "Enabled" again: it is checked, the tooltip shows the hotkey, and Ctrl+Alt+B works again.
- T7: Click "Settings…". A tray message says that a settings window comes in a later version, and shows the full path of `settings.json`. If the message ends with "Click here to read more.", click it: a message box shows the full text.
- T7: Click "Exit". The tray icon disappears, and `TurboSkimmer.exe` is no longer in Task Manager. Ctrl+Alt+B does nothing now.
- T7: Single instance. While Turbo Skimmer runs, start `TurboSkimmer.exe` a second time. A message box says "Turbo Skimmer is already running. Find it in the tray, next to the clock." Click OK. Task Manager shows only one `TurboSkimmer.exe`, and there is only one tray icon.
- T7: Quiet second start. While Turbo Skimmer runs, run `TurboSkimmer.exe --autostart` in a command prompt. No message appears, no second tray icon appears, and Task Manager shows only one `TurboSkimmer.exe` after a moment.

## T8 Settings window, start with Windows, uninstall
- T8: Choose Settings from the tray menu. Double-click the tray icon. Both actions open the same settings window.
- T8: Minimize Settings and choose Settings again. The existing window returns to the front.
- T8: Enable Dim parts without text, then use Tab from Hotkey. Check this order: Hotkey, Live mode hotkey, Bold ratio, Font, OCR language, the two scope radios, Start with Windows, Dim, Dim strength, Restore defaults, Save, Cancel. Use arrow keys within the scope radio group. Shift+Tab reverses the order. Check access keys and a screen reader. Each setting has a label and a plain hint.
- T8: At 1920x1080 and 150% scale, open Settings. The title bar and buttons stay visible. Scroll to reach all fields. Repeat at 1366x768 and 100% scale.
- T8: Select the Hotkey box and press a new combination. Save, then press it in Notepad. The overlay opens without a restart.
- T8: Select the Live mode hotkey box and press a different combination. Save. The new combination triggers live mode's current behavior.
- T8: Choose a hotkey that another app uses. Save. A red message appears under that box. The old hotkey still works.
- T8: Give both hotkeys the same combination. Save. The live hotkey box shows a red message and Settings stays open.
- T8: Move the bold ratio slider. The percentage and preview change immediately. Save. The next overlay uses that ratio.
- T8: Choose another font. The preview changes immediately. Save. The next overlay uses that font.
- T8: Choose another installed OCR language. Save, then read text in that language. Windows recognizes the text with that language.
- T8: On a Windows account without OCR languages, open Settings. A note explains how to install a language.
- T8: Choose Only the active window. Save and read a window smaller than the monitor. The overlay covers that window only.
- T8: Select Dim parts without text and change Dim strength. Save. The next overlay dims the background at that strength.
- T8: Select Start with Windows and save. Sign out and sign in. Turbo Skimmer appears in the tray.
- T8: Clear Start with Windows and save. Sign out and sign in. Turbo Skimmer does not start automatically.
- T8: Enable Start with Windows, exit, and move TurboSkimmer.exe. Start it from the new location. The Run entry uses the new quoted path.
- T8: Change settings, then Cancel or press Escape. Reopen Settings. The saved values remain unchanged.
- T8: Select Restore defaults. The controls and preview show defaults. Cancel keeps the saved values; Save applies the defaults.
- T8: If settings were unreadable at startup, select Save. A warning asks before replacing the file. No keeps the file unchanged.
- T8: While Turbo Skimmer runs, run `TurboSkimmer.exe --uninstall`. A message asks you to exit first. Settings remain.
- T8: Exit Turbo Skimmer, then run `TurboSkimmer.exe --uninstall`. The settings folder and Run value are removed. A message says you can delete the exe.

## T9 App icon and tray icons
- T9: Set Windows display scaling to 100%, then start Turbo Skimmer. The tray shows a clear white B on an indigo badge.
- T9: Set Windows display scaling to 150%, then restart Turbo Skimmer. The tray B remains clear and fits the tray.
- T9: Turn Enabled off in the tray menu. The badge becomes light grey. Turn Enabled on. The indigo badge returns.
- T9: At 100%, 125% and 150% scaling, check both B bowls with Enabled on and off. Both bowls remain clear.
- T9: Open the build folder in Explorer. TurboSkimmer.exe shows the indigo B icon in small and large icon views.
- T9: Open Settings from the tray menu. The title bar shows the indigo B icon.

## T10 Live mode
- T10: Start Turbo Skimmer. Open a long web page in a browser. Press Ctrl+Alt+Shift+B. In about a second, the words get bold starts. Point at the tray icon: the tooltip is "Turbo Skimmer – live mode on", with "Last overlay: N ms" on a second line. Right-click the tray icon: "Live mode" has a check mark.
- T10: Scroll the page with the mouse wheel. The bold text disappears as soon as the page moves (within about half a second). Stop scrolling: the bold text comes back on the new text within about a second, and it covers the text exactly.
- T10: While live mode is on, click a link or a button on the page. The click works as usual and live mode stays on. Select text with the mouse: the selection works. Type in a text box on the page: the letters appear, and live mode stays on.
- T10: While live mode is on, switch to another window with Alt+Tab. Live mode stays on and follows the screen.
- T10: While live mode is on, press Esc. Live mode stops at once: the bold text disappears, and the tooltip shows "Turbo Skimmer – Ctrl+Alt+B" again. Esc does not reach the browser (for example, a video in full screen stays in full screen).
- T10: Start live mode again with Ctrl+Alt+Shift+B, and press Ctrl+Alt+Shift+B again. Live mode stops. Start it again and press Ctrl+Alt+B: live mode stops, and no still overlay appears.
- T10: Start live mode with the tray menu: right-click the tray icon and click "Live mode". Live mode starts. Click "Live mode" again: it stops.
- T10: Start live mode, then click "Enabled" in the tray menu. Live mode stops at once, and "Live mode" is grey in the menu. Click "Enabled" again. Start live mode again, then click "Exit": live mode stops and Turbo Skimmer ends.
- T10: No ghost text. Start live mode on a page with text and wait 10 seconds without moving anything. The bold text stays sharp and in place: there is no doubled, blurred or thicker text, and it does not flicker. (Turbo Skimmer never reads its own overlay.)
- T10: Screenshot check. While live mode is on, press Win+Shift+S and take a screenshot of an area with bold text, then paste it into Paint. The screenshot shows the original text without the bold overlay.
- T10: Capture exclusion test. While you use the PC (the display must be on), run `dotnet test tests/TurboSkimmer.Windows.Tests -c Release --filter "FullyQualifiedName~CaptureExclusionTests" --logger "console;verbosity=detailed"` in Git Bash. A small coloured square flashes in the top-left corner of the main monitor for a moment. The output shows `Pattern in the capture: excluded 0 %, not excluded (control) 100 %` (or values close to these), and the test passes. If the output says `SKIPPED`, the display was off or locked: run it again while you use the PC.
- T10: Active window only. Exit Turbo Skimmer, set `"scope": "activeWindow"` in `%AppData%\TurboSkimmer\settings.json` and start Turbo Skimmer again. Start live mode on a browser window that does not fill the screen. Only the text in that window gets bold starts. Click another window with text: within about a second the bold text moves to that window. Set `"scope": "monitorUnderMouse"` again afterwards.

## T11 Dim/focus option
- T11: Turn on 'Dim parts without text' in Settings, or set "dimEnabled": true in settings.json before starting Turbo Skimmer. Press the hotkey on a page with text. Areas without text get darker. Text areas stay bright.
- T11: Turn off 'Dim parts without text' and press the hotkey. Areas without text keep their original brightness.
- T11: With dim enabled, press the hotkey on a blank page without text. The page does not get darker.

## T12 Release package and README
- T12: In a command prompt in the repository folder, run `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release\package.ps1`. After about 3 minutes, it ends with `==> Release package done` and shows the zip path and size (about 90 MB). `release-artifacts\` has `TurboSkimmer-<version>-win-x64.zip` and `TurboSkimmer-<version>-self-test.txt`, with the current version (for example `0.2.0`). The report ends with `Result: PASS`.
- T12: Download the zip from the Builds tab. Right-click it, click Extract All, and extract it into a new folder. The folder has only `TurboSkimmer.exe` and `README.md`.
- T12: Use a PC without the .NET runtime, or a clean Windows user account. (Check: in a command prompt, `dotnet --list-runtimes` is not recognized, or it shows no `Microsoft.WindowsDesktop.App 10`.) Double-click `TurboSkimmer.exe`. If Windows shows "Windows protected your PC", click More info, then Run anyway. Within a few seconds, the indigo B icon appears in the tray. No error about a missing .NET runtime appears. The tooltip is "Turbo Skimmer – Ctrl+Alt+B".
- T12: Open a command prompt in that folder (type `cmd` in the File Explorer address bar). Run `TurboSkimmer.exe --version`. You see the current version, for example `0.2.0` (it can appear after the next prompt line).
- T12: Open `README.md` from the folder in Notepad. The text is easy to read. Do the steps of "How to use it", "Change the hotkey" and "Uninstall" (the easy way). Each step works as the README says. After `TurboSkimmer.exe --uninstall`, the folder `%AppData%\TurboSkimmer` is gone.

## T13 Live mode: small moving areas
- T13: Blinking caret. Open Notepad with a few lines of text and click in the text, so the caret blinks. Press Ctrl+Alt+Shift+B. In about a second, the words get bold starts. Wait 10 seconds without typing: the bold text stays, and it does not flicker or go away when the caret blinks.
- T13: Playing video. Open a web page with a playing video next to text (for example a news page with a video, or an animated ad or GIF). Start live mode. Within about 2 seconds, the text next to the video gets bold starts, and the video itself gets no bold text. The bold text stays while the video plays. Pause the video: within a few seconds, the text in the video picture (if any) also gets bold starts.
- T13: Scroll. With live mode on and the video page open, scroll the page with the mouse wheel. The bold text disappears at once when the page moves. Stop scrolling: the bold text comes back on the new text within about 2 seconds, and it covers the text exactly. No bold text stays at the old place.
- T13: Typing. With live mode on in Notepad, type a sentence. While you type, the bold text can go away and come back. Old bold text never covers the letters that you type for more than about a second. Stop typing: within about 2 seconds, all lines, the new line included, get bold starts.
- T13: Capture failures. Start live mode and press Win+L. Wait 10 seconds, then unlock the PC. Live mode is still on, and the bold text comes back. At most one tray message shows: "Turbo Skimmer could not capture the screen. Windows can block this while it shows a security prompt or the lock screen. Try again." Lock and unlock again: no second message shows until you stop and start live mode.

## T14 Live mode on real pages, session summary
In each T14 item: if the bold text does not show or does not stay, stop live mode with Esc. Then open `%AppData%\TurboSkimmer\errors.log` (Win+R, `notepad %AppData%\TurboSkimmer\errors.log`), copy the last line that has `Live mode summary:` after the date and time, and put it in your report.
- T14: Page with parts that keep updating. Open the Agent Manager dashboard on a project page with a running log, a countdown ("resets in …") and pulsing dots. Press Ctrl+Alt+Shift+B. Within about 3 seconds, the still text gets bold starts. The countdown and the pulsing dots get no bold text. Wait 30 seconds: the bold text stays. When new log lines come, the bold text can go away for less than a second, and it comes back with the new lines. It does not go away and come back each second.
- T14: Large video. Open a web page with a video that fills more than a quarter of the screen and has text next to it or below it (for example a video site in theatre mode, not full screen). Play the video and start live mode. Within about 3 seconds, the text next to the video gets bold starts, and the video gets none. The bold text stays while the video plays. (In version 0.1.0, no bold text showed here.)
- T14: Normal web page. Open a long article with only text and pictures. Start live mode. In about a second, the words get bold starts, and the bold text stays for 30 seconds without flicker. If the taskbar clock shows seconds, the bold text also stays.
- T14: Scroll. With live mode on the article, turn the mouse wheel one step. The bold text disappears at once, and comes back on the new text in about a second. Then scroll without a stop for about 2 seconds. The bold text stays away while the page moves. Stop: the bold text comes back within about 2 seconds and covers the text exactly. No bold text stays at the old place.
- T14: Summary line. Start live mode, wait 10 seconds, and press Esc. Open `errors.log` as above. The last line has `Live mode summary:` after the date and time, and ends with `the user stopped it.`. It has only numbers and times, and no word from your screen. Start and stop live mode one more time: exactly one more summary line is in the file.

## T15 Fade the rest of each word

- T15: Open Settings. Turn on **Fade the rest of each word**. The preview fades only the letters after each bold start.
- T15: Set **Fade strength** to 10%, then 80%. The preview shows a slight fade, then a strong fade.
- T15: Turn fading off. The slider becomes disabled. The preview uses the original text colour for every letter.
- T15: Save fading at 80%. Reopen Settings. The checkbox stays selected and the slider shows 80%.
- T15: Change the fade controls, then click Cancel. Reopen Settings. The saved values remain.
- T15: Click Restore defaults. Fading becomes off and strength becomes 40%. Save to keep these values.
- T15: Use the normal overlay on light and dark pages. Compare fading off, 10%, and 80%. Bold starts keep their original colour.
- T15: Include words with leading punctuation or numbers. These prefixes keep their original colour when fading is on.
- T15: Repeat the light and dark page checks with **Dim parts without text** on and off. Fading stays the same.
- T15: Turn on live mode with fading at 80%. Scroll, then stop. Updated words have faded ends and unchanged bold starts.

## T16 Release 0.2.0
Use `release-artifacts\TurboSkimmer-0.2.0-win-x64.zip`. Start with version 0.1.0 installed and running, with **Start with Windows** on.
- T16: In 0.1.0, open Settings and write down the values (bold ratio, font, hotkeys, OCR language, what to read, dim, dim strength). Close the window with Cancel.
- T16: Start the 0.2.0 exe while 0.1.0 still runs (extract the zip to a new folder first). The message "Turbo Skimmer is already running. Find it in the tray, next to the clock." appears, and only one tray icon stays.
- T16: Right-click the tray icon and click **Exit**. Extract the zip, and put the new `TurboSkimmer.exe` in place of the old one (click **Replace the file in the destination**). Windows replaces it without a "file in use" message.
- T16: Open a command prompt in that folder and run `TurboSkimmer.exe --version`. You see `0.2.0` (it can appear after the next prompt line).
- T16: Double-click the new `TurboSkimmer.exe`. The tray icon appears within a few seconds. No message about a setting that was changed to an allowed value appears.
- T16: Open Settings. Every value is the same as the values that you wrote down. **Fade the rest of each word** is off, and **Fade strength** is 40% and not available. Click Cancel.
- T16: Sign out of Windows and sign in again. The tray icon appears. In Task Manager, on the **Details** tab, right-click `TurboSkimmer.exe` and click **Properties**, then **Details**. **Product version** is 0.2.0.
- T16: Open Settings, turn on **Fade the rest of each word**, set **Fade strength** to 60% and click **Save**. Open a web page with text and press Ctrl+Alt+B. The bold starts keep the text colour, and the rest of each word is lighter on a light page (darker on a dark page). Press Esc.
- T16: Open the Agent Manager dashboard on a project page with a running log and a countdown. Press Ctrl+Alt+Shift+B. Within about 3 seconds, the still text gets bold starts with faded ends, and the countdown gets none. The bold text stays for 30 seconds.
- T16: Press Esc. Open `%AppData%\TurboSkimmer\errors.log` (Win+R, `notepad %AppData%\TurboSkimmer\errors.log`). The last line has `Live mode summary:` after the date and time, and ends with `the user stopped it.`. It has only numbers and times.
- T16: Open Settings, turn off **Fade the rest of each word** and click **Save**. Press Ctrl+Alt+B on the web page. Every letter has its original colour again.

## T17 Live mode switch, fast first live overlay
In each T17 item: if the first bold text takes longer than about 2 seconds, open `%AppData%\TurboSkimmer\errors.log` and copy the last line that has `Live mode summary:` after the date and time into your report. Its part "first frame after … ms" gives the time.
- T17: Switch on. Open a long web page with text and make sure that live mode is off (no check mark at **Live mode** in the tray menu). Press Ctrl+Alt+Shift+B. The bold text appears in about 1 second. **Live mode** in the tray menu has a check mark, and the tray icon tooltip says "Turbo Skimmer – live mode on". Scroll: the bold text follows the page.
- T17: Ctrl+Alt+B two times. With live mode on and the bold text visible, press Ctrl+Alt+B. The bold text closes, and **Live mode** still has its check mark. Press Ctrl+Alt+B again. The live bold text comes back in about 1 second, and it follows the page when you scroll.
- T17: Esc. With the live bold text visible, press Esc. The bold text closes, and live mode stays on. Press Ctrl+Alt+B: the live bold text comes back in about 1 second.
- T17: Clicks and typing. With the live bold text visible, click in the page, type in a text box and press Alt+Tab. The bold text stays and follows the screen.
- T17: Switch off. Press Ctrl+Alt+Shift+B. The bold text closes, the check mark goes away, and the tooltip shows the hotkey again. Press Ctrl+Alt+B: one still bold picture shows. A click or a scroll closes it, as before.
- T17: Tray item. Right-click the tray icon and click **Live mode**. The menu closes, and the bold text appears on the monitor with the taskbar in about 1 second. No bold copy of the menu words appears. Click **Live mode** again: the bold text closes, and the check mark goes away.
- T17: Restart with the switch on. Turn live mode on. Right-click the tray icon and click **Exit**. Start `TurboSkimmer.exe` again. No bold text appears by itself, **Live mode** has its check mark, and the tooltip says "live mode on". Press Ctrl+Alt+B: the live bold text appears in about 1 second.
- T17: Settings window. Open **Settings…**. The box **Live mode (keep the bold text up to date)** shows the switch. Clear it and click **Save**: the tray check mark goes away. Open Settings again, select the box and click **Cancel**: the switch stays off. Click **Restore defaults**: the box is cleared. Select the box and click **Save**: the check mark comes back, and no bold text appears until you press Ctrl+Alt+B.
- T17: Busy page. Open the Agent Manager dashboard with a running log and a countdown. With live mode on, press Ctrl+Alt+B. The first bold text appears in about 1 second and stays (T20). The countdown and the log can lose their bold text; the rest of the page keeps it. Only if the log covers more than a quarter of the screen can all the bold text disappear for a moment when new log lines come.
- T17: Two monitors (only if you have two). With live mode on, point at the second monitor and press Ctrl+Alt+B. The live bold text appears on the second monitor. Press Esc, point at the first monitor and press Ctrl+Alt+B: the bold text appears on the first monitor.

## T18 Release 0.2.1 (live mode switch)
Use `release-artifacts\TurboSkimmer-0.2.1-win-x64.zip`. Start with the older version (0.2.0 or 0.1.0) installed and running, with **Start with Windows** on. Two edge cases stay in 0.2.1, and T19 fixes them in 0.2.2: with live mode on and the hotkey used by another program, the tooltip shows "live mode on" and not "hotkey in use"; and Save in an open Settings window can undo a switch change from the hotkey or the tray. These items do not test them.
- T18: In the older version, open Settings and write down the values (hotkeys, bold ratio, font, fade, fade strength, OCR language, what to read, dim, dim strength). If the older version is 0.1.0, it has no fade settings: after the update they get their defaults (fade off, fade strength 40%), so write down these values. Close the window with Cancel.
- T18: Right-click the tray icon and click **Exit**. Extract the zip, and put the new `TurboSkimmer.exe` in place of the old one (click **Replace the file in the destination**). Windows replaces it without a "file in use" message.
- T18: Open a command prompt in that folder and run `TurboSkimmer.exe --version`. You see `0.2.1` (it can appear after the next prompt line).
- T18: Double-click the new `TurboSkimmer.exe`. The tray icon appears within a few seconds, and no bold text appears by itself. No message about a setting that was changed to an allowed value appears.
- T18: Open Settings. Every value is the same as the values that you wrote down. The new box **Live mode (keep the bold text up to date)** is cleared, and **Live mode** in the tray menu has no check mark. Click Cancel.
- T18: Sign out of Windows and sign in again. The tray icon appears. In Task Manager, on the **Details** tab, right-click `TurboSkimmer.exe` and click **Properties**, then **Details**. **Product version** is 0.2.1.
- T18: Open a long web page with text. Press Ctrl+Alt+Shift+B. The bold text appears in about 1 second. **Live mode** in the tray menu has a check mark, and the tooltip says "Turbo Skimmer – live mode on". Scroll: the bold text follows the page.
- T18: Press Esc. The bold text closes, and **Live mode** keeps its check mark. Press Ctrl+Alt+B. The live bold text comes back in about 1 second, and it follows the page when you scroll.
- T18: Press Esc. Open `%AppData%\TurboSkimmer\errors.log` (Win+R, `notepad %AppData%\TurboSkimmer\errors.log`). The last line has `Live mode summary:` after the date and time, then `first frame after` and a time in ms, and ends with `the user stopped it.`. It has only numbers and times.
- T18: Right-click the tray icon and click **Exit**. Start `TurboSkimmer.exe` again. No bold text appears by itself, and **Live mode** has its check mark. Press Ctrl+Alt+B: the live bold text appears in about 1 second. Press Esc.
- T18: Right-click the tray icon and click **Live mode**. The check mark goes away. Press Ctrl+Alt+B: one still bold picture shows. A click or a scroll closes it, as in the older version.

## T19 Live mode switch: tooltip and settings window
- T19: Hotkey in use with live mode on. Turn live mode on and exit Turbo Skimmer. In `%AppData%\TurboSkimmer\settings.json`, set `"hotkey": "Win+E"` and start Turbo Skimmer again. After the message about Win+E, point at the tray icon: the tooltip is "Turbo Skimmer – hotkey in use", not "live mode on". **Live mode** in the tray menu still has its check mark. Exit, set `"hotkey": "Ctrl+Alt+B"` again and start Turbo Skimmer: the tooltip is "Turbo Skimmer – live mode on".
- T19: Switch changed while Settings is open. Turn live mode off. Open **Settings…**: the box **Live mode (keep the bold text up to date)** is clear. Leave the window open, right-click the tray icon and click **Live mode**. The box in the settings window becomes selected. Click **Save** in the settings window. Right-click the tray icon: **Live mode** still has its check mark, and the live bold text stays.
- T19: The last change wins. With live mode off, open **Settings…** and select the box **Live mode**. Leave the window open. In the tray menu, click **Enabled** two times (off, then on): the box stays selected. Click the tray item **Live mode** (on): the box stays selected. Click the tray item **Live mode** again (off): the bold text closes, and the box becomes clear. Click **Save**: **Live mode** in the tray menu has no check mark.

## T20 Live mode: a small change hides only its words
In each T20 item: if the bold text disappears for a moment where the item says that it stays, press Esc, open `%AppData%\TurboSkimmer\errors.log` and copy the last line that has `Live mode summary:` after the date and time into your report. Its parts "first frame after … ms" and "first stable frame after … ms" give the times until the bold text appears and until it stays.
- T20: Countdown. Open the Agent Manager dashboard on a project page with a countdown ("resets in …") and pulsing dots. With live mode on, press Ctrl+Alt+B. The bold text appears in about 1 second and stays: it does not disappear and come back. In the first seconds, the countdown loses its bold text at each change and gets it back with the new number. After about 3 seconds, the countdown and the dots have no bold text, and the rest of the page keeps its bold text. Wait 30 seconds: the bold text stays. Press Esc and open errors.log: the last `Live mode summary:` line has the same time after "first frame after" and "first stable frame after", and both are under about 1500 ms.
- T20: Small animation. Open a web page with text and a small animation (for example a loading spinner or a small animated picture). With live mode on, press Ctrl+Alt+B. The bold text appears in about 1 second and stays. Only the words next to the animation can lose their bold text; all other words keep it.
- T20: Tooltip. With the live bold text visible on a page with text, point at a button or a link that shows a small tooltip. The rest of the bold text stays. Only the words under the tooltip lose their bold text, and the tooltip text gets bold starts in about a second. Move the mouse away: the words under the tooltip get their bold text back in about a second.
- T20: Scroll still hides at once. With the live bold text visible on a long page, scroll down with the mouse wheel. All the bold text disappears at once when the page moves, and the bold text comes back on the new text about a second after the page stops.

## T21 Release 0.2.2 (switch fixes, stable live overlay on busy pages)
Use `release-artifacts\TurboSkimmer-0.2.2-win-x64.zip`. Start with the older version (0.2.1, 0.2.0 or 0.1.0) installed and running, with **Start with Windows** on.
- T21: In the older version, open Settings and write down the values (hotkeys, bold ratio, font, fade, fade strength, OCR language, what to read, dim, dim strength). If the older version is 0.1.0, it has no fade settings: after the update they get their defaults (fade off, fade strength 40%), so write down these values. Also write down if **Live mode** in the tray menu has a check mark (0.2.0 and 0.1.0 have no switch: after the update, live mode is off). Close the window with Cancel.
- T21: Right-click the tray icon and click **Exit**. Extract the zip, and put the new `TurboSkimmer.exe` in place of the old one (click **Replace the file in the destination**). Windows replaces it without a "file in use" message.
- T21: Open a command prompt in that folder and run `TurboSkimmer.exe --version`. You see `0.2.2` (it can appear after the next prompt line).
- T21: Double-click the new `TurboSkimmer.exe`. The tray icon appears within a few seconds, and no bold text appears by itself. No message about a setting that was changed to an allowed value appears.
- T21: Open Settings. Every value is the same as the values that you wrote down. The box **Live mode (keep the bold text up to date)** and the check mark at **Live mode** in the tray menu are the same as before the update. Click Cancel.
- T21: Sign out of Windows and sign in again. The tray icon appears. In Task Manager, on the **Details** tab, right-click `TurboSkimmer.exe` and click **Properties**, then **Details**. **Product version** is 0.2.2.
- T21: Switch on. Make sure that live mode is off. Open a long web page with text. Press Ctrl+Alt+Shift+B. The bold text appears in about 1 second. **Live mode** in the tray menu has a check mark, and the tooltip says "Turbo Skimmer – live mode on". Press Esc: the bold text closes, and the check mark stays. Press Ctrl+Alt+B: the live bold text comes back in about 1 second, and it follows the page when you scroll.
- T21: Settings window follows the switch. Press Esc. Open **Settings…**: the box **Live mode (keep the bold text up to date)** is selected. Leave the window open, right-click the tray icon and click **Live mode**. The box becomes clear. Click **Save**. Right-click the tray icon: **Live mode** has no check mark.
- T21: Busy page. Open the Agent Manager dashboard on a project page with a running log, a countdown ("resets in …") and pulsing dots. Turn live mode on with Ctrl+Alt+Shift+B. The bold text appears in less than 1 second and stays: it does not disappear and come back. The countdown and the dots lose their bold text, and the rest of the page keeps it. Wait 30 seconds: the bold text stays. When new log lines come, the words of the log can lose their bold text for about a second. Only if the log covers more than a quarter of the screen can all the bold text disappear for a moment.
- T21: Summary line. Press Esc. Open `%AppData%\TurboSkimmer\errors.log` (Win+R, `notepad %AppData%\TurboSkimmer\errors.log`). The last line has `Live mode summary:` after the date and time, and ends with `the user stopped it.`. The time after `first frame after` is under 1000 ms, and `first stable frame after` has the same time. The number before `small changes` is more than 0. The line has only numbers and times. If one of these is not true, copy the line into your report.
- T21: Switch off. Press Ctrl+Alt+Shift+B. The check mark goes away, and the tooltip shows the hotkey again. Press Ctrl+Alt+B: one still bold picture shows. A click or a scroll closes it, as in the older version.

## T24 Two release zips: portable and requires .NET 10

- T24: Exit Turbo Skimmer. Extract the portable zip to its own folder and start `TurboSkimmer.exe`. The tray icon appears.
- T24: Exit Turbo Skimmer. On a PC with the .NET 10 Desktop Runtime x64, extract the requires-dotnet10 zip to another folder. Start `TurboSkimmer.exe`. The tray icon appears.
- T24: In each extracted folder, open a command prompt and run `TurboSkimmer.exe --version`. Both print the version in the zip name.
- T24: Only if a PC without the .NET 10 Desktop Runtime is available, start the requires-dotnet10 exe there. A Windows message says "You must install or update .NET to run this application." If no .NET installation is found, it says "You must install .NET Desktop Runtime to run this application." The tray icon does not appear. Install the .NET 10 Desktop Runtime x64 from the README link, then start the exe. The tray icon appears.
## T22 Privacy options and Windows crash reports

- T22: Start Turbo Skimmer. Press Win+R, type `regedit`, and press Enter. Paste `HKEY_CURRENT_USER\Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications` into the address bar and press Enter.
  The right pane shows `TurboSkimmer.exe`, type `REG_DWORD`, and data `0x00000001 (1)`.
- T22: Open Settings on a 1366x768 screen at 100% scale. Scroll to Privacy. Save, Cancel and Restore defaults stay visible.
- T22: Read the warning above the boxes. It says the options affect every program in your whole Windows account.
  It also says your screen and its text stay on this PC, with or without these extra options.
- T22: Open the README Privacy table. Press Win+R, type `regedit`, and press Enter.
  For each account option, enter `HKEY_CURRENT_USER\` followed by its table path in the Registry Editor address bar.
  Press Enter. Find each listed value in the right pane. Write down its name, type and data, or record "missing".
  Change each box separately in Turbo Skimmer Settings and save. In Registry Editor, press F5 at each path to refresh.
  Only that option's values change to the private values in the table.
  Reopen Settings. Each selected box has all its private values. No UAC prompt appears.
- T22: Change the same values with another privacy tool. Reopen Settings. The boxes show the current values.
  If only some typing and writing values are private, that box is clear.
- T22: Change a privacy box, then click Restore defaults. Its selection stays. Click Cancel. No Windows privacy value changes.
- T22: Select a box and save. Restart Turbo Skimmer, clear that box and save. Its original values and types return.
  Values that were missing are missing again. If no backup exists, clearing a box deletes its listed values.
- T22: Click Open Windows diagnostic settings. Windows opens Diagnostics & feedback. Read the hint about optional diagnostic data and administrator rights.
- T22: Exit Turbo Skimmer and run `TurboSkimmer.exe --uninstall` in a disposable account. The app exclusion disappears.
  The account privacy values stay. The console and message explain how to undo them.

## T23 Release 0.2.3 (privacy options)

Use `release-artifacts\TurboSkimmer-0.2.3-win-x64-portable.zip`.
Start with version 0.2.2 or older installed and running, with **Start with Windows** on.

- T23: In the older version, open Settings. Record the hotkeys, bold ratio, font, fade, fade strength,
  OCR language, what to read, dim and dim strength. Also record the **Live mode** check mark in the tray menu.
  Version 0.1.0 has no fade settings: expect fade off and fade strength 40% after the update.
  Versions 0.1.0 and 0.2.0 have no live mode switch: expect live mode off after the update. Click **Cancel**.
- T23: Right-click the tray icon and click **Exit**. Extract the portable zip.
  Replace the old `TurboSkimmer.exe` with the new file. If Windows asks, click **Replace the file in the destination**.
  Windows replaces it without a "file in use" message.
- T23: Open a command prompt in that folder. Run `TurboSkimmer.exe --version`.
  You see `0.2.3` (it can appear after the next prompt line).
- T23: Double-click the new `TurboSkimmer.exe`. The tray icon appears within a few seconds.
  No bold text appears by itself. No message about a setting changed to an allowed value appears.
- T23: Open Settings. The recorded values stay unchanged; settings absent from the older version have the defaults stated above.
  The live mode box and tray check mark agree. Click **Cancel**.
- T23: Sign out of Windows and sign in again. The tray icon appears.
  In Task Manager, open **Details**. Right-click `TurboSkimmer.exe` and select **Properties**, then **Details**.
  **Product version** is `0.2.3`.
- T23: Open Settings and scroll to Privacy. Compare the boxes with the account values in the README Privacy table.
  Use Registry Editor as described in T22. Each box is selected only when all its values match the table.
  On a PC without these account option values, all three boxes are clear. Click **Cancel**.
- T23: Exit Turbo Skimmer. On a PC with the .NET 10 Desktop Runtime x64, extract
  `release-artifacts\TurboSkimmer-0.2.3-win-x64-requires-dotnet10.zip` to another folder.
  Start its `TurboSkimmer.exe`. No message about .NET appears, and the tray icon appears.
  Exit Turbo Skimmer and run `TurboSkimmer.exe --version` from a command prompt in that folder. You see `0.2.3`.
  Start the portable `TurboSkimmer.exe` again: with **Start with Windows** on, the app sets the sign-in start
  to the exe that runs.

## T25 Privacy follow-ups: a damaged backup file

- T25: This test deletes the value of one account option. Press Win+R, type `regedit`, and press Enter. Go to
  `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Privacy`. Write down the data of
  `TailoredExperiencesWithDiagnosticDataEnabled`, or "missing". In Turbo Skimmer Settings, select
  **Do not let Windows use diagnostic data for tips and ads** and click **Save**. Open
  `%AppData%\TurboSkimmer\privacy-diagnostic-tips.json` in Notepad. Replace all its text with `this is not JSON`
  and save. Open Turbo Skimmer Settings again, clear that box and click **Save**. No error message appears, and
  the settings window closes. In Registry Editor, press F5. `TailoredExperiencesWithDiagnosticDataEnabled` is
  gone. The file `privacy-diagnostic-tips.json` is gone. The last line of `errors.log` has `diagnostic-tips` and
  `JsonException`, but not `this is not JSON`. Afterwards, set **Tailored experiences** in Windows Settings >
  Privacy & security > Diagnostics & feedback back to the value that you wrote down.

## T28 Bold whole syllables

Before these items, open Turbo Skimmer Settings and write down the **OCR language** and the **Bold ratio**.
Open Notepad, set the font size to 20 (Format > Font), and type this line:
`computer settings together another different beginning information`.

- T28: Open Turbo Skimmer Settings. Below the **Bold ratio** preview, the box **Bold whole syllables** is clear.
  Its hint names English and Dutch text, and the Dutch OCR language in Windows Settings > Time & language >
  Language & region. Set **OCR language** to an English language (or **Automatic (Windows language)** on an
  English Windows). No "Not available" line shows below the hint. Set **Bold ratio** to 50% and select
  **Bold whole syllables**. In the preview, **beco**mes, **anot**her and **rat**io change to **be**comes,
  **an**other and **ra**tio. Click **Cancel**. Open Settings again: the box is clear. Select the box and click
  **Restore defaults**: the box is clear again. Click **Cancel**.
- T28: English text, bold ratio 50%. In Settings, set **OCR language** to an English language (or
  **Automatic (Windows language)** on an English Windows). No "Not available" line shows below the hint. Set
  **Bold ratio** to 50%, clear **Bold whole syllables** and click **Save**. Click in Notepad and press Ctrl+Alt+B.
  The bold parts are **comp**uter **sett**ings **toge**ther **anot**her **diffe**rent **begin**ning
  **inform**ation. Press Esc. In Settings, select **Bold whole syllables** and click **Save**. Press Ctrl+Alt+B.
  The bold parts are **com**puter **set**tings **to**gether **an**other **differ**ent **begin**ning
  **infor**mation. Press Esc.
- T28: English text, bold ratio 40%. Do the item above again with **Bold ratio** at 40%. With the box clear, the
  bold parts are **comp**uter **sett**ings **toge**ther **ano**ther **diff**erent **begi**nning **infor**mation.
  With the box selected, they are **com**puter **set**tings **to**gether **an**other **dif**ferent **begin**ning
  **infor**mation.
- T28: Dutch text. If Windows has no Dutch language, add Dutch in Windows Settings > Time & language >
  Language & region. In Turbo Skimmer Settings, choose the Dutch item in **OCR language** (for example
  **Dutch (Netherlands)**). No "Not available" line shows. Set **Bold ratio** to 50% and select
  **Bold whole syllables**. The preview shows a Dutch sentence that starts with **Le**zen, with **letter**type
  near the end. Click **Save**. In Notepad, type this new line:
  `lettertype voorbeeld verhouding makkelijker belangrijk venster`. Press Ctrl+Alt+B. The bold parts on that line are **letter**type **voor**beeld
  **verhou**ding **makke**lijker **belang**rijk **ven**ster. Press Esc. In Settings, clear the box and click
  **Save**. Press Ctrl+Alt+B. The bold parts are **lette**rtype **voorb**eeld **verho**uding **makkel**ijker
  **belan**grijk **vens**ter. Press Esc.
- T28: An OCR language without syllable rules. In Settings, choose an **OCR language** that is not English or
  Dutch, for example German. If the list has none, add one (for example German) in Windows Settings >
  Time & language > Language & region, or skip this item. Below the hint, this line appears:
  "Not available for German (Germany): the normal bold ratio is used." (with the name of your language).
  Select **Bold whole syllables**: the preview does not change. Choose an English OCR language: the line
  disappears. Choose the other language again, keep the box selected, set **Bold ratio** to 50% and click
  **Save**. Press Ctrl+Alt+B on the English line in Notepad. The bold parts are the same as with the box clear:
  **comp**uter **sett**ings **toge**ther **anot**her. Press Esc.
- T28: Live mode. In Settings, choose an English OCR language, set **Bold ratio** to 50%, select
  **Bold whole syllables** and click **Save**. Click in Notepad and press Ctrl+Alt+Shift+B. In less than a
  second, the bold parts are **com**puter **set**tings **to**gether **an**other. Type a space and the word
  `remember` at the end of the English line. In about a second, the new word gets the bold part **remem**ber.
  Press Ctrl+Alt+Shift+B to turn live mode off. In Settings, clear **Bold whole syllables** and click **Save**.
  Press Ctrl+Alt+Shift+B.
  The bold parts are **comp**uter **sett**ings **toge**ther **anot**her **reme**mber. Press Ctrl+Alt+Shift+B to
  turn live mode off.
- T28: Afterwards, set **OCR language** and **Bold ratio** back to the values that you wrote down, and click
  **Save**.

## T29 Release 0.2.4

- T29: In Turbo Skimmer 0.2.3, write down your settings, including the hotkey and bold ratio.
  Exit Turbo Skimmer from the tray. Extract `TurboSkimmer-0.2.4-win-x64-portable.zip` and replace the old
  `TurboSkimmer.exe` with the new one. Start Turbo Skimmer and open Settings. Your settings match the values
  you wrote down. **Bold whole syllables** is off.
- T29: Open Command Prompt in the folder with the new exe. Run `TurboSkimmer.exe --version`.
  It prints `0.2.4`.
- T29: In Settings, choose an English **OCR language** and set **Bold ratio** to 50%.
  Select **Bold whole syllables** and click **Save**. In Notepad, type `computer settings`.
  Point at the text and press your overlay hotkey. You see **com**puter **set**tings. Press Esc.

## Final review (manager)
- Final: Set the display scale to 125% (Settings > System > Display > Scale). Open a web page with text and press Ctrl+Alt+B. The bold words cover the original words exactly, as at 100% and 150%. The automated self-test checks only 100% and 150%.
- Final: Open a long web page and press Ctrl+Alt+B. Read the "Last overlay" time in the tray icon tooltip. It is under 1000 ms (the automated tests allow up to 2000 ms, so that a busy PC does not fail them).
