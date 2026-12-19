# Companion WinUI 3 preview

This standalone x64 Windows project is outside the shipping solution. It uses the original Companion icons and the Windows App SDK runtime from NuGet. The WinForms build, installer and update channel are unchanged.

From this directory on Windows with the .NET SDK pinned in global.json and the .NET 10 runtime installed:

```powershell
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet run -c Release --no-build
```

## Stage 2: preferences and local rules

Settings are saved only to `%LOCALAPPDATA%\UmbralBridge\WinUI-Preview\preferences.v1.dat` using Windows DPAPI for the current user. Save writes the validated draft via a temporary file. If the profile cannot be read, saving is disabled to avoid replacing it. Close the preview and move the file aside to start a new profile.

The theme follows Windows until overridden. The language selector uses Companion's seven embedded packs. Navigation, settings and rule labels use the selected pack after saving. Preview-only messages are Spanish or English. The idle interval accepts 1–240 whole minutes. The keep-awake switch resets on close.

Privacy and local rules edits are staged with Apply, then persisted with Save. Four slots use the existing Companion rule model. This isolated preview does not monitor processes, enforce power settings, access the installed profile, register startup, pair with Home Assistant, or install updates. Startup and beta choices are saved as preferences only.

## Smoke test

Run `dotnet run -c Release --no-build -- --check-ui` on an interactive Windows desktop. This checks navigation, minute bounds, draft changes, theme switching and saving. It also checks rendering at the monitor scale, horizontal bounds with the pane collapsed, maximized and restored layouts, and a fixed Save button while scrolling at the 540 × 420 logical minimum. It also tests rule validation, cancellation, privacy filtering, language changes, invalid writes and reopening a second window with a separate temporary profile. It writes six PNGs of the XAML content to a new temporary directory, then closes. The system caption buttons are drawn outside this content. A nonzero exit code indicates failure.
