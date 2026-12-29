# Changelog

All notable changes to this project are documented here.
Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) · Versioning: [SemVer](https://semver.org/), tagged per app (`simulator-vX.Y.Z`).

## [Unreleased]

## [middleware-v0.9.0] - 2026-12-29

### NextIT Bridge (middleware)
- Added
  - **Settings → Languages is now an editor**: every page title, label, button and message with an English and an Arabic box. Type a new text and press Save; it is stored in the database (new table **SYS_UiTexts**) and every page uses it at once (other servers within two minutes). Empty boxes keep the shipped text from `Resources/i18n/*.json`, shown in grey; the reset button goes back to it. Filters: search, only texts without Arabic, only texts changed here. Each change records who and when, and is written to the audit log.
  - **Names in English and Arabic**, stored side by side in the database: device name and location (`DEV_Devices.NameAr`, `LocationAr`), user name and department (`USR_Users.NameAr`, `DepartmentAr`), door, access group, time zone and holiday names (`ACC_*.NameAr`), operator name (`SYS_AppUsers.DisplayNameAr`). Every form that edits these has an *(English)* and an *(Arabic)* box; pages in Arabic show the Arabic name, or the English one when no Arabic was entered. Names sent to devices stay in English.
- Database
  - Needs a migration on your PC: `scripts\add-migration.cmd BilingualNames`, then **Save & prepare database** (or start Bridge: the Setup page offers the upgrade). Until then Settings → Languages shows a notice and cannot save.

## [middleware-v0.8.0] / [simulator-v0.12.0] - 2026-12-29

### Both apps
- Added
  - **English and Arabic.** A language menu (globe icon in the header, and on the Bridge sign-in page) switches every page between English and Arabic; Arabic shows right-to-left with an Arabic font. The choice is remembered (Bridge: cookie for a year; simulator: this browser).
  - **Texts are kept in plain JSON files** you can edit in Visual Studio or Notepad, one line per text (`"English text": "Arabic text"`). A text without Arabic is shown in English.
    - Bridge: `src/Middleware/NextIT.Middleware.Web/Resources/i18n/ar.json` (and `en.json` to reword English). Saved changes show on the next page load, no restart. **Settings → Languages** shows the file paths on the server and lists texts that still need Arabic.
    - Simulator: `src/Simulator/src/assets/i18n/ar.json` (and `en.json`); reload the browser after saving. The language menu shows the folder.
  - Checks that list texts without Arabic: `node tools/i18n/bridge-i18n-check.mjs` (Bridge) and `npm run i18n:check` in `src/Simulator` (`--write` / `npm run i18n:update` refreshes `en.json`).
- Notes
  - Dates, times and numbers keep the English format (Western digits, Gregorian dates) in both languages.
  - Texts written earlier into the database or activity log by the devices and background services (notifications, device activity, error and system logs) stay in the language they were written in.

### NextIT Bridge (middleware)
- Added: right-to-left theme files `wwwroot/theme/css/style.rtl.css` and `style-preset.rtl.css` (made with rtlcss from the theme); validation messages and confirmations in both languages.

### Simulator
- Added: right-to-left layout built in (postcss-rtlcss, `.postcssrc.json`), so the theme mirrors when Arabic is chosen.

## [simulator-v0.11.3] - 2026-12-28

### Simulator
- Fixed
  - Dashboard: the Virtual devices card says "Stored in NextIT Bridge" (devices are no longer kept in the browser).

## [middleware-v0.7.1] - 2026-12-25

### NextIT Bridge (middleware)
- Added
  - **Access control → User access**: every user with the number of doors they may open and their access groups (search by name, ID or department).
  - **Door access page per user** (also the *Door access* button on the user page): each door with **Allowed / No access**, the access group(s) that allow it and **when** (time zone, e.g. "Sun–Thu 07:00–19:00 · closed on holidays"), whether the user is on the door's device and whether the device has the rules, and the user's last event at that door. Filter All / Allowed / No access. Add the user to an access group or remove them (sent to the devices at once), and see their last door events. Disabled users are shown with no access.

## [middleware-v0.7.0] / [simulator-v0.11.2] - 2026-12-20

### NextIT Bridge (middleware)
- Added
  - **Operators** (Settings → Operators), the security users of Bridge like SecurityUsers in ASIS Agent: name, user name, email, phone, QID, role, active, password; created / changed by and when; last sign-in. Admins add, edit, reset passwords, activate and deactivate. Bridge always keeps one active Admin; nobody can deactivate or demote their own account. Every change is in the audit log.
  - **Operator role can make changes**: devices (approve, edit, operations, discovery), users, enrollment requests and access control. Settings (database, simulator, operators) and error logs stay Admin-only. Page-by-page privileges (view / add / edit / delete per page, like SecurityUserPrivileges) come later.
  - **Change my password** in the account menu.
  - A deactivated or deleted account is signed out on its next request; a changed role applies without signing in again.
- Changed
  - **Maroon** colours from the Next IT logo (#640434) instead of blue.
  - **NextIT Bridge** shown in the header bar; the browser tab title is just "NextIT Bridge".
  - The side menu keeps its scroll position when a menu item opens another page.
  - Theme credit removed from the footer (the MIT licence stays with the theme files).
- Database: SYS_AppUsers gets Email, Phone, Qid, CreatedBy, UpdatedUtc, UpdatedBy (**add a migration**: `scripts\add-migration.cmd Operators`).

### Simulator
- Changed
  - Browser tab title is just "NextIT Simulator"; footer shows "NextIT Simulator" without the theme credit.

## [middleware-v0.6.1] / [simulator-v0.11.1] - 2026-12-20

### NextIT Bridge (middleware)
- Changed
  - **Device type** is one list everywhere: **In, Out, In/Out, Enroll, Access Control** (device page, manual add, discovery, Devices list). Access Control also has *Door readers* (In, Out, In and out). Stored as before (DEV_Devices.DeviceType Attendance / Enroll / Access + Direction), so no database change.
  - **Deleting a user** removes it from every approved device Bridge can reach (not only those Bridge knew the user was on).

### Simulator
- Changed
  - **Device type** list in Add / Edit device and Bulk create: **In, Out, In/Out, Enroll, Access Control** (+ door readers for Access Control). The Devices list shows one *Device type* column and can filter by Enroll.
  - **Enroll** devices (enrollment stations) identify people and enroll users but keep no attendance record.
  - A user that NextIT Bridge removes from their last device (for example because the user was deleted in Bridge) is removed from the simulator too.

## [middleware-v0.6.0] / [simulator-v0.11.0] - 2026-12-20

### NextIT Bridge (middleware)
- Added – **Access control** (menu: Doors, Access groups, Time zones & holidays, Door events). Bridge is the master of access rules.
  - **Doors:** one per channel of every approved Access device (inBio 160/260/460, C3-200/400 → 1/2/4 doors), named after the device unless renamed. Open a door, lock down, emergency open, back to normal (per door or all), unlock and held-open seconds, anti-passback per device.
  - **Access groups:** time zone + doors (or all doors) + users (or all active users).
  - **Time zones** (a window per weekday, closed on holidays or not; up to 50) and **holidays**. Defaults: 24/7, Office hours (Sun–Thu 07:00–19:00), Qatar National Day. No default group: nobody opens a door until an Admin adds one.
  - **Rules to devices:** every change queues the full rule set for the access devices (ZKTeco Push: `DATA DELETE/UPDATE timezone`, `holiday`, `userauthorize`, `SET OPTIONS AntiPassback/Door<n>Drivertime/Detectortime`). Older rule commands not sent yet are cancelled. Each device shows *Waiting / Sent / Device has the rules / Failed*. Also sent when an access device is approved or reports itself, and when users are added, changed, approved or deleted.
  - **Door events:** devices upload `table=rtlog`; events are stored once each (ACC_Events) with names (granted, denied: no access / outside time / locked / not registered, door opened / closed, exit button, remote open) and **alarms** (forced open, held open, duress, anti-passback, emergency open) that raise a notification and can be acknowledged. Filter by device, user, alarms only; alarm count in the menu.
  - Commands per heartbeat raised from 10 to 50 so rule sets arrive faster.
- Database: new tables ACC_TimeZones, ACC_Holidays, ACC_Doors, ACC_Groups, ACC_GroupDoors, ACC_GroupUsers, ACC_RuleSync, ACC_Events and column DEV_Devices.AntiPassback (**add a migration**: `scripts\add-migration.cmd AccessControl`).

### Simulator
- Added
  - **Users** menu: every simulator user with the devices they are on (same list as the Punch Terminal's Users tab).
  - **Devices page:** the number under **Users** opens a popup with the device's users (photo, credentials, where they came from).
  - **Access devices follow NextIT Bridge:** the simulator applies Bridge's time zones, holidays, user authorizations, anti-passback, door times, door modes and remote open. Those doors use only Bridge's rules ("Rules from NextIT Bridge"); Bridge's groups and time zones are read-only here.
  - Door events (granted, denied, door opened/closed, exit button, remote open, alarms) are sent to Bridge as `rtlog` with ZKTeco event codes.
  - Edit and delete a device from the Access Control page.
- Fixed
  - Access Control showed **old device names**: door names now follow the device name (unless renamed), and doors, group entries and anti-passback of deleted devices are removed. The Devices list is the only source of devices.

## [middleware-v0.5.5] / [simulator-v0.10.5] - 2026-12-20

### NextIT Bridge (middleware)
- Added
  - **Settings → Simulator → Photo folder**: a folder on the Bridge PC with people's photos (JPG, PNG, WEBP, GIF, BMP). The Gateway lists it (`GET /sim/api/photos`) and serves single files (`GET /sim/api/photos/{name}`); only plain image file names inside the folder are served. Stored in SYS_Settings `Simulator.PhotoFolder`; the photos are never copied into the repository.

### Simulator
- Added
  - **New users get the next unused photo from the photo folder** instead of a drawn avatar: users enrolled on a device, users sent by NextIT Bridge, users added in the Users list, random and sample users. Uploaded or webcam photos are kept. When all photos are used, they are used again.
  - The photo shows on the device screen at check-in / check-out and is the attendance photo sent to Bridge.
  - **Use folder photos** button in the Users list gives existing users with drawn avatars a folder photo.

## [middleware-v0.5.4] / [simulator-v0.10.4] - 2026-12-20

### NextIT Bridge (middleware)
- Added
  - **User page → Devices:** filter buttons **All / On device / Not on device / Pending** with counts. "Select all" ticks only the devices shown.

### Simulator
- Changed
  - **Punch Terminal:** choosing a device also filters the **Punch log** and the **Users** list to that device (both can be switched to all devices or another device).
  - **Users list:** new **Devices** column showing every device the user is on, and a filter for *All users*, *On a device* or *On no device*.
  - **Person at the device:** the device's own users are listed first ("Users on this device"), others under "Not on this device".

## [middleware-v0.5.3] / [simulator-v0.10.3] - 2026-12-20

### NextIT Bridge (middleware)
- Changed
  - Users are not pushed to **Pull** devices (Bridge does not poll them yet, so the commands waited forever); the reason is shown. A device that calls the Gateway is marked as Push.
  - A device set to Pull that never connected shows a warning on its page explaining how to switch it to Push.

### Simulator
- Added
  - **Devices page:** click the number under **Users** to see the users stored on that device (ID, name, privilege, fingers / face / palm / card / password, and whether they came from NextIT Bridge or were enrolled on the device and sent).
  - Pull devices are marked *not connected to Bridge* with a **Use Push** button. The sample access device (Server Room Door) now uses Push.
- Fixed
  - After moving from the built-in test server to NextIT Bridge, users enrolled on the devices and their punches are sent to Bridge again (the test server had accepted them, so they never reached Bridge).

## [middleware-v0.5.2] / [simulator-v0.10.2] - 2026-12-19

### NextIT Bridge (middleware)
- Added
  - **Copy for search** and **Copy full error** buttons on each error log entry.
  - The user page shows when a device is *never connected* or *offline*, and explains why a push is still waiting.
- Fixed
  - A browser tab closing or reloading (for example Visual Studio's browser refresh) is no longer logged as an error ("The remote party closed the WebSocket connection…").

### Simulator
- Fixed
  - **Users didn't sync between the simulator and Bridge**: settings saved by older versions kept devices on the built-in test server (mock), so they never really connected to Bridge. They are now moved to NextIT Bridge once, automatically.
  - A yellow message shows whenever devices use the built-in test server or Push is off, with a **Send to NextIT Bridge** button.

## [middleware-v0.5.1] / [simulator-v0.10.1] - 2026-12-19

### NextIT Bridge (middleware)
- Added
  - **Users** column on the Devices page (Bridge users on the device / users the device reports) and a **Users on this device** list on each device page.

### Simulator
- Changed
  - **Employees are now called Users** everywhere in the simulator.
  - Users that NextIT Bridge sends to a device also become simulator users (name, card, password, finger / face / palm), so they can punch at the devices.
  - **Users** column on the Devices page (users stored on each device).

## [middleware-v0.5.0] / [simulator-v0.10.0] - 2026-12-19

### NextIT Bridge (middleware) – Users
- Added
  - **Users** (`USR_Users`): list with search, **Add user** (employee number = user ID on devices, name, department, card, device password encrypted, role, status), edit, delete (also removes the user from every device).
  - **Fingerprints, face, palm** per user (`USR_Credentials`), received from devices.
  - **Push to devices**: on a user's page, tick devices and press *Push to selected devices* (user + templates) or *Remove from selected devices*. Each device shows *Waiting for device → Sent → On device* or *Failed* (`USR_DeviceSync`); the page refreshes while copies are on their way.
  - **Enrollment from a device**: a new user enrolled on a device (ZKTeco OPERLOG) becomes an **enrollment request** (`USR_EnrollmentRequests`) with a notification, a dashboard banner and a menu badge. Open it to **Approve as new user**, **Merge into existing user**, or **Reject** (optionally deleting the user from the device). New templates of a user Bridge already knows are added straight away with an information notification.
  - User pages and enrollment requests show the person's **punches**.
  - Dashboard: users and users waiting for approval.
- Changed
  - Device commands have no length limit (template commands carry templates).

### Simulator
- Added
  - **Enroll on the device**: Punch Terminal / device popup → *Users on this device* → **Enroll**: pick a person or a new one, choose finger (0–9), face, palm, card, password, device admin; the device stores the user and uploads it to NextIT Bridge (OPERLOG). A new person also joins the simulator's employees so they can punch.
  - Each device keeps its own **user memory**; NextIT Bridge's user commands (DATA UPDATE USERINFO / FINGERTMP / FACE / BIODATA, DATA DELETE USERINFO) add, change and remove users there. Users can also be deleted on the device.
  - Device INFO reports users, fingerprints and faces stored on the device.

## [middleware-v0.4.1] / [simulator-v0.9.1] - 2026-12-19

### NextIT Bridge (middleware)
- Added
  - **Devices → Discover devices** (Admin):
    - **Simulated devices**: every device in the simulator (SIM_Devices), whether it is already in Bridge, **Add** or **Add all** (added approved, with name, location, use, direction, time zone, IP and protocol).
    - **Network scan**: an IP range and ports (default 4370 ZKTeco, 80 web, 8000 Hikvision); lists addresses that answer, and simulated devices whose virtual IP is in the range.
    - **Add a device by hand**: serial number, IP, port, brand, model, Push or Pull, location, use, direction, time zone.
  - **Delete device** (device page and device list, Admin): removes the device with its punches, photos (also the files), uploads, commands and history. A device that is still running comes back as a new device waiting for approval.
  - Devices have a **port** (for Pull mode); the device page shows the real connection mode.
- Changed
  - Visual Studio's browser-refresh connection errors are no longer written to the error log.
  - The .NET SDK in `global.json` may roll forward to a newer major version (projects still target .NET 10).

### Simulator
- Changed
  - New installs send to NextIT Bridge (HTTP server) by default instead of the built-in mock server.

## [middleware-v0.4.0] / [simulator-v0.9.0] - 2026-12-15

### NextIT Bridge (middleware)
- Added
  - **Simulator data in the database**: tables `SIM_Devices`, `SIM_People`, `SIM_LogBuffer` (punch attempts and the device log memory) and `SIM_Settings` (protocol, access control, activity log).
  - **Simulator API** in the Gateway (`/sim/api/state`, `/sim/api/{devices|people|attempts}/sync`, `/sim/api/settings/{key}`). The simulator sends only what changed.
  - **Settings → Simulator** (Admin): switch the Simulator API on or off (default: on for development PCs, off on installed servers), see how many simulator records exist, delete all simulator data.
- Not in this release (next): network scan, manual add and Pull mode.

### Simulator
- Changed
  - **No more browser storage**: devices, people, punches, access control, protocol settings and the activity log are loaded from and saved to NextIT Bridge. Every browser and every colleague using the same Bridge sees the same simulator. Only the Bridge address is remembered in the browser.
  - On the first connection, data an older version kept in this browser is moved into Bridge once (when Bridge has no simulator data yet).
  - **Connect screen** when Bridge is not reachable, with the Gateway address to use; a status pill (bottom right) shows when data was last saved. Changes made while Bridge is briefly unreachable are kept and retried.
- Removed
  - The "browser storage is full" warning (no longer possible).

## [middleware-v0.3.3] - 2026-12-05

### NextIT Bridge (middleware)
- Added
  - **NextIT Bridge Manager** (`NextIT.Bridge.Manager.exe`, Windows app): shows whether the Gateway is running and whether its database is ready, whether the port is free or used by another program, and the Windows service state (start / stop / restart when installed). Sets the Gateway's **listen address and port**, lists the server address to enter on devices and in the simulator, and adds a Windows Firewall rule for the port.
  - Gateway address and port are saved per PC in `C:\ProgramData\NextIT\Middleware\gateway.json`; the Gateway reads it at start (it wins over appsettings.json). The dashboard shows the saved port.

## [middleware-v0.3.2] / [simulator-v0.8.0] - 2026-12-05

### NextIT Bridge (middleware)
- Added
  - **Device details from the device**: model, firmware, device IP, users, fingerprints, faces and logs in memory (heartbeat INFO and the INFO command). Name, location, use (attendance / access), **direction (In / Out / In and out)** and time zone that the simulator reports fill the details until an Admin saves the form.
  - **Sync and operations** on the device page: Upload new logs now, Re-send all logs, Sync device clock, Read device info, Reboot. Devices waiting for approval only accept Read device info; new devices are asked for it on their first contact.
  - Direction and use shown in the device list; connection mode shown (Push; Pull comes in v0.4.0).
- Fixed
  - **Offline detection**: the watchdog now runs in the Gateway (it did not run when only Web and Gateway were started) and checks every 10 seconds; default limit 60 seconds. Pages also show a device as offline as soon as its last contact is older than the limit.
  - Device list filter tabs were drawn on top of the search box; they are now buttons.

### Simulator
- Added
  - Devices **run Bridge commands** instead of only acknowledging them: REBOOT reboots, INFO reports model, firmware, IP, counts, name, location, use, direction and time zone, CHECK uploads at once, DATA QUERY ATTLOG re-sends all stored logs, SET OPTIONS DateTime resets the clock drift.
  - Heartbeats carry the ZKTeco INFO parameter (firmware, users, logs, IP).

## [middleware-v0.3.1] / [simulator-v0.7.3] - 2026-12-05

### NextIT Bridge (middleware)
- Changed
  - **Gateway port is now 7081** (was 8081, which other software often uses). Devices and the simulator connect to `http://<bridge-pc>:7081`. To use another port on one PC, set `Kestrel:Endpoints:Http:Url` in the Gateway's `appsettings.Development.json` (not committed).
- Fixed
  - Setup wizard detects when the code has database changes with no migration, instead of crashing with "Invalid object name".

### Simulator
- Changed
  - Default HTTP server URL is `http://localhost:7081` (NextIT Bridge Gateway). The mock ADMS test server now uses port 7082.
  - Texts say "NextIT Bridge" instead of "middleware".

## [middleware-v0.3.0] - 2026-12-05

### NextIT Bridge (middleware) – Devices
- Added
  - **ZKTeco Push (ADMS) in the Gateway** (port 8081): handshake `GET /iclock/cdata`, uploads `POST /iclock/cdata` (ATTLOG, OPERLOG and other tables), photos `POST /iclock/fdata`, heartbeat with commands `GET /iclock/getrequest`, command results `POST /iclock/devicecmd`. Works with the simulator's HTTP mode and real ZKTeco push terminals.
  - **Automatic registration**: an unknown device is added as *Waiting for approval* and Admins are notified. Its data is kept. **Approve / Block / Unblock** on the device page; blocked devices get HTTP 403.
  - **Devices** page (status tabs, search, online/offline, punches today) and **device details** (name, location, time zone, attendance or access, simulator flag, history, recent punches, last uploads).
  - **Commands** to devices: INFO (model and firmware), CHECK, REBOOT; status Pending → Sent → Succeeded / Failed; no answer in 10 minutes = Failed. Approving a device asks it for INFO.
  - **Device logs** page: every punch as the device sent it, with device / user / date filters and punch photos. Repeated uploads of the same punch are stored once. Times are converted to UTC with the device's time zone.
  - **Online / offline**: a device silent for 90 seconds (setting `Devices.OfflineAfterSeconds`) is marked offline by the Worker and Admins are notified; the notification resolves itself when it reconnects.
  - **Notifications**: bell icon with unread count (refreshes every 20 seconds), Notifications page, mark read / all read.
  - Dashboard: devices online, waiting for approval, punches today.
  - New adapter project `NextIT.Adapters.ZKTeco` with the push message formats, plus unit tests.
- Changed
  - **Tables renamed by module**: `DEV_Devices`, `DEV_StatusHistory`, `EVT_RawLogs`, `EVT_Punches`, `EVT_Photos`, `EVT_AttendanceEvents`, `EVT_SyncCheckpoints`, `CMD_Commands`, `NTF_Notifications`, `NTF_Reads`, `SYS_AppUsers`, `SYS_AuditLog`, `SYS_Settings`, `SYS_Heartbeats`, `SYS_Outbox`, `SYS_DeadLetters`, `SYS_Logs`, `SYS_ErrorLogs`. The old Alerts table is replaced by notifications.
  - Punch photos are saved in `C:\ProgramData\NextIT\Middleware\photos\<serial>\<yyyy-MM>\`.
  - Option lists in filters now keep the chosen value correctly.

### NextIT Bridge (middleware) – naming
- Changed
  - Product name is now **NextIT Bridge**: admin UI title and menu, sign-in page, Windows service names (*NextIT Bridge Gateway*, *NextIT Bridge Worker*), solution `NextIT.Bridge.slnx` and launch profiles. Project, namespace, database and settings-folder names are unchanged.

## [middleware-v0.2.0] - 2026-12-02

### Middleware
- Added
  - **Two log files per service** in `C:\ProgramData\NextIT\Middleware\logs\<Service>\`: `error-YYYYMMDD.log` (errors only, kept 90 days) and `info-YYYYMMDD.log` (everything else, kept 30 days).
  - **Database log tables** `mw.sys_logs` (information, warnings; kept 90 days) and `mw.sys_errorLogs` (errors with exception and stack trace), written in the background once the database is ready.
  - **Monitoring → Error logs** (Admin): filter by status, service, dates and text; details with stack trace; mark as resolved with a note, reopen, resolve all shown. Dashboard shows a banner when errors are open.
  - **Monitoring → System logs** (Admin): browse information and warnings.
  - Signed-in user and request path are stored with every log entry.
- Changed
  - A failed database test or database creation during setup is logged as an error (server, database and authentication type, never the password).
- Fixed
  - Forms now include the anti-forgery token (Test connection, Save, Login, Sign out returned an empty 400 response).
  - EF Core Tools package added so `Add-Migration` works in Package Manager Console.

## [middleware-v0.1.0] - 2026-12-01

### Middleware
- Added
  - Visual Studio solution `NextIT.Middleware.slnx` (Simulator + Middleware); TMS stays in its own solution.
  - Projects: **Web** (ASP.NET Core MVC admin, Gradient Able theme), **Gateway** (device connection service, port 8081, `/health`), **Worker** (background service), **Core** (entities), **Infrastructure** (EF Core SQL Server, schema `mw`), **Adapters.Abstractions** (`IDeviceAdapter` for any device brand).
  - **Setup wizard** (local only): SQL Server with Windows or SQL authentication, Test connection, create / upgrade database, first Admin account.
  - **Configuration → Database** page for Admins; settings stored per machine, SQL password encrypted with Data Protection. No secrets in the repo.
  - Local sign-in (Admin, Operator roles), audit log, service heartbeats on the dashboard, Serilog logs, `/health`.
  - Web, Gateway and Worker can run as Windows Services.
  - Unit tests and **Middleware CI** workflow (build + test on GitHub).

## [simulator-v0.7.2] - 2026-12-01

### Simulator
- Added
  - **Device UI** in a neumorphic (soft UI) style, drawn like a real terminal: camera and status LED, screen with clock, date, punch state, network / middleware / log-memory indicators, result with the employee photo; **Check In, Check Out, Break Out, Break In, OT In, OT Out** keys; numeric keypad (user ID, PIN / OK); **Finger, Face, Card, Palm, Iris** sensors. Access devices show In / Out reader, door and Duress keys.
  - Tester panel beside the device: person at the device (with photo), result override, combined verify modes, last punches on this device.
  - **Punch Terminal** page now uses the device UI.
  - **Fleet Control**: new device button on each row opens the device UI in a popup with every row operation — Start / Stop, Reboot, network cut / restore, clock drift and Sync, log memory Fill / Delete logs — plus device info and middleware link status.
- Notes
  - Colours and shadows follow Themesberg's Neumorphism UI (MIT licence); the styles are written for this component only and do not change the rest of the app.

### Repository
- Added
  - **Online demo**: GitHub Actions publishes the simulator to GitHub Pages on every push to `main` (`.github/workflows/simulator-pages.yml`).
  - `scripts/run-simulator.ps1`: one command to run the simulator (optionally a given release and the mock ADMS server) on any Windows PC.

## [simulator-v0.7.1] - 2026-12-01

### Simulator
- Changed
  - **"Verification" renamed to "Punch Terminal"** (`/terminal`; the old `/verification` link redirects).
  - Punch Terminal: **Recent punches** list under the device screen; the **Punch log** tab (was "Attempts & logs") opens first, or Employees when there are none yet.
- Fixed
  - **Punch logs could disappear after a reload**: every attempt stored its own copy of the employee photo, which filled the browser's storage (about 5 MB) so new logs were no longer saved. Photos are now looked up from the employee, old copies are removed on load, and a red banner warns if browser storage is full.

## [simulator-v0.7.0] - 2026-11-30

### Simulator
- Added
  - **Access Control** page (`/access-control`) with four tabs:
    - **Doors**: every Access device gets its doors (inBio 160 = 1, inBio 260 / C3-200 = 2, inBio 460 / C3-400 = 4). Live lock and door-sensor state, *Remote open*, *Exit button*, *Open door* (forced if locked), *Close door*, door mode (Normal / Locked down / Emergency open), *Emergency open all*, *Lock down all*, and anti-passback per device.
    - **Access groups**: name, time zone, all or selected doors, all or selected employees.
    - **Time zones & holidays**: weekly allowed windows per day (defaults: 24/7 and Office hours Sun–Thu 07:00–19:00), "closed on holidays", holiday list (Qatar National Day pre-added).
    - **Events & alarms**: granted / denied / door events; alarms (forced open, held open, duress, anti-passback, lock down, emergency open) stay highlighted until acknowledged.
  - Punches on Access devices are decided by access control: door mode → access group → time zone / holiday → anti-passback. Denials: No Access, Outside Time Zone, Holiday, Anti-passback, Door Locked.
  - Granted access releases the lock for 5 s and simulates the person walking through; a door open longer than 15 s raises "held open".
  - Punch console on an Access device: reader (In / Out), door, and **Duress** (door opens, silent alarm).
  - Dashboard Alerts include active door alarms.
- Changed
  - Device time for all events uses one helper (time zone + drift).

## [simulator-v0.6.0] - 2026-11-30

### Simulator
- Added
  - **Scenarios** page (`/scenarios`) with 8 scenarios: Full working day, Morning rush, Late arrivals (with shift start), Missed punches, Night shift (crosses midnight), Duplicate punches, Verification failures (each followed by a successful retry), and **Load test** (punches per second for a duration).
  - Settings per scenario: date, number of active employees, devices, % affected, playback speed (1 / 5 / 20 / 100 per second or max), and "start stopped devices first".
  - Run / Pause / Resume / Stop with a progress bar, matched / rejected counters and a live feed.
  - Scenario punches carry the scenario's date and time, and go through the same checks, device buffer and Push upload as console punches.
- Changed
  - Attempts are written to browser storage at most twice a second, so load tests stay fast.

## [simulator-v0.5.1] - 2026-11-30

### Simulator
- Changed
  - **Device log buffer works like a real terminal**: punches stay in the device log after the middleware receives them (they used to be removed on upload, so the buffer looked empty). Fleet / Devices show stored logs and how many are still queued; *Clear* deletes the logs on the device.
  - **Verification page is compact**: one-row console (device, user with photo, Verify), short mode buttons, Result and Punch state as dropdowns, smaller device screen, and Employees / Attempts & logs in tabs.
  - **Protocol page** explains what it is and how to use it, and says why a device is not connected (stopped, network lost, Push disabled).
  - Dashboard "Middleware link" card shows live connected devices and the server in use.
  - **Next IT icon** in the header and as the browser tab icon (`src/assets/images/nextit-icon.png`, falls back to nextit.qa if the file is missing).
- Added
  - **Import photos**: pick many photos at once; they replace the illustrated avatars of employees in list order (resized to 160 px JPEG).

## [simulator-v0.5.0] - 2026-11-30

### Simulator — Employees
- Added
  - **Generate random employees** (1–500 at a time): realistic names, user IDs continuing from the highest ID, random cards, PINs and biometrics, a few expired.
  - **Employee photos**, pre-added for every employee as generated illustrated portraits (no real people's images). In the user form: *New avatar*, *Upload* (resized to a 240 px JPEG) or *Take photo* with the webcam.
  - **Active** button per employee, plus *Activate all* / *Deactivate all*. Only active employees can punch; others get "Not activated" on the device screen. Random employees start inactive; sample users start active.
  - Employee list: search, All / Active / Inactive filter, photo, "show more" paging.
  - **Photo capture**: every punch attempt carries the employee's photo; it shows on the device screen and in the attempts table (kept for the newest 150 attempts).
- Changed
  - Users saved by v0.4.0 get an avatar and stay active.

### Simulator — Push protocol (ZKTeco ADMS)
- Added
  - **Push engine** for online Push devices: handshake (`GET /iclock/cdata?options=all`), attendance upload (`POST /iclock/cdata?table=ATTLOG`), photo upload (`POST /iclock/fdata?table=ATTPHOTO`), heartbeat (`GET /iclock/getrequest`) and command replies (`POST /iclock/devicecmd`).
  - Records stay in the device buffer until the server answers `OK`; on failure the device retries after the server's ErrorDelay. Network loss or power off ends the session; queued records are sent after the next handshake.
  - **Protocol page** (`/protocol`): Built-in mock or real HTTP server, server URL + *Test*, realtime upload, batch size, photo upload, mock failure rate; per-device session status (connected, heartbeat, queued, sent, last error, *Upload now*, *Reconnect*); **traffic log** of every request/response.
  - **Mock ADMS server** `tools/mock-adms/server.mjs` (Node, no packages): answers all endpoints, can fail a % of requests and queue a command, saves records to `received/attlog.csv` and photos to `received/photos/`, web page on `/`.
  - The "Sent" column in Verification shows Queued → Sent.
- Changed
  - Verify codes aligned with ADMS servers: Password 0, Fingerprint 1, Card 2, Password+Fingerprint 3, Fingerprint+Card 4, Face 15, Palm 25.
  - Heartbeats are now real requests from Push devices; Fleet shows "Pull" for Pull devices.

## [simulator-v0.4.0] - 2026-11-30

### Simulator
- Added
  - **Verification** page (`/verification`):
    - **Punch console**: pick a device and a user, a verification mode, a result and a punch state, then *Verify & punch*.
    - Verification modes: Fingerprint, Face, Card, Password / PIN, Palm, Iris, and combined modes (Card + Fingerprint, Fingerprint + Password, Card + Password, Face + Card, Face + Fingerprint).
    - Results: **Auto** (decided from the user's enrollment and expiry) or forced Match, No Match, Low Quality, Spoof, Not Enrolled, Expired.
    - Punch states: Check-In, Check-Out, Break-Out, Break-In, OT-In, OT-Out, or **Auto** by device time (00:00 Check-In · 11:30 Break-Out · 12:30 Break-In · 15:00 Check-Out · 19:00 OT-In · 22:00 OT-Out). Access devices log In / Out from their direction.
    - **Device screen** that shows the clock, state and the result the way a terminal would ("Thank you", "Please try again", "Access denied" …).
    - **Enrolled users**: enroll / edit / delete users (user ID, name, card, password, fingerprint / face / palm / iris, valid-until date) and 5 sample users covering the edge cases (expired, no card, face-only …).
    - **Verification attempts & attendance logs** table with device filter.
  - Rules the device enforces: must be running; buffer must have space; network loss does not block punches (logs queue in the buffer).
  - A Match writes a ZKTeco-style attendance log (log ID, user ID, device time with drift, punch state code, verify code) and adds 1 to the device buffer.
- Changed
  - Dashboard "Punches today" counts real punches.
  - Clearing a device buffer in Fleet Control also removes its stored logs.

## [simulator-v0.3.0] - 2026-11-30

### Simulator
- Added
  - **Fleet Control** (`/fleet`):
    - Start, stop and reboot devices (reboot takes 8 s, with countdown).
    - Simulate **network loss** and restore per device; state shows Online / Offline / Stopped / Rebooting.
    - **Clock drift** buttons (−5m, −1m, +1m, +5m) and **Sync** per device.
    - **Buffer full**: fill or clear a device's log buffer.
    - Select several devices (or all) and start / stop / reboot them together.
    - **Bulk create** up to 200 devices with a name prefix, consecutive IP addresses, and optional auto-start.
    - Summary cards: Online, Offline, Stopped, Buffer full.
  - Heartbeat engine: online devices record a heartbeat every 10 s (sent to the middleware from v0.5.0).
  - **Activity log**: every device event (added, started, network lost, reboot, drift, buffer full …), kept in the browser, newest first.
- Changed
  - Dashboard: Online and Alerts cards use live state; "Recent activity" table replaces the placeholder.
  - Devices list shows the live state badge.
  - Devices saved by v0.2.0 are upgraded automatically.

## [simulator-v0.2.0] - 2026-11-30

### Simulator
- Added
  - **Device Manager** (`/devices`): add, edit and delete virtual devices in a modal form.
  - Device fields: serial number (auto-generated, unique), name, location, type (Attendance / Access), model, firmware, direction (In / Out / In-Out), protocol (Push / Pull), IP address, time zone, clock drift, log buffer capacity.
  - Validation: required fields, serial format and uniqueness, IPv4 format, drift and buffer ranges.
  - Device list with search (name, serial, location, IP), type filter, live device clock (time zone + drift) and buffer usage bar.
  - "Add sample devices" button for a quick start (2 attendance gates, 1 access door).
  - Devices are saved in the browser (localStorage), so they survive a refresh.
  - Dashboard device count and buffered-log total now come from the device store.
- Changed
  - Browser tab title reads "… | NextIT Simulator".

## [simulator-v0.1.1] - 2026-11-30

### Simulator
- Changed
  - Switched to the **Gradient Able** free admin theme by CodedThemes (MIT): blue gradient header, collapsible sidebar, breadcrumb page header, cards, footer.
  - Upgraded to Angular 22.3, Bootstrap 5.3, ng-bootstrap 21.
- Security
  - Angular 22.0.2 → 22.3.0 and a fresh lock file: npm audit down from 60 to 7 (moderate, ESLint dev tooling only); 0 in the shipped app (`npm audit --omit=dev`).
  - Dashboard now shows stat cards (devices, online, punches today, alerts), a recent-events table, middleware link and log buffer cards (static placeholders).
  - Each simulator page shows its scope and the version it is planned for.
- Added
  - Sidebar groups: Overview, Simulator, Integration, and **UI Kit (reference)** with the theme's buttons, badges, breadcrumb, collapse, tabs, typography, forms and tables pages.
  - `THEME-LICENSE.md` and theme credit in the footer.
  - `src/Simulator/README.md` with folder layout and how to add a screen.
- Removed
  - Theme demo content not needed: analytics dashboard, charts, sign-in/sign-up pages, chat panel, demo images, third-party tracking script in `index.html`.

## [simulator-v0.1.0] - 2026-11-30

### Simulator
- Added
  - Angular 21 app scaffolded in `src/Simulator` (standalone components, routing, SCSS).
  - App shell with sidebar navigation and version footer.
  - Placeholder pages (lazy-loaded): Dashboard, Devices, Fleet Control, Verification, Scenarios, Access Control, Protocol.

### Repository
- Added
  - README with Phase 1 simulator scope, modules and milestones.
  - Versioning, branching and commit conventions.
  - `.gitignore` for Angular and .NET; `src/`, `db/`, `docs/` folders.

[simulator-v0.7.2]: https://github.com/ShajiShaikhQA/NextIT-TMS/releases/tag/simulator-v0.7.2
[simulator-v0.7.1]: https://github.com/ShajiShaikhQA/NextIT-TMS/releases/tag/simulator-v0.7.1
[simulator-v0.7.0]: https://github.com/ShajiShaikhQA/NextIT-TMS/releases/tag/simulator-v0.7.0
[simulator-v0.6.0]: https://github.com/ShajiShaikhQA/NextIT-TMS/releases/tag/simulator-v0.6.0
[simulator-v0.5.1]: https://github.com/ShajiShaikhQA/NextIT-TMS/releases/tag/simulator-v0.5.1
[simulator-v0.5.0]: https://github.com/ShajiShaikhQA/NextIT-TMS/releases/tag/simulator-v0.5.0
[simulator-v0.4.0]: https://github.com/ShajiShaikhQA/NextIT-TMS/releases/tag/simulator-v0.4.0
[simulator-v0.3.0]: https://github.com/ShajiShaikhQA/NextIT-TMS/releases/tag/simulator-v0.3.0
[simulator-v0.2.0]: https://github.com/ShajiShaikhQA/NextIT-TMS/releases/tag/simulator-v0.2.0
[simulator-v0.1.1]: https://github.com/ShajiShaikhQA/NextIT-TMS/releases/tag/simulator-v0.1.1
[simulator-v0.1.0]: https://github.com/ShajiShaikhQA/NextIT-TMS/releases/tag/simulator-v0.1.0
