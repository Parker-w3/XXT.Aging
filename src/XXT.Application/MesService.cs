using System;
using System.Collections.Generic;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.Mes;

namespace XXT.Application
{
    /// <summary>单次 MES 交互记录（界面展示与排错用）。</summary>
    public class MesCallEntry
    {
        public DateTime Time { get; set; }
        public string Stage { get; set; }
        public string Action { get; set; }
        public string Target { get; set; }
        public bool Success { get; set; }
        public string Message { get; set; }
        public string TimeText { get { return Time.ToString("HH:mm:ss"); } }
        public string ResultText { get { return Success ? "成功" : "失败"; } }
    }

    /// <summary>
    /// MES 对接服务：根据系统参数中的模式创建对应协议客户端。
    /// 统一在客户端外包装调用记录：每一次 CheckSn/前工序/人员资质/工单/上传/过站等调用都会记录阶段、对象、结果与说明，
    /// 便于界面查看当前 MES 触发逻辑与现场排查。
    /// </summary>
    public class MesService
    {
        private readonly SettingsService _settings;
        private readonly object _logLock = new object();
        private readonly List<MesCallEntry> _log = new List<MesCallEntry>();

        public MesService(SettingsService settings)
        {
            _settings = settings;
        }

        public SettingsService Settings { get { return _settings; } }

        /// <summary>MES 交互记录变化事件（后台线程也可能触发，界面需自行切回 UI 线程）。</summary>
        public event EventHandler LogChanged;

        /// <summary>最近 MES 交互记录（最新在前，最多保留 300 条）。</summary>
        public IList<MesCallEntry> CallLog
        {
            get { lock (_logLock) { return _log.ToArray(); } }
        }

        public void ClearLog()
        {
            lock (_logLock) { _log.Clear(); }
            RaiseLogChanged();
        }

        public void Record(string stage, string action, string target, bool success, string message)
        {
            var entry = new MesCallEntry
            {
                Time = DateTime.Now,
                Stage = string.IsNullOrEmpty(stage) ? "MES" : stage,
                Action = action ?? string.Empty,
                Target = target ?? string.Empty,
                Success = success,
                Message = message ?? string.Empty
            };
            lock (_logLock)
            {
                _log.Insert(0, entry);
                while (_log.Count > 300) _log.RemoveAt(_log.Count - 1);
            }
            var text = "[MES][" + entry.Stage + "] " + entry.Action +
                       (entry.Target.Length > 0 ? " " + entry.Target : string.Empty) +
                       " -> " + (success ? "成功" : "失败") +
                       (entry.Message.Length > 0 ? "：" + entry.Message : string.Empty);
            try
            {
                if (success) Logger.Info(text); else Logger.Warn(text);
            }
            catch { }
            RaiseLogChanged();
        }

        private void RaiseLogChanged()
        {
            var handler = LogChanged;
            if (handler == null) return;
            try { handler(this, EventArgs.Empty); } catch { }
        }

        public IMesClient CreateClient()
        {
            return new LoggingMesClient(MesClientFactory.Create(_settings.MesMode), this);
        }

        public MesContext CreateContext(string userName = null, string stage = null)
        {
            return _settings.BuildMesContext(userName, stage);
        }

        public bool TestConnection(out string message)
        {
            var client = CreateClient();
            string error;
            var ok = false;
            try
            {
                ok = client.TestConnection(CreateContext(null, "连接测试"), out error);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            message = ok ? "[" + client.Name + "] 连接成功" : "[" + client.Name + "] 连接失败: " + (error ?? "未知错误");
            Logger.Info("MES 连接测试: " + message);
            return ok;
        }

        /// <summary>按当前系统设置生成 MES 触发逻辑说明（系统设置页与 MES 交互记录窗口共用）。</summary>
        public string DescribeFlow()
        {
            return DescribeFlow(
                _settings.MesMode != MesMode.Disabled,
                _settings.GetBool("MesCheckOnScan", true),
                _settings.GetBool("MesCheckOnStart", false),
                _settings.GetBool("MesCheckPrevious", true),
                _settings.GetBool("MesCheckUser", false),
                _settings.GetBool("MesFetchWorkOrder", true),
                _settings.GetBool("MesAutoUpload", true),
                _settings.GetBool("MesPassStation", true),
                _settings.GetBool("MesUploadFile", true),
                _settings.GetBool("MesBlockOnError", false));
        }

        public static string DescribeFlow(bool enabled, bool checkOnScan, bool checkOnStart, bool checkPrev, bool checkUser,
            bool fetchWorkOrder, bool uploadData, bool passStation, bool uploadFile, bool blockOnError)
        {
            if (!enabled) return Localization.T("MES 未启用：扫码上料、启动测试、测试完成均不会与 MES 通讯。", "MES disabled: scan load, start test and test completion will not communicate with MES.");
            if (Localization.IsEnglish)
            {
                var eScanParts = new List<string> { "CheckSn" };
                if (checkPrev) eScanParts.Add("Previous Process");
                if (checkUser) eScanParts.Add("Operator Qualify");
                if (fetchWorkOrder) eScanParts.Add("Work Order");
                var eScan = "1. Scan Load: " + (checkOnScan ? string.Join(" + ", eScanParts.ToArray()) + "; block load on failure" : "Off (no MES call)");
                var eStart = "2. Start Test: " + (checkOnStart
                    ? "recheck before every start (including scanned products)"
                    : "scanned products reuse check result and work order; unchecked products are checked before start");
                var eFinishParts = new List<string>();
                if (uploadData) eFinishParts.Add("Upload Test Data");
                if (passStation) eFinishParts.Add("Pass Station");
                if (uploadFile) eFinishParts.Add("Upload File (CSV preferred)");
                var eFinish = "3. Test Complete: " + (eFinishParts.Count == 0 ? "no report to MES" : string.Join(" -> ", eFinishParts.ToArray()));
                var ePolicy = "4. Failure Policy: " + (blockOnError ? "block on communication error" : "allow on communication error, log/alarm") +
                              "; business check failure always blocks (scan/start); upload failure does not affect local records";
                return string.Join("\n", new[] { eScan, eStart, eFinish, ePolicy });
            }
            var scanParts = new List<string> { "CheckSn" };
            if (checkPrev) scanParts.Add("前工序");
            if (checkUser) scanParts.Add("人员资质");
            if (fetchWorkOrder) scanParts.Add("补查工单");
            var scan = "1. 扫码上料：" + (checkOnScan ? string.Join(" + ", scanParts.ToArray()) + "；不通过拦截上料" : "关闭（不调用 MES）");
            var start = "2. 启动测试：" + (checkOnStart
                ? "每次启动前重新校验（含已扫码产品）"
                : "已扫码产品沿用校验结果与工单；未校验产品启动前校验");
            var finishParts = new List<string>();
            if (uploadData) finishParts.Add("上传测试数据");
            if (passStation) finishParts.Add("过站确认");
            if (uploadFile) finishParts.Add("上传文件(优先 CSV)");
            var finish = "3. 测试完成：" + (finishParts.Count == 0 ? "不上报 MES" : string.Join(" → ", finishParts.ToArray()));
            var policy = "4. 失败策略：" + (blockOnError ? "通讯异常阻断" : "通讯异常放行并记日志/报警") +
                         "；业务判定不通过始终拦截（扫码/启动），上传失败不影响本地落库";
            return string.Join("\n", new[] { scan, start, finish, policy });
        }

        /// <summary>记录型 MES 客户端包装：业务层无感，每次调用自动写入交互记录与运行日志。</summary>
        private sealed class LoggingMesClient : IMesClient
        {
            private readonly IMesClient _inner;
            private readonly MesService _owner;

            public LoggingMesClient(IMesClient inner, MesService owner)
            {
                _inner = inner;
                _owner = owner;
            }

            public string Name { get { return _inner.Name; } }

            private static string StageOf(MesContext context, string fallback)
            {
                var stage = context == null ? null : context.Stage;
                return string.IsNullOrEmpty(stage) ? fallback : stage;
            }

            private void Record(MesContext context, string action, string target, bool success, string message, string fallbackStage)
            {
                _owner.Record(StageOf(context, fallbackStage), action, target, success, message);
            }

            public bool TestConnection(MesContext context, out string error)
            {
                var ok = _inner.TestConnection(context, out error);
                Record(context, "TestConnection", context == null ? string.Empty : (context.BaseUrl ?? string.Empty), ok, error, "连接测试");
                return ok;
            }

            public bool Login(MesContext context, out string error)
            {
                var ok = _inner.Login(context, out error);
                Record(context, "Login", context == null ? string.Empty : (context.UserName ?? string.Empty), ok, error, "登录");
                return ok;
            }

            public bool CheckSn(MesContext context, string sn, out SnCheckResult result, out string error)
            {
                var ok = _inner.CheckSn(context, sn, out result, out error);
                var pass = ok && (result == null || result.Pass);
                var msg = pass ? ((result == null ? null : result.Message) ?? "通过") : (error ?? ((result == null ? null : result.Message) ?? "校验未通过"));
                Record(context, "CheckSn", sn, pass, msg, "校验");
                return ok;
            }

            public bool GetWorkOrder(MesContext context, string sn, out WorkOrderInfo order, out string error)
            {
                var ok = _inner.GetWorkOrder(context, sn, out order, out error);
                var msg = ok && order != null ? ("工单=" + (order.WorkOrder ?? string.Empty) + "，机型=" + (order.Model ?? string.Empty)) : error;
                Record(context, "GetWorkOrder", sn, ok, msg, "工单");
                return ok;
            }

            public bool CheckPreviousProcess(MesContext context, string sn, out PreviousProcessResult result, out string error)
            {
                var ok = _inner.CheckPreviousProcess(context, sn, out result, out error);
                var pass = ok && (result == null || result.Pass);
                var msg = pass ? (((result == null ? null : result.Message) ?? (result == null ? null : result.Step)) ?? "通过") : (error ?? ((result == null ? null : result.Message) ?? "前工序未通过"));
                Record(context, "CheckPreviousProcess", sn, pass, msg, "校验");
                return ok;
            }

            public bool UploadTestData(MesContext context, AgingTestData data, out string error)
            {
                var ok = _inner.UploadTestData(context, data, out error);
                Record(context, "UploadTestData", data == null ? string.Empty : data.Sn, ok, error, "完成上传");
                return ok;
            }

            public bool UploadFile(MesContext context, UploadFileInfo file, out string error)
            {
                var ok = _inner.UploadFile(context, file, out error);
                Record(context, "UploadFile", file == null ? string.Empty : file.Sn, ok, error, "完成上传");
                return ok;
            }

            public bool CompletePassStation(MesContext context, string sn, string workOrder, out PassStationResult result, out string error)
            {
                var ok = _inner.CompletePassStation(context, sn, workOrder, out result, out error);
                var pass = ok && (result == null || result.Success);
                var msg = pass ? ((result == null ? null : result.Message) ?? "过站成功") : (error ?? ((result == null ? null : result.Message) ?? "过站失败"));
                Record(context, "CompletePassStation", sn, pass, msg, "完成上传");
                return ok;
            }

            public bool CheckUserCertification(MesContext context, string userName, out CertificateResult result, out string error)
            {
                var ok = _inner.CheckUserCertification(context, userName, out result, out error);
                var pass = ok && (result == null || result.Authorized);
                var msg = pass ? ((result == null ? null : result.Message) ?? "已认证") : (error ?? ((result == null ? null : result.Message) ?? "无作业资质"));
                Record(context, "CheckUserCertification", userName, pass, msg, "校验");
                return ok;
            }

            public bool GetMultiPlateSn(MesContext context, string boardCode, out MultiPlateResult result, out string error)
            {
                var ok = _inner.GetMultiPlateSn(context, boardCode, out result, out error);
                var pass = ok && (result == null || result.Success);
                var msg = pass ? ((result == null ? null : result.Message) ?? "解析成功") : (error ?? ((result == null ? null : result.Message) ?? "解析失败"));
                Record(context, "GetMultiPlateSn", boardCode, pass, msg, "拼板解析");
                return ok;
            }
        }
    }
}
