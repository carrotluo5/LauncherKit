# DESIGN.md — LauncherKit 双岛桌面启动器设计规范（底座）

> 本文件是 `LauncherKit` 底座及其下游双岛 WPF + WebView2 桌面启动器的**唯一视觉与交互基础规范**。
> 涉及 `oil-ui` 或任何前端设计工具时，**第 2 节（WebView2 158 与宿主硬护栏）具有最高优先级**，覆盖一切通用 Web 审美或响应式建议。
> 底座严格保持业务无关；具体产品主题色板、文案与业务弹窗清单由各子项目根目录的 `DESIGN.md` 覆盖层声明。

---

## 1. 定位与视口锁定

- **产品形态**：无边框玻璃外框 + 双岛（左侧窄栏岛 + 主舞台岛）Windows 桌面启动器。
- **交互设备**：桌面键鼠交互为主；不面向移动端、平板或窄屏浏览器。
- **锁定视口**：
  - WPF 宿主窗口（`MainWindow`）：`1304 × 764 px`（含四周 `12 px` 透明阴影与外玻璃边框，由宿主原生绘制）。
  - WebView2 原生渲染画布：`1280 × 740 px`（固定尺寸，不缩放、不横向溢出、`overflow: hidden`）。
  - 浏览器预览画布（含外圈 `12 px` 模拟透明边框与阴影）：`1304 × 764 px`（内部双岛仍精确对应原生 `1280 × 740 px`）。
- **禁止响应式改版**：使用 `oil-ui` 或截图工具评审浏览器预览时，固定使用桌面视口 **`1304x764`**，**跳过 `mobile` 视口与小屏重排检查**。

---

## 2. 不可妥协的 WebView2 158 与宿主硬护栏

任何设计稿、CSS 改动或组件实现都必须满足以下硬约束：

1. **严禁 `backdrop-filter` 与 `backdrop-blur`（零例外）**
   - `ui/src` 与下游 `frontend/src` 内**禁止**出现任何 CSS `backdrop-filter` 或 Tailwind `backdrop-blur`（由 `scripts/check-no-backdrop-filter.ps1` 强制拦截）。
   - WebView2 158 在动态/交互表面使用实时背景模糊会产生 GPU 瓦片接缝和黑边。
   - **替代方案**：局部磨砂一律使用 `StageFrost` + `<FrostLayer />`（`.hg-frost`，对主舞台封面执行局部 Canvas 裁剪预模糊），或使用半透明实色底（`.hg-glass`、`.hg-glass-btn`、`.hg-popover`）。
2. **永久双岛裁剪（几何锁步）**
   - 与 `src/LauncherKit.Host.Wpf/DualIslandGeometry.cs` 及 `ui/src/utils/islandGeometry.ts`（`DUAL_ISLAND_GEOMETRY`）严格锁步：
     - 外壳边距（`outerMargin`）：`12 px`
     - 岛间缝隙：`10 px`
     - 内圆角（`islandCornerRadius`）：`16 px`
     - 左岛（`leftIsland`）：`Rect(12, 12, 94, 716)`
     - 主舞台岛（`stageIsland`）：`Rect(116, 12, 1152, 716)`
   - **禁止**把 `WebView.Clip` 扩展到透明边框（WebView2 158 会渲染为黑色），也禁止让任何阴影、右键菜单、弹窗或拖拽幽灵超出裁剪区。
   - 修改左侧栏宽度（`94 px`）、间隙（`10 px`）或外边距（`12 px`）时，必须同步修改宿主裁剪与几何常量。
3. **单一模态遮罩与模糊隔离**
   - 所有二级弹窗必须经由单一 `ModalHost`（`z-50`）渲染，且 `ModalBackdrop`（`bg-black/45`）与 `ModalShell` 卡片保持**同级兄弟**关系。
   - 宿主通过 `window.setOverlayMode({ active: Boolean(modal) })` 同步 WPF `OuterGlassDimmer` 的 200 ms cubic-out 遮罩淡入淡出。
   - 背景模糊（`filter: blur(9px)`）**仅**施加在 `.launcher-surface[inert][data-low-resource="false"] > .launcher-island > :is(aside, main)` 上；**严禁**对弹窗卡片、遮罩或 Portal 浮层施加 `filter: blur`。
4. **拖拽与 Portal 规则**
   - 在 `WebView2CompositionControl` 内**严禁**使用 HTML5 `draggable`（`kit.css` 全局已设 `-webkit-user-drag: none`）。
   - 排序与拖拽一律使用 Pointer Events（`useVerticalDockDrag`：`onPointerDown` + `window` `pointermove` / `pointerup`）。
   - 所有 `position: fixed` 的右键菜单、浮层与拖拽幽灵必须通过 `createPortal(..., document.body)` 挂载，避免 `transform` / `isolation` 祖先偏移坐标；拖拽幽灵须经 `clampStageDragGhost` 限制在主舞台岛内。
5. **低资源模式（`data-low-resource="true"`）**
   - 启用后关闭 `StageFrost` 采样、背景 `blur(9px)`、背景视频与轮播动画。
   - 所有浮层、侧栏、公告栏与工具条在**纯实色兜底底色**（`#18171a`、`#373941`、`#1C1D22`）下必须仍具备清晰对比度与可用层级。
6. **底座只读与零业务泄露**
   - 仅可在 `E:\Agent项目\LauncherKit` 编辑底座代码；下游 `shared/launcher-kit` 为只读子模块。
   - `LauncherKit` 仓库 `src/`、`ui/` 与本文档禁止出现任何具体产品或游戏域名标识（由 `scripts/check-no-domain-leak.ps1` 强制校验）。

---

## 3. 空间布局与层级（Z-Index）

```text
MainWindow (1304×764, 原生透明外框与外阴影)
└─ WebView2 (1280×740, p-[12px] gap-[10px])
   ├─ 左岛 (94×716, rounded-[16px], #18171a 实色防透底)
   │  └─ SidebarBottomButton (48×48, rounded-[12px])
   ├─ 主舞台岛 (1152×716, rounded-[16px], #1C1D22 兜底)
   │  ├─ 背景层: 主舞台视觉 / 封面 / 视频 (z-0)
   │  ├─ 顶部栏 TitleBar (h-[60px] px-5 z-30)
   │  │  ├─ 左侧: 信息胶囊 (h-9)
   │  │  ├─ 中间: 可拖拽空白区
   │  │  └─ 右侧: 更新/时长胶囊 + 圆形图标按钮 (统一 h-9 / 36×36)
   │  ├─ 右侧快捷栏 QuickToolRail (right-0 top-1/2 -translate-y-1/2 z-20, rounded-l-[18px], 按钮 40×40)
   │  └─ 底部停靠区 (inset-x-5 bottom-5 z-20, flex items-end justify-between)
   │     ├─ 左侧: NoticePanel (默认 w-[540px], max-w-[min(540px,calc(100vw-460px))])
   │     └─ 右侧: LaunchCommandBar (主动作与状态控制)
   ├─ 弹层 ModalHost (z-50)
   │  ├─ ModalBackdrop (absolute inset-0 bg-black/45)
   │  └─ ModalShell (居中, max-h-[85vh] max-w-[92vw])
   └─ 全局提示 ToastStack (z-[100], fixed left-1/2 top-4 -translate-x-1/2, max-w-[420px])
```

- 左岛 `.launcher-sidebar-island` 必须保持不透明实色 `#18171a`，防止 WPF `AllowsTransparency` 透出桌面图标。
- 顶部栏所有胶囊按钮与圆形控制按钮统一高度 **`h-9`（`36 px`）**，视觉基准线严格对齐。
- 浏览器预览（非原生宿主）时，在 `1280×740` 外围额外模拟 `12 px` 阴影边距与亮色桌面代理背景，仅用于排版核验，不代表最终 WPF 外框效果。

---

## 4. 色彩、表面与主题变量契约

### 4.1 底座默认表面（`ui/src/styles/kit.css`）

| 用途 | 类名 / Token | 默认值 |
| --- | --- | --- |
| 左岛 / 公告栏底色 | `.launcher-sidebar-island` / `.hg-notices` | `#18171a`（`.hg-notices > .hg-frost` 透明度 `0.24`） |
| 主舞台兜底底色 | `main` 容器 | `#1C1D22` |
| 右侧工具条 | `.hg-tool-rail` | `#373941`，内描边 `inset 1px 0 rgb(255 255 255 / 24%)`（`.hg-frost` 透明度 `0.64`） |
| 半透玻璃信息块 | `.hg-glass` | `rgba(24, 24, 28, 0.76)`，`shadow 0 8px 24px rgba(0,0,0,0.22)` |
| 半透玻璃按钮 | `.hg-glass-btn` | `rgba(24, 24, 28, 0.78)`，hover `rgba(50, 50, 58, 0.88)` |
| 下拉浮层 / 右键菜单 | `.hg-popover` | `#19191f`，内描边 `inset 0 0 0 1px rgb(255 255 255 / 7%)` |
| 模态弹窗卡片 | `.hg-dialog` | `var(--dialog-bg, rgb(29 30 36 / 96%))`，内描边 `var(--dialog-border, rgb(255 255 255 / 7%))` |
| 模态底栏 | `ModalShell` footer | `bg-black/25` + `border-t border-white/10` |
| 滚动条 | `::-webkit-scrollbar` | 宽 `6 px`，滑块 `rgba(255,255,255,0.22)`，hover `0.38` |

### 4.2 下游注入 CSS 变量契约

各子项目必须在 `:root` 中定义并在切换主题时动态更新以下变量：

- 必需强调色变量：`--accent`、`--accent-hover`、`--accent-pressed`、`--accent-fg`、`--accent-glow`
- 必需表面变量：`--surface-glass`、`--surface-glass-hover`
- 可选弹窗覆写变量：`--dialog-bg`、`--dialog-border`

**对比度底线**：`--accent-fg` 与 `--accent` 背景搭配须满足清晰可读性（亮黄/浅蓝/香槟金等高明度强调色一律搭配深色前景文字）。

### 4.3 语义色与状态呈现规范

| 语义 | 背景 / 环 | 文字 / 图标 | 典型场景 |
| --- | --- | --- | --- |
| Success | `bg-emerald-500/15` ~ `/20` | `text-emerald-300` | 已保存、已校验、更新完成提示 |
| Warning | `bg-amber-400/20` ~ `/24` / `bg-amber-500/18` | `text-amber-100` ~ `200` | 未绑定目录、缺失资源、待处理提示 |
| Danger / 停止 | `#B91C1C`（主按钮）、`bg-red-500/85`（关闭 hover）、`bg-[#261B1D]/95`（Toast） | `text-white` / `text-red-100` / `text-red-400` | 停止运行、关闭、错误提示 |
| Info | `bg-sky-500/15` | `text-sky-200` | 信息徽标、当前焦点标签 |

- **常规态 vs 异常态**：列表中的正常健康状态（如“已是最新”“已备份”）统一使用**中性纯文字**（`text-[11px] text-zinc-400`），禁止整排重复堆砌彩色胶囊或装饰圆点；彩色胶囊仅保留给异常、待操作或当前焦点。
- **禁用态主按钮**：强调色主按钮处于禁用态时，统一使用**中性暗底禁用态**（`bg-white/10 text-zinc-400`），避免低透明度强调色压暗发泥。

---

## 5. 字体与数字规范

- **界面正文字族**：`"Segoe UI", "Microsoft YaHei UI", "PingFang SC", system-ui, sans-serif`
- **技术等宽与数值字族（`.font-mono-tech`）**：`"JetBrains Mono", "Cascadia Mono", "Consolas", ui-monospace, monospace`，启用 `font-variant-numeric: tabular-nums`；所有版本号、游玩时长、下载速率、时间戳与哈希摘要必须使用 `.font-mono-tech` 避免数字跳动。
- **字号阶梯**：

| 层级 | 字号 / 字重 / 行高 | 颜色 |
| --- | --- | --- |
| 弹窗主标题 | `16px` (`text-base`) / `font-bold` | `text-white` |
| 分组标题 | `12px` (`text-xs`) / `font-semibold` | `text-zinc-300` |
| 设置项 / 列表主标签 | `13px` (`text-[13px]`) / `font-medium` / `leading-5` | `text-zinc-100` |
| 弹窗副标题 / 行说明 | `12px` (`text-xs`) / `leading-[18px]` | `text-zinc-400` |
| 分组副说明 | `11px` (`text-[11px]`) / `leading-4` | `text-zinc-400`（暗底可读文字不得低于 `4.5:1`，禁用 `text-zinc-500` 作为可读正文或提示） |
| 微徽标 / 计数角标 | 最低 `11px` (`text-[11px]`) / `leading-none` or `leading-[18px]` | 对应语义色或中性 `text-zinc-300`/`400`（禁止 `9px`/`10px` 极小文字） |

- 输入框占位符（`placeholder`）统一使用 `placeholder:text-zinc-400`（对比度 `>= 4.5:1`）。
- 叠加在主舞台封面/视频上的裸文字统一添加 `.hg-text-shadow`（双层柔和暗阴影）确保可读性。

---

## 6. 共享组件与防「AI 味」规范

1. **禁止“卡片套卡片”与多重描边**：
   - 在弹窗内部优先使用 `SettingsGroup`（单层 `rounded-xl border border-white/10 bg-white/[0.025]`，内部用 `divide-y divide-white/8` 分隔）组织配置项，不要再给每一行或嵌套容器重复套外框和重阴影。
   - 用留白、微弱明度差和字重层级建立秩序，而非到处增加彩色圆点、渐变边框或说明条。
2. **弹窗宽度阶梯**（`ModalShell`）：
   - 紧凑确认/错误弹窗：`w-[440px]`
   - 标准业务弹窗（默认）：`w-[680px]`
   - 多标签设置弹窗（`SettingsModalLayout`）：`w-[860px]`（左侧导航 `sm:w-44` + `border-r border-white/10`，内容区高 `h-[min(500px,calc(85vh_-_108px))]`，滚动容器启用 `overscroll-contain` 与 `[scrollbar-gutter:stable]`）
3. **优先复用 `@launcher-kit/ui` 原语**：
   - 容器与反馈：`ModalShell`、`ModalBackdrop`、`ToastStack`、`StageFrost` / `FrostLayer`
   - 设置体系：`SettingsModalLayout`、`SettingsGroup`、`SettingsToggle`、`KitCheckbox`
   - 账号与工具：`AccountAddBar`、`AccountSlotRow`、`ManageToolsModalContent`
   - 舞台与更新：`PlaytimePill`、`UpdateAvailablePill`、`NoticePanel`、`SidebarBottomButton`、`AppUpdatePanel`
   - 游玩时长统计弹窗基线：采用**单一四列摘要条**（`今日 / 本周 / 本月 / 累计`，不重复写两遍同一时长），下方柱状图须包含 Y 轴参考刻度、今日/选中日高亮与精确时长读数，坐标轴文字统一 `11px` 且对比度 `>= 4.5:1`。
4. **圆角一致性**：
   - 岛屿与弹窗外框：`16px`
   - 侧栏工具按钮与分组卡片：`12px`（`rounded-xl`）
   - 行内按钮与小控件：`8px`（`rounded-lg`），复选框：`5px`
   - 顶部栏控件、主启动栏按钮与角标：`rounded-full`

---

## 7. 动效与时序规范

| 场景 | 时长与曲线 | 位移 / 属性 |
| --- | --- | --- |
| `ModalBackdrop` & `ModalShell` 显隐 | `200ms` `cubic-bezier(0.33333, 1, 0.66667, 1)`（等价 WPF `CubicEase.Out`） | Backdrop `opacity 0↔1`；Dialog `opacity 0↔1`、`y: 6 → 0 → 4` |
| 主舞台失活模糊 | `200ms` `cubic-bezier(0.33333, 1, 0.66667, 1)` | `filter: blur(0 → 9px)`（仅非低资源模式） |
| 玻璃按钮 / 交互项悬停 | `150ms ease` | `background-color` / `transform` / `box-shadow` |
| Toast 入场 / 离场 | `160ms` | `opacity 0↔1`、`y: -12 ↔ 0` |
| 懒加载弹窗等待提示 | 延迟 `140ms` 显示（`.dialog-pending`） | 防止快速加载时闪烁“正在加载…” |
| 公告轮播自动翻页 | `5500ms` 间隔（折叠或低资源模式暂停） | 水平交叉滑入/滑出 |

- 未经明确要求，禁止在低资源模式仍保留循环动画或大面积重绘。

---

## 8. 文案精简原则

- 标题与按钮使用简洁动宾短语（如“添加槽位”“打开目录”“校验修复”）。
- 开关标题含义自明时，**不写冗余副文案**。
- 仅在涉及**重启生效、管理员权限、数据覆盖/迁移或风险操作**时，补充一行精炼提示或短徽标（如 `重启生效`）。
- 避免宣传式大段说明或把实现细节暴露给普通玩家。

---

## 9. 搭配 `oil-ui` 的工作流与验收

1. **视觉审查 / 截图命令**（在下游项目 `frontend` 目录启动 `npm.cmd run dev` 后执行）：
   ```powershell
   node "C:\Users\carro\.gemini\config\skills\oil-ui\scripts\shoot.mjs" http://127.0.0.1:<port> --size 1304x764 --out <tempDir>
   ```
   - 浏览器预览视口 `1304x764` 含外圈 `12 px` 代理框，内部双岛精确对应原生 WebView2 `1280×740`；跳过 `mobile` 与滚动叙事检查。
   - 若使用 `oil-ui` 的 3 方向对比页，仅在静态独立 HTML 演示中预览，落地回项目代码时**必须**改用 `@launcher-kit/ui` 原语并遵守零 `backdrop-filter` 规则。
2. **改动治理**：
   - 需要修改共享组件或 `kit.css` 时，先说明影响面并获用户批准，再仅于 `E:\Agent项目\LauncherKit` 内修改。
3. **提交前必跑检查**：
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\check-no-domain-leak.ps1
   powershell -ExecutionPolicy Bypass -File .\scripts\check-no-backdrop-filter.ps1 -Paths ui/src
   node ui/tests/run.mjs
   dotnet test LauncherKit.sln -c Release -p:Platform=x64
   ```
   - 浏览器截图无法验证 WPF 透明外框、裁剪边缘与 `OuterGlassDimmer` 联动，最终 UI 交付前必须通过下游应用真机窗口目视验收。
