<picture>
  <source media="(prefers-color-scheme: dark)" srcset="branding/dark.svg">
  <img alt="UmbralBridge" src="branding/light.svg" width="380">
</picture>

# UmbralBridge Companion

Windows power status and private desktop sessions for Home Assistant. Version 1.0.0.

[Illustrated user guide](docs/manual.md) · [Manual ilustrado en español](docs/manual.es.md)

Open **UmbralBridge** from Start or run the top-level `UmbralBridge.exe` with the complete WinUI folder present. Closing the window keeps Companion running in the notification area. Use the tray menu to exit. Existing private credentials and preferences carry over. If you used both beta 3 clients, disconnect and select the separate preview profile under Connection to use that pairing.

Install the matching Home Assistant integration first. On a fresh interactive Windows installation, the optional power service is selected by default. Under Administration in the dashboard card, generate a physical PC code when the installer opens the pairing wizard. If you cancel, run Setup again and select the power service under Physical PC. Updates leave existing pairings in place unless you choose to replace them. Pair each personal session separately in the app if desired.

## Media adapters

Open **Adapters** in the [WinUI desktop](src/UmbralBridge.WinUI/README.md) to manage local modules and connect up to four VLC instances. The SDK, worker and official VLC module live in the separate UmbralBridge/Adapters repository.

## Migrating from HASS.Agent

Back up Home Assistant and record your current automations before switching. UmbralBridge uses new credentials and settings. Pair again and check sensor references before retiring the previous installation. Home Assistant remains a trusted server.

## Media playback on develop

The desktop app tracks up to 16 sessions in the private card. Windows media sessions can offer individual and group controls. GPU detection identifies the foreground video process and can keep tracking it in the background. Its toggle requires focus. Optional sustained audio detection can identify VLC and foobar2000 without enabling control. A process may host several streams that Windows cannot distinguish.

To add a player API, implement IMediaProvider in PrivateAccess and register it in MediaPipeline. Use stable opaque session IDs, skip sources already represented, clear state on lock and supply SetPlaying only for explicit, identity-bound play and pause. Revalidate the target and state at execution. Never send a global media key. Group pauses accumulate until the sessions resume or disappear, the desktop locks or the connection resets.

### Local media tests

Use an unlocked Windows test desktop with VLC and foobar2000 closed. Run the following in PowerShell from the Companion repository. The first command needs FFmpeg on PATH or the -FFmpeg path option. The samples last three minutes and include a soft tone. The runner creates a foobar2000 playlist and opens a silent foreground video. Leave focus on VLC. Remove the temporary playlist and close the players afterwards.

    ./tools/New-Media.ps1
    ./tools/Test-Media.ps1 -Mode both -Control

Use -Mode video or -Mode music for single-player detection. Use -ObserveOnly to skip launching players. Omit -Control for detection only. Control tests require the exact fixture title and explicit Windows controls. The test process enables audio detection locally and does not connect to Home Assistant. Use -Foobar and -VLC for custom installation paths.

## Credits

Derived from [HASS.Agent.NET10](https://github.com/v1k70rk4/HASS.Agent.NET10) and the [private access fork](https://github.com/genio720/HASS.Agent.NET10). See [MIT license](LICENSE).
