using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using XXT.Application;
using XXT.Data;
using XXT.Device;
using XXT.Device.Can;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.Mes;
using XXT.UI;

namespace XXT.Host
{
    /// <summary>
    /// 离线自检：不依赖界面与真实硬件，验证数据库、认证、配方、引擎步骤执行、MES 模拟、
    /// 报表导出以及 Modbus TCP 驱动（内置回环从站）。结果写入 exe 目录 selftest_report.txt。
    /// 用法：XXT.Aging.exe --selftest（退出码 0 表示全部通过）。
    /// </summary>
    internal static class SelfTestRunner
    {
        private static readonly List<string> Lines = new List<string>();
        private static int _passed;
        private static int _failed;

        private static void Check(string name, bool condition, string detail = null)
        {
            if (condition) _passed++; else _failed++;
            Lines.Add((condition ? "[PASS] " : "[FAIL] ") + name + (string.IsNullOrEmpty(detail) ? string.Empty : "  →  " + detail));
        }

        public static int Run()
        {
            var exeDir = AppPaths.BaseDir;
            var root = Path.Combine(Path.GetTempPath(), "xxt_selftest_data");
            Lines.Clear();
            Lines.Add("XXT 老化测试系统自检报告  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Lines.Add(new string('-', 78));
            int code;
            try
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
                Directory.CreateDirectory(root);
                AppPaths.BaseDir = root;

                var services = AppServices.Create();
                try
                {
                    RunCore(services, root);
                }
                finally
                {
                    try { services.Shutdown(); } catch { }
                }
                code = _failed == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                _failed++;
                Lines.Add("[FAIL] 自检过程异常: " + ex);
                code = 1;
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }

            Lines.Add(new string('-', 78));
            Lines.Add("总计: " + (_passed + _failed) + " 项，通过 " + _passed + " 项，失败 " + _failed + " 项，结果: " + (code == 0 ? "全部通过" : "存在失败项"));
            try
            {
                File.WriteAllLines(Path.Combine(exeDir, "selftest_report.txt"), Lines.ToArray(), Encoding.UTF8);
            }
            catch { }
            return code;
        }

        private static void RunCore(AppServices services, string root)
        {
            var settings = services.Settings;
            settings.Set("DemoFaultInjection", "false");
            settings.Set("AutoDemo", "false");

            // 1. 数据库与种子
            var deviceCount = services.Devices.GetConfigs().Count;
            Check("数据库初始化与种子数据", settings.ChannelCount == 8 && deviceCount >= 7,
                "默认布局通道=" + settings.ChannelCount + "，设备配置=" + deviceCount);

            // 2. 认证与密码散列
            string error;
            var bad = services.Auth.ValidateLogin("admin", "wrong-password", out error);
            var admin = services.Auth.ValidateLogin("admin", "123456", out error);
            Check("认证：错误密码拒绝、正确密码通过", bad == null && admin != null && admin.Role == UserRole.Admin && !string.IsNullOrEmpty(admin.PasswordHash));

            // 3. 通道布局配置
            settings.Set("CabinetCount", "1");
            settings.Set("SlotRows", "2");
            settings.Set("SlotCols", "4");
            services.Engine.ReloadLayout();
            EngineSnapshot snap = null;
            services.Engine.TickOnce();
            services.Engine.SnapshotUpdated += delegate(object s, EngineSnapshot e) { snap = e; };
            services.Engine.TickOnce();
            var names = snap == null ? new List<string>() : snap.Channels.Select(c => c.Name).ToList();
            Check("布局配置 1 库位 × 2 行 × 4 列 = 8 通道", services.Engine.ChannelCount == 8 && names.Count == 8 && names.Contains("A8") && names.Contains("A1"),
                "通道名=" + string.Join(",", names));

            settings.Set("CabinetCount", "2");
            settings.Set("SlotRows", "2");
            settings.Set("SlotCols", "2");
            services.Engine.ReloadLayout();

            // 4. 配方校验与保存
            long badId;
            string saveError;
            badId = services.Recipes.Save(new Recipe { Name = "", Model = "X", TargetTemp = 50, TotalMinutes = 10 }, "admin", out saveError);
            Check("配方校验：空名称被拒绝", badId == 0 && !string.IsNullOrEmpty(saveError), saveError);

            var testRecipe = new Recipe
            {
                Name = "自检配方-快速老化",
                Model = "SELFTEST",
                Version = "T1.0",
                Description = "自检用短流程配方",
                TargetTemp = 55,
                Tolerance = 5,
                TotalMinutes = 20,
                Enabled = true,
                Steps = new List<RecipeStep>
                {
                    new RecipeStep { Seq = 1, Name = "升温段", DurationSeconds = 600, SetTemperature = 50, SetVoltage = 24, SetCurrent = 2, LoadOn = true },
                    new RecipeStep { Seq = 2, Name = "恒温段", DurationSeconds = 600, SetTemperature = 55, SetVoltage = 24, SetCurrent = 2, LoadOn = true }
                }
            };
            long recipeId = services.Recipes.Save(testRecipe, "admin", out saveError);
            var loaded = services.Recipes.GetById(recipeId);
            Check("配方保存与步骤读取", recipeId > 0 && loaded != null && loaded.Steps.Count == 2 && loaded.Name == testRecipe.Name,
                "Id=" + recipeId + "，步骤=" + (loaded == null ? 0 : loaded.Steps.Count));

            // 5. 引擎按步骤执行并自动判定
            var recordFile = Path.Combine(root, "exports");
            var last = snap;
            services.Engine.SnapshotUpdated += delegate(object s, EngineSnapshot e) { last = e; };
            var started = services.Engine.StartChannel(0, "AUTOTEST0001", recipeId, "admin");
            Check("引擎启动通道（含 MES 模拟校验）", started, started ? null : services.Engine.LastStartError);

            var maxTicks = 60;
            for (var i = 0; i < maxTicks; i++)
            {
                services.Engine.TickOnce();
                if (last != null && last.Channels.Count > 0)
                {
                    var st = last.Channels[0].State;
                    if (st == ChannelState.Pass || st == ChannelState.Fail || st == ChannelState.Fault) break;
                }
            }
            var finalChannel = last == null || last.Channels.Count == 0 ? null : last.Channels[0];
            Check("引擎流程走完并按步骤判定", finalChannel != null && finalChannel.State == ChannelState.Pass && finalChannel.StepCount == 2,
                finalChannel == null ? "无快照" : "状态=" + finalChannel.StateText + "，进度=" + finalChannel.Progress + "%，温度=" + finalChannel.CurrentTemp);

            var records = services.Reports.Query(DateTime.Today, DateTime.Today, "AUTOTEST0001", null);
            var rec = records.FirstOrDefault();
            Check("测试记录落库且含步骤/MES 信息", rec != null && rec.Result == TestResult.Pass && rec.DurationMinutes == 20 &&
                (rec.Remark ?? string.Empty).Contains("共 2 步") && (rec.Remark ?? string.Empty).Contains("MES已上传"),
                rec == null ? "未找到记录" : "结果=" + DisplayNames.Of(rec.Result) + "，时长=" + rec.DurationMinutes + " 分，备注=" + rec.Remark);

            // 6. 手动停止与复位
            var started2 = services.Engine.StartChannel(1, "AUTOTEST0002", recipeId, "admin");
            services.Engine.TickOnce();
            services.Engine.TickOnce();
            var stopped = services.Engine.StopChannel(1);
            services.Engine.TickOnce();
            var channel1 = last == null || last.Channels.Count < 2 ? null : last.Channels[1];
            Check("手动停止通道并回到空闲", started2 && stopped && channel1 != null && channel1.State == ChannelState.Idle);

            // 7. 报警产生与确认
            var alarm = services.Alarms.Raise(AlarmLevel.Warning, "自检", "自检告警：模拟超温预警");
            var unack = services.Alarms.UnacknowledgedCount();
            services.Alarms.Acknowledge(alarm.Id, "admin");
            var unack2 = services.Alarms.UnacknowledgedCount();
            Check("报警产生与确认", alarm.Id > 0 && unack >= 1 && unack2 == unack - 1, "确认前=" + unack + "，确认后=" + unack2);

            // 8. 报表汇总与 CSV 导出
            var today = services.Reports.Query(DateTime.Today, DateTime.Today, null, null);
            var summary = services.Reports.Summarize(today);
            var csvFile = Path.Combine(root, "test_export.csv");
            services.Reports.ExportCsv(today, csvFile);
            var csvOk = File.Exists(csvFile) && File.ReadAllLines(csvFile, Encoding.UTF8).Length >= 2;
            Check("报表汇总与 CSV 导出", summary.Total >= 1 && summary.Pass >= 1 && csvOk, "记录=" + summary.Total + "，良品=" + summary.Pass + "，良率=" + summary.YieldPercent.ToString("0.0") + "%");

            // 9. MES 模拟协议各方法
            var mesClient = services.Mes.CreateClient();
            var ctx = services.Mes.CreateContext("admin");
            SnCheckResult snResult;
            PreviousProcessResult prevResult;
            PassStationResult passResult;
            CertificateResult certResult;
            MultiPlateResult plateResult;
            string mesErr;
            var mesOk = mesClient.CheckSn(ctx, "MESTEST0001", out snResult, out mesErr) && snResult.Pass &&
                        mesClient.CheckPreviousProcess(ctx, "MESTEST0001", out prevResult, out mesErr) && prevResult.Pass &&
                        mesClient.UploadTestData(ctx, new AgingTestData { Sn = "MESTEST0001", Result = "PASS" }, out mesErr) &&
                        mesClient.CompletePassStation(ctx, "MESTEST0001","WO001", out passResult, out mesErr) && passResult.Success &&
                        mesClient.CheckUserCertification(ctx, "admin", out certResult, out mesErr) && certResult.Authorized &&
                        mesClient.GetMultiPlateSn(ctx, "BOARD001", out plateResult, out mesErr) && plateResult.Sns.Count == 2;
            Check("MES 模拟客户端接口（校验/上传/过站/资质/拼板）", mesOk);

            // 10. Modbus TCP 真实驱动回环
            RunModbusLoopbackTest();

            // 11. 扫码上料（按位/连续顺延）、产品详情数据与下料
            RunScanAndDetailTests(services, recipeId);

            // 12. 产品数据 CSV 采集、路径配置、文件查看与解析
            RunCsvDataTests(services, recipeId);

            // 13. MES 场景：扫码校验/启动沿用/完成后上传与过站/触发逻辑说明/异常策略
            RunMesWorkflowTests(services, recipeId);

            // 14. 窗口可自由调整：屏幕工作区适配尺寸、最小尺寸不超屏、四边/四角缩放命中
            RunWindowResizeTests();

            // 15. 新增：程序模型（湿度/循环/限值/CAN 指令）、判定与不良、PLC 下发/报警、无温箱、采集/矩阵仿真
            RunNewFeatureTests(services, root);
        }

        private static void RunNewFeatureTests(AppServices services, string root)
        {
            var settings = services.Settings;
            settings.Set("AutoDemo", "false");
            settings.Set("Simulation", "true");
            settings.Set("ChamberEnabled", "true");
            settings.Set("CommRetries", "3");
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }

            // A1：HUD 种子配方（湿度字段/循环/限值/CAN 指令）
            var all = services.Recipes.GetAll(true);
            var hud = all.FirstOrDefault(r => (r.Name ?? string.Empty).Contains("HUD"));
            var hudOk = hud != null && hud.Steps != null && hud.Steps.Count == 3
                        && hud.Steps.Any(st => st.LoopCount == 4 && st.LoopStartSeq == 2)
                        && hud.Steps.Any(st => st.MinVoltage > 0 && st.MaxVoltage > 0)
                        && hud.Steps.Any(st => st.RequireLit)
                        && hud.Steps.Any(st => !string.IsNullOrEmpty(st.CanActionsJson) && st.CanActionsJson.Contains("\"FrameId\""));
            Check("程序模型：HUD 循环示例配方（步骤级循环/限值/CAN 指令）", hudOk,
                hud == null ? "未找到 HUD 配方" : "步骤=" + hud.Steps.Count + "，步骤限值=" + string.Join(" / ", hud.Steps.Select(st => st.MinVoltage + "~" + st.MaxVoltage + "V").ToArray()) + "，CAN指令步骤数=" + hud.Steps.Count(st => !string.IsNullOrEmpty(st.CanActionsJson) && st.CanActionsJson != "[]"));

            // 循环/限值校验
            long badLoopId; string loopErr;
            var badLoop = new Recipe
            {
                Name = "自检-非法循环", Model = "SELFTEST", TargetTemp = 50, TotalMinutes = 10, Enabled = true,
                Steps = new List<RecipeStep>
                {
                    new RecipeStep { Seq = 1, Name = "A", DurationSeconds = 60, SetTemperature = 50 },
                    new RecipeStep { Seq = 2, Name = "B", DurationSeconds = 60, SetTemperature = 50, LoopStartSeq = 5, LoopCount = 2 }
                }
            };
            badLoopId = services.Recipes.Save(badLoop, "admin", out loopErr);
            var badLimit = new Recipe { Name = "自检-非法限值", Model = "SELFTEST", TargetTemp = 50, TotalMinutes = 10, Enabled = true, MinVoltage = 15, MaxVoltage = 12, Steps = new List<RecipeStep> { new RecipeStep { Seq = 1, Name = "A", DurationSeconds = 60, SetTemperature = 50 } } };
            long badLimitId; string limitErr;
            badLimitId = services.Recipes.Save(badLimit, "admin", out limitErr);
            Check("配方校验：非法循环起始/上下限颠倒被拒绝", badLoopId == 0 && badLimitId == 0 && !string.IsNullOrEmpty(loopErr) && !string.IsNullOrEmpty(limitErr),
                (loopErr ?? string.Empty) + " / " + (limitErr ?? string.Empty));

            // A2/A4：循环展开 + CAN 点亮指令 + 限值判定 + 记录
            var loopRecipe = new Recipe
            {
                Name = "自检-循环点亮判定", Model = "SELFTEST", Version = "T1.0", TargetTemp = 55, Tolerance = 5, TotalMinutes = 10, Enabled = true,
                MinVoltage = 12.8, MaxVoltage = 14.2, MinCurrent = 0.2, MaxCurrent = 3.2, RequireLit = true,
                CanActionsJson = "[{\"Seq\":1,\"Name\":\"点亮指令\",\"StepSeq\":2,\"Timing\":\"Enter\",\"FrameId\":\"0x101\",\"DataHex\":\"0100\",\"ExpectRxId\":\"0x181\",\"TimeoutMs\":50,\"MarkLit\":true,\"FailOnTimeout\":true},{\"Seq\":2,\"Name\":\"读状态\",\"StepSeq\":2,\"Timing\":\"Periodic\",\"FrameId\":\"0x102\",\"DataHex\":\"00\",\"ExpectRxId\":\"0x182\",\"TimeoutMs\":50,\"FailOnTimeout\":true},{\"Seq\":3,\"Name\":\"下电指令\",\"StepSeq\":0,\"Timing\":\"Exit\",\"FrameId\":\"0x103\",\"DataHex\":\"00\",\"FailOnTimeout\":false}]",
                Steps = new List<RecipeStep>
                {
                    new RecipeStep { Seq = 1, Name = "预热", DurationSeconds = 120, SetTemperature = 50, SetVoltage = 13.5, SetCurrent = 1.0, LoadOn = false },
                    new RecipeStep { Seq = 2, Name = "循环老化", DurationSeconds = 120, SetTemperature = 55, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true, LoopStartSeq = 2, LoopCount = 3 },
                    new RecipeStep { Seq = 3, Name = "下电", DurationSeconds = 120, SetTemperature = 55, SetVoltage = 0, SetCurrent = 0, LoadOn = false }
                }
            };
            string err;
            var loopId = services.Recipes.Save(loopRecipe, "admin", out err);
            var loopStarted = services.Engine.StartChannel(0, "LOOPTEST0001", loopId, "admin");
            ChannelSnapshot loopFinal = null;
            for (var i = 0; i < 60; i++)
            {
                services.Engine.TickOnce();
                var snap = services.Engine.CurrentSnapshot();
                loopFinal = snap.Channels.FirstOrDefault(ch => ch.Index == 0);
                if (loopFinal != null && (loopFinal.State == ChannelState.Pass || loopFinal.State == ChannelState.Fail || loopFinal.State == ChannelState.Fault)) break;
            }
            var loopRecord = services.Reports.Query(DateTime.Today, DateTime.Today, "LOOPTEST0001", null).FirstOrDefault();
            var loopPass = loopStarted && loopFinal != null && loopFinal.State == ChannelState.Pass && loopFinal.StepCount == 5
                           && loopFinal.LitText == "已点亮" && loopFinal.HasMeasuredVoltage && Math.Abs(loopFinal.MeasuredVoltage - 13.5) < 0.01
                           && loopRecord != null && loopRecord.Result == TestResult.Pass && Math.Abs(loopRecord.AvgVoltage - 13.5) < 0.01
                           && !string.IsNullOrEmpty(loopRecord.ExtraJson) && loopRecord.ExtraJson.Contains("已点亮");
            Check("循环程序展开(3 次→5 步)+CAN 点亮+电压/电流限值判定+记录", loopPass,
                loopFinal == null ? "无快照" : "状态=" + loopFinal.StateText + "，步骤数=" + loopFinal.StepCount + "，点亮=" + loopFinal.LitText + "，实测V=" + loopFinal.MeasuredVoltage + "，不良=" + loopFinal.FailReason + "，记录=" + (loopRecord == null ? "无" : loopRecord.Result + "/V=" + loopRecord.AvgVoltage));

            // PLC：限值下发（DB1 字节 20 = MinVoltage 12.8 → 414CCCCD）与报警字解析
            var plc = services.DeviceManager.DevicesOf(DeviceCategory.Plc).FirstOrDefault(d => d.DriverType == "SimS7Plc");
            string plcMsg = null;
            var plcReadOk = plc != null && plc.Execute("READ", "db=1;byte=20;len=4", out plcMsg) && (plcMsg ?? string.Empty).Contains("414CCCCD");
            var pushOk = services.Engine.Plc.PushCount > 0;
            Check("PLC 设定值/上下限下发（S7 映射写入 DB）", plcReadOk && pushOk,
                "读回=" + plcMsg + "，下发次数=" + services.Engine.Plc.PushCount + "，摘要=" + services.Engine.Plc.LastPushSummary
                + "，PLC设备=" + string.Join(",", services.DeviceManager.DevicesOf(DeviceCategory.Plc).Select(d => d.Name + ":" + d.DriverType + ":" + d.State).ToArray())
                + "，错误=" + services.Engine.Plc.LastError);

            if (plc != null)
            {
                var before = services.Alarms.Query(null, null, 500).Count(a => a.Source == "PLC" && a.Message.Contains("E101"));
                plc.Execute("SETBIT", "db=10;byte=0;bit=0;value=1", out plcMsg);
                services.Engine.Plc.PollAlarms();
                services.Engine.Plc.PollAlarms();
                var afterSet = services.Alarms.Query(null, null, 500).Count(a => a.Source == "PLC" && a.Message.Contains("E101"));
                plc.Execute("SETBIT", "db=10;byte=0;bit=0;value=0", out plcMsg);
                services.Engine.Plc.PollAlarms();
                var activeAfterClear = services.Engine.Plc.ActiveAlarmCodes.Contains("E101");
                plc.Execute("SETBIT", "db=10;byte=0;bit=0;value=1", out plcMsg);
                services.Engine.Plc.PollAlarms();
                var afterReset = services.Alarms.Query(null, null, 500).Count(a => a.Source == "PLC" && a.Message.Contains("E101"));
                Check("PLC 报警字解析显示：置位产生报警(来源 PLC)、不重复、恢复后可再次触发", afterSet == before + 1 && !activeAfterClear && afterReset == before + 2,
                    "置位后=" + afterSet + "，清零后激活=" + activeAfterClear + "，再次置位=" + afterReset + "（初始=" + before + "）");
            }
            else Check("PLC 报警字解析显示", false, "未找到 SimS7Plc 设备");

            // A2：限值越限直接判不良
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }
            var limitRecipe = new Recipe
            {
                Name = "自检-电压越限", Model = "SELFTEST", TargetTemp = 55, Tolerance = 5, TotalMinutes = 10, Enabled = true,
                MinVoltage = 14.0, MaxVoltage = 14.8,
                Steps = new List<RecipeStep> { new RecipeStep { Seq = 1, Name = "老化", DurationSeconds = 120, SetTemperature = 55, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true } }
            };
            var limitId = services.Recipes.Save(limitRecipe, "admin", out err);
            var limitStarted = services.Engine.StartChannel(1, "LIMITTEST0001", limitId, "admin");
            ChannelSnapshot limitFinal = null;
            for (var i = 0; i < 20; i++)
            {
                services.Engine.TickOnce();
                limitFinal = services.Engine.CurrentSnapshot().Channels.FirstOrDefault(ch => ch.Index == 1);
                if (limitFinal != null && (limitFinal.State == ChannelState.Pass || limitFinal.State == ChannelState.Fail || limitFinal.State == ChannelState.Fault)) break;
            }
            var limitRecord = services.Reports.Query(DateTime.Today, DateTime.Today, "LIMITTEST0001", null).FirstOrDefault();
            var limitFailOk = limitStarted && limitFinal != null && limitFinal.State == ChannelState.Fail && (limitFinal.FailReason ?? string.Empty).Contains("电压")
                              && limitRecord != null && limitRecord.Result == TestResult.Fail && (limitRecord.FailReason ?? string.Empty).Contains("电压");
            Check("限值判定：电压低于下限立即判不良并记录原因", limitFailOk,
                limitFinal == null ? "无快照" : "状态=" + limitFinal.StateText + "，原因=" + limitFinal.FailReason + "，记录=" + (limitRecord == null ? "无" : limitRecord.Result + "/" + limitRecord.FailReason));

            // A4：CAN 无应答（重试 3 次）直接判不良
            var canCfg = services.Devices.GetConfigs().FirstOrDefault(dc => string.Equals(dc.DriverType, "CanSim", StringComparison.OrdinalIgnoreCase));
            var canFailOk = false;
            string canDetail = "未找到 CAN 仿真设备";
            if (canCfg != null)
            {
                var oldParams = canCfg.Parameters;
                try
                {
                    canCfg.Parameters = "{\"simFailChannels\":[\"A3\"]}";
                    services.Devices.SaveConfig(canCfg);
                    services.Devices.Reload();
                    for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }
                    var canRecipe = new Recipe
                    {
                        Name = "自检-CAN无应答", Model = "SELFTEST", TargetTemp = 55, Tolerance = 5, TotalMinutes = 10, Enabled = true,
                        CanActionsJson = "[{\"Seq\":1,\"Name\":\"点亮指令\",\"StepSeq\":1,\"Timing\":\"Enter\",\"FrameId\":\"0x101\",\"DataHex\":\"0100\",\"ExpectRxId\":\"0x181\",\"TimeoutMs\":50,\"MarkLit\":true,\"FailOnTimeout\":true}]",
                        Steps = new List<RecipeStep> { new RecipeStep { Seq = 1, Name = "老化", DurationSeconds = 120, SetTemperature = 55, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true } }
                    };
                    var canId = services.Recipes.Save(canRecipe, "admin", out err);
                    var canStarted = services.Engine.StartChannel(2, "CANFAIL0001", canId, "admin");
                    ChannelSnapshot canFinal = null;
                    for (var i = 0; i < 20; i++)
                    {
                        services.Engine.TickOnce();
                        canFinal = services.Engine.CurrentSnapshot().Channels.FirstOrDefault(ch => ch.Index == 2);
                        if (canFinal != null && (canFinal.State == ChannelState.Pass || canFinal.State == ChannelState.Fail || canFinal.State == ChannelState.Fault)) break;
                    }
                    var canRecord = services.Reports.Query(DateTime.Today, DateTime.Today, "CANFAIL0001", null).FirstOrDefault();
                    canFailOk = canStarted && canFinal != null && canFinal.State == ChannelState.Fail && (canFinal.FailReason ?? string.Empty).Contains("CAN 通讯失败")
                                && canFinal.LitText == "点亮失败" && canRecord != null && canRecord.Result == TestResult.Fail;
                    canDetail = canFinal == null ? "无快照" : "状态=" + canFinal.StateText + "，原因=" + canFinal.FailReason + "，点亮=" + canFinal.LitText;
                }
                finally
                {
                    canCfg.Parameters = oldParams;
                    services.Devices.SaveConfig(canCfg);
                    services.Devices.Reload();
                }
            }
            Check("CAN 通讯失败重试后判不良（点亮失败/记录）", canFailOk, canDetail);

            // A5：采集模块/矩阵仿真设备
            var acq = services.DeviceManager.DevicesOf(DeviceCategory.PowerMeter).FirstOrDefault();
            string payload = null;
            var acqOk = acq != null && acq.Readback("A1", out payload) && payload != null && payload.Contains("V=13.50") && payload.Contains("I=1.20");
            var matrix = services.DeviceManager.DevicesOf(DeviceCategory.Other).FirstOrDefault(d => d.DriverType == "SimMatrix");
            string mm = null;
            var matrixOk = matrix != null && matrix.Execute("SELECT", "A1", out mm) && matrix.Execute("READBACK", null, out mm) && mm.Contains("A1") && matrix.Execute("OPENALL", null, out mm);
            Check("采集模块/矩阵驱动（仿真）：1Hz 级回读与选通/断开", acqOk && matrixOk, "回读=" + payload + "，矩阵=" + mm);

            // 无温箱运行（ChamberEnabled=false）：不要求温箱、不判定温度
            settings.Set("ChamberEnabled", "false");
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }
            var noChamberRecipe = new Recipe
            {
                Name = "自检-无温箱", Model = "SELFTEST", TargetTemp = 60, Tolerance = 3, TotalMinutes = 10, Enabled = true,
                Steps = new List<RecipeStep> { new RecipeStep { Seq = 1, Name = "老化", DurationSeconds = 120, SetTemperature = 60, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true } }
            };
            var ncId = services.Recipes.Save(noChamberRecipe, "admin", out err);
            var ncStarted = services.Engine.StartChannel(3, "NOCHAMBER0001", ncId, "admin");
            ChannelSnapshot ncFinal = null;
            for (var i = 0; i < 20; i++)
            {
                services.Engine.TickOnce();
                ncFinal = services.Engine.CurrentSnapshot().Channels.FirstOrDefault(ch => ch.Index == 3);
                if (ncFinal != null && (ncFinal.State == ChannelState.Pass || ncFinal.State == ChannelState.Fail || ncFinal.State == ChannelState.Fault)) break;
            }
            var ncRecord = services.Reports.Query(DateTime.Today, DateTime.Today, "NOCHAMBER0001", null).FirstOrDefault();
            Check("无温箱模式：不依赖温箱完成测试并按电参数/时间判定", ncStarted && ncFinal != null && ncFinal.State == ChannelState.Pass && ncRecord != null && ncRecord.Result == TestResult.Pass,
                ncFinal == null ? "无快照" : "状态=" + ncFinal.StateText + "，温度=" + ncFinal.CurrentTemp + "，原因=" + ncFinal.FailReason);
            settings.Set("ChamberEnabled", "true");

            // 温度语义：配方目标温度 65、公差 3，但步骤温度 40 → 按步骤 40℃ 运行，允许到 43℃（不受目标 65 覆盖）
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }
            var tempSemRecipe = new Recipe
            {
                Name = "自检-温度语义", Model = "SELFTEST", TargetTemp = 65, Tolerance = 3, TotalMinutes = 10, Enabled = true,
                Steps = new List<RecipeStep> { new RecipeStep { Seq = 1, Name = "40度老化", DurationSeconds = 120, SetTemperature = 40, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true } }
            };
            var tsId = services.Recipes.Save(tempSemRecipe, "admin", out err);
            var tsStarted = services.Engine.StartChannel(2, "TEMPSEM0001", tsId, "admin");
            ChannelSnapshot tsFinal = null;
            double tsStepTarget = 0;
            for (var i = 0; i < 20; i++)
            {
                services.Engine.TickOnce();
                tsFinal = services.Engine.CurrentSnapshot().Channels.FirstOrDefault(ch => ch.Index == 2);
                if (tsFinal != null && tsFinal.State == ChannelState.Running && tsFinal.TargetTemp > 0) tsStepTarget = tsFinal.TargetTemp;
                if (tsFinal != null && (tsFinal.State == ChannelState.Pass || tsFinal.State == ChannelState.Fail || tsFinal.State == ChannelState.Fault)) break;
            }
            var tsRecord = services.Reports.Query(DateTime.Today, DateTime.Today, "TEMPSEM0001", null).FirstOrDefault();
            Check("温度语义：步骤 40℃ 优先于配方目标 65℃，按 40+公差 3 判定通过",
                tsStarted && tsFinal != null && tsFinal.State == ChannelState.Pass && tsStepTarget == 40
                && tsRecord != null && tsRecord.Result == TestResult.Pass && tsRecord.MaxTemp <= 43.01
                && !string.IsNullOrEmpty(tsRecord.CsvPath) && File.Exists(tsRecord.CsvPath),
                tsFinal == null ? "无快照" : "步骤设定=" + tsStepTarget + "℃，最高=" + (tsRecord == null ? 0 : tsRecord.MaxTemp).ToString("0.0") + "℃，状态=" + tsFinal.StateText + "，原因=" + tsFinal.FailReason);

            // 工艺上限按配方最高设定温度（而非当前步骤设定温度）：60℃ → 40℃ 步骤切换后不因温差误判超温/故障
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }
            var overallRecipe = new Recipe
            {
                Name = "自检-整体工艺上限", Model = "SELFTEST", TargetTemp = 40, Tolerance = 3, TotalMinutes = 10, Enabled = true,
                Steps = new List<RecipeStep>
                {
                    new RecipeStep { Seq = 1, Name = "高温段", DurationSeconds = 120, SetTemperature = 60, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true },
                    new RecipeStep { Seq = 2, Name = "降温段", DurationSeconds = 120, SetTemperature = 40, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true }
                }
            };
            var overallId = services.Recipes.Save(overallRecipe, "admin", out err);
            var overallStarted = services.Engine.StartChannel(0, "OVERALL0001", overallId, "admin");
            var overallDetail = overallStarted ? services.Engine.GetChannelDetail(0) : null;
            ChannelSnapshot overallFinal = null;
            for (var i = 0; i < 40; i++)
            {
                services.Engine.TickOnce();
                overallFinal = services.Engine.CurrentSnapshot().Channels.FirstOrDefault(ch => ch.Index == 0);
                if (overallFinal != null && (overallFinal.State == ChannelState.Pass || overallFinal.State == ChannelState.Fail || overallFinal.State == ChannelState.Fault)) break;
            }
            var overallRecord = services.Reports.Query(DateTime.Today, DateTime.Today, "OVERALL0001", null).FirstOrDefault();
            Check("工艺上限按配方最高设定温度计算：高→低步骤切换不误判超温",
                overallStarted && overallDetail != null
                && Math.Abs(overallDetail.UpperLimit - 63.0) < 0.01 && Math.Abs(overallDetail.HardLimit - 68.0) < 0.01
                && overallFinal != null && overallFinal.State == ChannelState.Pass
                && overallRecord != null && overallRecord.Result == TestResult.Pass,
                overallFinal == null ? "无快照" : "工艺上限=" + (overallDetail == null ? 0 : overallDetail.UpperLimit) + "℃，硬限=" + (overallDetail == null ? 0 : overallDetail.HardLimit)
                + "℃，状态=" + overallFinal.StateText + "，原因=" + overallFinal.FailReason);

            // 手动上传 MES：已完成通道重新上传并记录结果
            string mesManualMsg;
            var mesManualOk = services.Engine.ManualMesUpload(3, "admin", out mesManualMsg);
            var mesSnap = services.Engine.CurrentSnapshot().Channels.FirstOrDefault(ch => ch.Index == 3);
            Check("手动上传 MES：已完成通道可重新上传并显示结果", mesManualOk && mesManualMsg == "MES已上传" && mesSnap != null && mesSnap.LastMesStatus == "MES已上传",
                "结果=" + mesManualOk + "，消息=" + mesManualMsg + "，状态=" + (mesSnap == null ? "无" : mesSnap.LastMesStatus));

            // 步骤级限值：每步限值可不同（第 1 步 12.5~15V 通过，第 2 步 14.0~15V 越限判不良）
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }
            var stepLimitRecipe = new Recipe
            {
                Name = "自检-步骤限值", Model = "SELFTEST", TargetTemp = 55, Tolerance = 5, TotalMinutes = 10, Enabled = true,
                Steps = new List<RecipeStep>
                {
                    new RecipeStep { Seq = 1, Name = "低压段", DurationSeconds = 120, SetTemperature = 55, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true, MinVoltage = 12.5, MaxVoltage = 15.0 },
                    new RecipeStep { Seq = 2, Name = "高压段", DurationSeconds = 120, SetTemperature = 55, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true, MinVoltage = 14.0, MaxVoltage = 15.0 }
                }
            };
            var stepLimitId = services.Recipes.Save(stepLimitRecipe, "admin", out err);
            var stepLimitStarted = services.Engine.StartChannel(0, "STEPLIMIT0001", stepLimitId, "admin");
            ChannelSnapshot stepLimitFinal = null;
            for (var i = 0; i < 20; i++)
            {
                services.Engine.TickOnce();
                stepLimitFinal = services.Engine.CurrentSnapshot().Channels.FirstOrDefault(ch => ch.Index == 0);
                if (stepLimitFinal != null && (stepLimitFinal.State == ChannelState.Pass || stepLimitFinal.State == ChannelState.Fail || stepLimitFinal.State == ChannelState.Fault)) break;
            }
            var stepLimitRecord = services.Reports.Query(DateTime.Today, DateTime.Today, "STEPLIMIT0001", null).FirstOrDefault();
            Check("步骤级限值：第 1 步通过、第 2 步按本步限值判不良并记录步骤号", stepLimitStarted && stepLimitFinal != null && stepLimitFinal.State == ChannelState.Fail
                && (stepLimitFinal.FailReason ?? string.Empty).Contains("步骤 2") && (stepLimitFinal.FailReason ?? string.Empty).Contains("电压")
                && stepLimitRecord != null && stepLimitRecord.Result == TestResult.Fail,
                stepLimitFinal == null ? "无快照" : "状态=" + stepLimitFinal.StateText + "，原因=" + stepLimitFinal.FailReason);

            // 清除单个不良
            string clearErr;
            var clearOneOk = services.Engine.ClearFailChannel(0, out clearErr);
            var afterClearOne = services.Engine.CurrentSnapshot().Channels.FirstOrDefault(ch => ch.Index == 0);
            Check("清除单个不良：仅复位不良通道为空闲", clearOneOk && afterClearOne != null && afterClearOne.State == ChannelState.Idle,
                "结果=" + clearOneOk + "，错误=" + clearErr + "，状态=" + (afterClearOne == null ? "无" : afterClearOne.StateText));

            // 步骤级 CAN 指令：每步进入时发送各自报文，留存最近交互
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }
            var stepCanRecipe = new Recipe
            {
                Name = "自检-步骤CAN", Model = "SELFTEST", TargetTemp = 55, Tolerance = 5, TotalMinutes = 10, Enabled = true,
                Steps = new List<RecipeStep>
                {
                    new RecipeStep { Seq = 1, Name = "上电点亮", DurationSeconds = 240, SetTemperature = 55, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true,
                        CanActionsJson = "[{\"Seq\":1,\"Name\":\"S1点亮\",\"Timing\":\"Enter\",\"FrameId\":\"0x111\",\"DataHex\":\"0100\",\"ExpectRxId\":\"0x191\",\"TimeoutMs\":50,\"MarkLit\":true,\"FailOnTimeout\":true}]" },
                    new RecipeStep { Seq = 2, Name = "读状态", DurationSeconds = 240, SetTemperature = 55, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true,
                        CanActionsJson = "[{\"Seq\":1,\"Name\":\"S2读状态\",\"Timing\":\"Enter\",\"FrameId\":\"0x112\",\"DataHex\":\"00\",\"ExpectRxId\":\"0x192\",\"TimeoutMs\":50,\"FailOnTimeout\":true}]" }
                }
            };
            var stepCanId = services.Recipes.Save(stepCanRecipe, "admin", out err);
            var stepCanStarted = services.Engine.StartChannel(1, "STEPCAN0001", stepCanId, "admin");
            ChannelDetail stepCanDetail = null;
            for (var i = 0; i < 10; i++)
            {
                services.Engine.TickOnce();
                stepCanDetail = services.Engine.GetChannelDetail(1);
                if (stepCanDetail != null && stepCanDetail.CanLog != null && stepCanDetail.CanLog.Any(l => l.Contains("S2读状态"))) break;
            }
            var stepCanLog = stepCanDetail == null || stepCanDetail.CanLog == null ? string.Empty : string.Join(" | ", stepCanDetail.CanLog.ToArray());
            Check("步骤级 CAN 指令：进入各步骤分别发送本步报文并留存最近交互", stepCanStarted && stepCanDetail != null
                && stepCanLog.Contains("S1点亮") && stepCanLog.Contains("S2读状态") && stepCanDetail.Channel.LitText == "已点亮",
                "留存=" + stepCanLog);

            // 无产品 / 禁用 / 启用状态与拦截；清除所有不良
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }
            var anyRecipeId = services.Recipes.GetEnabled().First().Id;
            string stateErr;
            var noProdOk = services.Engine.SetNoProduct(2, out stateErr);
            var noProdSnap = services.Engine.CurrentSnapshot().Channels.FirstOrDefault(ch => ch.Index == 2);
            var noProdStartBlocked = !services.Engine.StartChannel(2, null, anyRecipeId, "admin");
            var noProdLoadBlocked = !services.Engine.LoadProduct(2, "NOPROD0001", "admin", out stateErr);
            var enableFromNoProd = services.Engine.EnableChannel(2, out stateErr);
            var disabledOk = services.Engine.SetDisabled(3, out stateErr);
            var disabledSnap = services.Engine.CurrentSnapshot().Channels.FirstOrDefault(ch => ch.Index == 3);
            var disabledStartBlocked = !services.Engine.StartChannel(3, null, anyRecipeId, "admin");
            var disabledLoadBlocked = !services.Engine.LoadProduct(3, "DISABLED0001", "admin", out stateErr);
            var enableFromDisabled = services.Engine.EnableChannel(3, out stateErr);
            var afterEnable = services.Engine.CurrentSnapshot().Channels.FirstOrDefault(ch => ch.Index == 3);
            Check("位置状态：无产品/已禁用独立显示且拦截启动与扫码，位置启用恢复空闲",
                noProdOk && noProdSnap != null && noProdSnap.State == ChannelState.NoProduct && noProdSnap.StateText == "无产品"
                && noProdStartBlocked && noProdLoadBlocked && enableFromNoProd
                && disabledOk && disabledSnap != null && disabledSnap.State == ChannelState.Disabled && disabledSnap.StateText == "已禁用"
                && disabledStartBlocked && disabledLoadBlocked && enableFromDisabled && afterEnable != null && afterEnable.State == ChannelState.Idle,
                "无产品=" + (noProdSnap == null ? "无" : noProdSnap.StateText) + "，禁用=" + (disabledSnap == null ? "无" : disabledSnap.StateText) + "，启用后=" + (afterEnable == null ? "无" : afterEnable.StateText));

            // 清除所有不良
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }
            var failRecipe = new Recipe
            {
                Name = "自检-批量不良", Model = "SELFTEST", TargetTemp = 55, Tolerance = 5, TotalMinutes = 10, Enabled = true,
                Steps = new List<RecipeStep> { new RecipeStep { Seq = 1, Name = "老化", DurationSeconds = 120, SetTemperature = 55, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true, MinVoltage = 14.5, MaxVoltage = 15.5 } }
            };
            var failId = services.Recipes.Save(failRecipe, "admin", out err);
            services.Engine.StartChannel(0, "ALLFAIL0001", failId, "admin");
            services.Engine.StartChannel(1, "ALLFAIL0002", failId, "admin");
            for (var i = 0; i < 12; i++)
            {
                services.Engine.TickOnce();
                var sn = services.Engine.CurrentSnapshot().Channels;
                if (sn.Count(c => c.State == ChannelState.Fail) >= 2) break;
            }
            string clearAllErr;
            var cleared = services.Engine.ClearAllFail(out clearAllErr);
            var afterClearAll = services.Engine.CurrentSnapshot().Channels;
            Check("清除所有不良：批量复位不良通道为空闲", cleared >= 2 && afterClearAll.Count(c => c.State == ChannelState.Fail) == 0,
                "清除数量=" + cleared + "，剩余不良=" + afterClearAll.Count(c => c.State == ChannelState.Fail));
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }

            // 库位启动 -> 暂停 -> 继续 -> 停止；运行通道计数（含暂停）
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }
            var pauseRecipe = new Recipe
            {
                Name = "自检-暂停停止", Model = "SELFTEST", TargetTemp = 55, Tolerance = 5, TotalMinutes = 60, Enabled = true,
                Steps = new List<RecipeStep> { new RecipeStep { Seq = 1, Name = "长时老化", DurationSeconds = 3600, SetTemperature = 55, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true } }
            };
            var pauseRecipeId = services.Recipes.Save(pauseRecipe, "admin", out err);
            var ps0 = services.Engine.StartChannel(0, "PAUSETEST0001", pauseRecipeId, "admin");
            var ps1 = services.Engine.StartChannel(1, "PAUSETEST0002", pauseRecipeId, "admin");
            for (var i = 0; i < 3; i++) services.Engine.TickOnce();
            var snapRun = services.Engine.CurrentSnapshot();
            var elapsedBeforePause = snapRun.Channels[0].ElapsedSeconds;
            var runCountOk = snapRun.RunningCount >= 2 && snapRun.Channels[0].State == ChannelState.Running && elapsedBeforePause > 0;
            int pausedCount;
            var pausedByCab = services.Engine.PauseCabinet(0, out pausedCount);
            var snapPaused = services.Engine.CurrentSnapshot();
            for (var i = 0; i < 3; i++) services.Engine.TickOnce();
            var snapPaused2 = services.Engine.CurrentSnapshot();
            var pausedOk = pausedByCab >= 2 && snapPaused.Channels[0].State == ChannelState.Paused && snapPaused.Channels[0].StateText == "已暂停"
                           && snapPaused2.Channels[0].ElapsedSeconds == snapPaused.Channels[0].ElapsedSeconds
                           && snapPaused2.RunningCount >= 2;
            int resumedCount;
            var resumedByCab = services.Engine.ResumeCabinet(0, out resumedCount);
            for (var i = 0; i < 2; i++) services.Engine.TickOnce();
            var snapResumed = services.Engine.CurrentSnapshot();
            var resumedOk = resumedByCab >= 2 && snapResumed.Channels[0].State == ChannelState.Running
                            && snapResumed.Channels[0].ElapsedSeconds > snapPaused2.Channels[0].ElapsedSeconds;
            // 单通道暂停/继续
            var onePause = services.Engine.PauseChannel(0) && services.Engine.CurrentSnapshot().Channels[0].State == ChannelState.Paused;
            var oneResume = services.Engine.ResumeChannel(0) && services.Engine.CurrentSnapshot().Channels[0].State == ChannelState.Running;
            string stopErr;
            var stoppedByCab = services.Engine.StopCabinet(0, out stopErr);
            var snapStopped = services.Engine.CurrentSnapshot();
            var stoppedOk = stoppedByCab >= 2 && snapStopped.Channels[0].State == ChannelState.Idle && snapStopped.Channels[1].State == ChannelState.Idle
                            && snapStopped.RunningCount == 0;
            Check("库位启动/暂停/继续/停止：运行计数正确、暂停冻结计时、继续恢复计时、停止全部复位",
                ps0 && ps1 && runCountOk && pausedOk && resumedOk && onePause && oneResume && stoppedOk,
                "运行计数=" + snapRun.RunningCount + "，启动后已运行=" + elapsedBeforePause + "s，暂停数=" + pausedCount + "，暂停后状态=" + snapPaused2.Channels[0].StateText
                + "，继续数=" + resumedCount + "，继续后已运行=" + snapResumed.Channels[0].ElapsedSeconds + "s，停止数=" + stoppedByCab + "，停止后=" + snapStopped.Channels[0].StateText);
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }

            // 配方条码规则/长度、库位配方选择同步、扫码自动识别按位/顺延、条码自动切换配方与运行日志分类
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }
            var recipeA = new Recipe
            {
                Name = "自检-配方A", Model = "SELFTEST", TargetTemp = 55, Tolerance = 5, TotalMinutes = 10, Enabled = true,
                BarcodeRule = "RULEA", BarcodeLength = 0,
                Steps = new List<RecipeStep> { new RecipeStep { Seq = 1, Name = "老化A", DurationSeconds = 120, SetTemperature = 55, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true } }
            };
            var recipeB = new Recipe
            {
                Name = "自检-配方B", Model = "SELFTEST", TargetTemp = 60, Tolerance = 5, TotalMinutes = 10, Enabled = true,
                BarcodeRule = "RULEB", BarcodeLength = 15,
                Steps = new List<RecipeStep> { new RecipeStep { Seq = 1, Name = "老化B", DurationSeconds = 120, SetTemperature = 60, SetVoltage = 13.5, SetCurrent = 2.0, LoadOn = true } }
            };
            var idA = services.Recipes.Save(recipeA, "admin", out err);
            var idB = services.Recipes.Save(recipeB, "admin", out err);
            string recErr;
            var selectAOk = services.Engine.SetCabinetRecipe(0, idA, out recErr);
            var syncSnap = services.Engine.CurrentSnapshot();
            var perCab = services.Engine.SlotsPerCabinet;
            var syncOk = selectAOk && services.Engine.GetCabinetRecipeId(0) == idA && syncSnap.Channels.Take(perCab).All(ch => ch.RecipeName == "自检-配方A");
            string autoMsg1, autoMsg2, autoMsg3, autoMsg4;
            var posOk = services.Scan.ScanAuto("A-01", "admin", 0, out autoMsg1) && services.Scan.PendingIndex == 0 && autoMsg1.Contains("按位");
            var exactOk = services.Scan.ScanAuto("RULEA0001", "admin", 0, out autoMsg2) && autoMsg2.Contains("按位上料成功") && autoMsg2.Contains("自检-配方A");
            var seqOk = services.Scan.ScanAuto("RULEA0002", "admin", 0, out autoMsg3) && autoMsg3.Contains("连续顺延上料成功") && services.Scan.PendingIndex == 2;
            var afterScan = services.Engine.CurrentSnapshot();
            var loadedOk = afterScan.Channels[0].State == ChannelState.Ready && afterScan.Channels[0].Sn == "RULEA0001"
                           && afterScan.Channels[1].State == ChannelState.Ready && afterScan.Channels[1].Sn == "RULEA0002";
            var switchOk = services.Scan.ScanAuto("RULEB1234567890", "admin", 0, out autoMsg4) && services.Engine.GetCabinetRecipeId(0) == idB
                           && autoMsg4.Contains("自检-配方B") && services.Engine.CurrentSnapshot().Channels[3].RecipeName == "自检-配方B";
            string autoMsg5;
            var lenBlocked = !services.Scan.ScanAuto("RULEB123", "admin", 0, out autoMsg5) && autoMsg5.Contains("长度不符")
                             && services.Engine.CurrentSnapshot().Channels[3].State == ChannelState.Idle;
            var runLogs = services.Engine.CurrentSnapshot().RecentRunLogs;
            var logClassOk = runLogs != null && runLogs.Any(l => l.Kind == "ALARM" && l.Message.Contains("条码长度")) && runLogs.Any(l => l.Kind == "OK" && l.Message.Contains("选择配方"));
            Check("配方条码规则/长度 + 库位配方同步 + 自动识别按位/顺延 + 条码切换配方 + 运行日志分类",
                idA > 0 && idB > 0 && syncOk && posOk && exactOk && seqOk && loadedOk && switchOk && lenBlocked && logClassOk,
                "同步=" + syncOk + "，按位=" + autoMsg1 + " | " + autoMsg2 + "，顺延=" + autoMsg3 + "，切换=" + autoMsg4 + "，长度拦截=" + autoMsg5 + "，日志类=" + string.Join("/", runLogs.Take(4).Select(l => l.Kind + ":" + l.Tag).ToArray()));
            for (var i = 0; i < services.Engine.ChannelCount; i++) { try { services.Engine.ResetChannel(i); } catch { } }

            // 程序文件导入导出
            var progFile = Path.Combine(root, "selftest_loop.xprog.json");
            services.Recipes.ExportProgram(services.Recipes.GetById(loopId), progFile);
            string importErr;
            var imported = services.Recipes.ImportProgram(progFile, out importErr);
            Check("程序文件 .xprog.json 导出/导入往返", imported != null && imported.Steps != null && imported.Steps.Count == 3
                && imported.Steps.Any(st => st.RequireLit) && imported.Steps.Any(st => st.MinVoltage > 0)
                && imported.Steps.Any(st => !string.IsNullOrEmpty(st.CanActionsJson) && st.CanActionsJson.Contains("点亮指令")),
                imported == null ? importErr : "步骤=" + imported.Steps.Count + "，步骤限值=" + string.Join(" / ", imported.Steps.Select(st => st.MinVoltage + "~" + st.MaxVoltage + "V").ToArray()));
        }

        private static void RunWindowResizeTests()
        {
            // 1920×1080 100% 缩放（工作区 1920×1040）：还原窗口约 88% 居中，最小尺寸可缩放
            var hd = new Rectangle(0, 0, 1920, 1040);
            var minHd = WindowResizeHelper.ComputeMinimumSize(hd);
            var normalHd = WindowResizeHelper.ComputeNormalBounds(hd, minHd);
            var hdOk = hd.Contains(normalHd) && normalHd.Width < hd.Width && normalHd.Height < hd.Height &&
                       normalHd.X > hd.Left && normalHd.Y > hd.Top &&
                       minHd.Width <= normalHd.Width && minHd.Height <= normalHd.Height;
            // 150% 缩放（逻辑工作区约 1280×680）：最小尺寸与还原窗口必须完全落在工作区内，可拖小
            var scaled = new Rectangle(0, 0, 1280, 680);
            var minScaled = WindowResizeHelper.ComputeMinimumSize(scaled);
            var normalScaled = WindowResizeHelper.ComputeNormalBounds(scaled, minScaled);
            var scaledOk = scaled.Contains(normalScaled) && minScaled.Width <= scaled.Width &&
                           minScaled.Height <= scaled.Height && normalScaled.Width <= scaled.Width &&
                           normalScaled.Height <= scaled.Height;
            // 四边/四角命中（HT 值），窗口内部不误判为缩放
            var corner = WindowResizeHelper.HitTestResizeEdge(new Point(normalHd.Right - 1, normalHd.Bottom - 1), normalHd.Size, WindowResizeHelper.ResizeGrip);
            var left = WindowResizeHelper.HitTestResizeEdge(new Point(1, 200), normalHd.Size, WindowResizeHelper.ResizeGrip);
            var top = WindowResizeHelper.HitTestResizeEdge(new Point(400, 1), normalHd.Size, WindowResizeHelper.ResizeGrip);
            var inside = WindowResizeHelper.HitTestResizeEdge(new Point(400, 200), normalHd.Size, WindowResizeHelper.ResizeGrip);
            // 越界目标会被拉回工作区并保证最小尺寸
            var clamped = WindowResizeHelper.ClampNormalBounds(new Rectangle(-5000, -5000, 300, 200), hd, minHd);
            var clampOk = hd.Contains(clamped) && clamped.Width >= minHd.Width && clamped.Height >= minHd.Height;
            Check("窗口可自由调整：屏幕工作区适配尺寸、最小尺寸不超屏、四边/四角缩放命中",
                hdOk && scaledOk && corner == 17 && left == 10 && top == 12 &&
                inside == 0 && clampOk,
                "1920×1040 还原=" + normalHd.Width + "×" + normalHd.Height + "@" + normalHd.X + "," + normalHd.Y +
                " 最小=" + minHd.Width + "×" + minHd.Height +
                "；1280×680 还原=" + normalScaled.Width + "×" + normalScaled.Height +
                " 最小=" + minScaled.Width + "×" + minScaled.Height +
                "；命中 右下=" + corner + " 左=" + left + " 上=" + top + " 内部=" + inside);
        }

        private static void RunMesWorkflowTests(AppServices services, long recipeId)
        {
            var settings = services.Settings;
            var scan = services.Scan;
            var engine = services.Engine;
            settings.Set("AutoDemo", "false");
            settings.Set("CabinetCount", "2");
            settings.Set("SlotRows", "2");
            settings.Set("SlotCols", "2");
            engine.ReloadLayout();
            for (var i = 0; i < engine.ChannelCount; i++) engine.ResetChannel(i);
            settings.Set("MesMode", "Simulated");
            settings.Set("MesBaseUrl", "http://127.0.0.1:8080");
            settings.Set("MesCheckOnScan", "true");
            settings.Set("MesCheckOnStart", "false");
            settings.Set("MesFetchWorkOrder", "true");
            settings.Set("MesAutoUpload", "true");
            settings.Set("MesPassStation", "true");
            settings.Set("MesUploadFile", "true");
            settings.Set("MesCheckPrevious", "true");
            settings.Set("MesCheckUser", "false");
            settings.Set("MesBlockOnError", "false");
            services.Mes.ClearLog();

            // 13.1 扫码上料即校验（CheckSn + 前工序），返回并写入工单；启动已扫码产品沿用结果不重复校验
            scan.SetMode(ScanMode.Single);
            string msg;
            var p1 = scan.ScanPosition("A-01", "admin", out msg);
            var prod = scan.ScanProduct("MES_CHK_0001", "admin", out msg);
            var ch0 = engine.GetChannelDetail(0).Channel;
            var scanCheck = services.Mes.CallLog.Any(x => x.Stage == "扫码校验" && x.Action == "CheckSn" && x.Success);
            var scanPrev = services.Mes.CallLog.Any(x => x.Stage == "扫码校验" && x.Action == "CheckPreviousProcess" && x.Success);
            var workOrder = ch0.WorkOrder ?? string.Empty;
            var logCountBeforeStart = services.Mes.CallLog.Count;
            var started = engine.StartChannel(0, null, recipeId, "admin");
            var firstNewEntries = new List<MesCallEntry>();
            var logNow = services.Mes.CallLog;
            var delta = logNow.Count - logCountBeforeStart;
            for (var i = 0; i < delta && i < logNow.Count; i++) firstNewEntries.Add(logNow[i]);
            var reused = started && !firstNewEntries.Exists(x => x.Stage == "启动校验" && x.Action == "CheckSn");
            Check("MES 扫码校验：上料前 CheckSn+前工序并写入工单，启动沿用结果",
                p1 && prod && scanCheck && scanPrev && workOrder.Length > 0 && reused,
                "工单=" + workOrder + "，扫码调用=" + (scanCheck ? "有" : "无") + "，启动重复校验=" + (reused ? "无" : "有"));

            // 13.2 测试完成：上传测试数据 → 过站 → 上传数据文件（优先 CSV）
            var maxTicks = 80;
            for (var i = 0; i < maxTicks; i++)
            {
                engine.TickOnce();
                var st = engine.GetChannelDetail(0).Channel.State;
                if (st == ChannelState.Pass || st == ChannelState.Fail || st == ChannelState.Fault) break;
            }
            var logs = services.Mes.CallLog;
            var upData = logs.Any(x => x.Stage == "完成上传" && x.Action == "UploadTestData" && x.Success);
            var passSt = logs.Any(x => x.Stage == "完成上传" && x.Action == "CompletePassStation" && x.Success);
            var upFile = logs.Any(x => x.Stage == "完成上传" && x.Action == "UploadFile" && x.Success);
            var rec = services.Reports.Query(DateTime.Today, DateTime.Today, "MES_CHK_0001", null).FirstOrDefault();
            Check("MES 测试完成：上传测试数据、过站确认、上传数据文件",
                upData && passSt && upFile && rec != null && (rec.Remark ?? string.Empty).Contains("MES已上传"),
                "上传数据=" + upData + "，过站=" + passSt + "，上传文件=" + upFile + "，备注=" + (rec == null ? "无记录" : rec.Remark));

            // 13.3 触发逻辑说明（界面摘要与记录窗口共用）
            var flow = services.Mes.DescribeFlow();
            var flowOk = flow.Contains("扫码上料") && flow.Contains("启动测试") && flow.Contains("测试完成") && flow.Contains("失败策略");
            var disabledFlow = MesService.DescribeFlow(false, true, false, true, false, true, true, true, true, false);
            Check("MES 触发逻辑说明：扫码/启动/完成/失败策略与未启用提示",
                flowOk && disabledFlow.Contains("MES 未启用"),
                flowOk ? flow.Replace("\n", " | ") : "说明缺少阶段关键字");

            // 13.4 通讯异常策略：阻断模式拦截扫码，放行模式允许上料
            engine.ResetChannel(0);
            scan.ResetPending();
            settings.Set("MesMode", "Rest");
            settings.Set("MesBaseUrl", "http://127.0.0.1:1");
            settings.Set("MesBlockOnError", "true");
            var p2 = scan.ScanPosition("A-02", "admin", out msg);
            var strictBlocked = !scan.ScanProduct("MES_NET_0001", "admin", out msg);
            var blockedMsg = msg;
            var stillIdle = engine.GetChannelDetail(1).Channel.State == ChannelState.Idle;
            settings.Set("MesBlockOnError", "false");
            var lenientOk = scan.ScanProduct("MES_NET_0001", "admin", out msg);
            var nowReady = engine.GetChannelDetail(1).Channel.State == ChannelState.Ready;
            settings.Set("MesMode", "Simulated");
            settings.Set("MesBaseUrl", "http://127.0.0.1:8080");
            settings.Set("MesBlockOnError", "false");
            engine.ResetChannel(1);
            scan.ResetPending();
            Check("MES 通讯异常策略：阻断模式拦截、放行模式继续上料",
                p2 && strictBlocked && stillIdle && lenientOk && nowReady,
                "阻断=" + strictBlocked + (blockedMsg.Length > 0 ? "（" + blockedMsg + "）" : string.Empty) + "，放行上料=" + lenientOk);
        }

        private static void RunCsvDataTests(AppServices services, long recipeId)
        {
            var settings = services.Settings;
            settings.Set("AutoDemo", "false");
            settings.Set("CabinetCount", "2");
            settings.Set("SlotRows", "2");
            settings.Set("SlotCols", "2");
            services.Engine.ReloadLayout();
            for (var i = 0; i < services.Engine.ChannelCount; i++) services.Engine.ResetChannel(i);

            // 12.1 产品数据 CSV 采集：目录、表头（固定列 + CAN 回读信号列）、多行数值
            settings.Set("CsvDirectory", "selftest_csv");
            settings.Set("CsvSampleIntervalMs", "100");
            services.Engine.ReloadCsvSampling();
            var dir1 = settings.CsvDirectory;
            var started = services.Engine.StartChannel(0, "CSV0001", recipeId, "admin");
            for (var i = 0; i < 3; i++) services.Engine.TickOnce();
            var wrote1 = services.Engine.SampleProductDataNow();
            Thread.Sleep(130);
            services.Engine.TickOnce();
            var wrote2 = services.Engine.SampleProductDataNow();
            var files1 = Directory.Exists(dir1) ? Directory.GetFiles(dir1, "*.csv") : new string[0];
            CsvDocument doc = files1.Length > 0 ? CsvReader.Read(files1[0]) : new CsvDocument();
            var colTime = doc.Headers.IndexOf("采集时间");
            var colChannel = doc.Headers.IndexOf("通道");
            var colSn = doc.Headers.IndexOf("条码");
            var colTemp = doc.Headers.IndexOf("实测温度(℃)");
            var colVolt = doc.Headers.IndexOf("电池电压(V)");
            var headerOk = colTime >= 0 && colChannel >= 0 && colSn >= 0 && colTemp >= 0 && colVolt >= 0;
            var rowsOk = doc.Rows.Count >= 2 && doc.Rows.All(r => r.Length == doc.Headers.Count
                && colChannel < r.Length && r[colChannel] == "A1"
                && colSn < r.Length && r[colSn] == "CSV0001");
            double tmpVal, voltVal;
            var row0 = doc.Rows.Count > 0 ? doc.Rows[0] : new string[0];
            var valuesOk = doc.Rows.Count > 0 && colTemp < row0.Length && colVolt < row0.Length
                && double.TryParse(row0[colTemp], NumberStyles.Float, CultureInfo.InvariantCulture, out tmpVal)
                && double.TryParse(row0[colVolt], NumberStyles.Float, CultureInfo.InvariantCulture, out voltVal)
                && tmpVal > 0 && voltVal > 0;
            Check("产品数据 CSV：运行通道自动采集（固定列 + CAN 回读列，多行数值）",
                started && wrote1 >= 1 && wrote2 >= 1 && files1.Length == 1 && headerOk && rowsOk && valuesOk,
                "目录=" + dir1 + "，文件=" + files1.Length + "，行数=" + doc.Rows.Count + "，列数=" + doc.Headers.Count
                + "，CAN列=" + (colVolt >= 0 ? "有" : "无") + "，采样=" + wrote1 + "/" + wrote2);

            // 12.2 CSV 保存路径可配：改为相对目录 selftest_csv_alt 后，新测试文件写入新目录
            settings.Set("CsvDirectory", "selftest_csv_alt");
            var dir2 = settings.CsvDirectory;
            services.Engine.ResetChannel(0);
            var started2 = services.Engine.StartChannel(1, "CSV0002", recipeId, "admin");
            services.Engine.TickOnce();
            services.Engine.TickOnce();
            services.Engine.SampleProductDataNow();
            var files2 = Directory.Exists(dir2) ? Directory.GetFiles(dir2, "*.csv") : new string[0];
            var altDoc = files2.Length > 0 ? CsvReader.Read(files2[0]) : new CsvDocument();
            var altOk = dir2 != dir1 && files2.Length == 1 && Path.GetFileName(files2[0]).IndexOf("CSV0002", StringComparison.OrdinalIgnoreCase) >= 0
                        && altDoc.Headers.Count > 0 && altDoc.Rows.Count >= 1
                        && altDoc.Rows.Any(r => r.Length > 6 && r[6] == "老化中");
            Check("CSV 路径可配：修改保存目录后新文件写入新目录", started2 && altOk,
                "目录1=" + dir1 + "，目录2=" + dir2 + "，新目录文件=" + files2.Length
                + (files2.Length > 0 ? "，文件=" + Path.GetFileName(files2[0]) + "，行=" + altDoc.Rows.Count : string.Empty));

            // 12.3 生命周期与解析：停止后文件句柄释放可独占读取；CSV 解析支持引号/逗号转义；采样间隔限制 100~60000ms
            services.Engine.ResetChannel(1);
            var closedOk = false;
            if (files2.Length > 0)
            {
                try
                {
                    using (var fs = new FileStream(files2[0], FileMode.Open, FileAccess.ReadWrite, FileShare.None)) closedOk = true;
                }
                catch { closedOk = false; }
            }
            var quoted = CsvReader.Parse("a,b,c\r\n1,\"x,y\",\"he said \"\"hi\"\"\"\r\n");
            var quoteOk = quoted.Headers.Count == 3 && quoted.Rows.Count == 1
                          && quoted.Rows[0][1] == "x,y" && quoted.Rows[0][2] == "he said \"hi\"";
            settings.Set("CsvSampleIntervalMs", "10");
            var minClamp = settings.CsvSampleIntervalMs == 100;
            settings.Set("CsvSampleIntervalMs", "99999");
            var maxClamp = settings.CsvSampleIntervalMs == 60000;
            settings.Set("CsvSampleIntervalMs", "1000");
            settings.Set("CsvDirectory", string.Empty);
            var defaultDirOk = string.Equals(settings.CsvDirectory, AppPaths.DefaultCsvDir, StringComparison.OrdinalIgnoreCase);
            Check("CSV 文件关闭/解析/采样间隔限制", closedOk && quoteOk && minClamp && maxClamp && defaultDirOk,
                "关闭=" + closedOk + "，转义=" + quoteOk + "，间隔限幅=" + minClamp + "/" + maxClamp + "，默认目录=" + defaultDirOk);
        }

        private static void RunScanAndDetailTests(AppServices services, long recipeId)
        {
            var settings = services.Settings;
            settings.Set("AutoDemo", "false");
            settings.Set("CabinetCount", "2");
            settings.Set("SlotRows", "2");
            settings.Set("SlotCols", "2");
            services.Engine.ReloadLayout();
            for (var i = 0; i < services.Engine.ChannelCount; i++) services.Engine.ResetChannel(i);

            // 位置码解析：顺序位号 / 行列写法 / 越界拒绝
            SlotPosition pos;
            string err;
            var parserOk = SlotCodeParser.TryParse("A-01", 2, 2, 2, out pos, out err) && pos.ChannelIndex == 0
                           && SlotCodeParser.TryParse("A01", 2, 2, 2, out pos, out err) && pos.ChannelIndex == 0
                           && SlotCodeParser.TryParse("A101", 2, 2, 2, out pos, out err) && pos.ChannelIndex == 0 && pos.Row == 0 && pos.Col == 0
                           && SlotCodeParser.TryParse("A102", 2, 2, 2, out pos, out err) && pos.ChannelIndex == 1 && pos.Row == 0 && pos.Col == 1
                           && SlotCodeParser.TryParse("A201", 2, 2, 2, out pos, out err) && pos.ChannelIndex == 2 && pos.Row == 1 && pos.Col == 0
                           && SlotCodeParser.TryParse("b-02", 2, 2, 2, out pos, out err) && pos.ChannelIndex == 5
                           && !SlotCodeParser.TryParse("Z-01", 2, 2, 2, out pos, out err)
                           && !SlotCodeParser.TryParse("A-09", 2, 2, 2, out pos, out err);
            Check("位置码解析（A-01/A01/A101/A102/A201/B-02，越界拒绝）", parserOk);

            // 按位上料：位置码 → 产品码；重复条码 / 已占用位置拦截
            var scan = services.Scan;
            scan.SetMode(ScanMode.Single);
            string msg;
            var p1 = scan.ScanPosition("A-02", "admin", out msg);
            var waitingReady = scan.WaitingForProduct && scan.PendingIndex == 1;
            var s1 = scan.ScanProduct("SCAN0001", "admin", out msg);
            ChannelState st;
            string sn, name;
            services.Engine.TryGetSlot(1, out st, out sn, out name);
            var loadedSingle = p1 && waitingReady && s1 && st == ChannelState.Ready && sn == "SCAN0001" && !scan.WaitingForProduct;
            var p2 = scan.ScanPosition("A-03", "admin", out msg);
            var dup = scan.ScanProduct("SCAN0001", "admin", out msg);
            var dupMsg = msg;
            services.Engine.TryGetSlot(2, out st, out sn, out name);
            var dupBlocked = p2 && !dup && st == ChannelState.Idle;
            var occupiedReject = !scan.ScanPosition("A-02", "admin", out msg);
            var s2 = scan.ScanProduct("SCAN0002", "admin", out msg);
            services.Engine.TryGetSlot(2, out st, out sn, out name);
            Check("按位上料：位置码+产品码落到指定位置，重复/已占用拦截",
                loadedSingle && dupBlocked && occupiedReject && s2 && st == ChannelState.Ready && sn == "SCAN0002",
                dupBlocked ? dupMsg : "按位上料流程异常");

            // 已上料产品可直接启动，使用扫码条码；详情包含基本数据/曲线/步骤
            scan.ResetPending();
            var started = services.Engine.StartChannel(1, null, recipeId, "admin");
            var bootTick = services.Engine.CurrentSnapshot().Channels[1];
            var startingSeen = bootTick != null && bootTick.PowerStarting && bootTick.StateText == "正在启动" && bootTick.ElapsedSeconds == 0;
            for (var i = 0; i < 6; i++) services.Engine.TickOnce();
            var detail = services.Engine.GetChannelDetail(1);
            var detailOk = started && detail != null && detail.Channel != null && detail.Channel.Sn == "SCAN0001"
                           && detail.Channel.State == ChannelState.Running && detail.Points.Count >= 4
                           && detail.Steps.Count == 2 && detail.HardLimit > detail.UpperLimit
                           && Math.Abs(detail.UpperLimit - 60.0) < 0.01 && Math.Abs(detail.HardLimit - 65.0) < 0.01
                           && detail.PositionCode == "A-02" && detail.StartTime.HasValue;
            Check("产品详情数据：基本数据+温度曲线+工艺步骤", detailOk,
                detail == null ? "无详情" : "SN=" + detail.Channel.Sn + "，采样=" + detail.Points.Count + "，步骤=" + detail.Steps.Count + "，上限=" + detail.UpperLimit + "，硬限=" + detail.HardLimit);
            var canDetail = services.Engine.GetChannelDetail(1);
            var canDevices = services.DeviceManager.DevicesOf(DeviceCategory.CanBus);
            var canOk = canDetail != null && canDetail.CanSignals != null && canDetail.CanSignals.Count >= 4
                        && canDetail.CanSignals.Any(x => x.Name == "电池电压") && !string.IsNullOrEmpty(canDetail.CanStatusText);
            Check("CAN 回读数据：产品详情包含 CAN 信号（仿真/适配器）", canOk && canDevices.Count >= 1 && startingSeen,
                canDetail == null ? "无详情" : "信号=" + (canDetail.CanSignals == null ? 0 : canDetail.CanSignals.Count) + "，CAN=" + canDetail.CanStatusText + "，启动提示=" + (startingSeen ? "正在启动" : "未出现"));

            EngineSnapshot last = null;
            services.Engine.SnapshotUpdated += delegate(object s, EngineSnapshot e) { last = e; };
            for (var i = 0; i < 80; i++)
            {
                services.Engine.TickOnce();
                if (last != null && last.Channels.Count > 1 && last.Channels[1].State != ChannelState.Running) break;
            }
            var rec = services.Reports.Query(DateTime.Today, DateTime.Today, "SCAN0001", null).FirstOrDefault(r => r.Sn == "SCAN0001");
            var detailAfter = services.Engine.GetChannelDetail(1);
            Check("扫码产品启动完成：按扫码条码判定并落库", rec != null && rec.Result == TestResult.Pass && detailAfter != null
                && detailAfter.Channel.State == ChannelState.Pass && detailAfter.Steps.Count == 2 && detailAfter.Steps[0].Status == "已完成" && detailAfter.Steps[1].Status == "已完成",
                rec == null ? "未找到记录" : "结果=" + DisplayNames.Of(rec.Result) + "，步骤=" + detailAfter.Steps[0].Status + "/" + detailAfter.Steps[1].Status);

            // 连续顺延：先扫位置码，连续扫产品码；起始位占用自动顺延；填满当前库位后停止且不跨库位
            for (var i = 0; i < services.Engine.ChannelCount; i++) services.Engine.ResetChannel(i);
            scan.SetMode(ScanMode.Sequential);
            var preLoaded = services.Engine.LoadProduct(0, "PRE0001", "admin", out err);
            var seqPos = scan.ScanPosition("A-01", "admin", out msg) && scan.PendingIndex == 1;
            var seq1 = scan.ScanProduct("SEQ0001", "admin", out msg);
            var next1 = scan.PendingIndex == 2;
            var seq2 = scan.ScanProduct("SEQ0002", "admin", out msg);
            var next2 = scan.PendingIndex == 3;
            var seq3 = scan.ScanProduct("SEQ0003", "admin", out msg);
            var fullMsg = msg ?? string.Empty;
            var fullStop = !scan.WaitingForProduct && scan.PendingIndex == -1;
            var seq4 = scan.ScanProduct("SEQ0004", "admin", out msg);
            services.Engine.TryGetSlot(1, out st, out sn, out name);
            var sn1 = sn;
            services.Engine.TryGetSlot(2, out st, out sn, out name);
            var sn2 = sn;
            services.Engine.TryGetSlot(3, out st, out sn, out name);
            var sn3 = sn;
            var bIdle = true;
            for (var i = 4; i < 8; i++)
            {
                services.Engine.TryGetSlot(i, out st, out sn, out name);
                if (st != ChannelState.Idle) bIdle = false;
            }
            Check("连续顺延：自动跳过已占用位，填满当前库位后停止且不跨库位",
                preLoaded && seqPos && seq1 && next1 && seq2 && next2 && seq3 && fullStop && !seq4
                && sn1 == "SEQ0001" && sn2 == "SEQ0002" && sn3 == "SEQ0003" && bIdle && fullMsg.Contains("已满"),
                "A2=" + sn1 + "，A3=" + sn2 + "，A4=" + sn3 + "；提示=" + fullMsg);

            // 下料：已上料未启动的产品可移除并恢复空闲
            services.Engine.ResetChannel(0);
            var unloadLoaded = services.Engine.LoadProduct(0, "UNLOAD01", "admin", out err);
            var unloadOk = services.Engine.UnloadProduct(0, out err);
            services.Engine.TryGetSlot(0, out st, out sn, out name);
            Check("下料：已上料产品移除后位置恢复空闲", unloadLoaded && unloadOk && st == ChannelState.Idle && string.IsNullOrEmpty(sn));

            for (var i = 0; i < services.Engine.ChannelCount; i++) services.Engine.ResetChannel(i);
            scan.ResetPending();

            // 上电启动：正在启动阶段不计时，上电到位后才开始计时
            var upStarted = services.Engine.StartChannel(0, "BOOT0001", recipeId, "admin");
            var bootSnap = services.Engine.CurrentSnapshot().Channels[0];
            var bootStarting = upStarted && bootSnap != null && bootSnap.State == ChannelState.Running && bootSnap.PowerStarting
                               && bootSnap.StateText == "正在启动" && bootSnap.ElapsedSeconds == 0;
            for (var i = 0; i < 4; i++) services.Engine.TickOnce();
            var bootAfter = services.Engine.CurrentSnapshot().Channels[0];
            var bootDetail = services.Engine.GetChannelDetail(0);
            var bootDone = bootAfter != null && bootAfter.State == ChannelState.Running && !bootAfter.PowerStarting
                           && bootAfter.ElapsedSeconds >= 1 && bootDetail != null && bootDetail.StartTime.HasValue;
            Check("上电启动：正在启动阶段不计时，上电到位后开始计时", bootStarting && bootDone,
                "开始=" + (bootSnap == null ? "-" : bootSnap.StateText + "，秒=" + bootSnap.ElapsedSeconds) +
                "；到位后=" + (bootAfter == null ? "-" : bootAfter.StateText + "，秒=" + bootAfter.ElapsedSeconds));
            services.Engine.ResetChannel(0);

            // 库位一键启动：只启动当前库位所有有条码（已上料）通道
            string loadErr;
            var l0 = services.Engine.LoadProduct(0, "CAB0001", "admin", out loadErr);
            var l1 = services.Engine.LoadProduct(1, "CAB0002", "admin", out loadErr);
            int cabStarted;
            string cabErr;
            var cabOk = services.Engine.StartCabinet(0, recipeId, "admin", out cabStarted, out cabErr);
            ChannelState cabSt0, cabSt2;
            string cabSn0, cabSn2, cabNm0, cabNm2;
            services.Engine.TryGetSlot(0, out cabSt0, out cabSn0, out cabNm0);
            services.Engine.TryGetSlot(2, out cabSt2, out cabSn2, out cabNm2);
            var cabTest = l0 && l1 && cabOk && cabStarted == 2 && cabSt0 == ChannelState.Running && cabSt2 == ChannelState.Idle && string.IsNullOrEmpty(cabSn2);
            Check("库位启动：一键启动当前库位所有有条码通道（空闲位不启动）", cabTest,
                "已启动=" + cabStarted + "；A1=" + cabSt0 + "/" + cabSn0 + "，A3=" + cabSt2 + "/" + cabSn2 + (string.IsNullOrEmpty(cabErr) ? string.Empty : "；" + cabErr));
            for (var i = 0; i < services.Engine.ChannelCount; i++) services.Engine.ResetChannel(i);

            // CAN 仿真设备信号生成（真实卡未接入时的回退数据）
            var canCfg = new DeviceConfig
            {
                Id = 9101,
                Name = "CAN 自检（仿真）",
                Category = DeviceCategory.CanBus,
                DriverType = "CanSim",
                Address = "virtual",
                Enabled = true,
                Simulated = true,
                Parameters = "{}"
            };
            var canDev = DeviceDriverRegistry.Create(canCfg);
            canDev.Open();
            var canBus = canDev as CanBusDevice;
            var sigs = canBus == null ? new List<CanSignalValue>() : new List<CanSignalValue>(canBus.GetChannelSignals("A1", 0, 25));
            var canSimOk = canDev.State == DeviceState.Idle && sigs.Count >= 4 && sigs.Any(x => x.Name == "电池电压");
            string canMsg;
            var canReadCmd = canDev.Execute("READBACK", null, out canMsg);
            Check("CAN 设备驱动（仿真）：通道信号回读与指令", canSimOk && canReadCmd,
                "状态=" + DisplayNames.Of(canDev.State) + "，信号=" + sigs.Count + "，回读=" + canMsg);
            canDev.Close();

            // ZLG zlgcan.dll 运行库随程序发布（zlgcan.dll + kerneldlls 位于程序目录，供 CanZlgCanFd 驱动加载）
            var runDir = AppDomain.CurrentDomain.BaseDirectory;
            var zlgDll = Path.Combine(runDir, "zlgcan.dll");
            var kernelDir = Path.Combine(runDir, "kerneldlls");
            var zlgOk = File.Exists(zlgDll) && Directory.Exists(kernelDir)
                        && File.Exists(Path.Combine(kernelDir, "USBCANFD.dll"))
                        && File.Exists(Path.Combine(kernelDir, "usbcan.dll"))
                        && File.Exists(Path.Combine(kernelDir, "devices_property", "can.xml"));
            Check("ZLG CAN 运行库：程序目录带 zlgcan.dll + kerneldlls（与 exe 同级）", zlgOk,
                "目录=" + runDir + "，zlgcan=" + (File.Exists(zlgDll) ? "存在" : "缺失") +
                "，kerneldlls=" + (Directory.Exists(kernelDir) ? "存在" : "缺失"));

            // 中英文切换：登录/运行日志/弹窗/扫码关键文本在英文模式下不再残留中文
            var langBackup = Localization.Language;
            Localization.Language = "en";
            var enSamples = new[]
            {
                Localization.T("用户登录"),
                Localization.Tr("通道 C01 完成: SN1 判定不良（产品未点亮（未收到点亮成功应答）），记录已保存。"),
                Localization.Tr("最近扫码：\n17:35:35  上料成功 → 库位 B 第 2 行第 1 列（B3）"),
                Localization.Tr("确认启动库位 A 的老化测试？\n\n待启动通道：2 个\n使用配方：R\n\n启动后通道将上电并按配方开始计时，温度/电压/电流越限或通讯失败将判为不良。"),
                Localization.Tr("[MES][自动校验] CheckPreviousProcess SN -> 成功：前工序通过"),
                Localization.Tr("设备「Chamber1」已保存并重新加载驱动（当前状态：待机）。")
            };
            var enOk = enSamples[0] == "User Login";
            foreach (var sample in enSamples)
            {
                foreach (var ch in sample)
                {
                    if (ch >= 0x4e00 && ch <= 0x9fff) { enOk = false; break; }
                }
            }
            Localization.Language = langBackup;
            Check("中英文切换：登录/运行日志/弹窗/扫码文本英文模式无中文残留", enOk, "样本=" + enSamples.Length + "，结果=" + string.Join(" | ", enSamples).Substring(0, Math.Min(120, string.Join(" | ", enSamples).Length)));
        }

        private static void RunModbusLoopbackTest()
        {
            using (var slave = new FakeModbusSlave())
            {
                slave.Start();
                // 温箱：输入寄存器 0 为温度×10（初值 652 → 65.2℃），保持寄存器 10 为目标温度×10（初值 650 → 65.0℃）
                var cfg = new DeviceConfig
                {
                    Id = 9001,
                    Name = "回环温箱",
                    Category = DeviceCategory.TemperatureChamber,
                    DriverType = "ModbusTcp",
                    Address = "127.0.0.1:" + slave.Port,
                    Enabled = true,
                    Parameters = "{\"unitId\":1,\"timeoutMs\":500,\"tempReg\":0,\"tempScale\":0.1,\"targetTempReg\":10,\"targetTempScale\":0.1}"
                };
                var device = DeviceDriverRegistry.Create(cfg);
                device.Open();
                var openOk = device.State == DeviceState.Idle;
                device.Poll(DateTime.Now);
                var metrics = device.GetMetrics().ToDictionary(m => m.Name, m => m.Value);
                string tempVal, targetVal;
                metrics.TryGetValue("温度", out tempVal);
                metrics.TryGetValue("设定温度", out targetVal);
                Check("Modbus TCP 驱动连接与寄存器采集", openOk && tempVal == "65.2" && targetVal == "65.0",
                    "状态=" + DisplayNames.Of(device.State) + "，温度=" + tempVal + "，设定温度=" + targetVal);

                string message;
                var writeOk = device.Execute("SETTEMP", "70.5", out message);
                var regValue = slave.HoldingRegisters[10];
                device.Poll(DateTime.Now);
                metrics = device.GetMetrics().ToDictionary(m => m.Name, m => m.Value);
                metrics.TryGetValue("设定温度", out targetVal);
                Check("Modbus TCP 指令下发写保持寄存器（SETTEMP→70.5℃）", writeOk && regValue == 705 && targetVal == "70.5",
                    "寄存器值=" + regValue + "，回读=" + targetVal + "，响应=" + message);

                // 电子负载：线圈 0 拉载开关
                var loadCfg = new DeviceConfig
                {
                    Id = 9002,
                    Name = "回环负载",
                    Category = DeviceCategory.ElectronicLoad,
                    DriverType = "ModbusTcp",
                    Address = "127.0.0.1:" + slave.Port,
                    Enabled = true,
                    Parameters = "{\"unitId\":1,\"timeoutMs\":500,\"voltageReg\":0,\"voltageScale\":0.01,\"currentReg\":1,\"currentScale\":0.01,\"loadCoil\":0}"
                };
                var load = DeviceDriverRegistry.Create(loadCfg);
                load.Open();
                var loadOff = load.Execute("OFF", null, out message);
                var coilAfterOff = slave.Coils[0];
                var loadOn = load.Execute("ON", null, out message);
                var coilAfterOn = slave.Coils[0];
                Check("Modbus TCP 线圈控制（电子负载 ON/OFF）", loadOff && !coilAfterOff && loadOn && coilAfterOn);
                load.Close();

                // 异常路径：连接不存在的端口应进入故障状态且不抛异常
                var badCfg = new DeviceConfig
                {
                    Id = 9003,
                    Name = "不可达设备",
                    Category = DeviceCategory.TemperatureChamber,
                    DriverType = "ModbusTcp",
                    Address = "127.0.0.1:" + slave.Port + "1",
                    Enabled = true,
                    Parameters = "{\"timeoutMs\":150}"
                };
                var badDevice = DeviceDriverRegistry.Create(badCfg);
                badDevice.Open();
                Check("Modbus TCP 连接失败安全降级为故障状态", badDevice.State == DeviceState.Fault, "状态=" + DisplayNames.Of(badDevice.State));

                device.Close();
            }
        }
    }

    /// <summary>自检用最小 Modbus TCP 从站：支持 FC01/02/03/04/05/06。</summary>
    internal class FakeModbusSlave : IDisposable
    {
        private readonly TcpListener _listener;
        private Thread _thread;
        private volatile bool _running;
        public ushort[] HoldingRegisters = new ushort[200];
        public ushort[] InputRegisters = new ushort[200];
        public bool[] Coils = new bool[128];
        public int Port { get; private set; }

        public FakeModbusSlave()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            InputRegisters[0] = 652;   // 65.2℃
            HoldingRegisters[10] = 650; // 65.0℃ 目标
            HoldingRegisters[0] = 2400; // 24.00V
            HoldingRegisters[1] = 200;  // 2.00A
            Coils[0] = true;
        }

        public void Start()
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _running = true;
            _thread = new Thread(AcceptLoop) { IsBackground = true };
            _thread.Start();
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client;
                try { client = _listener.AcceptTcpClient(); }
                catch { break; }
                ThreadPool.QueueUserWorkItem(_ => Handle(client));
            }
        }

        private void Handle(TcpClient client)
        {
            try
            {
                using (client)
                using (var stream = client.GetStream())
                {
                    client.ReceiveTimeout = 3000;
                    while (_running)
                    {
                        var header = ReadExact(stream, 7);
                        if (header == null) break;
                        var length = (header[4] << 8) | header[5];
                        if (length < 2) break;
                        var pdu = ReadExact(stream, length - 1);
                        if (pdu == null) break;
                        var response = Process(pdu);
                        var resp = new byte[7 + response.Length];
                        resp[0] = header[0];
                        resp[1] = header[1];
                        resp[4] = (byte)((response.Length + 1) >> 8);
                        resp[5] = (byte)((response.Length + 1) & 0xFF);
                        resp[6] = header[6];
                        Buffer.BlockCopy(response, 0, resp, 7, response.Length);
                        stream.Write(resp, 0, resp.Length);
                        stream.Flush();
                    }
                }
            }
            catch { }
        }

        private static byte[] ReadExact(NetworkStream stream, int count)
        {
            var buffer = new byte[count];
            var offset = 0;
            while (offset < count)
            {
                var read = stream.Read(buffer, offset, count - offset);
                if (read <= 0) return null;
                offset += read;
            }
            return buffer;
        }

        private byte[] Process(byte[] pdu)
        {
            var function = pdu[0];
            var address = (pdu[1] << 8) | pdu[2];
            var value = (pdu[3] << 8) | pdu[4];
            switch (function)
            {
                case 0x03:
                case 0x04:
                {
                    var count = value;
                    var data = new byte[2 + count * 2];
                    data[0] = function;
                    data[1] = (byte)(count * 2);
                    var table = function == 0x03 ? HoldingRegisters : InputRegisters;
                    for (var i = 0; i < count; i++)
                    {
                        var v = address + i < table.Length ? table[address + i] : (ushort)0;
                        data[2 + i * 2] = (byte)(v >> 8);
                        data[3 + i * 2] = (byte)(v & 0xFF);
                    }
                    return data;
                }
                case 0x01:
                case 0x02:
                {
                    var count = value;
                    var byteCount = (count + 7) / 8;
                    var data = new byte[2 + byteCount];
                    data[0] = function;
                    data[1] = (byte)byteCount;
                    for (var i = 0; i < count; i++)
                    {
                        if (address + i < Coils.Length && Coils[address + i]) data[2 + i / 8] |= (byte)(1 << (i % 8));
                    }
                    return data;
                }
                case 0x05:
                {
                    if (address < Coils.Length) Coils[address] = value == 0xFF00;
                    return new byte[] { function, pdu[1], pdu[2], pdu[3], pdu[4] };
                }
                case 0x06:
                {
                    if (address < HoldingRegisters.Length) HoldingRegisters[address] = (ushort)value;
                    return new byte[] { function, pdu[1], pdu[2], pdu[3], pdu[4] };
                }
                default:
                    return new byte[] { (byte)(function | 0x80), 0x01 };
            }
        }

        public void Dispose()
        {
            _running = false;
            try { _listener.Stop(); } catch { }
        }
    }
}
