# Turbo Skimmer

Turbo Skimmer makes text on your screen easier to skim. Press a hotkey, and Turbo Skimmer reads the words on
your screen with the text recognition (OCR) that is built into Windows. Then it draws every word again in the
same place, with the start of the word in **bold**. Your eyes jump faster from word to word.

Example. A normal sentence:

> Turbo Skimmer makes long pages faster to read.

The same sentence with Turbo Skimmer:

> **Tur**bo **Skim**mer **mak**es **lo**ng **pag**es **fas**ter **t**o **re**ad.

Turbo Skimmer works in every program: a web browser, a PDF reader, Word, a chat app, a game in a window. It
reads the pixels on the screen, so the program does not need to support it. Everything runs on your PC.
Turbo Skimmer uses no network and never saves a screenshot.

## Contents

- [What you need](#what-you-need)
- [Install and start](#install-and-start)
- [How to use it](#how-to-use-it)
- [Settings](#settings)
- [Privacy](#privacy)
- [Known limits](#known-limits)
- [Troubleshooting](#troubleshooting)
- [Uninstall](#uninstall)
- [Build from source](#build-from-source)
- [Credits](#credits)

## What you need

- Windows 11, or Windows 10 version 2004 or newer, 64-bit (x64).
  To see your version, press Win+R, type `winver` and press Enter.
- A text recognition (OCR) language for the language of your text. Most Windows languages include one, so
  you usually have it already. If not, see [No OCR language](#no-ocr-language).
- Choose the **portable** zip if you are not sure. It needs about 300 MB of free disk space.
  It includes .NET, so you do not need to install any extra software.
- The smaller **requires-dotnet10** zip needs the **.NET 10 Desktop Runtime x64**.
  Get it from [Microsoft](https://dotnet.microsoft.com/download/dotnet/10.0).
  Choose **.NET Desktop Runtime**, **Windows**, **x64**. The plain .NET Runtime does not include desktop support.

## Install and start

1. Download one zip for version 0.2.4:
   - `TurboSkimmer-0.2.4-win-x64-portable.zip`: choose this for use without an extra .NET installation.
   - `TurboSkimmer-0.2.4-win-x64-requires-dotnet10.zip`: choose this smaller download if you have the
     [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/10.0), or want to install it.
2. Right-click the zip file and click **Extract All**. Choose a folder that you keep, for example a new
   folder `Turbo Skimmer` in your Documents folder.
3. Open that folder and double-click `TurboSkimmer.exe`.
   - If Windows shows "Windows protected your PC", click **More info**, then **Run anyway**. Windows shows
     this message for programs that it does not know yet.
   - The first start can take a few seconds.
   - If the required runtime is missing, a Windows message says:
     "You must install or update .NET to run this application."
     If no .NET installation is found, it says "You must install .NET Desktop Runtime to run this application."
     Install the .NET 10 Desktop Runtime x64 from Microsoft, then start the exe again.
     You can also use the portable zip instead.
4. Find the Turbo Skimmer icon in the notification area of the taskbar, next to the clock: a white **B** on an
   indigo badge. If you do not see it, click the small arrow (**^**) next to the clock. To keep the icon
   visible, drag it from there to the taskbar.

No window opens. Turbo Skimmer waits in the tray until you press the hotkey. If you start it a second time,
a message tells you that it is already running.

To start Turbo Skimmer each time you sign in to Windows, turn on **Start with Windows** in the settings.

### Update to a new version

1. Right-click the tray icon and click **Exit**. Windows cannot replace `TurboSkimmer.exe` while it runs.
2. Choose the new portable zip, or the requires-dotnet10 zip if you have the .NET 10 Desktop Runtime x64.
   For version 0.2.4, these are `TurboSkimmer-0.2.4-win-x64-portable.zip` and
   `TurboSkimmer-0.2.4-win-x64-requires-dotnet10.zip`. You can change between the two builds at each update.
   Extract the zip file. Put the new `TurboSkimmer.exe` in place of the old one (click **Replace the
   file in the destination** if Windows asks).
3. Double-click the new `TurboSkimmer.exe`. To see the version, open a command prompt in that folder and
   run `TurboSkimmer.exe --version`.

Your settings stay: they are in `%AppData%\TurboSkimmer`, not next to the exe. New settings get their default
values. If **Start with Windows** is on, Turbo Skimmer updates the start-up entry each time it starts, so the
entry points to the new exe, also in another folder. The first start of the new version can take a few
seconds longer with the portable build: it unpacks its own helper files to `%TEMP%\.net\TurboSkimmer`.

## How to use it

### Bold words: Ctrl+Alt+B

1. Open a page with text, for example a web page or a document.
2. Press **Ctrl+Alt+B**.
3. In less than a second, every word on the monitor under your mouse pointer gets a bold start. The bold
   words cover the original words exactly, in the same size and colour. Numbers, and words whose colours
   Turbo Skimmer cannot read reliably, stay as they are.

The bold text is a still picture over your screen. The program below it continues to run.

Turn on **Bold whole syllables** in Settings to end each bold start at a syllable break, for example **com**puter
instead of **comp**uter. It works for English and Dutch text; for Dutch text, choose Dutch as the OCR language.

Turn on **Fade the rest of each word** in Settings to make each bold start stand out more.
**Fade strength** moves the remaining letters toward the page background colour, from 10% to 80% (default 40%).
The preview shows the effect. It works in normal and live mode, with screen dimming on or off.

The bold text closes at once when you do one of these:

- press **Esc**;
- click with the mouse (left or right);
- turn the mouse wheel;
- press any other key, for example a letter;
- switch to another window, for example with Alt+Tab;
- press **Ctrl+Alt+B** again.

Only Esc stays with Turbo Skimmer. A click, a scroll or a letter also goes to the program below, so it works
as usual: the click moves the text cursor, the page scrolls, and the letter appears.

If Turbo Skimmer finds no text, a message tells you: "Turbo Skimmer found no text to redraw on the screen."

### Live mode: Ctrl+Alt+Shift+B

Live mode keeps the bold text on the screen while you read, scroll and click. Live mode is a switch: it stays
on until you turn it off, also when you restart Turbo Skimmer.

- Press **Ctrl+Alt+Shift+B** to turn live mode on. You can also right-click the tray icon and click
  **Live mode**, or turn on **Live mode** in the settings. When you turn it on with the hotkey or the tray menu,
  the bold text appears at once, in less than a second.
- While live mode is on, **Ctrl+Alt+B** shows the bold text in live mode. Press **Ctrl+Alt+B** again or **Esc**
  to close the bold text. Live mode stays on, so the next **Ctrl+Alt+B** shows live bold text again.
- Turbo Skimmer then reads the screen again two times per second. When the page moves (for example when you
  scroll), the bold text disappears at once. When the page stops, the bold text comes back on the new text:
  in about a second after a short scroll, and in about 2 seconds after a long scroll.
- When only a small part of the page changes (for example a countdown, a new word in a text box or a small
  animation), the rest of the bold text stays on the screen. Only the words in the changed part lose their
  bold text at once, and they get it back with the new text in about a second.
- Parts of the screen that keep changing get no bold text, for example a video, an animation, a log that
  scrolls by itself, or a clock with seconds. The rest of the page keeps its bold text. When such a part is
  large (more than a quarter of the screen area), the first bold text can disappear for a moment and come back
  without that part.
- Clicks, typing and window switches work as usual and do not close the bold text.
- To turn live mode off, press **Ctrl+Alt+Shift+B** again, or click **Live mode** in the tray menu again. The
  bold text closes, and **Ctrl+Alt+B** shows one still picture again, as described above.

While live mode is on, the tray icon tooltip shows "Turbo Skimmer – live mode on" (unless the hotkey is in
use: then it shows "Turbo Skimmer – hotkey in use"), and **Live mode** in the tray menu has a check mark.
When Turbo Skimmer starts with live mode on, the bold text does not appear by itself: press **Ctrl+Alt+B**.

Live mode reads the monitor under the mouse pointer at the moment it starts (or only the active window, see
**What to read** in the settings). When you turn it on in the tray menu, the mouse pointer is on the monitor
with the taskbar. To read another monitor, press **Esc**, point at the other monitor and press **Ctrl+Alt+B**.

### Dim the rest of the screen

Turbo Skimmer can make the parts of the screen without text darker, so the text stands out. Turn on
**Dim parts without text** in the settings, and choose how dark with **Dim strength**.

### The tray menu

Right-click the tray icon to open the menu:

| Item | What it does |
|------|--------------|
| **Enabled** | When this has no check mark, the hotkeys do nothing. The icon turns grey. Click it again to turn Turbo Skimmer on. |
| **Live mode** | Turns live mode on or off (see [Live mode](#live-mode-ctrlaltshiftb)). A check mark shows that it is on. When you turn it on, the bold text appears at once. |
| **Settings…** | Opens the settings window. A double-click on the tray icon also opens it. |
| **Exit** | Closes Turbo Skimmer. The hotkeys stop working until you start it again. |

Point at the tray icon to see the hotkey. After the first use, the tooltip also shows the time of the last
overlay, for example "Last overlay: 640 ms".

### Screenshots

Screenshots and screen recordings show your screen without the bold text. Turbo Skimmer also never reads its
own bold text.

## Settings

Right-click the tray icon and click **Settings…**. Change what you want, then click **Save**. The changes work
at once; you do not need to restart Turbo Skimmer. **Cancel** (or Esc) closes the window without changes.
**Restore defaults** puts every setting back to its default value; click **Save** to keep them.

| Setting | What it does | Default |
|---------|--------------|---------|
| **Hotkey** | The key combination that shows the bold words. | Ctrl+Alt+B |
| **Live mode hotkey** | The key combination that turns live mode on and off. It must be different from the hotkey. | Ctrl+Alt+Shift+B |
| **Live mode (keep the bold text up to date)** | When this is on, the hotkey shows the bold text in live mode: it stays up to date while you scroll and read. Esc closes it, and live mode stays on for the next time. The live mode hotkey and the tray menu also turn it on and off. | Off |
| **Bold ratio** | How much of each word with 5 or more letters is bold, from 10% to 90%. Shorter words always get 1 bold letter (1 to 3 letters) or 2 bold letters (4 letters). The preview under the slider shows the result. | 50% |
| **Bold whole syllables** | The bold part of each word ends at a syllable break, as close as possible to the bold ratio: for example **com**puter and **set**tings instead of **comp**uter and **sett**ings. Works for English and Dutch text. Turbo Skimmer uses the rules of the OCR language that reads the text (for **Automatic**, the language that Windows chose). For Dutch text, add Dutch in Windows Settings > Time & language > Language & region, and choose **Dutch** as the **OCR language**. With other OCR languages, the normal bold ratio is used, and the settings window shows "Not available for" and the language name under the hint. The preview shows the result, with a Dutch sentence when the OCR language is Dutch. | Off |
| **Font** | The font of the redrawn words. | Segoe UI |
| **Fade the rest of each word** | Fades the part after each bold start toward the page background colour. Bold starts and leading punctuation keep their colour. | Off |
| **Fade strength** | How much the remaining letters fade, from 10% to 80%. Available when fading is on. | 40% |
| **OCR language** | The language of the text that you want to read. **Automatic (Windows language)** uses your Windows languages. The list shows only the languages that Windows can read. | Automatic |
| **What to read** | **The whole monitor under the mouse**, or **Only the active window** (the window that you use). A window is smaller, so it is also faster. | The whole monitor under the mouse |
| **Start with Windows** | Starts Turbo Skimmer when you sign in to Windows. | Off |
| **Dim parts without text** | Makes the parts of the screen without text darker, to help you focus. | Off |
| **Dim strength** | How dark the parts without text become, from 5% to 60%. | 25% |

### Change the hotkey

1. Open the settings.
2. Click in the **Hotkey** box.
3. Press the new combination. It must have Ctrl, Alt or Win, and one other key, for example Ctrl+Alt+R.
4. Click **Save**.

If another program already uses the combination, a red message appears under the box, and the old hotkey
continues to work. Choose another combination. Do the same for the **Live mode hotkey** box.

### The settings file

Turbo Skimmer keeps its settings in `%AppData%\TurboSkimmer\settings.json`. Use the settings window to change
them. One setting is only in this file: `liveIntervalMs`, the time between two reads in live mode, from 250 to
2000 milliseconds (default 500). To change it, exit Turbo Skimmer, edit the file with Notepad, and start
Turbo Skimmer again. If a value in the file is not valid, Turbo Skimmer uses an allowed value and tells you.

## Privacy

- Everything runs on your PC. Turbo Skimmer has no network code: it never sends anything to the internet.
  An automated test checks this.
- Turbo Skimmer keeps the screen pictures only in memory, and only while it needs them. It never saves a
  screenshot.
- It never saves or logs the text that it reads from your screen.
- It saves only these files, in `%AppData%\TurboSkimmer`:
  - `settings.json`: your settings;
  - `errors.log`: technical error details (for example an error code) and one summary line each time live
    mode stops (only numbers and times), never text from your screen;
  - `settings.json.bad`: only if `settings.json` was damaged, a copy of the damaged file, so that your old
    values are not lost.
  - `privacy-*.json`: the old Windows account values, including their types and missing values, for undoing
    privacy options. Each new selection replaces that option's backup. Clearing a box keeps the backup until
    the next selection or uninstall.
  - While it saves the settings, Turbo Skimmer writes a short-lived `.tmp` file next to `settings.json`.
    Privacy backups also use a short-lived `.tmp` file.
- **Start with Windows** adds the value `TurboSkimmer` to your Windows start-up list
  (`HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`).
- The first time that a portable version of Turbo Skimmer starts, it unpacks a few helper files (parts of Windows
  Presentation Foundation, no data) to `%TEMP%\.net\TurboSkimmer`.

At each normal start, Turbo Skimmer excludes `TurboSkimmer.exe` from Windows Error Reporting for your account.
A Windows crash dump can contain screen pixels or recognised text from memory. This exclusion is always on; it
has no checkbox. If Windows refuses the write, Turbo Skimmer logs the failure and continues. The diagnostic
commands `--version` and `--self-test` do not change Windows settings. `--uninstall` removes the exclusion.
Turbo Skimmer does not create local crash dumps.

The settings window has **Privacy (Windows settings for your account)** with three options:

- **Turn off Windows error reports for all programs**: Windows stops sending program error reports for your
  account.
- **Do not let Windows use diagnostic data for tips and ads**: Windows stops using diagnostic data for
  personalised suggestions.
- **Do not send what I type and write to Microsoft**: Windows stops collecting typing, handwriting and contact
  data for input personalisation. This can reduce personalised word suggestions and handwriting recognition.

**These options change Windows settings for your whole Windows account on this PC, not only for Turbo Skimmer.**
They apply to every program that you use in this account. Turbo Skimmer itself never sends anything: your
screen and its text always stay on this PC, with or without these options. The options are an extra safety
step.

Each checkbox shows the current Windows values, including changes made by another tool. It is selected only
when all its values match the table below. **Save** writes only changed boxes. **Cancel** writes nothing.
**Restore defaults** leaves the privacy boxes unchanged. Before applying a selection, Turbo Skimmer saves the
old values in `%AppData%\TurboSkimmer`. To undo an option, clear its box and click **Save**. This restores the
saved values, including their original types. If no backup exists, it deletes the listed values and lets
Windows use its defaults. A damaged backup file counts as no backup: Turbo Skimmer deletes the listed values
and the damaged file, and writes one line in `errors.log`. A failed save leaves the window open with an error.
A registry transaction prevents partly applied options.

All paths below are under `HKEY_CURRENT_USER` (HKCU). All private values are `REG_DWORD`. Turbo Skimmer does
not write HKLM, stop services, request administrator rights or show a UAC prompt.

| Rule or option | Key path under HKCU | Value name | Private value |
|---|---|---|---|
| Always-on crash exclusion | `Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications` | `TurboSkimmer.exe` | `1` |
| Error reports for all programs | `Software\Microsoft\Windows\Windows Error Reporting` | `Disabled` | `1` |
| Diagnostic tips and ads | `Software\Microsoft\Windows\CurrentVersion\Privacy` | `TailoredExperiencesWithDiagnosticDataEnabled` | `0` |
| Typing and writing | `Software\Microsoft\Input\TIPC` | `Enabled` | `0` |
| Typing and writing | `Software\Microsoft\InputPersonalization` | `RestrictImplicitInkCollection` | `1` |
| Typing and writing | `Software\Microsoft\InputPersonalization` | `RestrictImplicitTextCollection` | `1` |
| Typing and writing | `Software\Microsoft\InputPersonalization\TrainedDataStore` | `HarvestContacts` | `0` |

**Open Windows diagnostic settings** opens `ms-settings:privacy-feedback`. Optional diagnostic data is a
setting for the whole PC and needs administrator rights, so Turbo Skimmer does not change it. Turn off
**Send optional diagnostic data** on that page. Privacy tools such as
[O&O ShutUp10++](https://www.oo-software.com/en/shutup10) and
[Win11Debloat](https://github.com/Raphire/Win11Debloat) also offer these Windows privacy settings. Their
changes can cover more settings and use different scopes. You do not need either tool for Turbo Skimmer.

Sources for the registry values:

- Microsoft documents `Disabled = 1` under HKCU in
  [WER Settings](https://learn.microsoft.com/en-us/windows/win32/wer/wer-settings). That page lists
  `ExcludedApplications` as `REG_SZ`. But Windows' own function
  [WerAddExcludedApplication](https://learn.microsoft.com/en-us/windows/win32/api/werapi/nf-werapi-weraddexcludedapplication)
  writes the program name as `REG_DWORD` 1 (tested on Windows 11, build 26200). Turbo Skimmer writes the same
  value. With `FALSE`, that function uses HKCU. Its page does not document the stored value type.
- Microsoft's
  [VDI configuration guide](https://learn.microsoft.com/en-us/windows-server/remote/remote-desktop-services/remote-desktop-services-vdi-optimize-configuration)
  links to the
  [VDOT default-user settings](https://github.com/The-Virtual-Desktop-Team/Virtual-Desktop-Optimization-Tool/blob/main/2009/ConfigurationFiles/DefaultUserSettings.json).
  These list `RestrictImplicitInkCollection = 1`, `RestrictImplicitTextCollection = 1` and
  `HarvestContacts = 0` as DWORDs. VDOT loads a user hive at a temporary mount; Turbo Skimmer uses only the
  current user's HKCU.
- The exact `TailoredExperiencesWithDiagnosticDataEnabled` and `TIPC\Enabled` mappings could not be confirmed
  in Microsoft product documentation. Turbo Skimmer writes both values as `REG_DWORD` 0 (see the table above).
  Microsoft's
  [diagnostic data guide](https://learn.microsoft.com/en-us/windows/privacy/configure-windows-diagnostic-data-in-your-organization)
  describes the related diagnostic-data features, but does not establish these two registry mappings.

## Known limits

- **Games in exclusive full screen.** Windows cannot capture a game in exclusive full-screen mode: Turbo
  Skimmer sees a black screen there. In the game settings, choose **borderless window** (or "windowed full
  screen").
- **Programs that run as administrator.** When a program that runs as administrator is in front, Windows
  does not let Turbo Skimmer see your keys and clicks in that program. The hotkey, Esc and clicks in that
  program can then do nothing. Click the taskbar or a window of another program, then use Turbo Skimmer as
  usual. This is a Windows safety rule.
- **Rotated text.** Turbo Skimmer reads only horizontal text. It does not redraw vertical, rotated or
  strongly slanted text.
- **Protected windows.** Some programs block screen capture (for example some video players and password
  managers). Turbo Skimmer finds no text in them.
- **Small or blurry text.** Very small, blurry or decorative text can be missed or read wrong.
- **One monitor at a time.** The hotkey reads only the monitor under the mouse pointer (or only the active
  window).
- **Live mode and areas that change now and then.** When a small part of the page changes now and then (for
  example new lines in a small log every few seconds), only the words in that part lose their bold text for a
  moment, and they come back with the new text. When a large area (more than a quarter of the capture area)
  changes, for example a large slide show, all the bold text disappears for a moment at each change. Areas
  that change faster (a video) and small areas that change each second (a clock) get no bold text, and the
  rest of the page keeps its bold text.
- **Live mode and small changes.** If a small area changes back and forth quickly (a tooltip shown twice, a
  Play/Pause button), live mode can show old words there until the next change. To read the screen again,
  press Ctrl+Alt+Shift+B two times (stop and start live mode).
- **Bold whole syllables.** The syllable breaks come from hyphenation rules for English and Dutch. In some
  words, a hyphenation break is not where you hear the syllable break. Turbo Skimmer uses the rules of the OCR
  language: with an English OCR language, Dutch words get the English rules. For Dutch text, choose Dutch as
  the **OCR language**. Other languages keep the normal bold ratio.
- **Windows text recognition.** Microsoft supports the Windows text recognition only for apps with a package
  identity (apps from an installer package or the Store). Turbo Skimmer is a single exe without a package,
  and the text recognition works on Windows 10 and 11 today. A later Windows update can block this. Then
  Turbo Skimmer shows "Windows text recognition is not available", and a new version of Turbo Skimmer with a
  package is necessary.

## Troubleshooting

### The hotkey is in use

If another program already uses the hotkey, Turbo Skimmer shows a message, for example: "Ctrl+Alt+B is
already used by another program, so Turbo Skimmer can't use it." The tray icon tooltip then shows "Turbo
Skimmer – hotkey in use".

1. Right-click the tray icon and click **Settings…**.
2. Choose another hotkey (see [Change the hotkey](#change-the-hotkey)) and click **Save**.

### No OCR language

If Windows has no text recognition for your language, Turbo Skimmer shows a message: "Turbo Skimmer cannot
read text, because Windows has no text recognition (OCR) language." To add a language:

1. Open Windows **Settings** > **Time & language** > **Language & region**.
2. Click **Add a language**, choose the language of your text, and install it. Make sure that its language
   features are installed too.
3. Exit Turbo Skimmer and start it again.

Or add only the text recognition for a language with PowerShell. Right-click **Start**, click **Terminal
(Admin)** or **Windows PowerShell (Admin)**, and run this command. Replace `en-US` with your language:

```
Add-WindowsCapability -Online -Name Language.OCR~~~en-US~0.0.1.0
```

To see which text recognition languages you have, run this command in the same window:
`Get-WindowsCapability -Online -Name Language.OCR* | Where-Object State -eq Installed`.

If you chose a language in the **OCR language** setting that Windows does not have, Turbo Skimmer tells you
which language to add. You can also choose **Automatic (Windows language)**.

### The bold text is slow to appear

Normally the bold text appears in less than a second. The first time after Turbo Skimmer starts, it can take
a little longer. The tray icon tooltip shows the time of the last overlay.

- Choose **Only the active window** in the settings: a smaller area is faster to read.
- A very large monitor (for example 4K) with a lot of text takes longer.
- Close programs that use a lot of processor power, for example a game or a video export.
- Test the speed. Open a command prompt in the folder with `TurboSkimmer.exe` (in File Explorer, click the
  address bar, type `cmd` and press Enter). Then run:

  ```
  start /wait TurboSkimmer.exe --self-test --report "%TEMP%\turbo-skimmer-self-test.txt"
  notepad "%TEMP%\turbo-skimmer-self-test.txt"
  ```

  The report shows a "Speed" line for a page with a lot of text on a 2560x1440 screen. The total is under
  2000 ms on a normal PC. The last line is `Result: PASS`. Delete the file afterwards.

### Live mode does not show the bold text

Live mode leaves out the parts of the screen that keep changing (see [Live mode](#live-mode-ctrlaltshiftb)).
If the page has still text and live mode still shows no bold text, or the bold text does not stay:

1. Start live mode on that page. Wait about 10 seconds, then press **Esc** to close the bold text.
2. Press Win+R, type `notepad %AppData%\TurboSkimmer\errors.log` and press Enter.
3. Find the last line that has `Live mode summary:` after the date and time. Copy this line and send it with
   your problem report.

Each time live mode stops, it writes one such line. The line tells how often live mode read the screen, how
often the screen changed, how often live mode showed the bold text, and how long the first bold text took to
appear ("first frame") and to stay on the screen ("first stable frame"). The line has only numbers and times.
It never contains text from your screen.

### Other messages

- "Turbo Skimmer is already running. Find it in the tray, next to the clock." Turbo Skimmer already runs.
  Look for the icon next to the clock.
- A message about a setting that was changed to an allowed value: a value in `settings.json` was not valid.
  Open the settings, check the values and click **Save**.
- A message that says "The details are in errors.log": the file `%AppData%\TurboSkimmer\errors.log` has
  technical details. It never contains text from your screen.

## Uninstall

The easy way:

1. Right-click the tray icon and click **Exit**.
2. Open a command prompt in the folder with `TurboSkimmer.exe` (in File Explorer, click the address bar, type
   `cmd` and press Enter).
3. Run `TurboSkimmer.exe --uninstall`. A message confirms removal of its settings, start-with-Windows entry
   and crash report exclusion.
4. Delete `TurboSkimmer.exe` (and its folder, if you made one).

Uninstall prints: "The Windows privacy options stay. You can change them in Windows Settings, or clear the
boxes in Turbo Skimmer before uninstalling." To restore the saved account values, clear the privacy boxes and
save **before** uninstalling. Uninstall deletes their backup files.

By hand:

1. Open the settings, turn off **Start with Windows**, and click **Save**.
2. Right-click the tray icon and click **Exit**.
3. Delete the folder `%AppData%\TurboSkimmer` (type `%AppData%` in the File Explorer address bar to open it).
4. Delete `TurboSkimmer.exe`.

A manual uninstall leaves the crash report exclusion. To remove it, use `--uninstall` before deleting the exe,
or delete only `TurboSkimmer.exe` from the `ExcludedApplications` key in the Privacy table.

You can also delete the folder `%TEMP%\.net\TurboSkimmer`. It has the helper files that Turbo Skimmer unpacks
when it starts for the first time. Windows can also delete it when it cleans temporary files.

## Build from source

You need Windows 10 or 11, the [.NET SDK 10](https://dotnet.microsoft.com/download) (10.0.100 or newer) and
Git Bash (from Git for Windows).

Build the solution and run every automated test:

```
bash scripts/ci/check.sh
```

The check stops with an error and a non-zero exit code when something fails. To run the same check as the
build server (Linux, offline, needs Docker): `bash scripts/ci/check-in-docker.sh`.

Make both release zips (from cmd or PowerShell in the repository folder):

```
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release\package.ps1
```

The script runs both test projects and publishes two single-file builds from the same source and version.
It checks each build's runtime mode, `--version`, and `--self-test`. Each zip contains only `TurboSkimmer.exe`
and this README. Files appear in `release-artifacts\`:

- `TurboSkimmer-0.2.4-win-x64-portable.zip`
- `TurboSkimmer-0.2.4-win-x64-requires-dotnet10.zip`
- `TurboSkimmer-0.2.4-portable-self-test.txt`
- `TurboSkimmer-0.2.4-requires-dotnet10-self-test.txt`

The version comes from `Directory.Build.props` (now 0.2.4). The script removes old artifacts for that version,
including the old zip name without a build type. Both reports must end with `Result: PASS`.
Any failed check stops the script with exit code 1. The first run needs the internet for Windows runtime packages.
The build PC needs the .NET 10 Desktop Runtime x64 to check the requires-dotnet10 build.
The script prints exe and zip sizes, plus medians from three self-test processes per build.
Each process uses a fresh extraction folder. The OS file cache is not cleared.
The first pipeline time is OCR, layout and rendering of the first synthetic page, after the self-test's OCR warm-up.
The Speed total measures the later, warm 2560x1440 pipeline. Neither measurement includes capture or a visible overlay.

Check release-script failure handling: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release\package.Tests.ps1`.

Run from source: `dotnet run --project src/TurboSkimmer.App`.

Command-line options of `TurboSkimmer.exe`:

| Option | What it does |
|--------|--------------|
| (none) | Starts Turbo Skimmer in the tray. |
| `--version` | Prints the version and ends. |
| `--self-test [--report <file>]` | Tests the full overlay pipeline on test pages, without a window and without a screen capture. Prints a report (and writes it to the file). Exit code 0: pass, 1: fail, 2: no OCR language. |
| `--uninstall` | Removes the settings folder and the start-with-Windows entry. Exit Turbo Skimmer first. |
| `--autostart` | Used by **Start with Windows**: a normal start, but without a message when Turbo Skimmer already runs. |

The rules for developers are in `AGENTS.md`, and the plan is in `docs/PLAN.md`.

## Credits

Turbo Skimmer contains two hyphenation pattern files from the hyph-utf8 package (https://www.hyphenation.org/tex).
They let Turbo Skimmer find the syllables of English and Dutch words. Both files are inside `TurboSkimmer.exe`,
unchanged. Their licences ask for these notices.

**Hyphenation patterns for American English** (`hyph-en-us.tex`, version 2005-05-30, by Gerard D.C. Kuiken):

```text
Copyright (C) 1990, 2004, 2005 Gerard D.C. Kuiken

Copying and distribution of this file, with or without modification,
are permitted in any medium without royalty provided the copyright
notice and this notice are preserved.
```

**Hyphenation patterns for Dutch** (`hyph-nl.tex`, version 1.1, by Piet Tutelaers), under the MIT licence:

```text
Copyright (C) 1996 Piet Tutelaers

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
