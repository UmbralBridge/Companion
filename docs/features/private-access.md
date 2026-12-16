# Private access (preview)

Install the matching experimental integration first. Remove the legacy Windows service before upgrading. Existing shortcuts with `--private` still work.

## Physical PC (experimental)

Use the default Program Files folder and select **Install and authorize the power service in Home Assistant** in interactive Setup. As a Home Assistant administrator, open **Private PCs → Administration → Pair physical PC**. Choose **Copy for Windows Setup**, paste into the first field of the Windows dialog, verify the HTTPS address and select **Pair** within two minutes. You can also enter the physical PC code and HTTPS address separately. This is required when viewing the dashboard over HTTP.

The owner's cards show the machine automatically, even without a paired desktop account. The owner can give other Home Assistant users read access to the basic machine status. Each personal session has a separate credential and separate access settings.

An upgrade keeps the current pairing by default. Skipping leaves existing pairings unchanged. Silent updates never prompt for or replace a pairing. Rerun interactive Setup to replace a revoked machine credential. Uninstall removes the Windows service and local machine credential. Remove the old card entry separately.

`HASS.Agent.NET10.Power` runs as LocalService, with access to the machine DPAPI blob restricted to the service SID, administrators and SYSTEM. It starts before login. It reports power events and renews its availability every three seconds. It accepts no commands. Each desktop account retains its own pairing.

If the integration advertises `supports_uptime`, each existing power report also includes Windows uptime in whole seconds. This uses the Windows tick count, which can include sleep and survive Fast Startup. Restarting the service or Home Assistant does not reset this clock. Older integrations receive the original power report.

The optional Wininit ETW listener requires Windows 11 build 22621 or later. It recognizes only the exact flags observed in Wininit event 55 version 0 during full shutdown, hybrid shutdown and restart tests. Both shutdown modes report the same `shutdown` request. Either event in a pair is sufficient because the second can arrive as the service stops.

The request expires after 15 seconds. A resume clears it immediately. Windows may cancel a request, and a lost connection alone cannot confirm a shutdown. Check normal suspend, cancelled shutdown, full shutdown, fast startup and restart on a test PC before relying on automation.

## Personal session

On a confirmed Windows logoff, the client sends `logoff` on the personal connection. A cancelled session end leaves it connected. The service never receives the identity of the signed-in user.

If Home Assistant rejects a saved connection, check that the original account can still see the personal entry. Check the server URL and integration version before replacing a pairing. A network or certificate error does not erase the saved credential.

1. Enter your Home Assistant HTTPS origin, including the port if needed. Windows must trust its certificate. Choose **Save settings** to remember the address before pairing. No code is stored.
2. Sign in to Home Assistant with your usual account. Choose **Pair my session** on your private card and enter your own one-time code within two minutes. No account token is needed.
3. To keep this pairing, select **Save and connect on startup**, choose **Save settings** and then **Connect**. Without saving, the credential lasts only for this session. Unpair the old entry before pairing again. A new pairing creates a new device ID, so check your automation references.
4. Upgrade the integration first. Version 10.15.0-beta.1 does not support this device protocol. When migrating, unpair the old PC and revoke its old token in Home Assistant. Windows ignores legacy tokens and deletes the old profile when saving the new connection.

## Saving settings

The connection status and the connect or disconnect button stay visible across all three tabs. Use **Connection** for pairing and saved credentials, **Preferences** for language, startup, activity and privacy rules, and **Updates** for version information and the beta channel.

**Save settings** applies the language, server, login startup, pairing preference, idle threshold, music option and beta channel together. Restart the app for a language change. You can save preferences without entering a server on a new installation. **Privacy and local rules** has its own Save button. The manual activity override applies immediately and resets on exit.

## Starting with Windows

**Start automatically on login** registers the current executable for this Windows user. **Save and connect on startup** controls whether the client can connect without a prompt. Login launches and automatic reconnections start in the notification area. A first manual launch opens setup. Use `--open-window` to start with the window visible.

Minimize or close the window to hide it and keep the session running. Double-click the tray icon or choose **Open** to restore it. Right-click the icon and choose **Exit** to stop the client. The private client runs only while that Windows user is signed in.

If a saved connection cannot reach Home Assistant at login, the client retries after 2, 4, 8, 16 and then 30 seconds between attempts. **Disconnect** cancels the wait. The client stops on an authentication error or an interrupted credential exchange and leaves the status in the window for review. Initial manual pairing attempts are never replayed.

## Saved connections and preferences

Remembering a connection is optional and off by default. Windows DPAPI protects the saved address and any paired device credential for the current Windows account. The client stores one connection under the user's private registry key. A saved credential is bound to the original HTTPS host and port. The client never saves the pairing code.

Opening the app with a saved connection starts a connection attempt. Disconnect stops the current session. To prevent future automatic connections, disconnect and select **Forget saved connection** or clear the remember checkbox and save settings. Clearing the checkbox removes the credential locally and retains the URL. **Forget saved connection** removes both. To revoke the device credential and remove all grants, unpair on the owner’s card. Processes running as the same Windows user may be able to decrypt the credential.

The language, idle threshold and music setting persist per Windows account. The manual hold resets when the app closes. No private preference or credential is copied to the shared agent configuration.

## Privacy and local rules

**Play / pause** prioritizes a playing Windows media session. If Windows only reports a paused session, the foreground video decoder takes precedence. Keep the player in the foreground. The media title comes only from a playing Windows session, so a paused browser tab cannot supply a stale title for another video. The active window title remains a separate permission. The companion can send the Windows media command to a foreground window whose process has a GPU video decoder. It rechecks the window and process before sending. Support depends on the player. The card can show availability even when the player ignores the command.

**Count music as activity** controls whether detected music and experimental audio keep the PC in use. Playback rules still detect both. A compatible integration offers separate permissions for `media_playing`, `media_type` (music, video or unknown) and `media_counts_as_activity`. These work with title sharing off. Pausing stops playback immediately upon detection, while the activity grace period can keep the PC in use.

Native video takes priority over music. For music or when no native session is playing, the companion looks for two consecutive increases in the same GPU video decoder counter within the current Windows session. This takes about four seconds and works without audio. Background video and video calls can also count as playback. Software decoding and some GPU drivers may not expose a video counter.

For other players, optionally enable **Also detect sustained audio (experimental)**. Audio detection is off by default. It checks output levels from the same process over at least four seconds and excludes system sounds. Calls and games can also count as playback. Neither fallback sends audio, levels, GPU samples or process IDs to Home Assistant. Audio levels alone provide neither titles nor playback controls.

### Player selection

Playing sessions take priority. Among paused sessions, the companion prefers the foreground app, then recently playing sessions still present, then the current Windows session. The owner can target a specific player from the private card when multiple sessions are available. Titles from paused sessions can be reported when media title sharing is enabled. The session list is temporary and clears on lock or disconnect. Existing rules that match titles may match paused content. Use the playback result to check if it is playing.

When a foreground app has sustained video decoding without a native session, the companion tracks its window while the process, decoder and caption still match. A paused video can stay listed in the background. Bring the window to the foreground to control it. The owner’s card can use its caption when both title options allow it. The shared media attribute does not inherit window captions. GPU counters alone cannot distinguish a pause from the end of a clip. The app can remain listed as paused while its decoder and caption stay unchanged. A compatible integration offers separate permissions for `media_state`, `media_player` and `media_session_count`.

Update the integration before Windows. The server derives the PC identifier from its device credential. Multiple PCs can use the same owner account.

Open **Privacy and local rules**. By default, titles are sent to the private server while unlocked. Clear both title checkboxes to evaluate rules without sending titles. Saving applies to subsequent reports. Rules and title preferences are protected by Windows DPAPI per Windows user, independent of the connection.

Configure up to four numbered rules. Match the foreground executable or a running process in the current session (for example, `vlc.exe`), match a case-insensitive substring of the active window or media title, or detect playback independently of the music preference. Each enabled rule sends its boolean result when known and unlocked. Enter an optional name (up to 64 characters) to display it on the private card alongside that result. Anyone with access to the rule can see the name. Leave it blank for a numbered label. Older integrations receive only the result. Text and process names used as conditions stay local. The normal status report and any separately enabled titles still travel over WSS.

In the card, review **Manage access** and **Automation permissions** before reusing a rule number. Permissions follow the number. Publishing results can disclose habits. Publishing titles or other fields can expose them to Home Assistant users and history. Enable only the results needed. A missing result is not a false result.

## Choosing an update channel

The app checks the fork at startup and every 12 hours. Stable releases are the default. Select **Include beta releases** and choose **Save settings** to check immediately and include beta installers in future checks for this Windows user. Clearing it and saving returns to stable checks without downgrading the installed version. The beta channel compares the most recent 100 release entries by version, skipping drafts, alpha and release candidate builds. Both channels require the same signed manifest and local installation confirmation. Select **Check for updates** to refresh manually. When a newer compatible installer is available, select **Download**. You can cancel the transfer. After the app verifies the signed manifest and installer, confirm the version at the PC to open the Windows setup wizard. Declining discards the download. The app closes when the wizard starts.

If the build lacks a trusted public key or Windows cannot verify ML-DSA-87, installation stays blocked. See [Windows release signing](../../FORK_SIGNING.md) for the first trusted installation.

The server is trusted. This is not end-to-end encrypted. Use an isolated Home Assistant test instance and avoid debug logging of WebSocket messages.

### Disconnection notices

Disconnect and tray Exit send a best-effort manual close notice. Hiding the window keeps the session active. At Windows shutdown the client uses a recent USER32 event 1074 to distinguish shutdown from restart when the localized action is recognized (English or Spanish). Otherwise it reports unknown. Only the reason code leaves the PC. Suspension depends on a power report reaching the server before networking stops. A sudden loss of contact cannot identify a power transition.
