# Private access (preview)

Start HASS.Agent normally. The private desktop is the only connection mode. Existing shortcuts with `--private` still work. Upgrade both projects together. Remove the legacy Windows service before upgrading and stop any other publisher that exposes the same PC. Existing Home Assistant history and retained MQTT messages are unaffected.

1. Enter your Home Assistant HTTPS origin, including the port if needed. Windows must trust its certificate.
2. Sign in to Home Assistant with your usual account. Choose **Pair a PC** on your private card and enter your own one-time code within two minutes. No account token is needed.
3. Select **Save and connect on startup** to keep this pairing and connect. Without saving, the credential lasts only for this session. Unpair the old entry before pairing again. A new pairing creates a new device ID, so check your automation references.
4. Upgrade the integration first. Version 10.15.0-beta.1 does not support this device protocol. When migrating, unpair the old PC and revoke its old token in Home Assistant. Windows ignores legacy tokens and deletes the old profile when saving the new connection.

## Starting with Windows

**Start automatically on login** registers the current executable for this Windows user. **Save and connect on startup** controls whether the client can connect without a prompt. With both options enabled, a login launch starts in the notification area. Older startup entries without the login argument open the window until you toggle the startup setting off and on.

Minimize to hide the window. Double-click the tray icon or choose **Open** to restore it. Closing the window or selecting **Exit** ends the session. The private client runs only while that Windows user is signed in.

If a saved connection cannot reach Home Assistant at login, the client retries after 2, 4, 8, 16 and then 30 seconds between attempts. **Disconnect** cancels the wait. The client stops on an authentication error or an interrupted credential exchange and shows the window for review. Initial manual pairing attempts are never replayed.

## Saved connections and preferences

Remembering a connection is optional and off by default. After successful pairing, Windows DPAPI protects the server address and device credential for the current Windows account. The client stores one connection under the user's private registry key. A saved credential is bound to the original HTTPS host and port. The client never saves the pairing code.

Opening the app with a saved connection starts a connection attempt. Disconnect stops the current session. To prevent future automatic connections, disconnect and select **Forget saved connection** or clear the remember checkbox. This removes the saved credential locally. To revoke the device credential and remove all grants, unpair on the owner’s card. Processes running as the same Windows user may be able to decrypt the credential.

The language, idle threshold and music setting persist per Windows account. The manual hold resets when the app closes. No private preference or credential is copied to the shared agent configuration.

The local identifier is a random value stored under LocalAppData, protected with Windows DPAPI for the current user and bound to their SID, machine name and server URL. Switching accounts or changing the URL can require pairing again. Use one dedicated account per PC.

The owner can delegate window and media titles, play/pause and screen lock separately. A lock or failed session check stops sharing titles. The client checks every two seconds. It attempts to reconnect after a network interruption. The optional shared sensor exposes coarse activity and power states to Home Assistant users. The private tray menu only opens or exits the app. The service, MQTT, local HTTP server and remote update commands are disabled.

## Installing a stable update

The app checks the fork at startup and every 12 hours. Select **Check for updates** to refresh manually. When a newer compatible installer is available, select **Download**. You can cancel the transfer. After the app verifies the signed manifest and installer, confirm the version at the PC to open the Windows setup wizard. Declining discards the download. The app closes when the wizard starts.

If the build lacks a trusted public key or Windows cannot verify ML-DSA-87, installation stays blocked. See [Windows release signing](../../FORK_SIGNING.md) for the first trusted installation.

The server is trusted. This is not end-to-end encrypted. Use an isolated Home Assistant test instance and avoid debug logging of WebSocket messages.
