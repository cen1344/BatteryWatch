<div align="center">

# BatteryWatch · 电池监控

**一个超小体积、免安装的 Windows 电池监控小工具**
**A tiny, portable battery monitor for Windows**

[中文](#中文) &nbsp;|&nbsp; [English](#english)

![主界面 / Main window](screenshots/main-zh.png)

</div>

---

## 中文

### 这是什么

BatteryWatch 是一个**单文件、免安装、极轻量**的 Windows 电池监控工具。它在托盘常驻，按固定间隔把电池数据追加写入 CSV，随时可以看曲线、导数据，或导出一份像 `powercfg /batteryreport` 那样带分析和图表的 HTML 报告。

它最实用的场景：**换过电池（尤其是第三方电池）之后长期记录满充容量**，用来判断电量计有没有完成学习、电池是否虚标。

### 为什么会有这个软件

说白了：**换不起原装电池**。

原厂电池报价太贵，最后买的是第三方电池。而第三方电池的所有参数都靠它自己的 BMS 报：满充容量可能一上来就等于设计容量（典型的虚标），电量百分比能在几分钟里从 60% 掉到 20%，温度、循环次数干脆不报。日常用着心里没底 —— 万一它哪天鼓包、发烫，我至少想提前看到点征兆，而不是某天突然闻到焦味,把我炸崩了。

所以就写了这个小工具：常驻托盘，按间隔把电量、功率、电压、满充容量、温度一条条记到 CSV，需要时导出一份带趋势和自动分析的 HTML 报告。**它不能阻止电池坏掉，也不能保证第三方电池安全**——该做的还是别把电用到底、别在床上充一整夜、发现鼓包或异常发烫立刻停用送修——但至少能让我看清这块电池是在变好，还是在慢慢变坏。

如果你也是因为同样的原因在用第三方电池，这个工具应该正好对上你的需求。

### 特点

- **超小体积**：单个 exe，免安装、无运行时依赖；私有内存约 40 MB，60 秒采样时 CPU 占用 <0.5%
- **运行简单**：双击就能跑，界面只有一屏，托盘常驻；Win10/11 自带的 .NET Framework 4.x 即可运行，无第三方库
- **便携**：程序放哪数据就放哪，整个文件夹复制到别的电脑继续用
- **双语**：界面、图表、托盘菜单、HTML 报告全部支持 中文 / English 即时切换
- **关窗不停**：点 × 只是收进托盘，后台继续记录；真正退出用托盘右键菜单
- **会说话**：电量跳变、每日体检异常都会弹托盘提醒，托盘图标本身也随电量变色
- **能导出**：CSV（可选时间范围）+ 自包含 HTML 报告（概要 / 参数 / 每日容量 / 使用统计 / 自动分析 / 趋势曲线）

### 功能一览

| 功能 | 说明 |
| --- | --- |
| 实时监控 | 电量 %、充电/放电状态、功率 W、电压 V、剩余/满充/设计容量、健康度、温度、预计充满或可用时间 |
| 交互趋势图 | 单张大图可切换指标（电量 / 功率 / 电压 / 满充容量 / 剩余容量 / 温度）与加载范围（6 小时～全部）；横轴收紧到所选范围内的有效数据，纵轴按可见点最大/最小值自适应，电量图可右键切回固定 0–100%。工具条提供平移、框选缩放、数据光标、放大/缩小和重置，也支持滚轮缩放、拖动、底部滚动条和双击重置；带完整坐标轴标题、单位、刻度与网格，右键可存 PNG。绘制按像素抽稀，只在数据变化或交互时重绘 |
| 记录表 | 最近 200 条样本，倒序显示，刷新时保持滚动位置 |
| 托盘图标 | 按电量变色（绿 / 橙 / 红），充电时加闪电，体检异常时右上角加红色「!」 |
| 电量跳变提醒 | 15 分钟内变化 ≥ 8% 弹一次提醒（30 分钟内不重复），用于发现电量计失准 |
| 每日体检 | 可一键开关；开启后每天到设定时刻做一次自检。健康度与容量基线取中位数、温度至少 3 个采样点，避免单次 WMI 抖动误报；异常才升级为感叹号图标，结果显示在底部状态栏 |
| CSV 记录 | 全程追加写入 UTF-8 BOM 的 CSV，Excel 直接打开不乱码 |
| 导出 CSV | 另存一份数据副本，可选范围：全部 / 今天 / 近 7 天 / 近 30 天 |
| 导出报告 | 自包含 HTML：概要、电池参数（含温度）、每日平均/最低满充容量、使用统计、自动分析结论、两张内联 SVG 曲线 |
| 窗口自适应 | 初始尺寸按屏幕工作区计算，底部设置栏与按钮行自动换行，窄窗口不裁切控件 |
| 可调参数 | 采样间隔 5–3600 秒；每日体检时刻 0–23 时；开机自启（写 HKCU 的 Run 项，无需管理员） |

### 快速开始

1. 双击 `BatteryWatch.exe`，无需安装。
2. 想开机就记录：勾选「开机自启」。
3. 想换数据位置：点「数据目录 → 更改…」，会询问是否把已有记录复制过去。
4. 点 × 收进托盘继续记录；右键托盘图标 →「退出」才是真的关掉。

### 命令行参数

```
BatteryWatch.exe --minimized                    启动后直接收进托盘
BatteryWatch.exe --selftest                     读一次电池并生成 selftest.txt（排查用）
BatteryWatch.exe --report D:\out\report.html    直接生成一份 HTML 报告后退出
```

### 数据与配置

便携优先：

- exe 所在目录**可写** → 数据放 `exe目录\Data\battery.csv`，配置 `exe目录\settings.ini`
- exe 所在目录**不可写**（例如放进 `C:\Program Files`）→ 自动改用 `%LOCALAPPDATA%\BatteryWatch`

首次运行会尝试把旧版存放在 `%LOCALAPPDATA%\BatteryWatch\battery.csv` 的记录复制一份过来。

`settings.ini`：

```ini
interval=60                                    # 采样间隔（秒）
design=98998                                   # 设计容量（mWh），首次运行自动读取
lang=0                                         # 0 = 中文，1 = English
datadir=C:\path\to\Data                        # 数据目录，可自定义
checkhour=9                                    # 每日体检的整点（0–23）
checkenabled=1                                 # 每日体检开关：1 开 / 0 关
lastcheck=2026-12-22                           # 最近一次体检日期（程序自己写）
```

### CSV 字段

```
time,percent,source,state,remaining_mWh,full_mWh,design_mWh,rate_mW,voltage_mV,health_pct,temp_c
2026-12-22 20:29:13,31,AC,CHG,30500,98998,98998,34900,12600,100.0,25.4
```

- `source`：`AC` 市电 / `BAT` 电池
- `state`：`CHG` 充电中、`FULL` 已充满、`DIS` 放电中、`AC` 接电源但未充未放、`IDLE` 待机
- `rate_mW`：正数充电、负数放电
- `temp_c`：电池温度（℃），电池不上报温度时留空；旧版 10 列文件仍可正常读取
- 旧版本写入的中文状态词（交流 / 充电中 / 已充满）也兼容读取

### 编译

不需要 Visual Studio，也不需要 .NET SDK，用 Windows 自带的 .NET Framework 编译器：

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
# 或指定输出目录
powershell -ExecutionPolicy Bypass -File build.ps1 -OutDir D:\portable\BatteryWatch
```

产物：`bin\BatteryWatch.exe`。

### 源码结构

```
src\Program.cs     入口、单实例、命令行参数、托盘图标（按电量现画）
src\MainForm.cs    主窗口、托盘菜单、双语切换、导出、每日体检、跳变提醒
src\ChartPanel.cs  GDI+ 手绘交互趋势图（指标切换 / 缩放平移 / 十字光标，无图表库）
src\Report.cs      HTML 报告生成（内联 CSS + SVG，含每日满充容量表）
src\Battery.cs     WMI / GetSystemPowerStatus 读取电池（含温度）
src\Store.cs       CSV 追加（带重试）、尾部读取、行数缓存、按范围导出
src\Config.cs      便携目录、settings.ini、旧数据迁移
src\Lang.cs        中英文文案表
assets\app.ico     图标
```

技术栈：C# 5 / .NET Framework 4.x，无第三方库；绘图用 System.Drawing；数据读取用 `root\wmi` 的 `BatteryStatus`、`BatteryFullChargedCapacity`、`BatteryStaticData` 与 `kernel32!GetSystemPowerStatus`。

### 关于第三方电池

新换的第三方电池，刚装上时 Windows 通常读到「满充容量 = 设计容量、健康度 100%」，这**不代表电池真的全新无损**，而是 BMS 电量计还没学习。建议：

1. 正常充放电使用 1–3 个完整循环（充满 → 用到较低电量 → 再充满）；
2. 保持记录，观察报告里「满充容量变化」曲线与「每日满充容量」表是否从设计容量逐步回落到真实值；
3. 若长期停在设计容量、且电量出现大幅跳变（如 90% → 60%），说明电量计数据不可信或为克隆 BMS，健康度仅供参考。
4. 多数第三方电池不上报温度（WMI 没有 `Temperature` 属性），界面和报告会显示「—」或「未上报」，属正常现象。

### 已知限制

- 仅 Windows（Win7 及以上，建议 Win10/11）
- 循环次数依赖电池固件上报 `BatteryCycles`，多数第三方电池不上报，报告显示「未上报」
- 温度依赖固件在 `BatteryStatus` 中提供 `Temperature`；不提供时程序连续 3 次读不到就不再查询，避免浪费 CPU
- 采样间隔最小 5 秒，不建议设得过小，避免频繁唤醒磁盘

### 更新日志

- **v1.3.0**：图表升级为单张可交互趋势图，可切换电量/功率/电压/满充/剩余/温度与 6 小时～全部时间范围，支持滚轮缩放、拖动平移、底部滚动条、双击或按钮重置、十字光标逐点查看、右键另存 PNG；新增 MATLAB 风格工具条，可切换平移、框选缩放和数据光标，并提供放大、缩小与重置按钮；横轴收紧到所选加载深度内的有效数据，纵轴按可见点极值自动收紧，电量图可右键固定回 0–100%，修正滚动/拖动后时间窗边界跳动；坐标轴带标题、单位、刻度与网格，坐标边距按刻度文字和轴标题动态计算，修复窗口较矮时顶部/底部文字被遮；界面改为「菜单栏 + 分组设置 + 底部状态栏」的常规布局，设置项采用标签在上的对齐排列，数据目录使用只读路径框与明确的「更改目录」按钮，修复语言下拉与目录按钮被裁切、表格列被压窄的问题，图表选择会记忆；体检算法改用中位数基线与最少样本数（健康度取近 24h 中位数、容量衰减对比前后两段中位数、温度需 ≥3 点），跨长间隔的电量跳变与单次脏数据不再误报；CSV 解析对异常功率/电压做物理范围钳制；长周期图表按需加载并缓存，后台占用不变
- **v1.2.0**：新增温度采集与展示、电量跳变提醒、托盘图标随电量/充电/异常变化、导出时间范围、报告「每日平均/最低满充容量」表、可开关的每日体检（时刻可设）；窗口尺寸按屏幕自适应、底部控件自动换行；修复 ToolTip / 托盘菜单 / WMI 集合未释放、写入失败静默丢数据、启动重复读盘、点两次 × 才能收进托盘等问题；界面刷新改为尾部读取 + 行数缓存
- **v1.1.0**：多文件工程化重构，双语、可自定义数据目录、HTML 报告、便携运行
- **v1.0.0**：首版单文件工具

### License

MIT — 见 [LICENSE](LICENSE)

---

## English

### What it is

BatteryWatch is a **single-file, install-free, ultra-light** battery monitor for Windows. It sits in the tray, appends battery samples to a CSV at a fixed interval, and can export a self-contained HTML report with charts and automatic analysis — similar in spirit to `powercfg /batteryreport`.

Its most practical use: **log full charge capacity over weeks after replacing a battery** (especially a third-party one) to see whether the fuel gauge has learned the real capacity, or whether the pack is over-rated.

### Why this exists

Because I couldn't afford the OEM pack.

The original battery was far too expensive, so I ended up with a third-party one. Everything about such a pack comes from its own BMS: full charge capacity often equals design capacity from day one (a textbook over-rating), the percentage can drop from 60% to 20% within minutes, and temperature or cycle count is simply not reported. That leaves you guessing — and if the pack ever starts swelling or running hot, I'd rather see the warning signs early than notice a burning smell one day.

So this little tool exists: it lives in the tray, logs charge level, power, voltage, full capacity and temperature to a CSV, and exports an HTML report with trends and automatic analysis. **It cannot stop a battery from failing, and it is not a safety guarantee** — still avoid full discharges, don't charge overnight on a bed, and stop using the pack immediately if it swells or gets unusually hot — but it does tell me whether this battery is settling in or slowly going bad.

If you ended up on a third-party pack for the same reason, this tool is probably for you.

### Highlights

- **Tiny footprint**: one small exe, no installer, no runtime to install; ~40 MB private memory, well under 0.5% CPU at a 60 s interval
- **Simple to run**: double-click and go; single-screen UI, tray resident, closing the window keeps it logging; runs on the .NET Framework 4.x that ships with Win10/11, zero third-party libraries
- **Portable**: data lives next to the exe; copy the folder to another PC and keep going
- **Bilingual**: UI, charts, tray menu and the HTML report switch instantly between 中文 and English
- **Closing ≠ quitting**: the × button hides it to the tray and recording continues; exit from the tray menu
- **It talks back**: sudden level jumps and daily-check anomalies raise tray notifications, and the tray icon itself changes with the charge level
- **Exports**: CSV (optionally time-filtered) plus a self-contained HTML report (summary / battery / daily capacity / usage / analysis / trends)

### Features

| Feature | Description |
| --- | --- |
| Live readings | Charge %, state, power W, voltage V, remaining/full/design capacity, health, temperature, time to full or empty |
| Interactive chart | One large chart switches metric (level / power / voltage / full capacity / remaining / temperature) and loading depth (6 h to all time). The X axis fits valid points in the selected depth, while the Y axis fits the visible min/max; level can be locked back to 0–100% from the context menu. A MATLAB-style toolbar provides pan, box zoom, data cursor, zoom in/out and reset; wheel zoom, dragging, a scrollbar and double-click reset are also supported. Axes include titles, units, ticks and grid, with right-click PNG export. Series are decimated to pixel width and repaint only on data change or interaction |
| Sample table | Latest 200 samples, newest first; keeps the scroll position on refresh |
| Tray icon | Colour by level (green / amber / red), a bolt while charging, a red "!" badge when the daily check finds an anomaly |
| Level-jump alert | One notification when the level moves ≥ 8% within 15 min (max one per 30 min) — catches a drifting fuel gauge |
| Daily check | Can be switched off; when on, runs once a day at the configured hour. Health and capacity baselines use medians and temperature needs at least 3 readings, so a single bad WMI sample does not raise a false alarm; the result sits in the status bar |
| CSV logging | Append-only UTF-8 (BOM) CSV, opens cleanly in Excel |
| Export CSV | Save a copy, filtered by all / today / last 7 days / last 30 days |
| Export report | Self-contained HTML: summary, battery parameters (incl. temperature), daily average/min full capacity, usage stats, automatic analysis, two inline SVG charts |
| Responsive layout | Initial size follows the screen work area; the settings and action rows wrap instead of clipping |
| Configurable | Interval 5–3600 s; daily-check hour 0–23; optional start with Windows (HKCU Run key, no admin) |

### Quick start

1. Double-click `BatteryWatch.exe` — no installer.
2. Tick "Start with Windows" if you want it to log from boot.
3. To move the data: "Data folder → Change…", it offers to copy existing records.
4. Clicking × sends it to the tray and keeps logging; use the tray menu → Exit to really quit.

### Command line

```
BatteryWatch.exe --minimized                    start hidden in the tray
BatteryWatch.exe --selftest                     read the battery once, write selftest.txt
BatteryWatch.exe --report D:\out\report.html    generate an HTML report and exit
```

### Data & configuration

Portable first:

- exe folder **writable** → data in `exe\Data\battery.csv`, settings in `exe\settings.ini`
- exe folder **not writable** (e.g. `C:\Program Files`) → falls back to `%LOCALAPPDATA%\BatteryWatch`

On first run it copies an existing `%LOCALAPPDATA%\BatteryWatch\battery.csv` (written by older builds) into the new location.

`settings.ini`:

```ini
interval=60                                    # sampling interval in seconds
design=98998                                   # design capacity in mWh, auto-detected on first run
lang=0                                         # 0 = Chinese, 1 = English
datadir=C:\path\to\Data                        # data folder, user configurable
checkhour=9                                    # hour of the daily check (0–23)
checkenabled=1                                 # daily check switch: 1 on / 0 off
lastcheck=2026-12-22                           # date of the last check (written by the app)
```

### CSV format

```
time,percent,source,state,remaining_mWh,full_mWh,design_mWh,rate_mW,voltage_mV,health_pct,temp_c
2026-12-22 20:29:13,31,AC,CHG,30500,98998,98998,34900,12600,100.0,25.4
```

- `source`: `AC` on mains / `BAT` on battery
- `state`: `CHG` charging, `FULL` fully charged, `DIS` discharging, `AC` on mains but idle, `IDLE` no activity
- `rate_mW`: positive while charging, negative while discharging
- `temp_c`: battery temperature in °C, empty when the pack does not report it; older 10-column files still parse
- Chinese state words written by older builds (交流 / 充电中 / 已充满) are still parsed

### Build

No Visual Studio, no .NET SDK — just the .NET Framework compiler bundled with Windows:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
# custom output folder
powershell -ExecutionPolicy Bypass -File build.ps1 -OutDir D:\portable\BatteryWatch
```

Output: `bin\BatteryWatch.exe`.

### Project layout

```
src\Program.cs     entry point, single instance, CLI switches, dynamically drawn tray icon
src\MainForm.cs    main window, tray menu, language switching, exports, daily check, jump alert
src\ChartPanel.cs  interactive GDI+ trend chart (metric switch, zoom/pan, crosshair; no chart library)
src\Report.cs      HTML report generator (inline CSS + SVG, daily capacity table)
src\Battery.cs     battery readings via WMI / GetSystemPowerStatus (incl. temperature)
src\Store.cs       CSV append with retry, tail reader, row-count cache, ranged export
src\Config.cs      portable paths, settings.ini, data migration
src\Lang.cs        Chinese/English string table
assets\app.ico     icon
```

Stack: C# 5 / .NET Framework 4.x, zero dependencies; `System.Drawing` for drawing; readings from `root\wmi` (`BatteryStatus`, `BatteryFullChargedCapacity`, `BatteryStaticData`) and `kernel32!GetSystemPowerStatus`.

### A note on third-party batteries

A freshly installed aftermarket pack usually reports **full charge capacity = design capacity, health 100%**. That does not mean the pack is genuinely new and healthy — it means the BMS fuel gauge has not learned the pack yet. Recommended:

1. Run 1–3 full cycles (charge full → discharge to a low level → charge full again);
2. Keep logging and watch whether the "full charge capacity" curve and the daily capacity table drift down from the design value to the real one;
3. If it stays pinned at design capacity while the level jumps abruptly (e.g. 90% → 60%), the gauge is unreliable or a cloned BMS — treat the reported health as indicative only.
4. Most third-party packs do not report temperature (no `Temperature` property in WMI). The UI and the report then show "—" / "not reported", which is normal.

### Limitations

- Windows only (Win7+, Win10/11 recommended)
- Cycle count depends on the firmware exposing `BatteryCycles`; most third-party packs do not, so the report shows "not reported"
- Temperature depends on the firmware providing `Temperature` in `BatteryStatus`; after three failed reads the app stops querying it to save CPU
- Minimum interval is 5 s — do not set it too low, it just wakes the disk for nothing

### Changelog

- **v1.3.0**: one large interactive chart with switchable metric (level/power/voltage/full/remaining/temperature) and range (6 h to all time), wheel zoom, drag pan, a scrollbar, double-click/button reset, crosshair point readout and right-click PNG save; added a MATLAB-style toolbar for pan, box zoom, data cursor, zoom in/out and reset; the X axis now fits valid data within the selected loading depth and the Y axis fits visible extrema, with an optional 0–100% lock for the level chart, fixing boundary jumps while scrolling or dragging; axes include titles, units, ticks and grid, with label-aware margins so edge ticks and axis titles are not clipped in short windows; UI reorganised into a menu bar, aligned grouped settings and a bottom status bar, with a read-only folder field and an explicit "Change folder" button, fixing clipped language/folder controls and squeezed grid columns; the chart selection is remembered; the daily check now uses median baselines and minimum sample counts (24 h median health, before/after median capacity comparison, ≥3 temperature points), and ignores jumps across long gaps and single corrupt readings; impossible power/voltage values from CSV are clamped; long-range chart data loads on demand and is cached, so background cost stays unchanged
- **v1.2.0**: temperature logging, level-jump alerts, tray icon reflecting level/charging/anomaly, time-ranged export, daily average/min capacity table in the report, togglable daily check with configurable hour; responsive window sizing and wrapping footer controls; fixed leaked ToolTips / tray menu / WMI collections, silent data loss on write failure, duplicate startup load, and the "close button needs two clicks" bug; UI refresh now reads only the file tail and caches the row count
- **v1.1.0**: multi-file project, bilingual UI, configurable data folder, HTML report, portable layout
- **v1.0.0**: first single-file release

### License

MIT — see [LICENSE](LICENSE)

<details>
<summary>报告样式 / Report preview</summary>

![报告 / Report](screenshots/report-zh.png)
![主界面 English](screenshots/main-en.png)

</details>
