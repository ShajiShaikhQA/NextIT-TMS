# NextIT Device Simulator

Angular app that emulates ZKTeco-style attendance and access-control devices for the NextIT TMS (Phase 1).

- **Framework:** Angular 22, Bootstrap 5, ng-bootstrap
- **Theme:** [Gradient Able (free)](https://github.com/codedthemes/gradient-able-free-admin-template) by CodedThemes, MIT licence — see [`THEME-LICENSE.md`](THEME-LICENSE.md)
- **Device UI:** neumorphic style after [Neumorphism UI](https://github.com/themesberg/neumorphism-ui) by Themesberg (MIT), scoped to `features/device-terminal`
- **Node.js:** 22.22.3 or newer (or 24.15+)

## Run

```bash
npm install
npm start          # http://localhost:4200
npm run build-prod # production build in dist/
```

## Folder layout

```
src/app/
├── core/
│   ├── models/          # VirtualDevice, SimUser, VerifyMode, AttendanceLog …
│   └── services/        # DeviceStore, FleetService (engine), ActivityLog,
│                        #   UserStore, AttendanceService (verify + punch),
│                        #   PushService + AdmsTransport (ADMS push), ProtocolSettingsStore,
│                        #   ScenarioService (scenarios / load), AccessService (doors, groups, alarms)
├── features/            # simulator screens (dashboard, devices, fleet, verification,
│                        #   scenarios, access-control, protocol)
├── theme/
│   ├── layout/admin/    # header, sidebar, footer (Gradient Able layout)
│   │   └── navigation/navigation.ts   # sidebar menu – add new screens here
│   └── shared/          # app-card, breadcrumb, spinner, SharedModule
└── demo/                # theme reference pages (UI Kit menu): buttons, badges,
                         #   tabs, typography, forms, tables – copy markup from here
src/scss/                # theme styles; NextIT additions in scss/_nextit.scss
```

## Testing Push against a server

```bash
node ../../tools/mock-adms/server.mjs   # from src/Simulator, or: node tools/mock-adms/server.mjs from the repo root
```
Then **Protocol → HTTP server → http://localhost:7082 → Test**. See `tools/mock-adms/README.md`.

## Adding a new screen

1. Create the component in `src/app/features/<name>/`, importing `SharedModule` to use `<app-card>`.
2. Add a route in `src/app/app-routing.module.ts`.
3. Add a menu entry in `src/app/theme/layout/admin/navigation/navigation.ts` (icons: Feather, e.g. `feather icon-tablet`).
