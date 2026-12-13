# Private access (preview)

Start the Windows app with `--private` after closing the regular tray app. Use the matching integration from the privacy branch and its private PC card. This preview only supports the interactive desktop. Keep the Windows service and other publishers disabled for the test. Do not use an existing setup that publishes the same information through ordinary entities.

1. Enter your Home Assistant HTTPS origin, including the port if needed. Windows must trust its certificate.
2. Use a dedicated non-administrator Home Assistant account for this PC. Enter its long-lived token in the password field. The client keeps the token in memory for this run only.
3. Sign in to Home Assistant as yourself on a trusted device. Choose **Pair a PC** on the private card. Enter that code in Windows and connect. Never accept a code from someone else.
4. Leave the pairing code blank on subsequent connections. To transfer ownership, unpair from the owner's card first.

The local identifier is a random value stored under LocalAppData, protected with Windows DPAPI for the current user and bound to their SID, machine name and server URL. Switching accounts or changing the URL can require pairing again. Use one dedicated account per PC.

Only window and media titles, play/pause and screen lock are supported. A lock, session switch or failed status check stops sharing. The client checks every two seconds. A network interruption may leave old values visible briefly. Disconnect and connect again after a connection failure. This mode does not run the standard agent, its update checks or its automation sensors.

The server is trusted. This is not end-to-end encrypted. Use an isolated Home Assistant test instance and avoid debug logging of WebSocket messages.
