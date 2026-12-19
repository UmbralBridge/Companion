# Companion WinUI 3 preview

This standalone x64 Windows project is outside the shipping solution. It uses the original Companion icons and the Windows App SDK runtime from NuGet. The WinForms build, installer and update channel are unchanged.

From this directory on Windows with the .NET SDK pinned in global.json and the .NET 10 Desktop Runtime installed:

```powershell
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet run -c Release --no-build
```

## Stage 2: preferences and local rules

Settings are saved only to `%LOCALAPPDATA%\UmbralBridge\WinUI-Preview\preferences.v1.dat` using Windows DPAPI for the current user. Save writes the validated draft via a temporary file. If the profile cannot be read, saving is disabled to avoid replacing it. Close the preview and move the file aside to start a new profile.

The theme follows Windows until overridden. The language selector uses Companion's seven embedded packs. Navigation, settings and rule labels use the selected pack after saving. Preview-only messages are Spanish or English. The idle interval accepts 1–240 whole minutes. The keep-awake switch resets on close.

Privacy and local rules edits are staged with Apply, then persisted with Save. Four slots use the existing Companion rule model. Startup and beta choices are saved as preferences only.

## Stage 3: private Home Assistant session

Use the Connection tab with a trusted HTTPS Home Assistant origin. Review and save privacy preferences first. Use a fresh code from the UmbralBridge card. The WinUI preview has its own pairing and does not import the installed client's credentials. A new pairing can register a separate session in Home Assistant.

Connect starts the shared Companion WebSocket client. While connected, the same Windows activity, media, rule reporting and remote controls as the private client are active, including workstation locking. Disconnect or close the window to stop. Transient network failures can trigger retries. Launching the app does not initiate a connection.

Remember is opt-in. The credential is protected with current-user DPAPI and bound to the server under `HKCU\\Software\\UmbralBridge\\WinUI3\\Preview`. To change a remembered server, disconnect and forget the local pairing. Revoke access separately on the Home Assistant card.

The WinUI project links the shared client and desktop metrics sources directly. The native monitor notification window still requires Windows Forms runtime support.

## Smoke test

Run `dotnet run -c Release --no-build -- --check-ui` on an interactive Windows desktop. This checks navigation, minute bounds, draft changes, theme switching and saving. It also checks rendering at the monitor scale, horizontal bounds with the pane collapsed, maximized and restored layouts, and a fixed Save button while scrolling at the 540 × 420 logical minimum. It also tests rule validation, cancellation, privacy filtering, language changes, invalid writes and reopening a second window with a separate temporary profile. It checks input validation and writes seven PNGs of the XAML content to a new temporary directory, then closes. The system caption buttons are drawn outside this content. A nonzero exit code indicates failure.

For the WSS integration check, run `dotnet run -c Debug -- --check-ui` with the .NET 10 ASP.NET Core runtime installed. The Debug-only fixture runs on loopback with a short-lived certificate pinned for that test instance. It uses synthetic pairing data, a unique test registry path and disabled title sharing. It checks reporting, endpoint binding, disconnect, resume, forget and a transient connection. This does not exercise a live Home Assistant instance.
