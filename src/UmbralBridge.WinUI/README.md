# Companion desktop

Open **UmbralBridge** from Start or run the top-level `UmbralBridge.exe` with the complete WinUI folder present. Closing the window keeps Companion running in the notification area. Use the tray menu to exit. Existing private credentials and preferences carry over. If you used both beta 3 clients, disconnect and select the separate preview profile under Connection to use that pairing.

The launcher owns service commands and local access checks. Keep it one level above this executable. Login uses the existing per-user Run entry. Private and Preview credentials stay in their respective registry keys. Preferences use separate protected files under LocalAppData after saving. The machine service has independent credentials.

Run the WinUI executable with `--check-ui` to exercise isolated profiles and layout. Debug also tests a loopback WSS session. Never use real pairing data for these checks.

## Media adapters

Select VLC in **Adapters**. Enable VLC's HTTP interface on 127.0.0.1 only, with a password and a different port for each process. Add the port and password, an optional alias and the desired control permission. Repeat for up to four processes in your Windows session. Home Assistant uses the existing media controls for individual and group actions. Read-only instances remain outside control groups. Credentials and grants last for the application session. When VLC exits, Companion removes the instance and frees its slot. Pausing playback or a temporary HTTP timeout keeps the binding. Reconnect after restarting Companion or VLC. If the port is closed, verify that the HTTP interface is running on that exact port. If VLC rejects the password, check the HTTP password for that instance.

Uninstalling the bundled module removes it from the active catalog for this user and keeps a copy for offline restoration. To install a compatible community module, copy its JSON package or a folder containing `manifest.json` and `adapter.wasm` to `%LOCALAPPDATA%\UmbralBridge\Adapters`. Review the source before granting access. Replacing the package requires a new grant. Remove the local files to uninstall. Only the VLC transport is supported in this release. Companion does not fetch community code or load arbitrary DLLs.

## Building with adapters

From the Companion root, check out the revision in `tools/Adapters.commit` in a sibling Adapters directory. Run `./tools/Build-Adapters.ps1` in PowerShell 7. Add `-LiveVlcFixture C:/media/UmbralBridge-Video.mp4` for the two-instance VLC test. Add `-LiveAudioFixture C:/media/UmbralBridge-Audio.mp3` to also exercise video and music together, manual pause exclusion, permission revocation and closing one instance. Both fixtures run with dummy or disabled outputs. To publish WinUI locally set the MSBuild property `AdapterBundle` to the absolute path of `../Adapters/tests/obj/adapter-bundle-v1`. Standalone builds without the bundle omit the tab. Use `-Bundle` only with a trusted build because it contains native executable code.

Tag builds require the pinned commit on GitHub. For a private Adapters repository configure the read-only repository secret `ADAPTERS_READ_TOKEN` in Companion. Review both the revision and the official package digest in VlcAdapter.cs when updating. Pull requests build without this secret.
