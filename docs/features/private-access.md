# Private access (preview)

Start HASS.Agent normally. The private desktop is the only connection mode. Existing shortcuts with `--private` still work. Upgrade both projects together. Remove the legacy Windows service before upgrading and stop any other publisher that exposes the same PC. Existing Home Assistant history and retained MQTT messages are unaffected.

1. Enter your Home Assistant HTTPS origin, including the port if needed. Windows must trust its certificate.
2. Use a dedicated non-administrator Home Assistant account for this PC. Enter its long-lived token in the password field. The client keeps the token in memory for this run only.
3. Sign in to Home Assistant as yourself on a trusted device. Choose **Pair a PC** on the private card. Enter that code in Windows and connect. Never accept a code from someone else.
4. Leave the pairing code blank on subsequent connections. To transfer ownership, unpair from the owner's card first.

The local identifier is a random value stored under LocalAppData, protected with Windows DPAPI for the current user and bound to their SID, machine name and server URL. Switching accounts or changing the URL can require pairing again. Use one dedicated account per PC.

The owner can delegate window and media titles, play/pause and screen lock separately. A lock or failed session check stops sharing titles. The client checks every two seconds. It attempts to reconnect after a network interruption. The optional shared sensor exposes coarse activity and power states to Home Assistant users. Stable release checks only notify you. The tray, service, MQTT, local HTTP server and remote update commands are disabled.

The server is trusted. This is not end-to-end encrypted. Use an isolated Home Assistant test instance and avoid debug logging of WebSocket messages.
