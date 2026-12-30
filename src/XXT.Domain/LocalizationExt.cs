using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace XXT.Domain
{
    /// <summary>中英文翻译补充：静态词条 + 动态文本（日志/弹窗/扫码提示）模板规则。</summary>
    public static partial class Localization
    {
        private sealed class Rule
        {
            public Regex Pattern;
            public string Replacement;
            public Func<Match, string> Fn;
        }

        private static readonly List<Rule> Rules = new List<Rule>();
        private static readonly Regex SlotRefRegex = new Regex(@"库位 ([A-Z]+) 第 (\d+) 行第 (\d+) 列\s*[（(]([A-Za-z0-9]+)[）)]", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static void M(string zh, string en)
        {
            Map[zh] = en;
        }

        private static void R(string pattern, string replacement)
        {
            Rules.Add(new Rule { Pattern = new Regex(pattern, RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.CultureInvariant), Replacement = replacement });
        }

        private static void Rf(string pattern, Func<Match, string> fn)
        {
            Rules.Add(new Rule { Pattern = new Regex(pattern, RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.CultureInvariant), Fn = fn });
        }

        /// <summary>把中文动态文本翻译为当前语言（英文模式）；找不到匹配时原样返回。</summary>
        public static string Tr(string zh)
        {
            if (string.IsNullOrEmpty(zh)) return zh ?? string.Empty;
            if (!IsEnglish) return zh;
            var start = 0;
            while (start < zh.Length && char.IsWhiteSpace(zh[start])) start++;
            var end = zh.Length;
            while (end > start && char.IsWhiteSpace(zh[end - 1])) end--;
            if (start > 0 || end < zh.Length)
            {
                var core = zh.Substring(start, end - start);
                var tr = Tr(core);
                return tr == core ? zh : zh.Substring(0, start) + tr + zh.Substring(end);
            }
            var result = TranslateCore(zh);
            if (result.IndexOf(" 行第 ", StringComparison.Ordinal) >= 0 && result.IndexOf("库位 ", StringComparison.Ordinal) >= 0)
            {
                result = SlotRefRegex.Replace(result, "Cabinet $1 Row $2 Col $3 ($4)");
            }
            return result;
        }

        private static string TranslateCore(string zh)
        {
            string en;
            if (Map.TryGetValue(zh, out en)) return en;
            for (var i = 0; i < Rules.Count; i++)
            {
                var r = Rules[i];
                var m = r.Pattern.Match(zh);
                if (!m.Success) continue;
                return r.Fn != null ? (r.Fn(m) ?? zh) : m.Result(r.Replacement);
            }
            return zh;
        }

        /// <summary>多行文本逐行翻译（用于最近扫码记录等带时间前缀的多行内容）。</summary>
        public static string TrLines(string text)
        {
            if (string.IsNullOrEmpty(text) || !IsEnglish) return text ?? string.Empty;
            var lines = text.Replace("\r\n", "\n").Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                var m = Regex.Match(lines[i], @"^(\d\d:\d\d:\d\d\s+)(.*)$");
                lines[i] = m.Success ? m.Groups[1].Value + Tr(m.Groups[2].Value) : Tr(lines[i]);
            }
            return string.Join("\n", lines);
        }

        static Localization()
        {
            AddEntries();
            AddRules();
        }

        private static void AddEntries()
        {
            // ---------- 设计器/控件静态文本 ----------
            M("0 = 不判定", "0 = Not Judged");
            M("CAN 回读数据", "CAN Readback Data");
            M("位置 A1 · 库位 A · 第 1 行 第 1 列 · 位置码 A-01", "Position A1 · Cabinet A · Row 1 Col 1 · Position Code A-01");
            M("例如：192.168.1.31:502 或 COM3:9600", "e.g. 192.168.1.31:502 or COM3:9600");
            M("例如：A 线老化测试站", "e.g. Line A Aging Station");
            M("例如：XXT 老化测试系统", "e.g. XXT Aging Test System");
            M("例如：XXT-65W", "e.g. XXT-65W");
            M("例如：http://127.0.0.1:8080", "e.g. http://127.0.0.1:8080");
            M("例如：张工", "e.g. John Zhang");
            M("例如：温箱 1#", "e.g. Chamber 1#");
            M("例如：电源适配器高温老化", "e.g. Adapter High-Temp Aging");
            M("公差", "Tol.");
            M("创建时间", "Created At");
            M("启用 / 停用", "Enable / Disable");
            M("填入示例", "Fill Example");
            M("对象", "Target");
            M("尚未测试", "Not Tested");
            M("工艺时长", "Process Time");
            M("已运行时长", "Elapsed");
            M("带载", "Load On");
            M("帧 ID / 原始报文", "Frame ID / Raw Data");
            M("平均温度(℃)", "Avg Temp (℃)");
            M("当前 MES 触发逻辑", "MES Trigger Logic");
            M("当前温度", "Current Temp");
            M("扫码模式", "Scan Mode");
            M("拉载", "Load");
            M("按位上料", "Fixed Slot");
            M("最低温度", "Min Temp");
            M("最高温度", "Max Temp");
            M("未启用", "Disabled");
            M("测试完成", "Test Complete");
            M("测试进度", "Progress");
            M("清空记录", "Clear Log");
            M("温湿箱", "Temp/Humidity Chamber");
            M("电压(V)", "Voltage (V)");
            M("电流(A)", "Current (A)");
            M("系统管理员 · admin（管理员）", "Administrator · admin (Admin)");
            M("说明", "Description");
            M("运行参数", "Run Parameters");
            M("连续顺延", "Sequential");
            M("配方：电源适配器高温老化 · 机型：XXT-65W · 工单：—", "Recipe: Adapter High-Temp Aging · Model: XXT-65W · WO: —");
            M("工业老化测试系统", "Industrial Aging Test System");

            // ---------- 登录 / 账号 ----------
            M("登录失败", "Login failed");
            M("用户名或密码错误", "Invalid username or password");
            M("该账号已被停用，请联系管理员", "Account disabled. Please contact the administrator.");
            M("用户名至少 2 个字符", "Username must be at least 2 characters");
            M("用户名至少 2 个字符。", "Username must be at least 2 characters.");
            M("密码至少 4 位", "Password must be at least 4 characters");
            M("初始密码至少 4 位。", "Initial password must be at least 4 characters.");
            M("新密码至少 4 位。", "New password must be at least 4 characters.");
            M("用户名已存在", "Username already exists");
            M("用户不存在", "User not found");
            M("原密码不正确", "Current password is incorrect");
            M("不能停用当前登录的账号。", "Cannot disable the currently logged-in account.");
            M("保存失败", "Save failed");
            M("重置失败", "Reset failed");
            M("操作失败", "Operation failed");
            M("从未登录", "Never");
            M("请先选择要编辑的账号。", "Select an account to edit.");
            M("请先选择要重置密码的账号。", "Select an account to reset password.");
            M("请先选择账号。", "Select an account.");
            M("请填写显示名。", "Enter display name.");
            M("编辑用户", "Edit User");

            // ---------- 通用提示 ----------
            M("未知原因", "Unknown reason");
            M("请稍后重试。", "Please try again later.");
            M("操作员", "Operator");
            M("信号", "Signal");
            M("尚未开始", "Not started");
            M("暂无交互记录", "No CAN I/O");
            M("报警", "Alarm");
            M("警告", "Warning");
            M("成功", "Success");
            M("信息", "Info");
            M("失败", "Fail");
            M("老化", "Aging");
            M("已上料，待启动", "Loaded, waiting to start");
            M("位置已禁用", "Position disabled");
            M("正在启动", "Starting");
            M("正在启动：上电准备中…", "Starting: powering up...");
            M("温度超出上限", "Temperature over limit");
            M("待机", "Standby");

            // ---------- 配方编辑 / 校验 ----------
            M("请先在表格中选中要设置的步骤。", "Select a step in the table first.");
            M("恒温老化", "Constant Temp Aging");
            M("不判定", "Not Judged");
            M("格式错误", "Format error");
            M("请填写配方名称。", "Enter recipe name.");
            M("请填写适用机种。", "Enter applicable model.");
            M("目标温度格式不正确。", "Invalid target temperature.");
            M("温度公差格式不正确。", "Invalid temperature tolerance.");
            M("总时长格式不正确。", "Invalid total duration.");
            M("条码长度格式不正确（0~128，0 表示不限制）。", "Invalid barcode length (0-128, 0 = unlimited).");
            M("请至少添加一个老化步骤。", "Add at least one aging step.");
            M("下限不能大于上限。", "Lower limit cannot exceed upper limit.");
            M("限值格式不正确（数字或留空）。", "Invalid limit (number or blank).");
            M("配方为空", "Recipe is empty");
            M("请填写配方名称", "Enter recipe name");
            M("请填写适用机种", "Enter applicable model");
            M("目标温度应在 0~150℃ 之间", "Target temperature must be within 0~150℃");
            M("温度公差应在 0~20℃ 之间", "Temperature tolerance must be within 0~20℃");
            M("总时长必须大于 0", "Total duration must be greater than 0");
            M("条码规则长度不能超过 64 个字符", "Barcode rule cannot exceed 64 characters");
            M("条码长度应在 0~128 之间（0 表示不限制）", "Barcode length must be within 0~128 (0 = unlimited)");
            M("判定上下限不能为负数（0 表示不启用）", "Limits cannot be negative (0 = disabled)");
            M("电压下限不能大于上限", "Voltage lower limit cannot exceed upper limit");
            M("电流下限不能大于上限", "Current lower limit cannot exceed upper limit");
            M("温度下限不能大于上限", "Temperature lower limit cannot exceed upper limit");
            M("湿度下限不能大于上限", "Humidity lower limit cannot exceed upper limit");
            M("循环展开后步骤数超过 2000，请减少循环次数", "Expanded steps exceed 2000. Reduce loop count.");
            M("程序文件内容为空", "Program file is empty");
            M("产品未点亮（未收到点亮成功应答）", "Product not lit (no lit-success response)");
            M("未配置 CAN 总线设备", "CAN bus device not configured");
            M("请先选择要编辑的配方。", "Select a recipe to edit.");
            M("请先选择要删除的配方。", "Select a recipe to delete.");
            M("请先选择要导出的配方。", "Select a recipe to export.");
            M("导入失败。", "Import failed.");
            M("程序已导入并保存。", "Program imported and saved.");

            // ---------- 设备 / 调试 / 设置 ----------
            M("请填写设备名称。", "Enter device name.");
            M("请选择驱动类型。", "Select driver type.");
            M("请填写通讯地址。", "Enter communication address.");
            M("驱动参数需为 JSON 对象，例如 {\"unitId\":1}。", "Driver parameters must be a JSON object, e.g. {\"unitId\":1}.");
            M("请先选择要编辑的设备。", "Select a device to edit.");
            M("请先选择要删除的设备。", "Select a device to delete.");
            M("请先选择一台设备。", "Select a device first.");
            M("请先选择一台设备查看详情", "Select a device on the left to view details");
            M("设备详情", "Device Details");
            M("实时指标", "Live Metrics");
            M("暂无指标数据", "No metrics");
            M("无指标返回", "No metrics returned");
            M("设备驱动尚未加载。", "Device driver not loaded.");
            M("已重新加载全部设备驱动。", "All device drivers reloaded.");
            M("保存设备配置失败：", "Failed to save device config: ");
            M("删除设备失败", "Failed to delete device");
            M("删除设备失败：", "Failed to delete device: ");
            M("新增设备失败", "Failed to add device");
            M("编辑设备失败", "Failed to edit device");
            M("请先选择调试设备。", "Select a debug device first.");
            M("请先选择设备", "Select a device first");
            M("请输入调试指令。", "Enter a debug command.");
            M("无返回信息", "No response");
            M("执行成功：", "OK: ");
            M("执行失败：", "Failed: ");
            M("请填写系统名称。", "Enter system name.");
            M("刷新间隔应为 200 ~ 60000 毫秒之间的整数。", "Refresh interval must be an integer between 200 and 60000 ms.");
            M("数据保留天数应为 1 ~ 3650 之间的整数。", "Retention days must be an integer between 1 and 3650.");
            M("产品数据采样间隔应为 100 ~ 60000 毫秒之间的整数（可设 1000 或更短）。", "CSV sample interval must be an integer between 100 and 60000 ms (1000 or less allowed).");
            M("CSV 保存目录无效或无法创建：", "Invalid CSV folder or cannot create: ");
            M("请先填写正确的数据保留天数。", "Enter a valid retention days value first.");
            M("选择产品数据 CSV 保存目录", "Select product CSV folder");
            M("打开历史产品数据 CSV", "Open Historical Product CSV");
            M("请选择 CSV 文件", "Select a CSV file");
            M("暂无 CSV 数据", "No CSV data");
            M("请勾选 Y 轴列", "Check Y-axis columns");
            M("所勾选的列没有可绘制的数值数据", "Selected columns contain no numeric data to plot");
            M("选择 CSV 并勾选列", "Select a CSV and check columns");
            M("等待温度采集...", "Waiting for temperature...");
            M("暂无报警记录", "No alarms");
            M("暂无温度采样数据", "No temperature samples");

            // ---------- 报警 / 产能 / 报表 ----------
            M("请先选择一条报警记录。", "Select an alarm record first.");
            M("该报警已确认，无需重复操作。", "This alarm is already acknowledged.");
            M("当前没有未确认的报警。", "No unacknowledged alarms.");
            M("确认将全部未确认报警标记为已确认？", "Acknowledge all unacknowledged alarms?");
            M("起始日期不能晚于结束日期。", "Start date cannot be later than end date.");
            M("当前查询结果为空，无法导出。", "No records to export.");
            M("已确认", "Acked");
            M("未确认", "Pending");
            M("否", "No");
            M("是", "Yes");
            M("离线", "Offline");
            M("当前", "Current");
            M("当前待上料", "Next Slot");
            M("空闲", "Idle");
            M("无产品", "No Product");
            M("已禁用", "Disabled");
            M("已暂停", "Paused");
            M("报警内容", "Alarm Message");

            // ---------- 仪表盘/弹窗 ----------
            M("当前库位未选择配方，请先选择启用配方。", "No recipe selected for this cabinet. Select an enabled recipe first.");
            M("库位启动失败。", "Cabinet start failed.");
            M("下料失败。", "Unload failed.");
            M("已清除该通道不良状态。", "Channel fail state cleared.");
            M("清除失败。", "Clear failed.");
            M("当前没有不良通道。", "No failed channels.");
            M("设置失败。", "Set failed.");
            M("禁用失败。", "Disable failed.");
            M("启用失败。", "Enable failed.");
            M("当前没有运行或暂停的通道。", "No running or paused channels.");
            M("选择配方失败。", "Recipe selection failed.");
            M("库位不存在", "Cabinet not found");
            M("配方不存在或库位未选择配方", "Recipe not found or no recipe selected for cabinet");
            M("配方不存在或未启用", "Recipe not found or not enabled");
            M("位置超出当前布局范围", "Position out of current layout");
            M("位置已禁用，请先右键「位置启用」", "Position is disabled. Right-click and choose Enable Slot first.");
            M("位置标记为无产品，请先右键「位置启用」", "Position is marked No Product. Right-click and choose Enable Slot first.");
            M("通道已暂停，请先继续或停止测试", "Channel is paused. Resume or stop the test first.");
            M("通道当前非空闲状态", "Channel is not idle");
            M("产品条码为空", "Product barcode is empty");
            M("上料失败", "Load failed");
            M("当前没有不良通道", "No failed channels");
            M("MES 未启用，请先在系统设置中配置 MES 模式", "MES is disabled. Configure MES mode in Settings first.");
            M("未启用任何 MES 上传项（上传数据/过站/文件均关闭）", "No MES upload item enabled (data/station/file all off)");
            M("MES上传失败", "MES upload failed");
            M("MES校验未通过，不能上料", "MES check failed, cannot load");
            M("未配置温箱设备", "Temperature chamber device not configured");
            M("无有效温度数据", "No valid temperature data");
            M("无应答", "No response");
            M("未配置帧 ID", "Frame ID not configured");
            M("请扫描位置码或产品条码。", "Scan a position code or product barcode.");
            M("按位上料：请先扫描位置码，再扫描产品码。", "Fixed slot: scan position code, then product code.");
            M("连续顺延：请先扫描位置码，再连续扫描产品码，系统自动顺延到当前库位末尾。", "Sequential: scan position code, then scan product codes continuously.");
            M("条码为空，请扫描位置码或产品条码。", "Barcode is empty. Scan a position code or product barcode.");
            M("产品码为空，请扫描产品码。", "Product code is empty. Scan product code.");
            M("请先扫描位置码。", "Scan position code first.");
            M("位置码为空，请扫描位置码。", "Position code is empty. Scan position code.");
            M("当前库位未选择配方，请先选择启用配方。", "No recipe selected for this cabinet. Select an enabled recipe first.");
            M("当前配方：—", "Current recipe: —");
            M("暂无 CSV 文件", "No CSV files");
            M("确认下料", "Unload");
            M("下料确认", "Unload");
            M("启动确认", "Start");
            M("停止库位确认", "Stop Cabinet");
            M("注销确认", "Logout");
            M("退出确认", "Exit");
            M("清空确认", "Clear");
            M("确认退出 XXT 老化测试系统？", "Exit XXT Aging Test System?");
            M("确认退出当前账号并返回登录界面？", "Log out and return to the login screen?");
            M("确认清空当前 MES 交互记录？（不影响运行日志）", "Clear current MES interaction log? (Run log is not affected)");
            M("确认将当前位置的产品下料？", "Unload the product at this position?");
            M("清除所有不良", "Clear All Fails");
            M("确认清除所有通道的不良状态？（测试记录不会被删除）", "Clear fail state of all channels? (Test records are kept)");
            M("查看详细数据", "View Details");
            M("启动测试", "Start Test");
            M("暂停测试", "Pause Test");
            M("继续测试", "Resume Test");
            M("停止测试", "Stop Test");
            M("复位通道", "Reset Channel");
            M("下料", "Unload");
            M("清除单个不良", "Clear This Fail");
            M("设置当前位置无产品", "Set No Product");
            M("位置禁用", "Disable Slot");
            M("位置启用", "Enable Slot");
            M("手动上传 MES", "Upload MES Manually");

            // ---------- 设备驱动帮助 ----------
            M("Modbus TCP（温箱/电源/负载/IO/PLC）", "Modbus TCP (Chamber / Power / Load / IO / PLC)");
            M("IP:端口，例 192.168.1.31:502", "IP:port, e.g. 192.168.1.31:502");
            M("Modbus TCP：地址 IP:端口（默认 502）；参数 unitId、timeoutMs 与寄存器映射（温度/电压/电流/线圈）。", "Modbus TCP: address IP:port (default 502); parameters unitId, timeoutMs and register map (temp/voltage/current/coil).");
            M("温箱仿真（无需硬件）", "Chamber Sim (no hardware)");
            M("可留空", "Optional");
            M("温湿箱仿真驱动：不连真实硬件，设定温度立即生效，可注入温度尖峰。", "Chamber simulation driver: no hardware, setpoint takes effect immediately, temperature spikes can be injected.");
            M("电子负载仿真", "Electronic Load Sim");
            M("电子负载仿真驱动：记录拉载状态并可注入过流故障。", "Electronic load simulation driver: tracks load state and can inject over-current faults.");
            M("IO 模块仿真", "IO Module Sim");
            M("IO 模块仿真驱动（门磁 / 指示灯等开关量）。", "IO module simulation driver (door sensor / indicators).");
            M("PLC 仿真", "PLC Sim");
            M("PLC 仿真驱动（安全回路 / 设备联锁状态点）。", "PLC simulation driver (safety loop / interlock status).");
            M("程控电源仿真（支持回读）", "Programmable Power Sim (with readback)");
            M("程控电源仿真驱动：支持 ON/OFF 输出与电压/电流回读。", "Programmable power simulation driver: ON/OFF output and voltage/current readback.");
            M("CAN 仿真（产品回读数据）", "CAN Sim (product readback)");
            M("CAN 总线仿真设备：按通道生成产品回读数据（电压/电流/温度/SOC/状态/故障码）。", "CAN bus simulation: generates per-channel product readback (voltage/current/temp/SOC/status/fault code).");
            M("ZLG 经典 USBCAN（ControlCAN.dll）", "ZLG Classic USBCAN (ControlCAN.dll)");
            M("设备索引，例 0", "Device index, e.g. 0");
            M("ZLG 传统 USBCAN 卡（ControlCAN.dll，USBCAN-I/II/II+/E-U）；参数 deviceType(默认4)、canIndex、baud、nodes、signals。", "ZLG legacy USBCAN (ControlCAN.dll, USBCAN-I/II/II+/E-U); params deviceType(default 4), canIndex, baud, nodes, signals.");
            M("ZLG 新一代 USBCANFD 卡（zlgcan.dll + kerneldlls）；参数 deviceType(默认42=100U；41=200U；43=MINI)、canIndex、baud、dataBaud、canFd、nodes、signals。", "ZLG USBCANFD (zlgcan.dll + kerneldlls); params deviceType(default 42=100U; 41=200U; 43=MINI), canIndex, baud, dataBaud, canFd, nodes, signals.");
            M("PCAN 通道号，例 0x51", "PCAN channel, e.g. 0x51");
            M("PEAK PCAN 卡（PCANBasic.dll，PCAN-USB 等）；参数 baud(默认500000)、nodes、signals，映射格式同 ZLG。", "PEAK PCAN (PCANBasic.dll, PCAN-USB); params baud(default 500000), nodes, signals, same map format as ZLG.");
            M("串口 SLCAN（CANable 等）", "Serial SLCAN (CANable etc.)");
            M("COM3:115200（串口:波特率）", "COM3:115200 (port:baud)");
            M("串口 SLCAN 适配器（CANable / candleLight 等）；参数 baud(CAN 波特率，默认500000)、nodes、signals。", "Serial SLCAN adapter (CANable / candleLight); params baud(default 500000), nodes, signals.");
            M("SCPI 程控电源（网口/串口）", "SCPI Programmable Power (LAN/Serial)");
            M("192.168.1.50:5025 或 COM7:9600", "192.168.1.50:5025 or COM7:9600");
            M("通用 SCPI 程控电源（Keysight / Rigol / Chroma / ITECH / GW / UNI-T 等）；参数 channelMap 与 voltageSet/readVoltage 等命令模板，{ch}=路号、{v}=设定值。", "Generic SCPI programmable power (Keysight / Rigol / Chroma / ITECH / GW / UNI-T); params channelMap and command templates like voltageSet/readVoltage, {ch}=channel, {v}=setpoint.");
            M("西门子 S7 PLC（S7comm/TCP 102）", "Siemens S7 PLC (S7comm/TCP 102)");
            M("IP:102，例 192.168.1.10:102", "IP:102, e.g. 192.168.1.10:102");
            M("西门子 S7 协议（S7-200SMART/300/400/1200/1500，端口 102）：下发配方设定值与上下限到 DB，读取报警字按位解析。参数 rack/slot 及 setpoints/limits/alarms 寄存器映射；S7-1200/1500 需关闭 DB 的优化块访问。实机需按 PLC 点表填写映射。", "Siemens S7 protocol (S7-200SMART/300/400/1200/1500, port 102): writes recipe setpoints and limits to DB, reads alarm word bit by bit. Params rack/slot and setpoints/limits/alarms register map; disable optimized DB access for S7-1200/1500. Fill mapping per PLC point table on real hardware.");
            M("西门子 S7 PLC 仿真（限值下发/报警字）", "Siemens S7 PLC Sim (limits / alarm word)");
            M("S7 PLC 仿真：内存 DB 区，支持 WRITE/READ 与 SETBIT 注入报警位；与 S7Plc 使用同一套映射 JSON 与命令，便于无 PLC 时验证限值下发与报警显示。", "S7 PLC simulation: in-memory DB area, supports WRITE/READ and SETBIT alarm injection; same map JSON and commands as S7Plc, for verifying limit push and alarms without a PLC.");
            M("继电器/CAN 选通矩阵（Modbus TCP）", "Relay / CAN Matrix (Modbus TCP)");
            M("IP:端口，例 192.168.1.40:502", "IP:port, e.g. 192.168.1.40:502");
            M("每库位 CAN 选通继电器矩阵（上位机控制，每次只选通一路）：SELECT:<通道> / OPENALL / READBACK；经 Modbus TCP FC05 写线圈，topology 配置通道→线圈偏移，coilBase 为起始线圈。", "Per-cabinet CAN relay matrix (host controlled, one channel at a time): SELECT:<ch> / OPENALL / READBACK via Modbus TCP FC05 coils; topology maps channel to coil offset, coilBase is first coil.");
            M("CAN 选通矩阵仿真", "CAN Matrix Sim");
            M("继电器矩阵仿真：记录当前选通通道，SELECT/OPENALL/READBACK 立即返回。", "Relay matrix simulation: tracks selected channel, SELECT/OPENALL/READBACK return immediately.");
            M("电压/电流采集模块（Modbus TCP）", "Voltage/Current Acquisition (Modbus TCP)");
            M("IP:端口，例 192.168.1.41:502", "IP:port, e.g. 192.168.1.41:502");
            M("电压/电流采集模块（1Hz 级轮询，每模组 32 路）：按通道读取两路保持寄存器（电压/电流）并按倍率换算；寄存器表确定后填 slotMap/regBase/vScale/iScale。", "Voltage/current acquisition (1Hz polling, 32 channels per module): reads two holding registers per channel (voltage/current) with scaling; fill slotMap/regBase/vScale/iScale once register table is fixed.");
            M("电压/电流采集模块仿真（1Hz 级）", "Voltage/Current Acquisition Sim (1Hz)");
            M("采集模块仿真：按配置返回固定电压/电流（默认 13.5V/1.2A），可用 simFailChannels 模拟某通道采集失败。", "Acquisition simulation: returns configured fixed voltage/current (default 13.5V/1.2A); simFailChannels simulates per-channel failures.");
            M("按设备手册填写", "Fill per device manual");
            M("JSON，可留空", "JSON, optional");
            M("选择驱动类型", "Select driver type");
            M("新增设备", "Add Device");
            M("编辑设备", "Edit Device");
            M("不限", "Unlimited");
            M("开始时间", "Start Time");
            M("温度设定", "Temp Setpoint");
            M("电参数", "Power");
            M("工艺上限 / 硬限", "Process Limit / Hard Limit");
            M("登录", "Login");
            M("校验", "Check");
            M("完成上传", "Finish Upload");
            M("拼板解析", "Panel Parse");
            M("通过", "Pass");
            M("校验未通过", "Check failed");
            M("前工序未通过", "Previous process not passed");
            M("过站成功", "Station passed");
            M("过站失败", "Station failed");
            M("已认证", "Certified");
            M("无作业资质", "No operator qualification");
            M("解析成功", "Parsed");
            M("解析失败", "Parse failed");
            M("前工序", "Previous Process");
            M("人员资质", "Operator Qualify");
            M("补查工单", "Work Order");
            M("上传测试数据", "Upload Test Data");
            M("过站确认", "Pass Station");
            M("上传文件(优先 CSV)", "Upload File (CSV preferred)");
            M("MES 未启用：扫码上料、启动测试、测试完成均不会与 MES 通讯。", "MES disabled: scan load, start test and test completion will not communicate with MES.");
            M("未配置 CAN 设备（使用仿真回读）", "CAN device not configured (using simulation)");
            M("未配置 CAN 设备", "CAN device not configured");
            M("点位", "Point");
            M("连接测试", "Connection Test");
            M("操作", "Action");
            M("内容", "Detail");
            M("工程师", "Engineer");
            M("管理员", "Administrator");
            M("错误", "Error");
            M("模拟 MES", "Simulated MES");
            M("REST 接口", "REST API");
            M("Sajet 接口", "Sajet API");
            M("留空使用 data\\csv", "Blank = data\\csv");
            M("采集时间", "Time");
            M("日期", "Date");
            M("实测温度", "Measured Temp");
            M("产品温度", "Product Temp");
            M("运行秒", "Elapsed (s)");
            M("老化测试报表_", "AgingReport_");
            M("开", "On");
            M("关", "Off");
            M("仿真", "Simulation");
            M("PLC 控制器", "PLC Controller");
            M("CAN 总线", "CAN Bus");
            M("电子负载", "Electronic Load");
            M("直流电源", "DC Power Supply");
            M("IO 模块", "IO Module");
            M("功率计", "Power Meter");
            M("条码枪", "Barcode Scanner");
            M("其他", "Other");
            M("产品条码", "Barcode");
            M("当前状态", "Status");
            M("配方 / 机型", "Recipe / Model");
            M("MES 工单", "MES WO");
            M("当前步骤", "Step");
            M("温度设定", "Temp Set");
            M("工艺上限 / 硬限", "Limit / Hard");
            M("开始时间", "Start");
            M("自动", "Auto");
            M("手动", "Manual");
            M("电压(V)", "Volt (V)");
            M("电流(A)", "Amp (A)");
            M("工艺时长", "Time");
            M("拉载", "Load");
            M("状态", "Status");
            M("校验通过", "Check passed");
        }

        private static void AddRules()
        {
            // ---------- 扫码提示 ----------
            R(@"^按位上料：位置 (.+)，请扫描产品码。$", "Fixed slot: position $1. Scan product code.");
            Rf(@"^位置 (.+) 当前为(.+)，不能按位上料（直接扫产品码可连续顺延）。$", m => "Position " + m.Groups[1].Value + " is " + Tr(m.Groups[2].Value) + " and cannot load fixed slot (scan product code for sequential).");
            Rf(@"^库位 ([A-Z]+) 已无空闲位置（起始位置 (.+) 当前为(.+)），请先复位/下料或扫描其他库位。$", m => "Cabinet " + m.Groups[1].Value + " has no free slot (start position " + m.Groups[2].Value + " is " + Tr(m.Groups[3].Value) + "). Reset/unload or scan another cabinet.");
            R(@"^库位 ([A-Z]+) 已无空闲位置，请先下料/复位或扫描位置码。$", "Cabinet $1 has no free slot. Unload/reset or scan a position code.");
            R(@"^位置 (.+) 已上料产品 (.+)，请先下料或选择其他位置。$", "Position $1 is loaded with $2. Unload or choose another position.");
            Rf(@"^位置 (.+) 当前为(.+)，不能上料（请先复位）。$", m => "Position " + m.Groups[1].Value + " is " + Tr(m.Groups[2].Value) + " and cannot be loaded (reset first).");
            R(@"^位置码已确认：(.+)，请扫描产品码。$", "Position code confirmed: $1. Scan product code.");
            Rf(@"^位置 (.+) 当前为(.+)，已自动顺延，从 (.+) 开始顺延，本库位剩余 (\d+) 个空位，请连续扫描产品码。$", m => "Position " + m.Groups[1].Value + " is " + Tr(m.Groups[2].Value) + ", auto-advanced. Starting from " + m.Groups[3].Value + ", " + m.Groups[4].Value + " free slots left. Continue scanning product codes.");
            R(@"^从 (.+) 开始顺延，本库位剩余 (\d+) 个空位，请连续扫描产品码。$", "Starting from $1, $2 free slots left. Continue scanning product codes.");
            R(@"^位置确认（自动顺延）→ (.+)$", "Position confirmed (auto next) -> $1");
            R(@"^位置确认（按位）→ (.+)$", "Position confirmed (fixed) -> $1");
            R(@"^位置确认 → (.+)$", "Position confirmed -> $1");
            Rf(@"^上料成功 → (.+)（(.+)）$", m => "Loaded -> " + Tr(m.Groups[1].Value) + " (" + m.Groups[2].Value + ")");
            R(@"^上料成功 → (.+)$", "Loaded -> $1");
            R(@"^上料成功：(.+) → (.+)，请扫描下一个位置码。$", "Loaded: $1 -> $2. Scan next position code.");
            R(@"^上料成功：(.+) → (.+)；库位 ([A-Z]+) 已满，请扫描新的位置码。$", "Loaded: $1 -> $2; cabinet $3 is full. Scan a new position code.");
            R(@"^上料成功：(.+) → (.+)；下一位 (.+)，请继续扫描产品码。$", "Loaded: $1 -> $2; next $3. Continue scanning product codes.");
            R(@"^按位上料成功：(.+) → (.+)；配方：(.+)。$", "Fixed slot loaded: $1 -> $2; recipe: $3.");
            R(@"^按位上料成功：(.+) → (.+)。$", "Fixed slot loaded: $1 -> $2.");
            R(@"^连续顺延上料成功：(.+) → (.+)；下一位 (.+)；配方：(.+)，请继续扫描产品码。$", "Sequential loaded: $1 -> $2; next $3; recipe: $4. Continue scanning.");
            R(@"^连续顺延上料成功：(.+) → (.+)；下一位 (.+)，请继续扫描产品码。$", "Sequential loaded: $1 -> $2; next $3. Continue scanning.");
            R(@"^连续顺延上料成功：(.+) → (.+)；库位 ([A-Z]+) 已满；配方：(.+)。$", "Sequential loaded: $1 -> $2; cabinet $3 is full; recipe: $4.");
            R(@"^连续顺延上料成功：(.+) → (.+)；库位 ([A-Z]+) 已满。$", "Sequential loaded: $1 -> $2; cabinet $3 is full.");
            R(@"^库位 ([A-Z]+) 第 (\d+) 行第 (\d+) 列（(.+)）$", "Cabinet $1 Row $2 Col $3 ($4)");
            R(@"^位置码格式无效：(.*)（示例：A-01、A01 或 A101）$", "Invalid position code: $1 (e.g. A-01, A01 or A101)");
            R(@"^位置码格式无效：(.*)$", "Invalid position code: $1");
            R(@"^位置码位号无效：(.*)$", "Invalid position number: $1");
            R(@"^位置码对应的库位不存在：(.*)（当前共 (\d+) 个库位）$", "Position code refers to a nonexistent cabinet: $1 ($2 cabinets configured)");
            R(@"^位置码超出当前布局范围：(.*)（库位内为 (\d+) 行 × (\d+) 列）$", "Position code out of current layout: $1 (cabinet is $2 rows x $3 cols)");

            // ---------- 弹窗/状态拼接 ----------
            Rf(@"^库位 ([A-Z]+) 已启动 (\d+) 个通道；(.*)$", m => "Cabinet " + m.Groups[1].Value + " started " + m.Groups[2].Value + " channels; " + Tr(m.Groups[3].Value));
            R(@"^库位 ([A-Z]+) 已继续运行 (\d+) 个通道。$", "Cabinet $1 resumed $2 channels.");
            R(@"^库位 ([A-Z]+) 已暂停 (\d+) 个通道（计时冻结）。$", "Cabinet $1 paused $2 channels (timers frozen).");
            R(@"^库位 ([A-Z]+) 已停止 (\d+) 个通道。$", "Cabinet $1 stopped $2 channels.");
            R(@"^库位 ([A-Z]+) 当前没有已扫码上料、等待启动的通道。$", "Cabinet $1 has no scanned channels waiting to start.");
            R(@"^库位 ([A-Z]+) 当前没有运行中的通道。$", "Cabinet $1 has no running channels.");
            R(@"^库位 ([A-Z]+) 当前没有运行或暂停的通道$", "Cabinet $1 has no running or paused channels");
            R(@"^确认启动库位 ([A-Z]+) 的老化测试？\n\n待启动通道：(\d+) 个\n使用配方：(.*)\n\n启动后通道将上电并按配方开始计时，温度/电压/电流越限或通讯失败将判为不良。$", "Start aging test for cabinet $1?\n\nChannels ready: $2\nRecipe: $3\n\nChannels will power on and start timing per recipe. Out-of-limit temperature/voltage/current or communication failure will be judged FAIL.");
            R(@"^确认停止库位 ([A-Z]+) 的全部运行/暂停通道？未完成的测试将中止，不会生成良品记录。$", "Stop all running/paused channels in cabinet $1? Unfinished tests will be aborted with no pass record.");
            R(@"^确认启动通道 (.+) 的老化测试？\n\n启动后将上电并按当前库位配方开始计时。$", "Start aging test for channel $1?\n\nThe channel will power on and start timing with the cabinet recipe.");
            R(@"^确认停止通道 (.+)（(.*)）的老化测试？$", "Stop aging test for channel $1 ($2)?");
            R(@"^已清除 (\d+) 个不良通道。$", "Cleared $1 failed channels.");
            R(@"^确认把位置 (.+) 设置为「无产品」？当前状态与条码将被清除。$", "Set position $1 to No Product? Current state and barcode will be cleared.");
            R(@"^确认禁用位置 (.+)？禁用后不能扫码上料与启动，需右键「位置启用」恢复。$", "Disable position $1? Scanning, loading and starting will be blocked until enabled via right-click.");
            Rf(@"^通道 (.+) 启动失败：(.*)$", m => "Channel " + m.Groups[1].Value + " start failed: " + Tr(m.Groups[2].Value));
            Rf(@"^通道启动失败：(.*)$", m => "Channel start failed: " + Tr(m.Groups[1].Value));
            Rf(@"^MES 上传成功：(.*)$", m => "MES upload OK: " + Tr(m.Groups[1].Value));
            Rf(@"^MES 上传失败：(.*)$", m => "MES upload failed: " + Tr(m.Groups[1].Value));
            Rf(@"^MES上传失败\((.*)\)$", m => "MES upload failed (" + m.Groups[1].Value + ")");
            R(@"^已确认 (\d+) 条报警。$", "Acknowledged $1 alarms.");
            R(@"^共 (\d+) 条，未确认 (\d+) 条$", "$1 records, $2 unacknowledged");
            R(@"^共 (\d+) 条记录　·　良品 (\d+)　·　不良 (\d+)　·　良率 ([\d.]+)%　·　平均温度 ([\d.]+)℃　·　双击记录查看 CSV 报表$", "$1 records · Pass $2 · Fail $3 · Yield $4% · Avg Temp $5℃ · Double-click a row to view CSV");
            R(@"^已导出 (\d+) 条记录到：\n(.*)$", "Exported $1 records to:\n$2");
            R(@"^未找到条码 (.*) 对应的 CSV 文件（可能已被清理或不在 CSV 保存目录中）。$", "CSV file for barcode $1 not found (may be cleaned up or outside CSV folder).");
            R(@"^(\d+) 分$", "$1 min");
            Rf(@"^(\d+) 条$", m => m.Groups[1].Value == "1" ? "1 item" : m.Groups[1].Value + " items");
            R(@"^(\d+) 步$", "$1 steps");
            R(@"^(\d+) 位$", "$1 chars");
            R(@"^(\d+) 分钟$", "$1 min");
            R(@"^共 (\d+) 个账号$", "$1 accounts");
            R(@"^共 (\d+) 条配方$", "$1 recipes");
            R(@"^共 (\d+) 台设备，在线 (\d+) 台$", "$1 devices, $2 online");
            Rf(@"^库位 ([A-Z]+) · (.*)$", m => "Cabinet " + m.Groups[1].Value + " · " + Tr(m.Groups[2].Value));
            Rf(@"^目标：(.*)（(.*)）$", m => "Target: " + m.Groups[1].Value + " (" + m.Groups[2].Value + ")");
            R(@"^当前配方：(.*)$", "Current recipe: $1");
            Rf(@"^最近扫码：\n(.*)$", m => "Recent scans:\n" + TrLines(m.Groups[1].Value));
            R(@"^第 (\d+) 行 第 (\d+) 列$", "Row $1 Col $2");
            R(@"^步骤 (\d+)/(\d+) (.+)$", "Step $1/$2 $3");
            R(@"^已暂停 · 步骤 (\d+)/(\d+) (.+)$", "Paused · Step $1/$2 $3");
            Rf(@"^已启动 (\d+) 个通道；(.+)$", m => "Started " + m.Groups[1].Value + " channels; " + Tr(m.Groups[2].Value));
            R(@"^设置已保存。通道布局已更新为 (\d+) 库位 × (\d+) 行 × (\d+) 列（共 (\d+) 个通道），全部通道已重置为空闲。\nCSV 保存目录与采样间隔已立即生效；刷新间隔、系统名称将在重启程序后生效。$", "Settings saved. Layout updated to $1 cabinets x $2 rows x $3 cols ($4 channels); all channels reset to Idle.\nCSV folder and sample interval take effect immediately; refresh interval and system name take effect after restart.");
            R(@"^设置已保存。CSV 保存目录与采样间隔已立即生效；刷新间隔、系统名称将在重启程序后生效。$", "Settings saved. CSV folder and sample interval take effect immediately; refresh interval and system name take effect after restart.");
            R(@"^共 (\d+) 个通道（超过上限 64）$", "$1 channels (exceeds limit 64)");
            R(@"^共 (\d+) 个通道$", "$1 channels");
            R(@"^已清理 (\d+) 条过期测试记录。$", "Cleaned $1 expired test records.");
            R(@"^确认清理 (\d+) 天之前的测试记录？此操作不可恢复。$", "Clean test records older than $1 days? This cannot be undone.");
            R(@"^确认删除设备「(.*)」及其配置？删除后对应驱动将不再加载。$", "Delete device \"$1\" and its config? The driver will no longer be loaded.");
            Rf(@"^设备「(.*)」已保存并重新加载驱动（当前状态：(.*)）。$", m => "Device \"$1\" saved and driver reloaded (status: " + Tr(m.Groups[2].Value) + ").");
            R(@"^设备「(.*)」配置已更新并重新加载驱动。$", "Device \"$1\" config updated and driver reloaded.");
            Rf(@"^设备「(.*)」当前状态：(.*)\n(.*)$", m => "Device \"" + m.Groups[1].Value + "\" status: " + Tr(m.Groups[2].Value) + "\n" + m.Groups[3].Value);
            Rf(@"^设备「(.*)」已执行打开操作，当前状态：(.*)$", m => "Device \"$1\" opened, current status: " + Tr(m.Groups[2].Value));
            R(@"^确认删除配方「(.*)」？删除后不可恢复。$", "Delete recipe \"$1\"? This cannot be undone.");
            R(@"^账号「(.*)」密码已重置。$", "Password reset for account \"$1\".");
            R(@"^已导出到：\n(.*)$", "Exported to:\n$1");
            R(@"^CSV 目录：(.*) · 暂无 CSV 文件$", "CSV folder: $1 · No CSV files");
            R(@"^CSV 目录：(.*)$", "CSV folder: $1");
            R(@"^无法读取 (.*)（可能被其它程序占用或文件为空）$", "Cannot read $1 (file may be in use or empty)");
            R(@"^CSV 文件不存在：(.*)$", "CSV file not found: $1");
            R(@"^CSV 文件为空或缺少表头：(.*)$", "CSV file is empty or missing header: $1");
            R(@"^打开 CSV 文件失败：(.*)$", "Failed to open CSV: $1");
            R(@"^打开 CSV 文件失败: (.*)$", "Failed to open CSV: $1");
            R(@"^\(表格显示前 (\d+) 行\)$", "(showing first $1 rows)");
            R(@"^（表格显示前 (\d+) 行）$", "(showing first $1 rows)");
            R(@"^(\d+) 行 × (\d+) 列$", "$1 rows x $2 cols");
            R(@"^列(\d+)$", "Col $1");
            R(@"^位置 (.+) · (.+) · 第 (\d+) 行 第 (\d+) 列 · 位置码 (.+)$", "Position $1 · $2 · Row $3 Col $4 · Position Code $5");
            R(@"^第 (\d+) 行 第 (\d+) 列$", "Row $1 Col $2");
            Rf(@"^配方：(.*) · 机型：(.*) · 工单：(.*)$", m => "Recipe: " + m.Groups[1].Value + " · Model: " + m.Groups[2].Value + " · WO: " + m.Groups[3].Value);
            R(@"^产品详细数据 · (.*)$", "Product Detail · $1");
            R(@"^历史测试记录 · (\d+)$", "Test Records · $1");
            R(@"^工艺步骤 · (\d+)$", "Process Steps · $1");
            R(@"^CAN 回读（全部 (\d+) 项）$", "CAN Readback (all $1)");
            R(@"^CAN 交互记录（全部 (\d+) 条）$", "CAN History (all $1)");
            R(@"^CAN 交互记录 · (.*)$", "CAN History · $1");
            R(@"^（空位置）$", "(empty slot)");
            R(@"^（设定 ([\d.]+)℃）$", "(set $1℃)");
            R(@"^实测 (.*?) · 设定 (.*)$", "Measured $1 · Set $2");
            R(@"^已暂停 · 等待继续$", "Paused · waiting");
            R(@"^· 点亮：(.*)$", "· Lit: $1");
            R(@"^历史测试记录$", "Test Records");
            R(@"^工艺步骤$", "Process Steps");
            R(@"^扫码记录 · (\d+) 条$", "Scan History · $1 items");
            R(@"^扫码记录$", "Scan History");
            R(@"^② 扫描产品码$", "2. Scan product code");
            R(@"^① 扫描位置码$", "1. Scan position code");
            R(@"^扫描产品条码$", "Scan product barcode");
            R(@"^扫描位置码，如 A-01 或 A101$", "Scan position code, e.g. A-01 or A101");
            R(@"^连续顺延上料中 · 等待产品码$", "Sequential loading · waiting for product code");
            R(@"^位置已确认 · 等待产品码$", "Position confirmed · waiting for product code");
            R(@"^等待扫描位置码$", "Waiting for position code");
            R(@"^操作未完成$", "Operation incomplete");
            R(@"^目标：(.*)（位置码 (.*)）$", "Target: $1 (position code $2)");
            R(@"^当前模式：(.*) · 站点 (.*)$", "Mode: $1 · Station $2");
            R(@"^当前模式：(.*)$", "Mode: $1");
            R(@"^最近 (\d+) 条（最新在前）$", "Last $1 entries (newest first)");
            R(@"^暂无记录$", "No records");
            R(@"^第 (\d+) 步 · 判定限值$", "Step $1 · Judgment Limits");
            R(@"^第 (\d+) 步 · CAN 指令$", "Step $1 · CAN Actions");
            R(@"^指令 (\d+)$", "Action $1");
            R(@"^进入步骤时$", "On Step Enter");
            R(@"^离开步骤时$", "On Step Exit");
            R(@"^每个周期$", "Every Cycle");
            R(@"^循环 (\d+)/(\d+)$", "Cycle $1/$2");
            R(@"^第(\d+)次$", "Cycle $1");
            R(@"^添加步骤后自动生成温度曲线$", "Temperature curve is generated after adding steps");
            R(@"^(\d+) 个信号$", "$1 signals");
            R(@"^暂无温度采样数据$", "No temperature samples");
            R(@"^硬限 ([\d.]+)℃$", "Hard limit $1℃");
            R(@"^设定 ([\d.]+)℃$", "Set $1℃");
            R(@"^工艺上限 ([\d.]+)℃$", "Process limit $1℃");
            R(@"^硬超温保护 ([\d.]+)℃$", "Hard over-temp $1℃");
            R(@"^采样 (\d+) 点$", "$1 samples");
            R(@"^总时长 (.*)$", "Total $1");
            Rf(@"^设定 ([\d.]+)V/([\d.]+)A · 实测 (.*?) · 拉载 (开|关)$", m => "Set " + m.Groups[1].Value + "V/" + m.Groups[2].Value + "A · Measured " + m.Groups[3].Value + " · Load " + Tr(m.Groups[4].Value));
            R(@"^电源电压电流$", "Power V/I");
            R(@"^设定 ([\d.]+)℃ ±([\d.]+)$", "Set $1℃ ±$2");
            R(@"^设定 ([\d.]+)℃ ±([\d.]+)℃$", "Set $1℃ ±$2℃");
            R(@"^设定 ([\d.]+)℃$", "Set $1℃");
            R(@"^电流最高 ([\d.]+)A 超过上限 ([\d.]+)A$", "Max current $1A exceeds upper limit $2A");
            R(@"^电流最低 ([\d.]+)A 低于下限 ([\d.]+)A$", "Min current $1A below lower limit $2A");
            R(@"^电流 ([\d.]+)A 超过上限 ([\d.]+)A$", "Current $1A exceeds upper limit $2A");
            R(@"^电流 ([\d.]+)A 低于下限 ([\d.]+)A$", "Current $1A below lower limit $2A");
            R(@"^电压最高 ([\d.]+)V 超过上限 ([\d.]+)V$", "Max voltage $1V exceeds upper limit $2V");
            R(@"^电压最低 ([\d.]+)V 低于下限 ([\d.]+)V$", "Min voltage $1V below lower limit $2V");
            R(@"^电压 ([\d.]+)V 超过上限 ([\d.]+)V$", "Voltage $1V exceeds upper limit $2V");
            R(@"^电压 ([\d.]+)V 低于下限 ([\d.]+)V$", "Voltage $1V below lower limit $2V");
            R(@"^湿度最高 ([\d.]+)%RH 超过上限 ([\d.]+)%RH$", "Max humidity $1%RH exceeds upper limit $2%RH");
            R(@"^湿度最低 ([\d.]+)%RH 低于下限 ([\d.]+)%RH$", "Min humidity $1%RH below lower limit $2%RH");
            R(@"^湿度 ([\d.]+)%RH 超过上限 ([\d.]+)%RH$", "Humidity $1%RH exceeds upper limit $2%RH");
            R(@"^湿度 ([\d.]+)%RH 低于下限 ([\d.]+)%RH$", "Humidity $1%RH below lower limit $2%RH");
            R(@"^温度最高 ([\d.]+)℃ 超过上限 ([\d.]+)℃（设定 ([\d.]+)℃ \+ 公差 ([\d.]+)℃）$", "Max temp $1℃ exceeds upper limit $2℃ (set $3℃ + tolerance $4℃)");
            R(@"^温度最高 ([\d.]+)℃ 超过上限 ([\d.]+)℃$", "Max temp $1℃ exceeds upper limit $2℃");
            R(@"^温度 ([\d.]+)℃ 超过上限 ([\d.]+)℃（设定 ([\d.]+)℃ \+ 公差 ([\d.]+)℃）$", "Temp $1℃ exceeds upper limit $2℃ (set $3℃ + tolerance $4℃)");
            R(@"^温度 ([\d.]+)℃ 超过上限 ([\d.]+)℃$", "Temp $1℃ exceeds upper limit $2℃");
            R(@"^温度 ([\d.]+)℃ 低于下限 ([\d.]+)℃$", "Temp $1℃ below lower limit $2℃");
            R(@"^超温保护动作: 实测 ([\d.]+)℃ 超过上限 ([\d.]+)℃$", "Over-temp protection: measured $1℃ exceeds upper limit $2℃");
            Rf(@"^步骤 (\d+) (.+?)：(.+)$", m => "Step " + m.Groups[1].Value + " " + m.Groups[2].Value + ": " + Tr(m.Groups[3].Value));
            Rf(@"^判定不良：(.*)$", m => "FAIL: " + Tr(m.Groups[1].Value));
            Rf(@"^温度采集失败: (.*)$", m => "Temperature read failed: " + m.Groups[1].Value);
            Rf(@"^CAN 选通矩阵切换失败（重试 (\d+) 次）(.*)$", m => "CAN matrix switch failed (retried " + m.Groups[1].Value + " times)" + m.Groups[2].Value);
            Rf(@"^步骤 (\d+) CAN 通讯失败：(.*)$", m => "Step " + m.Groups[1].Value + " CAN comm failed: " + m.Groups[2].Value);
            Rf(@"^(.+)中$", m => m.Groups[1].Value + " (running)");
            R(@"^正在启动：上电准备中…$", "Starting: powering up...");
            R(@"^正在启动$", "Starting");
            R(@"^待机$", "Standby");
            R(@"^无产品$", "No Product");
            R(@"^位置已禁用$", "Position disabled");
            R(@"^已上料，待启动$", "Loaded, waiting to start");
            R(@"^已暂停$", "Paused");

            // ---------- 运行日志（引擎/服务/设备） ----------
            R(@"^通道布局已更新：(\d+) 库位 × (\d+) 行 × (\d+) 列 = (\d+) 个通道。$", "Channel layout updated: $1 cabinets x $2 rows x $3 cols = $4 channels.");
            Rf(@"^老化流程引擎已启动（刷新周期 (\d+) ms，产品数据 CSV 采样间隔 (\d+) ms，(.+?)）。$", m => "Aging engine started (refresh " + m.Groups[1].Value + " ms, CSV sample " + m.Groups[2].Value + " ms, " + Tr(m.Groups[3].Value) + ").");
            R(@"^产品数据 CSV 采集间隔已更新为 (\d+) ms。$", "CSV sample interval updated to $1 ms.");
            R(@"^产品数据 CSV 定时采样异常: (.*)$", "CSV sampling error: $1");
            R(@"^产品数据 CSV 采样异常: (.*)$", "CSV sampling error: $1");
            R(@"^设备轮询异常: (.*)$", "Device poll error: $1");
            R(@"^CAN 轮询异常: (.*)$", "CAN poll error: $1");
            R(@"^PLC 报警轮询异常: (.*)$", "PLC alarm poll error: $1");
            Rf(@"^通道 (.+) 自动启动被拦截: (.*)$", m => "Channel " + m.Groups[1].Value + " auto start blocked: " + Tr(m.Groups[2].Value));
            Rf(@"^通道 (.+) 手动启动被拦截: (.*)$", m => "Channel " + m.Groups[1].Value + " manual start blocked: " + Tr(m.Groups[2].Value));
            R(@"^通道 (.+) 上电到位，开始工艺计时（(.+)）。$", "Channel $1 powered on, process timing started ($2).");
            R(@"^通道 (.+) 进入步骤 (\d+)/(\d+) (.+)（设定 ([\d.]+)℃ / 湿度 ([\d.]+)%RH / ([\d.]+)V / ([\d.]+)A）$", "Channel $1 entered step $2/$3 $4 (set $5℃ / humidity $6%RH / $7V / $8A)");
            Rf(@"^通道 (.+) 开始上电启动: (.+) / (.+)（(\d+) 步，目标 ([\d.]+)℃，上电到位后开始计时(.*?)）$", m => "Channel " + m.Groups[1].Value + " powering on: " + m.Groups[2].Value + " / " + m.Groups[3].Value + " (" + m.Groups[4].Value + " steps, target " + m.Groups[5].Value + "℃, timing starts after power on" + m.Groups[6].Value.Replace("，仿真时间压缩 ×", ", sim time scale x") + ")");
            R(@"^通道 (.+) 完成: (.+) 判定良品，平均温度 ([\d.]+)℃，记录已保存。$", "Channel $1 done: $2 PASS, avg temp $3℃, record saved.");
            Rf(@"^通道 (.+) 完成: (.+) 判定不良（(.*?)），记录已保存。$", m => "Channel " + m.Groups[1].Value + " done: " + m.Groups[2].Value + " FAIL (" + Tr(m.Groups[3].Value) + "), record saved.");
            Rf(@"^通道 (.+)（(.+)）判定不良[：:](.*)$", m => "Channel " + m.Groups[1].Value + " (" + m.Groups[2].Value + ") FAIL: " + Tr(m.Groups[3].Value));
            Rf(@"^通道 (.+)（(.+)）故障[：:](.*)$", m => "Channel " + m.Groups[1].Value + " (" + m.Groups[2].Value + ") fault: " + Tr(m.Groups[3].Value));
            R(@"^通道 (.+) 已暂停（(.+)，已运行 (\d+) 秒）。$", "Channel $1 paused ($2, elapsed $3 s).");
            R(@"^通道 (.+) 继续运行（(.+)）。$", "Channel $1 resumed ($2).");
            R(@"^通道 (.+) 手动停止: (.+)$", "Channel $1 stopped manually: $2");
            R(@"^库位 ([A-Z]+) 已暂停 (\d+) 个通道。$", "Cabinet $1 paused $2 channels.");
            R(@"^库位 ([A-Z]+) 已继续运行 (\d+) 个通道。$", "Cabinet $1 resumed $2 channels.");
            R(@"^库位 ([A-Z]+) 一键停止：通道 (.+)（(.*)）$", "Cabinet $1 stop all: channel $2 ($3)");
            R(@"^库位 ([A-Z]+) 已停止 (\d+) 个通道。$", "Cabinet $1 stopped $2 channels.");
            R(@"^库位 ([A-Z]+) 一键启动：已启动 (\d+) / (\d+) 个有条码通道。$", "Cabinet $1 start all: started $2 / $3 loaded channels.");
            R(@"^库位 ([A-Z]+) 选择配方：(.+)，已同步到 (\d+) 个通道。$", "Cabinet $1 recipe: $2, synced to $3 channels.");
            R(@"^库位 ([A-Z]+) 温箱输出使能: 目标 ([\d.]+)℃$", "Cabinet $1 chamber output ON: target $2℃");
            R(@"^库位 ([A-Z]+) 无运行通道，温箱已停止（回常温）。$", "Cabinet $1 has no running channels, chamber stopped (back to ambient).");
            R(@"^设备 (.+) 无运行通道，输出电压/电流已归零。$", "Device $1 has no running channels, output V/I set to zero.");
            R(@"^设备 (.+) 无运行通道，电子负载已关闭。$", "Device $1 has no running channels, electronic load turned off.");
            R(@"^库位 ([A-Z]+) 未配置 (.+) 设备，(.+?)指令未下发。$", "Cabinet $1 has no $2 device configured, $3 command not sent.");
            R(@"^设备 (.+) 下发 (.+) (.*?) 失败（重试 (\d+) 次）: (.*)$", "Device $1 command $2 $3 failed (retried $4 times): $5");
            R(@"^设备 (.+) (.+) 回读不符：目标 (.*?)，回读 (.*?)（(.*?)）$", "Device $1 $2 readback mismatch: target $3, readback $4 ($5)");
            R(@"^设备 (.+) 回读异常: (.*)$", "Device $1 readback error: $2");
            R(@"^通道 (.+) 步骤 (\d+) CAN 指令 (.+) 失败（重试 (\d+) 次）: (.*)$", "Channel $1 step $2 CAN action $3 failed (retried $4 times): $5");
            Rf(@"^(?:通道|位置) (.+) 扫码上料被条码长度校验拦截[：:](.*)$", m => "Position " + m.Groups[1].Value + " load blocked by barcode length check: " + Tr(m.Groups[2].Value.Trim()));
            R(@"^库位 ([A-Z]+) 条码 (.+) 包含配方规则「(.+)」，已自动切换到配方：(.+)$", "Cabinet $1 barcode $2 matches rule \"$3\", switched to recipe: $4");
            Rf(@"^位置 (.+) 扫码上料被 MES 拦截: (.*)$", m => "Position " + m.Groups[1].Value + " load blocked by MES: " + Tr(m.Groups[2].Value));
            Rf(@"^位置 (.+) 扫码上料: (.+)（操作员 (.*?)）(.*)$", m => "Position " + m.Groups[1].Value + " loaded: " + m.Groups[2].Value + " (operator " + m.Groups[3].Value + ")" + Tr(m.Groups[4].Value));
            R(@"^，MES 校验通过$", ", MES check passed");
            R(@"^，MES 校验通过，工单 (.+)$", ", MES check passed, WO $1");
            R(@"^位置 (.+) 已清除不良状态。$", "Position $1 fail state cleared.");
            R(@"^已清除所有不良：共 (\d+) 个通道。$", "All fails cleared: $1 channels.");
            R(@"^位置 (.+) 已设置为无产品。$", "Position $1 set to No Product.");
            R(@"^位置 (.+) 已禁用。$", "Position $1 disabled.");
            R(@"^位置 (.+) 已启用。$", "Position $1 enabled.");
            R(@"^位置 (.+) 下料: (.+)$", "Position $1 unloaded: $2");
            Rf(@"^位置 (.+) 手动上传 MES（(.*?)）：(.*?)（条码 (.*?)）$", m => "Position " + m.Groups[1].Value + " manual MES upload (" + m.Groups[2].Value + "): " + Tr(m.Groups[3].Value) + " (barcode " + m.Groups[4].Value + ")");
            R(@"^通道 (.+) 产品数据 CSV: (.*)$", "Channel $1 product CSV: $2");
            R(@"^通道 (.+) 产品数据 CSV 创建失败: (.*)$", "Channel $1 CSV create failed: $2");
            R(@"^通道 (.+) 产品数据 CSV 创建异常: (.*)$", "Channel $1 CSV create error: $2");
            R(@"^通道 (.+) 产品数据 CSV 写入失败: (.*)$", "Channel $1 CSV write failed: $2");
            R(@"^通道 (.+) 产品数据 CSV 写入异常: (.*)$", "Channel $1 CSV write error: $2");
            R(@"^通道 (.+) CSV 写入异常: (.*)$", "Channel $1 CSV write error: $2");
            R(@"^读取配方缓存失败: (.*)$", "Load recipe cache failed: $1");
            R(@"^读取 CAN 回读数据失败: (.*)$", "Read CAN readback failed: $1");
            R(@"^测试记录写库失败: (.*)$", "Save test record failed: $1");
            R(@"^解析配方 CAN 指令失败: (.*)$", "Parse recipe CAN actions failed: $1");
            R(@"^登录失败: (.*)$", "Login failed: $1");
            Rf(@"^用户登录成功: (.+) \((.+)\)$", m => "User logged in: " + m.Groups[1].Value + " (" + Tr(m.Groups[2].Value) + ")");
            Rf(@"^新增用户: (.+) \((.+)\)$", m => "User added: " + m.Groups[1].Value + " (" + Tr(m.Groups[2].Value) + ")");
            R(@"^重置用户密码: (.+)$", "Password reset: $1");
            R(@"^保存配方: (.+) \((.+)\)$", "Recipe saved: $1 ($2)");
            R(@"^删除配方 Id=(\d+)$", "Recipe deleted Id=$1");
            R(@"^配方程序已导出: (.*)$", "Recipe program exported: $1");
            R(@"^测试记录已导出: (.*?)，共 (\d+) 条$", "Test records exported: $1, $2 records");
            R(@"^清理过期测试记录 (\d+) 条（保留 (\d+) 天）$", "Cleaned $1 expired test records (retention $2 days)");
            R(@"^保存设备配置: (.+)（(.+) / (.+)）$", "Device config saved: $1 ($2 / $3)");
            R(@"^删除设备配置: (.*)$", "Device config deleted: $1");
            R(@"^设备已全部打开，共 (\d+) 台。$", "All devices opened: $1 total.");
            R(@"^打开设备异常: (.*)$", "Open device error: $1");
            R(@"^未注册的设备驱动: (.*)$", "Unregistered device driver: $1");
            R(@"^设备打开失败: (.*)$", "Device open failed: $1");
            R(@"^设备关闭异常: (.*)$", "Device close error: $1");
            R(@"^设备轮询异常: (.*)$", "Device poll error: $1");
            R(@"^PLC 参数下发已恢复。$", "PLC parameter push recovered.");
            R(@"^PLC 通讯已恢复。$", "PLC communication recovered.");
            R(@"^PLC 报警已恢复: (.*)$", "PLC alarm cleared: $1");
            R(@"^报警写库失败: (.*)$", "Save alarm failed: $1");
            Rf(@"^\[报警\]\[(.*?)\] (.*)$", m => "[Alarm][" + m.Groups[1].Value + "] " + Tr(m.Groups[2].Value));
            R(@"^报警已确认 Id=(\d+)，确认人: (.*)$", "Alarm acknowledged Id=$1 by $2");
            R(@"^已确认全部报警，共 (\d+) 条，确认人: (.*)$", "All alarms acknowledged: $1 records, by $2");
            R(@"^\[设备调试\] (.*)$", "[Debug] $1");
            R(@"^\[MES\] 模拟连接成功: (.*)$", "[MES] Simulated connection OK: $1");
            R(@"^\[MES\] 模拟登录成功: (.*)$", "[MES] Simulated login OK: $1");
            R(@"^\[MES\] 模拟上转载具测试数据: (.*)$", "[MES] Simulated test data upload: $1");
            R(@"^\[MES\] 模拟上传文件: (.*)$", "[MES] Simulated file upload: $1");
            R(@"^\[MES\] (.*)$", "[MES] $1");
            R(@"^设备 (.+) 打开失败: (.*)$", "Device $1 open failed: $2");
            R(@"^CAN 设备已打开: (.*)$", "CAN device opened: $1");
            R(@"^CAN 接收异常: (.*)$", "CAN receive error: $1");
            R(@"^CAN 信号解码失败: (.*)$", "CAN signal decode failed: $1");
            R(@"^数据库初始化完成，已写入默认账号与示例数据。$", "Database initialized with default accounts and sample data.");
            R(@"^XXT 老化测试系统启动。$", "XXT Aging Test System started.");
            R(@"^XXT 老化测试系统退出。$", "XXT Aging Test System exited.");
            R(@"^系统设置已保存。$", "Settings saved.");
            R(@"^通道布局修改为 (\d+) 库位 × (\d+) 行 × (\d+) 列。$", "Channel layout changed to $1 cabinets x $2 rows x $3 cols.");
            R(@"^仿真模式$", "Simulation");
            R(@"^现场模式$", "Live");
            R(@"^当前账号权限不足，无法访问「(.*)」。$", "Permission denied: cannot access \"$1\".");
            R(@"^库位 ([A-Z]+)$", "Cabinet $1");
            R(@"^通道 (.+) · 位置码 (.+)$", "Channel $1 · Position Code $2");
            R(@"^通道 (.+)$", "Channel $1");
            R(@"^第 (\d+) 行 第 (\d+) 列 · (.+)$", "Row $1 Col $2 · $3");
            R(@"^步骤 (\d+)$", "Step $1");
            R(@"^工单=(.*?)，机型=(.*)$", "WO=$1, Model=$2");
            R(@"^\[(.*?)\] 连接成功$", "[$1] Connected");
            R(@"^\[(.*?)\] 连接失败: (.*)$", "[$1] Connection failed: $2");
            R(@"^MES 条码校验未通过: (.*)$", "MES barcode check failed: $1");
            R(@"^MES 条码校验失败: (.*)$", "MES barcode check error: $1");
            R(@"^MES 前工序校验未通过: (.*)$", "MES previous process check failed: $1");
            R(@"^MES 前工序校验失败: (.*)$", "MES previous process check error: $1");
            R(@"^MES 人员认证未通过: (.*)$", "MES operator certification failed: $1");
            R(@"^MES 人员认证失败: (.*)$", "MES operator certification error: $1");
            R(@"^MES 校验异常: (.*)$", "MES check error: $1");
            R(@"^MES 校验未通过，不能上料$", "MES check failed, cannot load");
            R(@"^尚未开始$", "Not started");
            R(@"^未开始$", "Pending");
            R(@"^已完成$", "Done");
            R(@"^已中断$", "Abort");
            R(@"^待启动$", "Ready");
            R(@"^进行中$", "Running");
            R(@"^不限$", "Unlimited");
            R(@"^共 (\d+) 条$", "$1 records");
            R(@"^打开历史产品数据 CSV$", "Open Historical Product CSV");
            R(@"^CSV 文件 \(\*\.csv\)\|\*\.csv\|所有文件 \(\*\.\*\)\|\*\.\*$", "CSV files (*.csv)|*.csv|All files (*.*)|*.*");
            R(@"^CSV 文件 \(\*\.csv\)\|\*\.csv$", "CSV files (*.csv)|*.csv");
            R(@"^程序文件 \(\*\.xprog\.json;\*\.json\)\|\*\.xprog\.json;\*\.json$", "Program files (*.xprog.json;*.json)|*.xprog.json;*.json");
            R(@"^程序文件 \(\*\.xprog\.json\)\|\*\.xprog\.json$", "Program files (*.xprog.json)|*.xprog.json");
            R(@"^\[MES\]\[(.*?)\] (.*?) -> 成功$", "[MES][$1] $2 -> OK");
            Rf(@"^\[MES\]\[(.*?)\] (.*?) -> 成功[：:](.*)$", m => "[MES][" + Tr(m.Groups[1].Value) + "] " + m.Groups[2].Value + " -> OK: " + Tr(m.Groups[3].Value));
            R(@"^\[MES\]\[(.*?)\] (.*?) -> 失败$", "[MES][$1] $2 -> Fail");
            Rf(@"^\[MES\]\[(.*?)\] (.*?) -> 失败[：:](.*)$", m => "[MES][" + Tr(m.Groups[1].Value) + "] " + m.Groups[2].Value + " -> Fail: " + Tr(m.Groups[3].Value));
            R(@"^前工序通过$", "Previous process passed");
            R(@"^条码校验通过$", "Barcode check passed");
            R(@"^人员认证通过$", "Operator certified");
            R(@"^过站确认通过$", "Pass station OK");
            R(@"^上传成功$", "Upload OK");
            R(@"^上传失败$", "Upload failed");
            R(@"^自动校验$", "Auto Check");
            Rf(@"^(.+?)；(.+)$", m =>
            {
                var a = Tr(m.Groups[1].Value);
                var b = Tr(m.Groups[2].Value);
                if (a == m.Groups[1].Value && b == m.Groups[2].Value) return null;
                return a + "; " + b;
            });
            R(@"^扫码校验$", "Scan Check");
            R(@"^启动校验$", "Start Check");
            R(@"^手动上传$", "Manual Upload");
            R(@"^完成上传$", "Finish Upload");
            R(@"^手动上传 MES$", "Manual MES Upload");
            R(@"^条码长度不符：配方「(.+)」要求 (\d+) 位，实际 (\d+) 位$", "Barcode length mismatch: recipe \"$1\" requires $2 chars, actual $3");
            Rf(@"^条码长度不符：配方「(.+)」要求 (\d+) 位，实际 (\d+) 位$", m => "Barcode length mismatch: recipe \"" + m.Groups[1].Value + "\" requires " + m.Groups[2].Value + " chars, actual " + m.Groups[3].Value);
            Rf(@"^产品码 (.+) 已在 (.+) (.+?)（(.+)），不能重复上料$", m => "Product code " + m.Groups[1].Value + " already in " + Tr(m.Groups[2].Value) + " " + m.Groups[3].Value + " (" + Tr(m.Groups[4].Value) + "), cannot load again");
        }
    }
}
