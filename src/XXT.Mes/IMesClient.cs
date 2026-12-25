namespace XXT.Mes
{
    /// <summary>
    /// MES 客户端统一接口。不同客户的 MES 协议各异，通过实现该接口并在 MesClientFactory 注册接入。
    /// 业务层只依赖本接口，不感知具体协议。
    /// </summary>
    public interface IMesClient
    {
        string Name { get; }

        bool TestConnection(MesContext context, out string error);
        bool Login(MesContext context, out string error);
        bool CheckSn(MesContext context, string sn, out SnCheckResult result, out string error);
        bool GetWorkOrder(MesContext context, string sn, out WorkOrderInfo order, out string error);
        bool CheckPreviousProcess(MesContext context, string sn, out PreviousProcessResult result, out string error);
        bool UploadTestData(MesContext context, AgingTestData data, out string error);
        bool UploadFile(MesContext context, UploadFileInfo file, out string error);
        bool CompletePassStation(MesContext context, string sn, string workOrder, out PassStationResult result, out string error);
        bool CheckUserCertification(MesContext context, string userName, out CertificateResult result, out string error);
        bool GetMultiPlateSn(MesContext context, string boardCode, out MultiPlateResult result, out string error);
    }
}
