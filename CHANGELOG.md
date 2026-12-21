# UmbralBridge Companion

## 1.0.0

- The Connection page identifies the personal session and explains how to check physical PC status separately in Home Assistant.
- Includes the Windows power service, WinUI 3 desktop client, tray controls and optional VLC adapter.
- Install over RC.1 to retain settings and pairings. From beta.5 or earlier, download and run the installer manually. VLC grants last only for the running session.
- Added illustrated setup guides in [English](docs/manual.md) and [Spanish](docs/manual.es.md).

## 1.0.0-rc.1

- Release unused VLC slots when a player exits. Keep bindings during pauses and temporary HTTP failures.
- Distinguish closed ports, rejected passwords and timeouts. Ignore delayed driver activity from sessions already reported by VLC.
- Offer release candidates on the optional beta and RC update channel.

Upgrading from beta.5 or earlier requires downloading and running the signed-off setup manually. Keep your existing installation and Home Assistant pairing. VLC HTTP bindings are session-only and must be reconnected after restarting Companion. Use Integration 1.0.0-rc.1 for the updated dashboard.

## 1.0.0-beta.5

- Manage official VLC and compatible community modules in WinUI 3. Connect local VLC instances with separate read or control permissions.
- Move monitor power events, login policy, background update checks and session shutdown handling out of the retired desktop forms. Existing Home Assistant profiles keep their storage locations.

## 1.0.0-beta.4

Open **UmbralBridge** from Start or run the top-level `UmbralBridge.exe` with the complete WinUI folder present. Closing the window keeps Companion running in the notification area. Use the tray menu to exit. Existing private credentials and preferences carry over. If you used both beta 3 clients, disconnect and select the separate preview profile under Connection to use that pairing. Login startup, signed updates and physical PC setup now use the WinUI desktop client.

## 1.0.0-beta.3

Open **UmbralBridge WinUI 3** from Start or run `WinUI/UmbralBridge.WinUI.exe` in the ZIP. Use a new pairing code and review privacy settings first. WinUI has separate credentials and disconnects on close. The existing tray client remains available for automatic startup and updates. Disconnect it before testing to avoid duplicate sessions.

## 1.0.0-beta.2

- New light and dark Companion settings, pairing and privacy screens.
- Detect concurrent media sessions and control individual players or eligible groups from Integration beta.2. Experimental adapters are excluded.
- Offer the physical PC service by default on a clean interactive install. Check your setup selection before proceeding.

## 1.0.0-beta.1

- First independent preview with separate physical PC and personal session pairing. Requires a clean installation. Previous release notes remain in Git history.
