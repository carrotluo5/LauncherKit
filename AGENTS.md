# Agent Guardrails (`LauncherKit`)

1. **Single Write Source**: `E:\Agent项目\LauncherKit` is the ONLY editable copy of `LauncherKit`. Downstream apps mount it read-only at `shared/launcher-kit`; never edit files inside a consumer's `shared/launcher-kit` directory.
2. **Zero Domain Leak**: Product- and game-specific identifiers (`Talos`, `TalosLauncher`, `Cinderella`, `XelLauncher`, `SilverPalace`, `Endfield`, `Arknights`, `Skland`, `Skport`, `HeSdk`) are strictly forbidden anywhere in `src/`, `ui/`, or `scripts/` (including comments and test fixtures inside `src/`). Enforced by [`scripts/check-no-domain-leak.ps1`](scripts/check-no-domain-leak.ps1).
3. **Dual-Island Geometry & WebView2 158 Invariants**:
   - Window size `1304×764`, WebView2 size `1280×740`, permanent `ApplyIslandClip` union of `Rect(12, 12, 94, 716)` and `Rect(116, 12, 1152, 716)`. Never expand the clip over the transparent bezel.
   - Keep `WebViewGhostWindowGuard` attached to the browser process ID (`WS_EX_TRANSPARENT` click-through fix for transparent `Chrome_WidgetWin_1` helper windows).
   - Zero CSS `backdrop-filter` or Tailwind `backdrop-blur` anywhere in `ui/src` (enforced by [`scripts/check-no-backdrop-filter.ps1`](scripts/check-no-backdrop-filter.ps1)).
   - Use Pointer Events + `createPortal` to `document.body` for drag-and-drop and floating menus.
   - Never set `Icon="..."` in any `.xaml` file (apply runtime window icons defensively via `BitmapFrame.Create` inside `try/catch`).
   - Run a single `GC.Collect()` on exit to mitigate WebView2 158 exit code `0xC0000409`.
4. **Backward-Compatible Options API Design**: Parameterize consumer behavior through Options objects with safe defaults. Breaking changes require a `BREAKING:` commit prefix, a `CHANGELOG.md` migration note, and feature-branch pre-merge verification against downstream apps (push branch to remote, bump submodule in consumers, verify, then merge to `main` — no local path overrides).
5. **Commit & Tag Discipline**: Run `dotnet test`, `ui` tests (`node ui/tests/run.mjs`), `scripts/check-no-domain-leak.ps1`, and `scripts/check-no-backdrop-filter.ps1 -Paths ui/src` before pushing `main` and tagging `vX.Y.Z`.
