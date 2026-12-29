# LauncherKit

Shared, domain-agnostic foundation for dual-island WPF + WebView2 desktop launchers.

## Layers

- **`src/LauncherKit.Core/`** — Core .NET library (`net10.0-windows10.0.17763.0`, x64, zero external NuGet dependencies):
  - `LauncherKit.Core.Bridge` — Generic RPC messages, argument reader, structured exception mapping, and processor.
  - `LauncherKit.Core.WebView` — Ghost-window style policy and renderer suspension policy.
  - `LauncherKit.Core.Icons` — Website favicon probing, format detection, local icon import, and cleanup.
  - `LauncherKit.Core.Bilibili` — Safe cache path helpers and read-only, secret-redacting SQLite 3 `account.db` reader.
  - `LauncherKit.Core.IO` — Atomic file/directory helpers (`AtomicFileOps`: reparse-point guard, path containment, SHA-256, bounded shared copy, atomic directory replacement with rollback preservation, safe directory enumeration).
  - `LauncherKit.Core.Logging` — Ring-buffered rolling file logger (`RollingLogBuffer`: 5 MB `.bak` rotation, disk stack traces, multiline tailing).
  - `LauncherKit.Core.Updates` — Selectable GitHub mirrors, `latest.json` manifest + Releases API fallback, archive verification, atomic install/rollback, worker handshake, and optional legacy retirement.
- **`src/LauncherKit.Host.Wpf/`** — Shared WPF/WebView2 dual-island host helpers (`DualIslandGeometry`, `DualIslandWindowHelper`, `HostStartupGuard`, `WebViewGhostWindowGuard`, `TrayFlyoutHelper`, `TrayMenuWindow`).
- **`ui/`** — Shared React 19 + TypeScript UI primitives (`frost`, `StageFrost`, `ModalShell`, `ToastStack`, `SettingsLayout`, `AccountPrimitives`, `PlaytimePill`, `AppUpdatePanel`, `UpdateAvailablePill`, `SidebarBottomButton`, `ManageToolsModalContent`, `NoticePanel`, `useVerticalDockDrag`, `islandGeometry`, `modalEscape`, `settingsLogic`, `updateCheck`, `format`, `useLowResourceMode`, `createBridgeClient`, `styles/kit.css`) and test runner (`ui/scripts/run-frontend-tests.mjs`), consumed directly from source via Vite aliases and TypeScript paths.
- **`scripts/`** — Packaging, sync, and guardrail scripts (`package-windows-release.ps1`, `check-kit-sync.ps1`, `check-no-backdrop-filter.ps1`, `check-no-domain-leak.ps1`).

## Consumer Integration

Mount `LauncherKit` as a Git submodule at `shared/launcher-kit`:

```powershell
git submodule add <repo-url> shared/launcher-kit
```

### .NET Projects

Reference the shared assemblies directly:

```xml
<ItemGroup>
  <ProjectReference Include="..\..\shared\launcher-kit\src\LauncherKit.Core\LauncherKit.Core.csproj" />
  <ProjectReference Include="..\..\shared\launcher-kit\src\LauncherKit.Host.Wpf\LauncherKit.Host.Wpf.csproj" />
</ItemGroup>
```

`Directory.Build.props` guards `Version` and `Authors` with `MSBuildProjectName.StartsWith('LauncherKit.')` so child apps keep their own versioning.

### Frontend (`vite.config.ts`, `tsconfig.json`, `index.css`)

```ts
// vite.config.ts
resolve: {
  alias: {
    '@launcher-kit/ui': path.resolve(__dirname, '../shared/launcher-kit/ui/src'),
  },
}
```

```json
// tsconfig.json
"compilerOptions": {
  "paths": {
    "@launcher-kit/ui": ["../shared/launcher-kit/ui/src/index.ts"],
    "@launcher-kit/ui/*": ["../shared/launcher-kit/ui/src/*"]
  }
}
```

```css
/* src/index.css (Tailwind v4) */
@source "../../shared/launcher-kit/ui/src";
@import "../../shared/launcher-kit/ui/src/styles/kit.css";
```

### Making Shared Changes (Option 4, Method 1)

Never edit files directly inside a consumer's `shared/launcher-kit` checkout or add local path override hacks.

1. Edit and test changes in `E:\Agent项目\LauncherKit` on a feature branch.
2. Push the feature branch to the `LauncherKit` remote.
3. Point downstream consumer app(s) temporarily at that branch commit to verify builds and tests end-to-end.
4. Merge the verified branch into `main` on `LauncherKit`, tag `vX.Y.Z`, and bump the submodule pointer in consumer apps.

## Verification

```powershell
dotnet test LauncherKit.sln -c Release -p:Platform=x64
node ui/tests/run.mjs
powershell -ExecutionPolicy Bypass -File .\scripts\check-no-domain-leak.ps1
powershell -ExecutionPolicy Bypass -File .\scripts\check-no-backdrop-filter.ps1 -Paths ui/src
```

## License

Apache License 2.0 — Copyright 2026 carrotluo5.
