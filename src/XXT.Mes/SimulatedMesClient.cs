using System;
using System.Collections.Generic;
using XXT.Infrastructure;

namespace XXT.Mes
{
    /// <summary>未启用 MES 时的空实现。</summary>
    public class NullMesClient : IMesClient
    {
        public string Name { get { return "未启用"; } }
        public bool TestConnection(MesContext context, out string error) { error = "MES 未启用"; return false; }
        public bool Login(MesContext context, out string error) { error = "MES 未启用"; return false; }
        public bool CheckSn(MesContext context, string sn, out SnCheckResult result, out string error) { result = new SnCheckResult(); error = "MES 未启用"; return false; }
        public bool GetWorkOrder(MesContext context, string sn, out WorkOrderInfo order, out string error) { order = new WorkOrderInfo(); error = "MES 未启用"; return false; }
        public bool CheckPreviousProcess(MesContext context, string sn, out PreviousProcessResult result, out string error) { result = new PreviousProcessResult(); error = "MES 未启用"; return false; }
        public bool UploadTestData(MesContext context, AgingTestData data, out string error) { error = "MES 未启用"; return false; }
        public bool UploadFile(MesContext context, UploadFileInfo file, out string error) { error = "MES 未启用"; return false; }
        public bool CompletePassStation(MesContext context, string sn, string workOrder, out PassStationResult result, out string error) { result = new PassStationResult(); error = "MES 未启用"; return false; }
        public bool CheckUserCertification(MesContext context, string userName, out CertificateResult result, out string error) { result = new CertificateResult(); error = "MES 未启用"; return false; }
        public bool GetMultiPlateSn(MesContext context, string boardCode, out MultiPlateResult result, out string error) { result = new MultiPlateResult(); error = "MES 未启用"; return false; }
    }

    /// <summary>本地模拟 MES：联调与验收时使用，不依赖网络。</summary>
    public class SimulatedMesClient : IMesClient
    {
        private int _uploaded;

        public string Name { get { return "模拟 MES"; } }

        public bool TestConnection(MesContext context, out string error)
        {
            error = null;
            Logger.Info("[MES] 模拟连接成功: " + (context == null ? "(空上下文)" : context.BaseUrl));
            return true;
        }

        public bool Login(MesContext context, out string error)
        {
            error = null;
            Logger.Info("[MES] 模拟登录成功: " + (context == null ? string.Empty : context.UserName));
            return true;
        }

        public bool CheckSn(MesContext context, string sn, out SnCheckResult result, out string error)
        {
            error = null;
            result = new SnCheckResult
            {
                Pass = !string.IsNullOrWhiteSpace(sn),
                Message = string.IsNullOrWhiteSpace(sn) ? "条码为空" : "校验通过",
                Model = "XXT-65W",
                WorkOrder = "WO" + DateTime.Now.ToString("yyMMdd") + "01"
            };
            return true;
        }

        public bool GetWorkOrder(MesContext context, string sn, out WorkOrderInfo order, out string error)
        {
            error = null;
            order = new WorkOrderInfo
            {
                WorkOrder = "WO" + DateTime.Now.ToString("yyMMdd") + "01",
                Model = "XXT-65W",
                Quantity = 500,
                Passed = 486,
                Failed = 6
            };
            return true;
        }

        public bool CheckPreviousProcess(MesContext context, string sn, out PreviousProcessResult result, out string error)
        {
            error = null;
            result = new PreviousProcessResult { Pass = true, Step = "ICT", Message = "前工序通过" };
            return true;
        }

        public bool UploadTestData(MesContext context, AgingTestData data, out string error)
        {
            error = null;
            _uploaded++;
            Logger.Info("[MES] 模拟上转载具测试数据: " + data.Sn + " 结果=" + data.Result + " (累计 " + _uploaded + " 条)");
            return true;
        }

        public bool UploadFile(MesContext context, UploadFileInfo file, out string error)
        {
            error = null;
            Logger.Info("[MES] 模拟上传文件: " + file.Sn + " / " + file.FileName + " (" + (file.Content == null ? 0 : file.Content.Length) + " 字节)");
            return true;
        }

        public bool CompletePassStation(MesContext context, string sn, string workOrder, out PassStationResult result, out string error)
        {
            error = null;
            result = new PassStationResult { Success = true, Message = "过站成功" };
            return true;
        }

        public bool CheckUserCertification(MesContext context, string userName, out CertificateResult result, out string error)
        {
            error = null;
            result = new CertificateResult { Authorized = true, Message = "人员已认证" };
            return true;
        }

        public bool GetMultiPlateSn(MesContext context, string boardCode, out MultiPlateResult result, out string error)
        {
            error = null;
            result = new MultiPlateResult { Success = true, Message = "解析成功" };
            result.Sns.Add(boardCode + "-A");
            result.Sns.Add(boardCode + "-B");
            return true;
        }
    }
}
