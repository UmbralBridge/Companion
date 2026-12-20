# Companion desktop

Open **UmbralBridge** from Start or run the top-level `UmbralBridge.exe` with the complete WinUI folder present. Closing the window keeps Companion running in the notification area. Use the tray menu to exit. Existing private credentials and preferences carry over. If you used both beta 3 clients, disconnect and select the separate preview profile under Connection to use that pairing.

The launcher owns service commands and local access checks. Keep it one level above this executable. Login uses the existing per-user Run entry. Private and Preview credentials stay in their respective registry keys. Preferences use separate protected files under LocalAppData after saving. The machine service has independent credentials.

Run the WinUI executable with `--check-ui` to exercise isolated profiles and layout. Debug also tests a loopback WSS session. Never use real pairing data for these checks.
