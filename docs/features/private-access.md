# Private access (preview)

Start HASS.Agent normally. The private desktop is the only connection mode. Existing shortcuts with `--private` still work. Upgrade both projects together. Remove the legacy Windows service before upgrading and stop any other publisher that exposes the same PC. Existing Home Assistant history and retained MQTT messages are unaffected.

1. Enter your Home Assistant HTTPS origin, including the port if needed. Windows must trust its certificate.
2. Use a dedicated non-administrator Home Assistant account for this PC. Enter its long-lived token in the password field. The token stays in memory for the session unless you select **Remember this connection and connect when the app starts**.
3. Sign in to Home Assistant as yourself on a trusted device. Choose **Pair a PC** on the private card. Enter that code in Windows and connect. Never accept a code from someone else.
4. Leave the pairing code blank on subsequent connections. To transfer ownership, unpair from the owner's card first.

## Saved connections and preferences

Remembering a connection is optional and off by default. After the first successful report, Windows DPAPI protects the server address and token for the current Windows account. The client stores one connection under the user's private registry key. A saved token is bound to the original HTTPS host and port. The client never saves the pairing code or fills the token field with a stored secret.

Opening the app with a saved connection starts a connection attempt. Disconnect stops the current session. To prevent future automatic connections, disconnect and select **Forget saved connection** or clear the remember checkbox. This removes the saved credential locally. To revoke the token, use Home Assistant. To remove ownership and grants, unpair separately on the card. Processes running as the same Windows user may be able to decrypt the credential.

The language, idle threshold and music setting persist per Windows account. The manual hold resets when the app closes. No private preference or credential is copied to the shared agent configuration.

The local identifier is a random value stored under LocalAppData, protected with Windows DPAPI for the current user and bound to their SID, machine name and server URL. Switching accounts or changing the URL can require pairing again. Use one dedicated account per PC.

The owner can delegate window and media titles, play/pause and screen lock separately. A lock or failed session check stops sharing titles. The client checks every two seconds. It attempts to reconnect after a network interruption. The optional shared sensor exposes coarse activity and power states to Home Assistant users. Stable release checks only notify you. The tray, service, MQTT, local HTTP server and remote update commands are disabled.

The server is trusted. This is not end-to-end encrypted. Use an isolated Home Assistant test instance and avoid debug logging of WebSocket messages.
