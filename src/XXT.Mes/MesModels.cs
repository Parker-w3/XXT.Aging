using System;
using System.Collections.Generic;

namespace XXT.Mes
{
    public class MesContext
    {
        public MesContext()
        {
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public string BaseUrl { get; set; }
        public string AppId { get; set; }
        public string AppSecret { get; set; }
        public string UserName { get; set; }
        public string Password { get; set; }
        public string Factory { get; set; }
        public string Station { get; set; }
        /// <summary>当前调用阶段（扫码校验/启动校验/完成上传/连接测试），用于 MES 交互记录与日志分类。</summary>
        public string Stage { get; set; }

        /// <summary>客户自定义扩展参数（接口路径、鉴权方式、额外字段等）。</summary>
        public Dictionary<string, string> Parameters { get; private set; }

        public string GetParameter(string key, string defaultValue = null)
        {
            string value;
            return Parameters.TryGetValue(key, out value) ? value : defaultValue;
        }
    }

    public class SnCheckResult
    {
        public bool Pass { get; set; }
        public string Message { get; set; }
        public string Model { get; set; }
        public string WorkOrder { get; set; }
    }

    public class WorkOrderInfo
    {
        public string WorkOrder { get; set; }
        public string Model { get; set; }
        public int Quantity { get; set; }
        public int Passed { get; set; }
        public int Failed { get; set; }
    }

    public class AgingTestItem
    {
        public string Name { get; set; }
        public string Value { get; set; }
        public string Unit { get; set; }
        public string Result { get; set; }
    }

    public class AgingTestData
    {
        public AgingTestData()
        {
            Items = new List<AgingTestItem>();
        }

        public string Sn { get; set; }
        public string WorkOrder { get; set; }
        public string Model { get; set; }
        public string Station { get; set; }
        public string Operator { get; set; }
        public string Result { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public List<AgingTestItem> Items { get; private set; }
    }

    public class UploadFileInfo
    {
        public string Sn { get; set; }
        public string WorkOrder { get; set; }
        public string FileName { get; set; }
        public byte[] Content { get; set; }
        public string Result { get; set; }
    }

    public class PreviousProcessResult
    {
        public bool Pass { get; set; }
        public string Step { get; set; }
        public string Message { get; set; }
    }

    public class PassStationResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
    }

    public class MultiPlateResult
    {
        public MultiPlateResult()
        {
            Sns = new List<string>();
        }

        public bool Success { get; set; }
        public string Message { get; set; }
        public List<string> Sns { get; private set; }
    }

    public class CertificateResult
    {
        public bool Authorized { get; set; }
        public string Message { get; set; }
    }
}
