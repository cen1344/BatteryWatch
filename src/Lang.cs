using System.Collections.Generic;
using System.Globalization;

namespace BatteryWatch
{
    /// <summary>极简双语文本表：0 = 中文，1 = English。</summary>
    internal static class Lang
    {
        public static int Current;

        private static readonly Dictionary<string, string> Zh = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> En = new Dictionary<string, string>();

        public static string T(string key)
        {
            Dictionary<string, string> d = Current == 1 ? En : Zh;
            string v;
            return d.TryGetValue(key, out v) ? v : key;
        }

        public static string F(string key, params object[] args)
        {
            return string.Format(CultureInfo.InvariantCulture, T(key), args);
        }

        static Lang()
        {
            // ---------- 窗口 / 统计 ----------
            Zh["app.title"] = "电池监控 · BatteryWatch";
            En["app.title"] = "BatteryWatch · Battery Monitor";

            Zh["stat.percent"] = "当前电量"; En["stat.percent"] = "Battery";
            Zh["stat.state"] = "供电状态"; En["stat.state"] = "Power state";
            Zh["stat.power"] = "功率 / 电压"; En["stat.power"] = "Power / Voltage";
            Zh["stat.cap"] = "容量 / 健康度"; En["stat.cap"] = "Capacity / Health";
            Zh["stat.eta"] = "预计续航"; En["stat.eta"] = "Estimated";

            Zh["state.charging"] = "充电中"; En["state.charging"] = "Charging";
            Zh["state.full"] = "已充满"; En["state.full"] = "Fully charged";
            Zh["state.discharging"] = "放电中"; En["state.discharging"] = "Discharging";
            Zh["state.ac"] = "已接通电源"; En["state.ac"] = "AC connected";
            Zh["state.idle"] = "待机"; En["state.idle"] = "Idle";
            Zh["state.unknown"] = "未知"; En["state.unknown"] = "Unknown";

            // ---------- 控件 ----------
            Zh["lbl.interval"] = "采样间隔(秒)"; En["lbl.interval"] = "Interval (s)";
            Zh["lbl.autostart"] = "开机自启"; En["lbl.autostart"] = "Start with Windows";
            Zh["lbl.lang"] = "语言"; En["lbl.lang"] = "Language";
            Zh["lbl.datadir"] = "数据目录"; En["lbl.datadir"] = "Data folder";

            Zh["btn.now"] = "立即记录"; En["btn.now"] = "Sample now";
            Zh["btn.refresh"] = "刷新"; En["btn.refresh"] = "Refresh";
            Zh["btn.exportCsv"] = "导出 CSV"; En["btn.exportCsv"] = "Export CSV";
            Zh["btn.exportReport"] = "导出报告"; En["btn.exportReport"] = "Export report";
            Zh["btn.openFolder"] = "打开目录"; En["btn.openFolder"] = "Open folder";
            Zh["btn.changeDir"] = "更改…"; En["btn.changeDir"] = "Change…";

            Zh["col.time"] = "时间"; En["col.time"] = "Time";
            Zh["col.percent"] = "电量"; En["col.percent"] = "Level";
            Zh["col.state"] = "状态"; En["col.state"] = "State";
            Zh["col.remaining"] = "剩余 Wh"; En["col.remaining"] = "Left Wh";
            Zh["col.full"] = "满充 Wh"; En["col.full"] = "Full Wh";
            Zh["col.rate"] = "功率 W"; En["col.rate"] = "Power W";
            Zh["col.voltage"] = "电压 V"; En["col.voltage"] = "Volt V";
            Zh["col.health"] = "健康度"; En["col.health"] = "Health";

            // ---------- 图表 ----------
            Zh["chart.percent"] = "电量 %（最近 24 小时）";
            En["chart.percent"] = "Charge level % (last 24 h)";
            Zh["chart.capacity"] = "满充容量 Wh（最近 14 天，用于观察电量计学习结果）";
            En["chart.capacity"] = "Full charge capacity Wh (last 14 days)";
            Zh["chart.empty"] = "暂无数据，开始记录后会显示曲线";
            En["chart.empty"] = "No data yet — the chart appears once recording starts";

            // ---------- 底栏 / 提示 ----------
            Zh["footer.count"] = "共 {0} 条记录";
            En["footer.count"] = "{0} records";
            Zh["footer.saved"] = "已记录于 {0}";
            En["footer.saved"] = "Saved at {0}";

            Zh["eta.charge"] = "约 {0} 充满"; En["eta.charge"] = "~{0} to full";
            Zh["eta.use"] = "约 {0} 可用"; En["eta.use"] = "~{0} left";
            Zh["dur.min"] = "{0} 分钟"; En["dur.min"] = "{0} min";
            Zh["dur.hour"] = "{0} 小时 {1:00} 分"; En["dur.hour"] = "{0} h {1:00} min";

            Zh["tray.show"] = "显示主界面"; En["tray.show"] = "Show window";
            Zh["tray.now"] = "立即记录一次"; En["tray.now"] = "Sample now";
            Zh["tray.exportCsv"] = "导出 CSV…"; En["tray.exportCsv"] = "Export CSV…";
            Zh["tray.exportReport"] = "导出报告…"; En["tray.exportReport"] = "Export report…";
            Zh["tray.exit"] = "退出"; En["tray.exit"] = "Exit";

            Zh["balloon.title"] = "电池监控仍在后台记录";
            En["balloon.title"] = "Still recording in the background";
            Zh["balloon.text"] = "关闭窗口不会停止记录。右键托盘图标可打开界面或退出。";
            En["balloon.text"] = "Closing the window keeps recording. Right-click the tray icon to reopen or exit.";

            Zh["msg.title"] = "电池监控"; En["msg.title"] = "BatteryWatch";
            Zh["msg.single"] = "电池监控已经在运行，请查看任务栏右下角的托盘图标。";
            En["msg.single"] = "BatteryWatch is already running — check the tray icon.";
            Zh["msg.noData"] = "还没有记录到数据，等采样一次后再导出。";
            En["msg.noData"] = "No data yet — wait for the first sample.";
            Zh["msg.exported"] = "已导出 {0} 条记录到：\r\n{1}";
            En["msg.exported"] = "Exported {0} records to:\r\n{1}";
            Zh["msg.reportDone"] = "报告已生成：\r\n{0}";
            En["msg.reportDone"] = "Report saved to:\r\n{0}";
            Zh["msg.fail"] = "导出失败：{0}"; En["msg.fail"] = "Export failed: {0}";

            Zh["dlg.csvFilter"] = "CSV 文件 (*.csv)|*.csv|所有文件 (*.*)|*.*";
            En["dlg.csvFilter"] = "CSV file (*.csv)|*.csv|All files (*.*)|*.*";
            Zh["dlg.htmlFilter"] = "HTML 文件 (*.html)|*.html|所有文件 (*.*)|*.*";
            En["dlg.htmlFilter"] = "HTML file (*.html)|*.html|All files (*.*)|*.*";
            Zh["dlg.csvName"] = "电池数据_{0}.csv"; En["dlg.csvName"] = "battery-data-{0}.csv";
            Zh["dlg.htmlName"] = "电池报告_{0}.html"; En["dlg.htmlName"] = "battery-report-{0}.html";

            Zh["dir.title"] = "选择数据目录"; En["dir.title"] = "Choose data folder";
            Zh["dir.bad"] = "该目录不可写，请换一个位置。";
            En["dir.bad"] = "That folder is not writable, please choose another one.";
            Zh["dir.move"] = "是否把现有数据复制到新目录？";
            En["dir.move"] = "Copy existing records to the new folder?";

            // ---------- HTML 报告 ----------
            Zh["report.title"] = "电池监控报告"; En["report.title"] = "Battery report";
            Zh["report.generated"] = "生成时间"; En["report.generated"] = "Generated";
            Zh["report.computer"] = "计算机"; En["report.computer"] = "Computer";
            Zh["report.model"] = "机型"; En["report.model"] = "Model";
            Zh["report.os"] = "系统"; En["report.os"] = "OS";
            Zh["report.samples"] = "样本数"; En["report.samples"] = "Samples";
            Zh["report.period"] = "记录区间"; En["report.period"] = "Period";
            Zh["report.interval"] = "采样间隔"; En["report.interval"] = "Interval";
            Zh["report.summary"] = "概要"; En["report.summary"] = "Summary";
            Zh["report.params"] = "电池参数"; En["report.params"] = "Battery";
            Zh["report.stats"] = "使用统计"; En["report.stats"] = "Usage";
            Zh["report.analysis"] = "分析结论"; En["report.analysis"] = "Analysis";
            Zh["report.charts"] = "趋势图"; En["report.charts"] = "Trends";
            Zh["report.footer"] = "由 BatteryWatch v{0} 生成 · 数据文件 {1}";
            En["report.footer"] = "Generated by BatteryWatch v{0} · data {1}";
            Zh["report.health"] = "健康度"; En["report.health"] = "Health";
            Zh["report.fcc"] = "满充容量"; En["report.fcc"] = "Full charge capacity";
            Zh["report.design"] = "设计容量"; En["report.design"] = "Design capacity";
            Zh["report.days"] = "记录天数"; En["report.days"] = "Days covered";
            Zh["report.unit.day"] = "天"; En["report.unit.day"] = "d";
            Zh["report.unit.hour"] = "小时"; En["report.unit.hour"] = "h";
            Zh["report.name"] = "电池名称"; En["report.name"] = "Battery name";
            Zh["report.vendor"] = "厂商"; En["report.vendor"] = "Manufacturer";
            Zh["report.fccMax"] = "最高满充容量"; En["report.fccMax"] = "Max full capacity";
            Zh["report.fccMin"] = "最低满充容量"; En["report.fccMin"] = "Min full capacity";
            Zh["report.volt"] = "电压范围"; En["report.volt"] = "Voltage range";
            Zh["report.cycles"] = "循环次数"; En["report.cycles"] = "Cycle count";
            Zh["report.na"] = "未上报"; En["report.na"] = "not reported";
            Zh["report.chargeTime"] = "充电时长"; En["report.chargeTime"] = "Charging time";
            Zh["report.disTime"] = "放电时长"; En["report.disTime"] = "Discharging time";
            Zh["report.avgCharge"] = "平均充电功率"; En["report.avgCharge"] = "Avg charging power";
            Zh["report.avgDis"] = "平均放电功率"; En["report.avgDis"] = "Avg discharging power";
            Zh["report.runtime"] = "估算续航"; En["report.runtime"] = "Estimated runtime";
            Zh["report.fccChart"] = "满充容量变化（Wh）"; En["report.fccChart"] = "Full charge capacity (Wh)";
            Zh["report.pctChart"] = "电量变化（%，最近 48 小时）"; En["report.pctChart"] = "Charge level (%, last 48 h)";

            Zh["analysis.health.good"] = "电池健康度 {0:0.0}%，状态良好，正常使用即可。";
            En["analysis.health.good"] = "Health {0:0.0}% — good condition.";
            Zh["analysis.health.fair"] = "电池健康度 {0:0.0}%，已有一定衰减，续航会比新电池短。";
            En["analysis.health.fair"] = "Health {0:0.0}% — noticeable wear, runtime is shorter.";
            Zh["analysis.health.poor"] = "电池健康度 {0:0.0}%，衰减明显，建议准备更换。";
            En["analysis.health.poor"] = "Health {0:0.0}% — significant wear, consider replacement.";
            Zh["analysis.health.bad"] = "电池健康度 {0:0.0}%，已到寿命末期，建议更换。";
            En["analysis.health.bad"] = "Health {0:0.0}% — end of life, replacement recommended.";
            Zh["analysis.gauge"] = "满充容量长期等于设计容量（{0:0.0} Wh），电量计可能尚未学习或为克隆 BMS，健康度仅供参考。";
            En["analysis.gauge"] = "Full charge capacity equals design capacity ({0:0.0} Wh) for most samples — the gauge may be unlearned or a cloned BMS.";
            Zh["analysis.jumps"] = "检测到 {0} 次电量跳变，最大一次 {1:0}% → {2:0}%，说明电量计与实际容量不同步。";
            En["analysis.jumps"] = "{0} abrupt level jumps detected, worst {1:0}% → {2:0}%.";
            Zh["analysis.drop"] = "满充容量在 24 小时内最大下降 {0:0.0} Wh，属于异常衰减，建议复测。";
            En["analysis.drop"] = "Full capacity dropped {0:0.0} Wh within 24 h — abnormal.";
            Zh["analysis.none"] = "未发现明显异常。"; En["analysis.none"] = "No obvious anomaly detected.";

            // ---------- v1.2：温度 / 范围 / 体检 ----------
            Zh["stat.temp"] = "温度"; En["stat.temp"] = "Temp";
            Zh["col.temp"] = "温度℃"; En["col.temp"] = "Temp ℃";
            Zh["lbl.range"] = "导出范围"; En["lbl.range"] = "Range";
            Zh["range.all"] = "全部数据"; En["range.all"] = "All data";
            Zh["range.today"] = "今天"; En["range.today"] = "Today";
            Zh["range.week"] = "近 7 天"; En["range.week"] = "Last 7 days";
            Zh["range.month"] = "近 30 天"; En["range.month"] = "Last 30 days";
            Zh["lbl.checkHour"] = "每日体检"; En["lbl.checkHour"] = "Daily check";
            Zh["lbl.checkHourUnit"] = "点"; En["lbl.checkHourUnit"] = "h";
            Zh["btn.checkNow"] = "立即体检"; En["btn.checkNow"] = "Check now";
            Zh["report.temp"] = "温度范围"; En["report.temp"] = "Temperature range";
            Zh["report.tempAvg"] = "平均温度"; En["report.tempAvg"] = "Avg temperature";
            Zh["report.daily"] = "每日满充容量"; En["report.daily"] = "Daily full capacity";
            Zh["report.dailyDate"] = "日期"; En["report.dailyDate"] = "Date";
            Zh["report.dailyN"] = "样本"; En["report.dailyN"] = "Samples";
            Zh["report.dailyAvg"] = "平均 (Wh)"; En["report.dailyAvg"] = "Avg (Wh)";
            Zh["report.dailyMin"] = "最低 (Wh)"; En["report.dailyMin"] = "Min (Wh)";
            Zh["report.rangeNote"] = "仅统计 {0} 之后的数据。"; En["report.rangeNote"] = "Only samples after {0} are included.";
            Zh["analysis.temp.none"] = "电池未上报温度（部分第三方电池没有温控线），温度项无法参与判断。";
            En["analysis.temp.none"] = "Temperature is not reported by this battery (third-party packs often omit the sensor).";
            Zh["analysis.temp.high"] = "电池温度最高 {0:0.0} ℃，偏高，注意散热并避免边充边跑满载。";
            En["analysis.temp.high"] = "Peak temperature {0:0.0} ℃ — high, improve cooling and avoid heavy load while charging.";
            Zh["analysis.temp.ok"] = "温度在 {0:0.0}–{1:0.0} ℃ 之间，属正常范围。";
            En["analysis.temp.ok"] = "Temperature stayed within {0:0.0}–{1:0.0} ℃ — normal.";
            Zh["balloon.jumpTitle"] = "电量跳变提醒";
            En["balloon.jumpTitle"] = "Battery level jump";
            Zh["balloon.jump"] = "电量在 {2} 分钟内从 {0}% 变为 {1}%，电量计可能不准。";
            En["balloon.jump"] = "Level moved {0}% → {1}% within {2} min — the gauge may be inaccurate.";
            Zh["balloon.checkTitle"] = "电池每日体检";
            En["balloon.checkTitle"] = "Daily battery check";
            Zh["balloon.anomaly"] = "发现异常：{0}";
            En["balloon.anomaly"] = "Anomaly detected: {0}";
            Zh["balloon.ok"] = "体检完成，未发现异常。";
            En["balloon.ok"] = "Check finished, no anomaly found.";
            Zh["msg.writeFail"] = "写入记录失败：{0}\r\n请确认数据目录未被占用或设为只读。";
            En["msg.writeFail"] = "Failed to write a sample: {0}\r\nCheck that the data folder is not locked or read-only.";
            Zh["tray.tip"] = "{0}% · {1:0.0} W"; En["tray.tip"] = "{0}% · {1:0.0} W";
            Zh["anomaly.none"] = "无异常"; En["anomaly.none"] = "No anomaly";
            Zh["anomaly.health"] = "健康度 {0:0.0}% 偏低";
            En["anomaly.health"] = "health {0:0.0}% is low";
            Zh["anomaly.jump"] = "电量跳变 {0}% → {1}%";
            En["anomaly.jump"] = "level jump {0}% → {1}%";
            Zh["anomaly.drop"] = "24 小时满充容量下降 {0:0.0} Wh";
            En["anomaly.drop"] = "full capacity fell {0:0.0} Wh in 24 h";
            Zh["anomaly.temp"] = "温度 {0:0.0} ℃ 异常";
            En["anomaly.temp"] = "temperature {0:0.0} ℃ is abnormal";
        }
    }
}
