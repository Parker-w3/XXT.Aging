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
