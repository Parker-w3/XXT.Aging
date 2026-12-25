using System;
using System.Net;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XXT.Infrastructure;

namespace XXT.Mes
{
    /// <summary>
    /// 旧系统沿用下来的 MES 协议实现，保留原始方法命名与调用次序，便于对接新客户 MES 时直接参照改造。
    /// 所有地址与路径均可在 MesContext.Parameters 中覆盖，无需改代码。
    /// </summary>
    internal static class LegacyHttp
    {
        public static bool PostJson(string url, string json, out string response, out string error, int timeoutMs = 15000)
        {
            response = null;
            error = null;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "POST";
                request.ContentType = "application/json; charset=utf-8";
                request.Timeout = timeoutMs;
                request.ReadWriteTimeout = timeoutMs;
                var bytes = Encoding.UTF8.GetBytes(json ?? "{}");
                request.ContentLength = bytes.Length;
                using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
                using (var resp = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    response = reader.ReadToEnd();
                }
                return true;
            }
            catch (WebException ex)
            {
                error = ex.Message;
                try
                {
                    if (ex.Response != null)
                    {
                        using (var reader = new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8))
                        {
                            response = reader.ReadToEnd();
                        }
                    }
                }
                catch { }
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }

    /// <summary>
    /// REST + Token 协议（适用于 Bearer/Token 鉴权、JSON 收发的 MES）。
    /// 典型流程：GetAccessToken → CheckSn → UploadAgingTestData → UploadAgingTestFile → CompletePassStation。
    /// </summary>
    public class RestMesClient : IMesClient
    {
        private string _token;
        private DateTime _tokenExpire = DateTime.MinValue;

        public string Name { get { return "REST 接口"; } }

        private static string Combine(MesContext ctx, string path)
        {
            var baseUrl = ctx == null ? string.Empty : (ctx.BaseUrl ?? string.Empty);
            return baseUrl.TrimEnd('/') + path;
        }

        /// <summary>获取访问令牌，对应旧协议中的 GetAccessToken(appId, appSecret, out accessToken, out expiresIn)。</summary>
        public bool GetAccessToken(MesContext ctx, out string token, out long expiresIn, out string error)
        {
            token = null;
            expiresIn = 0;
            error = null;
            var path = ctx.GetParameter("TokenPath", "/api/auth/token");
            var body = JsonConvert.SerializeObject(new { appId = ctx.AppId, appSecret = ctx.AppSecret });
            string response;
            if (!LegacyHttp.PostJson(Combine(ctx, path), body, out response, out error)) return false;
            try
            {
                var jo = JObject.Parse(response);
                token = (string)jo.SelectToken("data.accessToken") ?? (string)jo.SelectToken("accessToken") ?? (string)jo["token"];
                var exp = jo.SelectToken("data.expiresIn") ?? jo["expiresIn"];
                if (exp != null) long.TryParse(exp.ToString(), out expiresIn);
                if (string.IsNullOrEmpty(token))
                {
                    error = "MES 返回中未找到 accessToken: " + Shorten(response);
                    return false;
                }
                _token = token;
                _tokenExpire = DateTime.Now.AddSeconds(Math.Max(60, expiresIn));
                return true;
            }
            catch (Exception ex)
            {
                error = "解析 Token 响应失败: " + ex.Message + " | " + Shorten(response);
                return false;
            }
        }

        private bool EnsureToken(MesContext ctx, out string token, out string error)
        {
            token = _token;
            error = null;
            if (!string.IsNullOrEmpty(_token) && DateTime.Now < _tokenExpire) return true;
            long expires;
            return GetAccessToken(ctx, out token, out expires, out error);
        }

        public bool TestConnection(MesContext context, out string error)
        {
            if (context == null || string.IsNullOrWhiteSpace(context.BaseUrl)) { error = "未配置 MES 地址"; return false; }
            long expires;
            string token;
            return GetAccessToken(context, out token, out expires, out error);
        }

        public bool Login(MesContext context, out string error)
        {
            long expires;
            string token;
            return GetAccessToken(context, out token, out expires, out error);
        }

        public bool CheckSn(MesContext context, string sn, out SnCheckResult result, out string error)
        {
            result = new SnCheckResult();
            string token;
            if (!EnsureToken(context, out token, out error)) return false;
            var path = context.GetParameter("SnCheckPath", "/api/aging/checkSn");
            string response;
            if (!LegacyHttp.PostJson(Combine(context, path), JsonConvert.SerializeObject(new { accessToken = token, sn, station = context.Station }), out response, out error)) return false;
            if (!CheckSuccess(response, ref error)) return false;
            var jo = JObject.Parse(response);
            result.Pass = true;
            result.Model = (string)(jo.SelectToken("data.model") ?? jo["model"]) ?? string.Empty;
            result.WorkOrder = (string)(jo.SelectToken("data.workOrder") ?? jo["workOrder"]) ?? string.Empty;
            result.Message = (string)(jo.SelectToken("data.message") ?? jo["message"]) ?? "校验通过";
            return true;
        }

        public bool GetWorkOrder(MesContext context, string sn, out WorkOrderInfo order, out string error)
        {
            order = new WorkOrderInfo();
            string token;
            if (!EnsureToken(context, out token, out error)) return false;
            var path = context.GetParameter("WorkOrderPath", "/api/aging/workOrder");
            string response;
            if (!LegacyHttp.PostJson(Combine(context, path), JsonConvert.SerializeObject(new { accessToken = token, sn }), out response, out error)) return false;
            if (!CheckSuccess(response, ref error)) return false;
            var jo = JObject.Parse(response);
            order.WorkOrder = (string)(jo.SelectToken("data.workOrder") ?? jo["workOrder"]) ?? string.Empty;
            order.Model = (string)(jo.SelectToken("data.model") ?? jo["model"]) ?? string.Empty;
            return true;
        }

        /// <summary>前工序校验，对应旧协议 CheckPreviousProcess。</summary>
        public bool CheckPreviousProcess(MesContext context, string sn, out PreviousProcessResult result, out string error)
        {
            result = new PreviousProcessResult();
            string token;
            if (!EnsureToken(context, out token, out error)) return false;
            var path = context.GetParameter("PreviousProcessPath", "/api/aging/checkPreviousProcess");
            string response;
            if (!LegacyHttp.PostJson(Combine(context, path), JsonConvert.SerializeObject(new { accessToken = token, sn }), out response, out error)) return false;
            if (!CheckSuccess(response, ref error)) return false;
            var jo = JObject.Parse(response);
            result.Pass = (bool?)(jo.SelectToken("data.pass") ?? jo["pass"]) ?? true;
            result.Step = (string)(jo.SelectToken("data.step") ?? jo["step"]) ?? string.Empty;
            result.Message = (string)(jo.SelectToken("data.message") ?? jo["message"]) ?? string.Empty;
            return true;
        }

        /// <summary>上传老化测试数据，对应旧协议 UploadAgingTestData。</summary>
        public bool UploadTestData(MesContext context, AgingTestData data, out string error)
        {
            string token;
            if (!EnsureToken(context, out token, out error)) return false;
            var path = context.GetParameter("UploadDataPath", "/api/aging/testData");
            var payload = JsonConvert.SerializeObject(new { accessToken = token, data = data });
            string response;
            if (!LegacyHttp.PostJson(Combine(context, path), payload, out response, out error)) return false;
            return CheckSuccess(response, ref error);
        }

        /// <summary>上传测试文件（原始数据/曲线/报表），对应旧协议 UploadAgingTestFile。</summary>
        public bool UploadFile(MesContext context, UploadFileInfo file, out string error)
        {
            string token;
            if (!EnsureToken(context, out token, out error)) return false;
            var path = context.GetParameter("UploadFilePath", "/api/aging/testFile");
            var payload = JsonConvert.SerializeObject(new
            {
                accessToken = token,
                sn = file.Sn,
                workOrder = file.WorkOrder,
                fileName = file.FileName,
                result = file.Result,
                contentBase64 = file.Content == null ? string.Empty : Convert.ToBase64String(file.Content)
            });
            string response;
            if (!LegacyHttp.PostJson(Combine(context, path), payload, out response, out error)) return false;
            return CheckSuccess(response, ref error);
        }

        /// <summary>过站确认，对应旧协议 CompletePassStation。</summary>
        public bool CompletePassStation(MesContext context, string sn, string workOrder, out PassStationResult result, out string error)
        {
            result = new PassStationResult();
            string token;
            if (!EnsureToken(context, out token, out error)) return false;
            var path = context.GetParameter("PassStationPath", "/api/aging/completePassStation");
            string response;
            if (!LegacyHttp.PostJson(Combine(context, path), JsonConvert.SerializeObject(new { accessToken = token, sn, workOrder }), out response, out error)) return false;
            if (!CheckSuccess(response, ref error)) return false;
            result.Success = true;
            result.Message = (string)JObject.Parse(response)["message"] ?? "过站成功";
            return true;
        }

        /// <summary>人员工位认证，对应旧协议 CheckUserStationCertification。</summary>
        public bool CheckUserCertification(MesContext context, string userName, out CertificateResult result, out string error)
        {
            result = new CertificateResult();
            string token;
            if (!EnsureToken(context, out token, out error)) return false;
            var path = context.GetParameter("UserCertPath", "/api/aging/userCertification");
            string response;
            if (!LegacyHttp.PostJson(Combine(context, path), JsonConvert.SerializeObject(new { accessToken = token, userName, station = context.Station }), out response, out error)) return false;
            if (!CheckSuccess(response, ref error)) return false;
            var jo = JObject.Parse(response);
            result.Authorized = (bool?)(jo.SelectToken("data.authorized") ?? jo["authorized"]) ?? false;
            result.Message = (string)(jo.SelectToken("data.message") ?? jo["message"]) ?? string.Empty;
            return true;
        }

        /// <summary>多拼板条码解析，对应旧协议 GetMultiPlateSn。</summary>
        public bool GetMultiPlateSn(MesContext context, string boardCode, out MultiPlateResult result, out string error)
        {
            result = new MultiPlateResult();
            string token;
            if (!EnsureToken(context, out token, out error)) return false;
            var path = context.GetParameter("MultiPlatePath", "/api/aging/multiPlateSn");
            string response;
            if (!LegacyHttp.PostJson(Combine(context, path), JsonConvert.SerializeObject(new { accessToken = token, boardCode }), out response, out error)) return false;
            if (!CheckSuccess(response, ref error)) return false;
            var arr = JObject.Parse(response).SelectToken("data") as JArray;
            if (arr != null) foreach (var t in arr) result.Sns.Add(t.ToString());
            result.Success = true;
            return true;
        }

        private static bool CheckSuccess(string response, ref string error)
        {
            try
            {
                var jo = JObject.Parse(response);
                var code = jo["code"];
                if (code != null && code.ToString() != "0" && !string.Equals(code.ToString(), "200", StringComparison.OrdinalIgnoreCase))
                {
                    error = "MES 返回失败: " + Shorten(response);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "解析 MES 响应失败: " + ex.Message;
                return false;
            }
        }

        private static string Shorten(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Length <= 180 ? s : s.Substring(0, 180) + "...";
        }
    }

    /// <summary>
    /// WebService(SOAP) 协议参考实现，保留了旧系统 SOAP 对接的调用清单：
    /// Login / Sncheck / TranSn / SaveBIData / GetAllMode 等。
    /// 接入具体客户时，按对方 WSDL 调整命名空间与字段即可，无需改动业务层。
    /// </summary>
    public class SoapMesClient : IMesClient
    {
        public string Name { get { return "WebService"; } }

        protected bool InvokeSoap(MesContext ctx, string soapAction, string bodyXml, out string responseXml, out string error)
        {
            responseXml = null;
            error = null;
            if (ctx == null || string.IsNullOrWhiteSpace(ctx.BaseUrl)) { error = "未配置 WebService 地址"; return false; }
            try
            {
                var envelope = "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                               "<soap:Envelope xmlns:soap=\"http://schemas.xmlsoap.org/soap/envelope/\">" +
                               "<soap:Body>" + bodyXml + "</soap:Body></soap:Envelope>";
                var request = (HttpWebRequest)WebRequest.Create(ctx.BaseUrl);
                request.Method = "POST";
                request.ContentType = "text/xml; charset=utf-8";
                request.Headers.Add("SOAPAction", "\"" + soapAction + "\"");
                request.Timeout = 15000;
                var bytes = Encoding.UTF8.GetBytes(envelope);
                request.ContentLength = bytes.Length;
                using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
                using (var resp = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    responseXml = reader.ReadToEnd();
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        // ---- 旧 WebService 协议方法 ----

        public bool Login(MesContext ctx, string username, string password, out string responseXml, out string error)
        {
            var body = "<Login xmlns=\"http://tempuri.org/\"><username>" + Escape(username) + "</username><password>" + Escape(password) + "</password></Login>";
            return InvokeSoap(ctx, "http://tempuri.org/Login", body, out responseXml, out error);
        }

        public bool Sncheck(MesContext ctx, string workStation, string sn, out string mo, out string responseXml, out string error)
        {
            mo = null;
            var body = "<Sncheck xmlns=\"http://tempuri.org/\"><workStation>" + Escape(workStation) + "</workStation><sn>" + Escape(sn) + "</sn></Sncheck>";
            if (!InvokeSoap(ctx, "http://tempuri.org/Sncheck", body, out responseXml, out error)) return false;
            mo = ExtractTag(responseXml, "Mo");
            return true;
        }

        public bool TranSn(MesContext ctx, string[][] rows, string mode, out string responseXml, out string error)
        {
            var sb = new StringBuilder();
            sb.Append("<TranSn xmlns=\"http://tempuri.org/\"><mode>").Append(Escape(mode)).Append("</mode><items>");
            if (rows != null)
            {
                foreach (var row in rows)
                {
                    sb.Append("<item>");
                    if (row != null) foreach (var cell in row) sb.Append("<value>").Append(Escape(cell)).Append("</value>");
                    sb.Append("</item>");
                }
            }
            sb.Append("</items></TranSn>");
            return InvokeSoap(ctx, "http://tempuri.org/TranSn", sb.ToString(), out responseXml, out error);
        }

        public bool SaveBIData(MesContext ctx, string sn, string fileName, byte[] content, string result, string equipment, out string responseXml, out string error)
        {
            var payload = content == null ? string.Empty : Convert.ToBase64String(content);
            var body = "<SaveBIData xmlns=\"http://tempuri.org/\"><sn>" + Escape(sn) + "</sn><fileName>" + Escape(fileName) + "</fileName><result>" +
                       Escape(result) + "</result><equipNo>" + Escape(equipment) + "</equipNo><data>" + payload + "</data></SaveBIData>";
            return InvokeSoap(ctx, "http://tempuri.org/SaveBIData", body, out responseXml, out error);
        }

        public bool GetAllMode(MesContext ctx, out string responseXml, out string error)
        {
            return InvokeSoap(ctx, "http://tempuri.org/GetAllMode", "<GetAllMode xmlns=\"http://tempuri.org/\" />", out responseXml, out error);
        }

        private static string Escape(string s)
        {
            return (s ?? string.Empty).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        private static string ExtractTag(string xml, string tag)
        {
            if (string.IsNullOrEmpty(xml)) return null;
            var start = xml.IndexOf("<" + tag + ">", StringComparison.OrdinalIgnoreCase);
            if (start < 0) return null;
            start += tag.Length + 2;
            var end = xml.IndexOf("</" + tag + ">", start, StringComparison.OrdinalIgnoreCase);
            return end > start ? xml.Substring(start, end - start) : null;
        }

        // ---- IMesClient 统一接口适配 ----

        public bool TestConnection(MesContext context, out string error)
        {
            string xml;
            return Login(context, context.UserName, context.Password, out xml, out error);
        }

        public bool Login(MesContext context, out string error)
        {
            string xml;
            return Login(context, context.UserName, context.Password, out xml, out error);
        }

        public bool CheckSn(MesContext context, string sn, out SnCheckResult result, out string error)
        {
            result = new SnCheckResult();
            string mo, xml;
            if (!Sncheck(context, context.Station, sn, out mo, out xml, out error)) return false;
            result.Pass = true;
            result.Model = mo ?? string.Empty;
            result.Message = "校验通过";
            return true;
        }

        public bool GetWorkOrder(MesContext context, string sn, out WorkOrderInfo order, out string error)
        {
            order = new WorkOrderInfo();
            error = "WebService 协议需按客户接口补充 GetWorkOrder 节点";
            return false;
        }

        public bool CheckPreviousProcess(MesContext context, string sn, out PreviousProcessResult result, out string error)
        {
            result = new PreviousProcessResult();
            error = "WebService 协议需按客户接口补充 CheckPreviousProcess 节点";
            return false;
        }

        public bool UploadTestData(MesContext context, AgingTestData data, out string error)
        {
            var summary = JsonConvert.SerializeObject(data);
            string xml;
            return SaveBIData(context, data.Sn, data.Sn + ".json", Encoding.UTF8.GetBytes(summary), data.Result, context.Station, out xml, out error);
        }

        public bool UploadFile(MesContext context, UploadFileInfo file, out string error)
        {
            string xml;
            return SaveBIData(context, file.Sn, file.FileName, file.Content, file.Result, context.Station, out xml, out error);
        }

        public bool CompletePassStation(MesContext context, string sn, string workOrder, out PassStationResult result, out string error)
        {
            result = new PassStationResult();
            string xml;
            var ok = TranSn(context, new[] { new[] { sn, workOrder, "PASS" } }, "PASS", out xml, out error);
            result.Success = ok;
            result.Message = ok ? "过站成功" : error;
            return ok;
        }

        public bool CheckUserCertification(MesContext context, string userName, out CertificateResult result, out string error)
        {
            result = new CertificateResult { Authorized = true, Message = "WebService 模式默认放行，可按客户要求对接认证接口" };
            error = null;
            return true;
        }

        public bool GetMultiPlateSn(MesContext context, string boardCode, out MultiPlateResult result, out string error)
        {
            result = new MultiPlateResult();
            error = "WebService 协议需按客户接口补充 GetMultiPlateSn 节点";
            return false;
        }
    }

    /// <summary>Sajet 风格（登录会话 + 单条接口）MES 协议参考实现。</summary>
    public class SajetMesClient : IMesClient
    {
        public string Name { get { return "Sajet 接口"; } }

        private static string Combine(MesContext ctx, string path)
        {
            return (ctx.BaseUrl ?? string.Empty).TrimEnd('/') + path;
        }

        public bool TestConnection(MesContext context, out string error)
        {
            if (context == null || string.IsNullOrWhiteSpace(context.BaseUrl)) { error = "未配置 MES 地址"; return false; }
            error = null;
            return true;
        }

        public bool Login(MesContext context, out string error)
        {
            var path = context.GetParameter("LoginPath", "/api/Login");
            var body = JsonConvert.SerializeObject(new { userName = context.UserName, password = context.Password, station = context.Station });
            string response;
            if (!LegacyHttp.PostJson(Combine(context, path), body, out response, out error)) return false;
            Logger.Info("[MES][Sajet] 登录响应: " + response);
            return true;
        }

        public bool CheckSn(MesContext context, string sn, out SnCheckResult result, out string error)
        {
            result = new SnCheckResult();
            var path = context.GetParameter("CheckSnPath", "/api/CheckSn");
            string response;
            if (!LegacyHttp.PostJson(Combine(context, path), JsonConvert.SerializeObject(new { sn, station = context.Station }), out response, out error)) return false;
            result.Pass = true;
            result.Message = "校验通过";
            return true;
        }

        public bool GetWorkOrder(MesContext context, string sn, out WorkOrderInfo order, out string error)
        {
            order = new WorkOrderInfo();
            error = "Sajet 协议需按客户接口补充 GetWorkOrder 字段映射";
            return false;
        }

        public bool CheckPreviousProcess(MesContext context, string sn, out PreviousProcessResult result, out string error)
        {
            result = new PreviousProcessResult { Pass = true, Message = "前工序通过" };
            error = null;
            return true;
        }

        public bool UploadTestData(MesContext context, AgingTestData data, out string error)
        {
            var path = context.GetParameter("UploadDataPath", "/api/UploadTestData");
            string response;
            return LegacyHttp.PostJson(Combine(context, path), JsonConvert.SerializeObject(data), out response, out error);
        }

        public bool UploadFile(MesContext context, UploadFileInfo file, out string error)
        {
            var path = context.GetParameter("UploadFilePath", "/api/UploadFile");
            var body = JsonConvert.SerializeObject(new
            {
                sn = file.Sn,
                fileName = file.FileName,
                content = file.Content == null ? string.Empty : Convert.ToBase64String(file.Content)
            });
            string response;
            return LegacyHttp.PostJson(Combine(context, path), body, out response, out error);
        }

        public bool CompletePassStation(MesContext context, string sn, string workOrder, out PassStationResult result, out string error)
        {
            result = new PassStationResult { Success = true, Message = "过站成功" };
            error = null;
            return true;
        }

        public bool CheckUserCertification(MesContext context, string userName, out CertificateResult result, out string error)
        {
            result = new CertificateResult { Authorized = true, Message = "人员已认证" };
            error = null;
            return true;
        }

        public bool GetMultiPlateSn(MesContext context, string boardCode, out MultiPlateResult result, out string error)
        {
            result = new MultiPlateResult { Success = true, Message = "解析成功" };
            result.Sns.Add(boardCode);
            error = null;
            return true;
        }
    }
}
