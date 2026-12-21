# UmbralBridge 1.0.0 · User guide

[Español](manual.es.md) · [Companion for Windows](https://github.com/UmbralBridge/Companion/releases) · [Home Assistant integration](https://github.com/UmbralBridge/Integration/releases)

**Choose what to connect.** You can stop after pairing the physical PC if you only need power status. Each Windows user can decide separately whether to share a personal session.

| What you want | Where to start | What you should see |
| --- | --- | --- |
| Power and uptime before Windows sign-in | Windows Setup, section 2 | **Physical PC** in the dashboard |
| Activity, playback and lock controls | Companion, section 3 | **My session** in the dashboard |
| Both | Complete both pairings with separate codes | Two independent status indicators |

The English examples use a simulated PC and an isolated Windows profile. The address in the empty field is a placeholder. Use your own trusted HTTPS address.

## 1. Add the dashboard card

You need Home Assistant 2026.6 or later and a Windows x64 PC. Back up Home Assistant before installation.

1. In HACS, open **Custom repositories**. Add `https://github.com/UmbralBridge/Integration` as an **Integration**. Download UmbralBridge 1.0.0 and restart Home Assistant.
2. In **Settings → Devices & services**, add **UmbralBridge** if it is not configured already. Reload the dashboard.
3. Edit the dashboard, select **Add card → By card**, search for **UmbralBridge** and select **UmbralBridge · Private PCs**. Save. If you prefer a manual card, use the following YAML.

```yaml
type: custom:umbral-bridge-card
```

The card registers automatically. If the picker only shows update entities, switch to **By card**. If the card is missing, refresh the browser after the restart.

![Private PCs with Administration expanded and a connected example PC](images/private-pcs.png)

*The example shows the result after step 2. A new dashboard starts without a PC.*

## 2. Pair the physical PC

1. Run **UmbralBridge-Setup-1.0.0.exe** as an administrator. Keep the default Program Files location. On a fresh installation, the power service is selected by default.
2. Wait for **Pair physical PC** in Windows. As a Home Assistant administrator, open **Private PCs → Administration → Pair physical PC** and select **Copy for Windows Setup**.
3. Paste into the first field in Windows. Verify the HTTPS address, then confirm within two minutes. If you cannot copy, enter the physical PC code and address separately. Finish Setup.
4. Check for **Connected** under **Physical PC**. Windows installs and starts the power service after successful pairing. If you skipped pairing, run Setup again and select the power service.

**Personal session disconnected** is expected at this point. The power service works independently. Windows Fast Startup can preserve uptime across a shutdown. **Last change** records when Home Assistant saw a state change.

## 3. Connect a personal session

![Connection page showing the personal session notice and empty pairing fields](images/connection.png)

1. Sign in to Home Assistant with your own account. Choose **Pair my session** on the card.
2. In **Companion → Connection**, enter your Home Assistant HTTPS address and the new personal code within two minutes. Never share a code or paste one from another person.
3. Review **Preferences** and your local privacy rules. The owner can see permitted titles and grant access to others. Use **Remember and reconnect at startup** only if you want to save the pairing. Select **Connect**.
4. Check **My session**. Closing the window leaves Companion in the tray. Use **Exit** to end the desktop session. The power service continues independently.

## 4. Control playback with VLC

![Adapters page with the official VLC adapter enabled and no user credentials](images/vlc.png)

1. If you want VLC control, configure VLC's HTTP interface manually on loopback only (`127.0.0.1`) with a password. Start VLC. Use a different local port for each instance.
2. Open **Adapters → VLC → Enable for this session**. Choose a recognizable alias and enter the local port and VLC password. Scroll down if needed. Enable **Allow pause and resume** for control, or leave it off for read-only access. Select **Connect VLC**.
3. Connect up to four instances. In **My session**, choose the player or leave automatic selection enabled. Group resume applies only to compatible sessions paused by the group. Reconnect the adapter after restarting VLC or exiting Companion.

A closed port usually means VLC is not listening on that port. For rejected credentials, verify the HTTP password in VLC. No browser extension or change of default player is required.

## 5. Update or remove access

- **Upgrading from RC.1**. Update Integration in HACS and restart Home Assistant. Install Companion over the existing copy. Leave clean installation and replacement of the existing pairing unchecked. Verify both statuses before creating any new code.
- **Coming from beta.5 or earlier**. Download the Windows installer manually. Keep the existing UmbralBridge settings. Older HASS.Agent credentials require a new pairing.
- **Removing a PC**. Check the device name carefully. In its gear menu, choose **Connection details → Unpair**. This revokes its permissions. Remove a personal session separately if needed. Review automations referring to old IDs before pairing again.
