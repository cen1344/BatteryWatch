<div align="center">

# BatteryWatch · 电池监控

**一个 62 KB 的便携版 Windows 电池监控小工具**
**A 62 KB portable battery monitor for Windows**

[中文](#中文) &nbsp;|&nbsp; [English](#english)

![主界面 / Main window](screenshots/main-zh.png)

</div>

---

## 中文

### 这是什么

BatteryWatch 是一个**单文件、免安装、极轻量**的 Windows 电池监控工具。它在托盘常驻，按固定间隔把电池数据追加写入 CSV，随时可以看曲线、导数据，或导出一份像 `powercfg /batteryreport` 那样带分析和图表的 HTML 报告。

它最实用的场景：**换过电池（尤其是第三方电池）之后长期记录满充容量**，用来判断电量计有没有完成学习、电池是否虚标。

### 特点

- **轻**：exe 约 62 KB，私有内存约 35 MB，空闲 CPU 接近 0（每 60 秒读一次 WMI）
- **免安装**：Win10/11 自带 .NET Framework 4.x 即可运行，无第三方依赖、无运行时安装包
- **便携**：程序放哪数据就放哪，整个文件夹复制到别的电脑继续用
- **双语**：界面、图表、托盘菜单、HTML 报告全部支持 中文 / English 即时切换
- **关窗不停**：点 × 只是收进托盘，后台继续记录；真正退出用托盘右键菜单
- **能导出**：CSV 全量副本 + 自包含 HTML 报告（概要 / 参数 / 使用统计 / 自动分析 / 趋势曲线）

### 功能一览

| 功能 | 说明 |
| --- | --- |
| 实时监控 | 电量 %、充电/放电状态、功率 W、电压 V、剩余/满充/设计容量、健康度、预计充满或可用时间 |
| 双曲线图 | 上：最近 24 小时电量曲线；下：最近 14 天满充容量曲线（观察电量计学习过程） |
| 记录表 | 最近 200 条样本，倒序显示 |
| CSV 记录 | 全程追加写入 UTF-8 BOM 的 CSV，Excel 直接打开不乱码 |
| 导出 CSV | 另存一份完整数据副本 |
| 导出报告 | 生成自包含 HTML：概要、电池参数、使用统计、自动分析结论、两张内联 SVG 曲线 |
| 托盘常驻 | 关闭窗口只隐藏；右键菜单：显示界面 / 立即记录 / 导出 / 退出 |
| 可调参数 | 采样间隔 5–3600 秒；开机自启（写 HKCU 的 Run 项，无需管理员） |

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
```

### CSV 字段

```
time,percent,source,state,remaining_mWh,full_mWh,design_mWh,rate_mW,voltage_mV,health_pct
2026-12-22 20:29:13,31,AC,CHG,30500,98998,98998,34900,12600,100.0
```

- `source`：`AC` 市电 / `BAT` 电池
- `state`：`CHG` 充电中、`FULL` 已充满、`DIS` 放电中、`AC` 接电源但未充未放、`IDLE` 待机
- `rate_mW`：正数充电、负数放电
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
src\Program.cs     入口、单实例、命令行参数、托盘图标
src\MainForm.cs    主窗口、托盘菜单、双语切换、导出
src\ChartPanel.cs  GDI+ 手绘双曲线（无图表库）
src\Report.cs      HTML 报告生成（内联 CSS + SVG）
src\Battery.cs     WMI / GetSystemPowerStatus 读取电池
src\Store.cs       CSV 追加、读取、状态码
src\Config.cs      便携目录、settings.ini、旧数据迁移
src\Lang.cs        中英文文案表
assets\app.ico     图标
```

技术栈：C# 5 / .NET Framework 4.x，无第三方库；绘图用 System.Drawing；数据读取用 `root\wmi` 的 `BatteryStatus`、`BatteryFullChargedCapacity`、`BatteryStaticData` 与 `kernel32!GetSystemPowerStatus`。

### 关于第三方电池

新换的第三方电池，刚装上时 Windows 通常读到「满充容量 = 设计容量、健康度 100%」，这**不代表电池真的全新无损**，而是 BMS 电量计还没学习。建议：

1. 正常充放电使用 1–3 个完整循环（充满 → 用到较低电量 → 再充满）；
2. 保持记录，观察报告里「满充容量变化」曲线是否从设计容量逐步回落到真实值；
3. 若长期停在设计容量、且电量出现大幅跳变（如 90% → 60%），说明电量计数据不可信或为克隆 BMS，健康度仅供参考。

### 已知限制

- 仅 Windows（Win7 及以上，建议 Win10/11）
- 循环次数依赖电池固件上报 `BatteryCycles`，多数第三方电池不上报，报告显示「未上报」
- 采样间隔最小 5 秒，不建议设得过小，避免频繁唤醒磁盘

### License

MIT — 见 [LICENSE](LICENSE)

---

## English

### What it is

BatteryWatch is a **single-file, install-free, ultra-light** battery monitor for Windows. It sits in the tray, appends battery samples to a CSV at a fixed interval, and can export a self-contained HTML report with charts and automatic analysis — similar in spirit to `powercfg /batteryreport`.

Its most practical use: **log full charge capacity over weeks after replacing a battery** (especially a third-party one) to see whether the fuel gauge has learned the real capacity, or whether the pack is over-rated.

### Highlights

- **Light**: ~62 KB exe, ~35 MB private memory, near-zero idle CPU (one WMI read per 60 s)
- **No install**: runs on the .NET Framework 4.x that ships with Win10/11; no third-party libraries
- **Portable**: data lives next to the exe; copy the folder to another PC and keep going
- **Bilingual**: UI, charts, tray menu and the HTML report switch instantly between 中文 and English
- **Closing ≠ quitting**: the × button hides it to the tray and recording continues; exit from the tray menu
- **Exports**: a full CSV copy plus a self-contained HTML report (summary / battery / usage / analysis / trends)

### Features

| Feature | Description |
| --- | --- |
| Live readings | Charge %, charging/discharging state, power W, voltage V, remaining/full/design capacity, health, time to full or empty |
| Two charts | Top: charge level for the last 24 h. Bottom: full charge capacity for the last 14 days (gauge learning) |
| Sample table | Latest 200 samples, newest first |
| CSV logging | Append-only UTF-8 (BOM) CSV, opens cleanly in Excel |
| Export CSV | Save a full copy of the data |
| Export report | Self-contained HTML: summary, battery parameters, usage stats, automatic analysis, two inline SVG charts |
| Tray resident | Close to tray; right-click menu: show / sample now / export / exit |
| Configurable | Interval 5–3600 s; optional start with Windows (HKCU Run key, no admin) |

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
```

### CSV format

```
time,percent,source,state,remaining_mWh,full_mWh,design_mWh,rate_mW,voltage_mV,health_pct
2026-12-22 20:29:13,31,AC,CHG,30500,98998,98998,34900,12600,100.0
```

- `source`: `AC` on mains / `BAT` on battery
- `state`: `CHG` charging, `FULL` fully charged, `DIS` discharging, `AC` on mains but idle, `IDLE` no activity
- `rate_mW`: positive while charging, negative while discharging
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
src\Program.cs     entry point, single instance, CLI switches, tray icon
src\MainForm.cs    main window, tray menu, language switching, exports
src\ChartPanel.cs  hand-drawn twin charts with GDI+ (no chart library)
src\Report.cs      HTML report generator (inline CSS + SVG)
src\Battery.cs     battery readings via WMI / GetSystemPowerStatus
src\Store.cs       CSV append, load, state codes
src\Config.cs      portable paths, settings.ini, data migration
src\Lang.cs        Chinese/English string table
assets\app.ico     icon
```

Stack: C# 5 / .NET Framework 4.x, zero dependencies; `System.Drawing` for drawing; readings from `root\wmi` (`BatteryStatus`, `BatteryFullChargedCapacity`, `BatteryStaticData`) and `kernel32!GetSystemPowerStatus`.

### A note on third-party batteries

A freshly installed aftermarket pack usually reports **full charge capacity = design capacity, health 100%**. That does not mean the pack is genuinely new and healthy — it means the BMS fuel gauge has not learned the pack yet. Recommended:

1. Run 1–3 full cycles (charge full → discharge to a low level → charge full again);
2. Keep logging and watch whether the "full charge capacity" curve in the report drifts down from the design value to the real one;
3. If it stays pinned at design capacity while the level jumps abruptly (e.g. 90% → 60%), the gauge is unreliable or a cloned BMS — treat the reported health as indicative only.

### Limitations

- Windows only (Win7+, Win10/11 recommended)
- Cycle count depends on the firmware exposing `BatteryCycles`; most third-party packs do not, so the report shows "not reported"
- Minimum interval is 5 s — do not set it too low, it just wakes the disk for nothing

### License

MIT — see [LICENSE](LICENSE)

<details>
<summary>报告样式 / Report preview</summary>

![报告 / Report](screenshots/report-zh.png)
![主界面 English](screenshots/main-en.png)

</details>
