# Privacy

JoyPro has no account, no telemetry and no analytics. Your profiles, game configurations and logs stay on your PC. A
problem report is a zip file that JoyPro only creates when you press "Send report" or "Save only". "Send report" shows
what goes in first and then uploads it privately to the developer (only the developer can open it; the public GitHub
issue shows only your text and the versions); "Save only" keeps it on your PC (see "Problem report" below). User name,
e-mail addresses and passwords are removed from it.

**Automatic problem reports** (asked once; Settings > Privacy and Settings > Report a problem): only when you said yes,
a crash, a file JoyPro could not write, or a device you marked with "Wrong device?" is sent as a short report that
becomes a public issue on JoyPro's GitHub page. Without your yes nothing is sent; the reports wait on your PC and
the Reports page (and Settings > Report a problem) lists them ("Send now"). See "Automatic problem reports" below.

**Your reports** (the Reports page, 2.7.12): every report carries a key of this PC, made from Windows' machine id with a
one-way function (the machine id itself never leaves the PC); the report service keeps only a salted hash of that key,
so only you see your reports and only you can reply to them. JoyPro asks the report service for their state and the
developer's answers only when you open the Reports page (at most once a minute), press Refresh, and once after the
start when this PC sent reports and you said yes to automatic reports. A reply you send is posted on the report's
public issue, with user name, e-mail addresses and passwords removed. Details: [logging.md](logging.md) "The Reports
page".

**Telemetry recording** (Settings > Telemetry recording, off by default; [telemetry-recording.md](telemetry-recording.md))
records your games' telemetry into files in a folder you pick. It connects to nothing on the internet: it only listens
on 127.0.0.1, reads the games' local files or shared memory and asks the game's own local server (War Thunder), and
only while the game runs. Nothing is uploaded. War Thunder's chat is never read; kill messages in a recording name
other players, as the game's HUD does. Delete recordings in the same section.

**Usage statistics** ([usage-statistics.md](usage-statistics.md)) always run: JoyPro reads which games, aircraft and
ships you use from the games' own files on this PC (logs, journals, logbooks, replays, savegames) and from Steam's
local playtime file, and keeps a summary in its data folder (`<data>\Usage`). Nothing is sent anywhere; the Statistics
page that shows it is opt-in. Problem reports do not include the summary.

JoyPro connects to the internet only for the things listed below. Each connection shows your **IP address** to the
site it contacts (as any browser visit does). The site's own privacy policy applies to it.

| What | When | Site | What is sent |
|---|---|---|---|
| Update check | "Check for updates" (Settings > About JoyPro and updates, More menu), or at start when "Check for updates at start" is on; the download only after "Update now" ([updates](updates.md)) | GitHub (`api.github.com`, release downloads from `github.com`) | IP address, user agent `JoyPro2/<version>` |
| Device photos | only after you said yes for that device (see "Device photos" below), when the Layout page or a device card on the Start page shows it | the maker's own web site named in JoyPro's photo list (`DB\DevicePhotos`), e.g. VKB, Virpil, Thrustmaster, Winwing, Logitech, MOZA; a listed review site or Wikimedia Commons where the maker has no photo; the Wayback Machine (`web.archive.org`) when an address is dead | IP address; a photo is checked against its SHA-256 and kept in `<data>\DeviceReference\ReferencePhotos`, loaded only once |
| Device photo list | at most once a day, when the device cards are read, unless "Makers' product photos" is Never (Settings > Privacy); only the list of photo addresses, no photo ([device reference](device-reference.md#the-photo-list-in-the-releases)) | GitHub release downloads (`github.com`, release `joypro-device-photos` of JoyPro's repository) | IP address, user agent `JoyPro2/<version>`; a newer valid list is kept in `<data>\DeviceReference\PhotoList` |
| Cockpit photos | only after you said yes for that aircraft on the Cockpits page (see "Cockpit photos" below) | the site named in JoyPro's cockpit database (`DB\Cockpits`), mostly Wikimedia Commons (`upload.wikimedia.org`) and official pages | IP address; a photo is kept in `%LOCALAPPDATA%\JoyPro2\DeviceImages` and loaded only once |
| Cockpit picture packs | when you open an aircraft on the Cockpits page that has no pictures from your games: the list of packs (`manifest.json`, once per session) unless Settings > Privacy > "Pictures from JoyPro's releases (cockpits, 3D device views)" is "Never"; a pack only after you press Download (or with "Always download"), also for "Download pictures for all my aircraft" / one game ([cockpits](cockpits.md#picture-packs)) | GitHub release downloads (`github.com`, releases `cockpit-pictures-v1`, `cockpit-pictures-wt-v1` and `cockpit-pictures-wt-v1-part2` of JoyPro's repository) | IP address, user agent `JoyPro2/<version>`; the pictures are kept in `<data>\GameData\CockpitPictures` |
| 3D device views | when the device cards find a connected device whose model has a 3D view in JoyPro's releases: the list (`manifest.json`, once per session) unless Settings > Privacy > "Pictures from JoyPro's releases (cockpits, 3D device views)" is "Never"; the device's pack only after you press Download (or with "Always download") ([device reference](device-reference.md#3d-view)) | GitHub release downloads (`github.com`, release `device-3d-v1` of JoyPro's repository) | IP address, user agent `JoyPro2/<version>`; the views are kept in `<data>\DeviceReference\Turntables` |
| Game covers | once per game, when Steam has no cover of it on this PC (a game not in your Steam library, or not on Steam) and "Game covers from the internet" is ticked (Settings > Privacy, its own setting, on by default; unticked = no download, and no downloaded cover is shown) | Steam's store image server (`shared.akamai.steamstatic.com`) for Steam games and FSX; for games not on Steam the publisher's site: Roberts Space Industries (`robertsspaceindustries.com`, `cdn.robertsspaceindustries.com`) for Star Citizen, `www.falcon-bms.com` for Falcon BMS, Lockheed Martin's `www.prepar3d.com` for Prepar3D. The full list: `engine media sources` | IP address, user agent `JoyPro2`; pictures are kept in `%LOCALAPPDATA%\JoyPro2\Media\Covers` and loaded only once (a failed one is tried again a day later) |
| BYOJoystick mod for VTOL VR (optional) | only after you tick the consent and press Install BYOJoystick on the VTOL VR card | JoyPro connects to nothing itself: it opens the Steam client on the Workshop page (and the VTOL VR Mod Loader's page when it is missing); Steam downloads the mod after you subscribe | what Steam sends for any download (Steam's privacy policy) |
| Layout picture from a web address | only when you enter a picture address in the Layout editor | the address you entered | IP address |
| Local AI model (optional) | only after you tick "I accept" and press Download (Relations > Auto-build relations from all my actions > By description) | GitHub (llama.cpp), Hugging Face (model file) | IP address |
| Optional drivers (vJoy, HidHide, ViGEmBus) | only after you tick "I have read ..." and press Install on a Components card (Settings > Components, Virtual Joystick page; docs/components.md) | GitHub release downloads (`github.com`: jshafer817/vJoy, nefarius/HidHide, nefarius/ViGEmBus) | IP address, user agent `JoyPro2/<version>` |
| .NET Framework 4.8 installer | only when it is missing and you press Install | Microsoft (`go.microsoft.com`) | IP address |
| Report a problem (Reports page) | only when you press "Send report" and confirm what goes in | JoyPro's report relay; it keeps the zip in the developer's private GitHub repository (not public) and opens a public issue with your text, the JoyPro, Windows and .NET version and the report's id | the zip (below), your text; IP address (only a daily-salted hash for the rate limit), user agent `JoyPro2/<version>` |
| Report a problem (fallback) | only when you press "Open GitHub Issue Page" (shown after "Save only" or when sending did not work) | GitHub, in your browser | what you type there |
| Your reports (Reports page) | when you open the Reports page (at most once a minute), press Refresh or Send reply, and once after the start when this PC sent reports and you said yes to automatic reports | JoyPro's report relay | the key of this PC (a one-way value of Windows' machine id; the relay keeps only a salted hash of it), your reply text (scrubbed); IP address (only a daily-salted hash for the rate limit), user agent `JoyPro2/<version>` |
| Automatic problem reports | only after your yes (the welcome, or the question on the Start page; Settings > Privacy "Send problem reports automatically"), or when you press "Send now" on the Reports page or in Settings > Report a problem: at the start and right after a crash, a refused write or a "Wrong device?" pick | JoyPro's report relay (a small web service on Cloudflare Workers whose address ships in `DB\Reports\relay.json`); it opens the issue on GitHub (JoyPro's repository) | the report below; IP address (the relay keeps only a daily-salted hash of it for its rate limit), user agent `JoyPro2/<version>` |

### Problem report (the Reports page)

"Send report" makes one zip with your description and what the developer needs to find a problem, so you are not asked
for a second file. It is made only when you press the button and lists what goes in before anything is made or sent.
Then it is **uploaded privately to the developer**: the relay keeps it in the developer's private GitHub repository,
where only the developer can open it, and opens a public issue that shows only your text, the JoyPro, Windows and .NET
version and the report's id, never the zip or a link to it. While "Send problem reports automatically" or "Also send
the contents of these files" is off, the dialog says that this one report is sent once; your switches stay as they are.
A copy stays on your PC. "Save only" makes the same zip and **keeps it on your PC**; nothing is uploaded. It holds:

- JoyPro's logs (at least the last 14 days, back to the oldest saved version of your open profile, at most 100 MB),
  errors and crash reports;
- JoyPro's settings and state (app settings, the game lists and installed packs with their versions, update records);
- your devices (names, VID:PID, GUIDs) and the vJoy / HidHide state;
- per installed game: the folders JoyPro uses (drive, free space), JoyPro's backups (the list and the newest one), for
  MSFS the input profiles JoyPro reads;
- with the box **Include my open profile and its history (your binds and device names)** (on by default, remembered):
  the open profile (only that one), its saved versions (history) and each game's current bind files with JoyPro's
  files next to them. Untick it to leave these out.

Your user folder becomes `%USERPROFILE%`, your Windows user name `<user>` and the PC name `<pc>`; e-mail addresses,
passwords and tokens are removed and Steam ids replaced by a hash, in every text and also inside the copies of the
profile and its history. Only the copies in the zip are changed, never your files. Your usage statistics are not in it.
You can open the zip and look at everything before you send it. Details: [logging.md](logging.md#support-file).

### Automatic problem reports

Asked once: in the welcome of a new user (no answer counts as no), or on the Start page for a user who answered the
welcome before 2.7.7 ("Send problem reports automatically?", Yes / No). Settings > Privacy and Settings > Report a
problem change it (`<data>\Reports\settings.json`, kept over a restart). What a report holds:

- **sent**: the error or crash text (exception type, message and stack), JoyPro's version, the Windows and .NET
  version, the language, your connected devices with their USB ids (VID:PID) and the model JoyPro took them for, and the
  paths of the files JoyPro touched in that run (with `%USERPROFILE%` in place of your user folder); for a refused
  write the folder and what Windows answered; for "Wrong device?" the device's USB id, name, inputs, JoyPro's guess and
  your pick;
- **not sent**: your profile and binds, the contents of any file (unless you tick "Also send the contents of these
  files" in Settings > Report a problem: then up to 10,000 characters of each touched file, scrubbed), your user name,
  PC name, e-mail addresses, passwords and tokens (removed by the same rules as the logs, and again by the relay).

The report becomes a **public** GitHub issue (labels `auto-report`, `crash` / `error` / `wrong-detection` and the
version); the same problem again adds a short "seen again" comment to the open issue. The reports wait in
`<data>\Reports\pending` (one JSON file each, readable) and move to `Reports\sent` with the issue number. Offline they
stay; without your yes nothing leaves the PC. The app holds no token: the relay holds the GitHub token
(`tools/report-relay`).

### Device photos (asked per device)

JoyPro ships no product photo. Its photo list (`DB\DevicePhotos`) holds only the address of each photo on the maker's
own web site. When JoyPro recognizes one of your devices and such a photo exists, it asks once for that device, on the
Layout page and on the device's card on the Start page:

> JoyPro found the product photo of your <model> on <maker's site>. Download it and show it here? (It is only stored on
> this PC.)  **Yes** · **No** · **Always for all my devices** · **Never**

- Until you say yes, nothing is downloaded and JoyPro shows its own drawing of the device or the outline of its kind.
- "Download the reference photo" on the Layout page (the maker's photo a JoyPro line drawing was made from) downloads
  only on the click and, without a yes for that device, asks this question first.
- The answer is kept per device model (`%LOCALAPPDATA%\JoyPro2\DeviceReference\settings.json`). The "Maker's photo of
  this device" switch on the Layout page changes it for the shown device.
- Settings > Privacy > "Makers' product photos": **Ask for each device** (default), **Always download** or **Never**, and
  "Ask again for every device" (forgets the answers). Never also takes back every yes. This replaces the old
  "Manufacturer photos" switch (off there counts as Never).
- The engine never downloads a device photo; with Never the GUI asks it not even to name the photo addresses
  (`engine hud devices --no-device-photos`).
- When a connected device's reference photos are not on this PC, the Start page and the Layout page offer them
  (**Download** · **Not now** · **Always download** · **No**). Download is the yes for that device. "Download reference
  photos automatically" (Settings > Privacy, also set by Always download) downloads them in the background for every
  device that appears; Never switches it off.
- Besides the maker's own site a photo may come from a listed review site or Wikimedia Commons
  (`DB\DevicePhotos\_sources.json`; the picture strip names the site and the licence) and, when the address is dead or
  the photo changed, from its snapshot in the Wayback Machine (`web.archive.org`). These sites see your IP address.
- Downloaded photos are checked against their SHA-256 and kept in `<data>\DeviceReference\ReferencePhotos`.

### Cockpit photos

The Cockpits page (docs/cockpits.md) links real photos of cockpits. JoyPro ships only their addresses. Before it loads
any photo of an aircraft it asks:

> JoyPro has photos of the <aircraft> cockpit on <sites>. Download them and show them here? (They are only stored on
> this PC.)  **Yes** · **No** · **Always for cockpits** · **Never**

- Until you say yes, nothing is downloaded; JoyPro's own drawings and the "Open the page" links (your browser) work
  without it.
- The answers are kept with the device photo answers (`cockpit:<aircraft>`, "Always" / "Never" as `cockpit:*`).
  Settings > Privacy > "Makers' product photos: Never" also stops cockpit photos; "Ask again for every device" forgets
  the cockpit answers too.
- The engine never downloads a cockpit photo.

Game covers are a separate setting (Settings > Privacy > "Game covers from the internet"), see the table.

Everything else is local:

- Force feedback telemetry talks to the games on your own PC only (`127.0.0.1`: DCS and IL-2 over UDP, War Thunder's
  local web server on port 8111).
- The local AI model runs on your PC (`llama-server` on `127.0.0.1`); your requests never leave the PC.
- Game covers are read from your own Steam library first (Steam's cache on this PC); only the missing ones are
  downloaded (see the table). DCS aircraft pictures are read from your DCS installation.
- Command lists are built from your installed games on this PC (docs/games/README.md). For War Thunder JoyPro reads the
  game's packed archives (`gui.vromfs.bin`, `lang.vromfs.bin`) by default, read only and offline; Settings > Games turns
  that off (then JoyPro's own list).
- Everything JoyPro keeps on this PC is in one folder, `%LOCALAPPDATA%\JoyPro2` (logs, game data, backups, profile
  history, usage statistics, pictures; `JOYPRO_DATA_DIR` for portable setups), plus the GUI settings in
  `%APPDATA%\JoyPro2` and your profiles. Up to 2.3 part of it was in `%LOCALAPPDATA%\JoyPro`; 2.4 moves it into
  JoyPro2 on its first start and leaves a link with the old name for older versions (docs/installs.md "Data folder").

GitHub: https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement ·
Hugging Face: https://huggingface.co/privacy ·
Valve (Steam): https://store.steampowered.com/privacy_agreement/ ·
Cloud Imperium (RSI): https://robertsspaceindustries.com/en/privacy ·
Lockheed Martin: https://www.lockheedmartin.com/en-us/contact/privacy-center.html

For the operator of a public download page or shop: these connections belong in the site's privacy notice
(Datenschutzerklärung) as well.
