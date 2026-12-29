# NextIT-TMS

**Next IT – Time Management System** with Attendance & Access Control.

| App | Technology | Phase 1 status |
| --- | --- | --- |
| Device Simulator | Angular 22 + Bootstrap 5 (Gradient Able theme) | 🟡 In progress — `simulator-v0.7.2` (device UI, Punch Terminal, Access Control) — next: Pull protocol (v0.8.0) |
| **NextIT Bridge** (middleware) | ASP.NET Core MVC admin + Gateway + Worker Service | 🟡 In progress (v0.2.0) |
| TMS | ASP.NET Core MVC + Web API | ⚪ Not started |
| Database | SQL Server | ⚪ Not started |

---

## Phase 1 – Device Simulator

### Goal
Emulate ZKTeco-style attendance and access-control devices in the browser, so the Middleware and TMS can be built and tested end to end **without real hardware**. Real devices can be plugged in later with no Middleware change.

The simulator talks **only to the Middleware**, never to the TMS directly.

### Modules

| # | Module | What it does |
| --- | --- | --- |
| 1 | **Device Manager** | Create virtual devices: serial number, name, location, direction (In/Out), type (Attendance / Access), device clock, local log buffer |
| 2 | **Fleet Control** | Start, stop, reboot, simulate network loss, clock drift, buffer full; bulk-create devices |
| 3 | **Verification** | Card, Fingerprint, Face, Palm, Iris, PIN and combined modes (e.g. Card + Fingerprint) |
| 4 | **Verification Outcomes** | Choose the result per attempt: Match, No Match, Low Quality, Spoof, Not Enrolled, Expired |
| 5 | **Punch States** | Check-In, Check-Out, Break-Out / Break-In, OT-In / OT-Out; automatic state by time rules |
| 6 | **Scenario Runner & Load Generator** | Scripted scenarios: late arrivals, missed punches, night shifts, high-volume load |
| 7 | **Access Control** | Doors, access groups, time zones, holidays, anti-passback, door forced / held open, duress, emergency unlock |
| 8 | **Protocol – Push** | ZKTeco ADMS-style HTTP: heartbeat → send logs in batches → wait for `OK` → resend if no `OK` |
| 9 | **Protocol – Pull** | SDK-style: Middleware requests logs after a checkpoint (via a SignalR channel, since a browser app cannot be polled directly) |

### Phase 1 scope rules
- No authentication. A **username only** identifies the user for the audit trail.
- Runs on a local or internal network only.
- Full authentication (passwords, roles, SSO) is planned for Phase 2.

### Simulator milestones

| Version | Milestone |
| --- | --- |
| `simulator-v0.1.0` | ✅ Angular project scaffold, layout, navigation |
| `simulator-v0.1.1` | ✅ Gradient Able admin theme (header, sidebar, cards, UI Kit reference pages) |
| `simulator-v0.2.0` | ✅ Device Manager (create / edit / list virtual devices) |
| `simulator-v0.3.0` | ✅ Fleet Control (start, stop, reboot, network loss, drift, buffer full) |
| `simulator-v0.4.0` | ✅ Verification modes + outcomes + punch states |
| `simulator-v0.5.0` | ✅ Employees (random, photos, Active) + Push protocol (ADMS) with built-in and Node mock server |
| `simulator-v0.6.0` | ✅ Scenario Runner & Load Generator |
| `simulator-v0.7.0` | ✅ Access Control |
| `simulator-v0.8.0` | Pull protocol (SignalR channel) |
| `simulator-v1.0.0` | Phase 1 simulator complete and tested with Middleware |

---

## Phase 2 – Planned

| Feature | Description |
| --- | --- |
| **User & credential sync to the simulator** | When the middleware is in place, it pushes employees, cards, PINs, biometric templates and photos to devices through ADMS commands (`DATA UPDATE USERINFO`, `BIOPHOTO` …). The simulator will apply these commands, so its employees come from the middleware / TMS database instead of being generated locally. |
| **Full authentication** | Passwords, roles and permissions, SSO (moved from Phase 1). |

The device terminal screen idea is covered by the Verification page (punch console + device screen), so it was dropped from Phase 2.

More Phase 2 items will be added as they are agreed.

---

## Demo the simulator

**Online (no install):** https://shajishaikhqa.github.io/NextIT-TMS/
Published automatically from `main` by GitHub Actions (`.github/workflows/simulator-pages.yml`). Use the **Built-in mock** server on the Protocol page there; a browser on an `https://` page cannot reach `http://localhost` servers.
Each visitor's data stays in their own browser.

**On another PC (Windows):**
```powershell
winget install --id Git.Git -e
winget install --id OpenJS.NodeJS.LTS -e
# close and reopen PowerShell
git clone https://github.com/ShajiShaikhQA/NextIT-TMS.git
cd NextIT-TMS
powershell -ExecutionPolicy Bypass -File scripts\run-simulator.ps1                 # latest main
powershell -ExecutionPolicy Bypass -File scripts\run-simulator.ps1 -WithMockServer # + mock ADMS server
powershell -ExecutionPolicy Bypass -File scripts\run-simulator.ps1 -Version simulator-v0.7.1
```

---

## Repository structure

```
NextIT-TMS/
├── src/
│   ├── Simulator/          # Angular device simulator
│   ├── Middleware/         # ASP.NET Core: Web (admin UI), Gateway (device connection service), Worker, Core, Infrastructure, Adapters
│   ├── TMS/                # ASP.NET Core (separate solution, later)
│   └── Shared/             # shared contracts (later)
├── tests/                  # NextIT.Middleware.UnitTests (xUnit)
├── NextIT.Bridge.slnx      # Visual Studio solution: Simulator + NextIT Bridge
├── tools/
│   └── mock-adms/          # Node mock ADMS server for testing Push
├── scripts/                # run-simulator.ps1 (demo on any PC)
├── .github/workflows/      # simulator-pages.yml (online demo), middleware-ci.yml (build + tests)
├── db/                     # SQL scripts / migrations
├── docs/                   # design notes
├── CHANGELOG.md
└── README.md
```

---

## Versioning

- **Semantic Versioning** (`MAJOR.MINOR.PATCH`) per app.
- Git tags are prefixed by app: `simulator-v0.1.0`, `middleware-v0.1.0`, `tms-v0.1.0`.
- The simulator version lives in `src/Simulator/package.json` and must match its tag.
- Every release is recorded in [`CHANGELOG.md`](CHANGELOG.md).

### Branches
| Branch | Purpose |
| --- | --- |
| `main` | Stable, tagged releases only |
| `develop` | Integration branch for ongoing work |
| `feature/<app>-<short-name>` | One feature, e.g. `feature/simulator-device-manager` |
| `fix/<app>-<short-name>` | Bug fixes |

### Commit messages (Conventional Commits)
```
feat(simulator): add device manager list screen
fix(simulator): correct clock drift calculation
docs: update phase 1 simulator scope
```

---

## Getting started (Simulator)

Prerequisites: Node.js 22.22.3+ (or 24.15+), Angular CLI, Git, VS Code.

```bash
git clone https://github.com/ShajiShaikhQA/NextIT-TMS.git
cd NextIT-TMS/src/Simulator
npm install
npm start
```
Open http://localhost:4200. See [`src/Simulator/README.md`](src/Simulator/README.md) for the folder layout and how to add screens.


## Languages (English / Arabic)

Both apps switch between **English** and **Arabic** (right-to-left) from the globe icon in the header. Every text comes from a plain JSON file – edit it in Visual Studio or Notepad, one line per text:

```json
"Devices": "الأجهزة",
"{0} device(s) waiting for approval.": "{0} جهاز بانتظار الموافقة."
```

| App | Arabic texts | English wording (optional) | After saving |
| --- | --- | --- | --- |
| NextIT Bridge | `src/Middleware/NextIT.Middleware.Web/Resources/i18n/ar.json` | `…/Resources/i18n/en.json` | next page load (no restart) |
| Simulator | `src/Simulator/src/assets/i18n/ar.json` | `src/Simulator/src/assets/i18n/en.json` | reload the browser |

- Keep the left-hand side as it is (it is the English text the code looks up). Keep `{0}`, `{1}` (Bridge) or `{name}` (simulator) placeholders.
- A text without Arabic shows in English. **Bridge → Settings → Languages** shows where the files are on that server and lists texts still missing; the same list on the command line: `node tools/i18n/bridge-i18n-check.mjs` and, for the simulator, `npm run i18n:check` in `src/Simulator`.
- New page text in code: Bridge views use `@T("Text")` (or `@T("Saved {0}", name)`), controllers `T("…")`; simulator templates use `{{ 'Text' | t }}`, code `t('Text')`. Then run the check with `--write` / `npm run i18n:update` to refresh `en.json` and add the Arabic line.
- Dates, times and numbers keep the English format in both languages.
- **Change texts without editing files:** Bridge → **Settings → Languages** has an English and an Arabic box for every text. Saved texts go to the database (table `SYS_UiTexts`), win over the files and survive updates.
- **Data in two languages:** names people type in (devices, users, doors, access groups, time zones, holidays, operators – and shifts in TMS) have an English and an Arabic field, stored side by side (`Name` / `NameAr`). Pages in Arabic show the Arabic name when there is one.

---

## Getting started (NextIT Bridge)

**NextIT Bridge** is the product name of the middleware: it connects the attendance / access devices to NextIT TMS, turns raw device logs into clean attendance information and sends it on. Project and code names stay `NextIT.Middleware.*`.


Prerequisites: Visual Studio 2026 with the **ASP.NET and web development** workload, .NET SDK 10, SQL Server (Express is fine), Node.js (for the simulator project).

1. Clone the repo and open **`NextIT.Bridge.slnx`** in Visual Studio.
2. The repo holds **no secrets and no connection string**. On first run the middleware opens a **Setup wizard** (only reachable from the same PC) where you pick the SQL Server, Windows or SQL authentication, test the connection, create the database and the first admin.
3. Settings are saved per machine in `C:\ProgramData\NextIT\Middleware` (`database.json`; a SQL password is encrypted with ASP.NET Core Data Protection). Change them later under **Configuration → Database** (Admin only).
4. To run the simulator, Web, Gateway and Worker together, choose the **Everything (Simulator + Bridge)** launch profile next to the Start button.

| Service | Purpose | Default URL |
| --- | --- | --- |
| NextIT.Middleware.Web | Admin UI, setup wizard, configuration | https://localhost:7080 |
| NextIT.Middleware.Gateway | Device connection service (simulator now, real devices later) | http://localhost:7081 |
| NextIT.Middleware.Worker | Background jobs | – |

Optional overrides (CI, servers): environment variable `NEXTIT_MIDDLEWARE_HOME` moves the settings folder; `ConnectionStrings__Middleware` replaces the saved database settings.
