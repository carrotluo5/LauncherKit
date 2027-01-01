# Changelog

All notable changes to `LauncherKit` are documented in this file.

## [0.4.2] - 2027-01-01

Shared UI visual polish, border simplification, focus-visible accessibility rings, additive `AppUpdatePanel` source-control slot, and domain-agnostic `DESIGN.md` reference.

### Added
- **`DESIGN.md`**: domain-agnostic dual-island UI design system tokens, typography floor (`11px`), contrast rules, and WebView2 guardrails for downstream launchers.
- **`ui/src/components/AppUpdatePanel.tsx`**: optional `extraSourceControl` slot (`ReactNode`) for collapsible mirror selectors; `modeBadge` is now optional.
- **`ui/src/components/AccountPrimitives.tsx`**: additive `'plain'` tone on `AccountSlotBadge` for non-pill status metadata.

### Changed
- **`ui/src/components/AccountPrimitives.tsx`**, **`ui/src/components/AppUpdatePanel.tsx`**, **`ui/src/components/ManageToolsModalContent.tsx`**, **`ui/src/components/ModalShell.tsx`**, **`ui/src/components/NoticePanel.tsx`**, and **`ui/src/components/SettingsLayout.tsx`**: simplified nested borders/chrome, improved dark-surface contrast and disabled CTA states, aligned `NoticePanel` external-link columns, bumped `SettingsModalLayout` body height to `min(532px, calc(85vh - 92px))` with compact rows, added `Globe` placeholder and centered labels in `ManageToolsModalContent`, and added `focus-visible` accent rings across interactive controls.

## [0.4.1] - 2026-12-29

Audit polish release internalizing an unused UI helper export and updating the `README.md` module catalog.

### Changed
- **`ui/src/index.ts`** & **`ui/src/components/ManageToolsModalContent.tsx`**: internalized `ToolThumb` (used only within `ManageToolsModalContent`).
- **`README.md`**: updated `## Layers` to document `LauncherKit.Core.IO`, `LauncherKit.Core.Logging`, `HostStartupGuard`, `TrayFlyoutHelper`, `package-windows-release.ps1`, `ui/scripts/run-frontend-tests.mjs`, and current `@launcher-kit/ui` primitives.

## [0.4.0] - 2026-12-29

Parameterized Windows release packaging, shared WPF tray flyout Win32 positioning helper, and internal partial splits for update transport and website icon parsing (zero public API changes).

### Added
- **`scripts/package-windows-release.ps1`**: parameterized Windows x64 release packager supporting staging, reparse-point checks, forbidden runtime exclusions, required files/native DLL checks, NuGet/runtime/extra third-party notices, `ReleaseManifest.json`, zip + SHA-256 checksum, Inno Setup compilation, and optional `latest.json` emission.
- **`LauncherKit.Host.Wpf.TrayFlyoutHelper`**: shared Win32 `ApplyToolWindowStyle` (32/64-bit safe) and `ShowNearCursor` DPI-aware monitor clamping + 120 ms CubicOut entrance animation.
- **`src/LauncherKit.Core/Updates/AppUpdateTransport.cs`** and **`src/LauncherKit.Core/Icons/WebsiteIconParser.cs`**: internal partial splits reducing file size and separating concerns cleanly.

### Changed
- **`LauncherKit.Host.Wpf.TrayMenuWindow`**: delegates Win32 tool-window style and cursor-clamped popup animation to `TrayFlyoutHelper`.
- **`LauncherKit.Core.Updates.AppUpdateService`** and **`LauncherKit.Core.Icons.WebsiteIconService`**: internally split into partial files with identical public APIs.

## [0.3.0] - 2026-12-29

Cross-app consolidation of host startup guard, rolling log buffer, atomic file IO, vertical dock drag, tool management UI, notice panel, modal escape helper, island geometry constants, base CSS, and Vite SSR test runner.

### Added
- **`LauncherKit.Core.IO.AtomicFileOps`**: `IsReparsePoint`, `IsPathWithinRoot`, `ComputeSha256`, `CopyFileShared` (optional `maxBytes`, optional `writeThrough`), `ReplaceDirectoryAtomic` (preserves rollback directory when rollback fails), `TryDeleteDirectory`, and `EnumerateSafeFiles`.
- **`LauncherKit.Core.Logging.RollingLogBuffer`**: ring-buffered 1000-entry logger with `.bak` 5 MB rotation, disk stack traces, multiline tailing, `Log`/`LogWarn`/`LogError`/`GetAll`/`GetRecent`/`Clear`, and `Logged` event.
- **`LauncherKit.Host.Wpf.HostStartupGuard`**: OS version check, global exception handlers, UAC elevation/relaunch, argument quoting with backslash escaping, single-instance mutex acquisition/release, and startup dialogs.
- **`ui/src/utils/modalEscape.ts`**, **`ui/src/utils/islandGeometry.ts`**, **`ui/src/hooks/useVerticalDockDrag.ts`**, **`ui/src/components/ManageToolsModalContent.tsx`**, **`ui/src/components/NoticePanel.tsx`**, and **`ui/scripts/run-frontend-tests.mjs`**.

### Changed
- **`BilibiliCacheSafety`**: removed moved file/path helpers now exclusively owned by `LauncherKit.Core.IO.AtomicFileOps` (breaking change for callers using the removed methods on `BilibiliCacheSafety`).
- **`ui/src/styles/kit.css`**: absorbed shared `@layer base` reset, `.hg-dialog` (with `--dialog-bg` / `--dialog-border` variables), and `.hg-text-shadow`.

## [0.2.1] - 2026-12-28

Additive startup auto-update check helpers, concise update panel defaults, and account row subtitle tooltip support.

### Added
- **`ui/src/utils/updateCheck.ts`**: `StartupUpdateCheckOptions` and `scheduleStartupUpdateCheck` (delayed non-blocking startup check, silent error handling, unmount/in-flight cancellation).
- **`ui/src/components/UpdateAvailablePill.tsx`**: `UpdateAvailablePill` (`36px` top-bar pill with zero `backdrop-filter`).

### Changed
- **`ui/src/components/AppUpdatePanel.tsx`**: added optional `initialUpdate` and `onUpdateChange` props to sync startup check results with manual checks; simplified default status and action labels (`立即更新`, `更新日志`).
- **`ui/src/components/AccountPrimitives.tsx`**: added optional `subtitleTitle` prop and simplified default tooltip labels on `AccountSlotRow`.

## [0.2.0] - 2026-12-28

Additive UI unification and settings logic primitives for dual-island launchers.

### Added
- **`ui/src/utils/settingsLogic.ts`**: `PostLaunchAction`, `CloseWindowAction`, `resolvePostLaunchAction`, `postLaunchActionToPatch`, `closeActionToPatch`, `trayVisibilityToPatch`, and `formatPlaytimeSummary`.
- **`ui/src/components/SettingsLayout.tsx`**: `KitCheckbox`, `SettingsModalLayout`, `SettingsGroup`, `SettingsToggle`, `SettingsSegmented`, `SettingsActionRow`, `AccentSwatchGrid`, and `LogsViewer`.
- **`ui/src/components/AccountPrimitives.tsx`**: `AccountAddBar` and `AccountSlotRow` (non-wrapping status badges, single-line truncated metadata, custom `KitCheckbox`, inline rename, and two-step delete confirmation).
- **`ui/src/components/PlaytimePill.tsx`**: uniform `PlaytimePill` displaying weekly and total playtime with optional expand chevron and trailing slot.
- **`ui/src/components/AppUpdatePanel.tsx`**: callback-driven update panel with source pills, mode badge, optional route chain, and zero native selects/checkboxes.
- **`ui/src/components/SidebarBottomButton.tsx`**: unified bottom-left `48×48` sidebar action button (`LayoutGrid` default).
- **`ui/src/styles/kit.css`**: `.launcher-sidebar-island` solid dark surface eliminating desktop transparency bleed-through.

## [0.1.0] - 2026-12-28

Initial extraction of shared launcher infrastructure into a standalone, domain-agnostic repository.

### Added
- **`LauncherKit.Core`** (`net10.0-windows10.0.17763.0`, x64):
  - `LauncherKit.Core.Bridge`: `RpcRequest`, `RpcResponse` (with `ErrorCode` and `ErrorData`), `RpcEvent`, `IRpcStructuredException`, `BridgeArgReader`, `IBridgeMethodHandler<TContext>`, and `BridgeRpcProcessor<TContext>` (supports both raw JSON objects and JSON-encoded string payloads).
  - `LauncherKit.Core.WebView`: `GhostWindowStyleDecision`, `WebViewGhostWindowPolicy`, and `WebViewResourcePolicy`.
  - `LauncherKit.Core.Icons`: `WebsiteIconOptions`, `WebsiteIconProbeResult`, `WebsiteIconImportResult`, and `WebsiteIconService` (HTML title/icon discovery, magic-byte validation, atomic local import, virtual-host URL generation, and unused icon cleanup).
  - `LauncherKit.Core.Bilibili`: `BilibiliAccountRow`, `BilibiliCacheSafety` (cache directory regex, reparse-point checks, path containment, bounded shared copy, SHA-256 helpers, INI reader, atomic directory replacement), and `BilibiliSqliteAccountReader` (pure-C# read-only SQLite 3 parser with WAL awareness, overflow page support, and secret redaction).
  - `LauncherKit.Core.Updates`: `AppUpdateOptions`, `AppUpdateMirrorOption`, `AppUpdateMirrorEndpoint`, `AppUpdateInfo`, `AppUpdateMirrors` (`auto`, `direct`, selectable mirrors, legacy `preferMirror` mapping), and `AppUpdateService` (`latest.json` static manifest discovery with GitHub Releases API fallback, SHA-256 `FixedTimeEquals` verification, `ReleaseManifest.json` coverage & hash validation, path-traversal/symlink/reparse/device-name guards, atomic install & rollback, PID + mutex worker handshake, and optional legacy asset retirement).
- **`LauncherKit.Host.Wpf`**: shared WPF/WebView2 host infrastructure (`DualIslandGeometry`, `DualIslandWindowHelper`, `WebViewGhostWindowGuard`, and `TrayMenuWindow`).
- **`ui/`**: domain-agnostic React 19 + TypeScript primitives (`frost`, `StageFrost`, `ModalShell`, `ToastStack`, `format`, `useLowResourceMode`, `createBridgeClient`, and `kit.css`).
- **`scripts/`**:
  - `check-kit-sync.ps1`: verifies read-only submodule integrity, warns on uncommitted/unpushed sibling base repo changes, and checks upstream drift.
  - `check-no-backdrop-filter.ps1`: rejects `backdrop-filter` and `backdrop-blur` inside UI source trees.
  - `check-no-domain-leak.ps1`: rejects product-specific identifiers inside `src/` and `ui/`.
- **`.github/workflows/ci.yml`**: Windows CI covering `dotnet test`, domain-leak check, backdrop-filter check, and Node 22 UI tests.
