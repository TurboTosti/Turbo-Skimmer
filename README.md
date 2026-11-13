# Turbo Skimmer

Turbo Skimmer is a small Windows 11 tray app that makes text easier to skim. Press a hotkey (Ctrl+Alt+B by
default) and it reads the words on the screen under your mouse with the built-in Windows text recognition.
Then it draws every word again in the same place, with the first part of the word in **bold**, so your eyes
jump faster from word to word. It works in every app, because it works on the pixels on the screen.
Everything runs on your PC: no network, no screenshots saved.

## Build and test

You need Windows, the .NET SDK 10 (10.0.100 or newer) and Git Bash.

```
bash scripts/ci/check.sh
```

This one command builds the whole solution and runs every automated test. It stops with an error when
something fails.

To run the same check as Agent Manager (Linux, offline, needs Docker):

```
bash scripts/ci/check-in-docker.sh
```

Run the app from source: `dotnet run --project src/TurboSkimmer.App`.
Show the version: `TurboSkimmer.exe --version`.
