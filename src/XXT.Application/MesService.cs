using XXT.Infrastructure;
using XXT.Mes;

namespace XXT.Application
{
    /// <summary>MES 对接服务：根据系统参数中的模式创建对应协议客户端。</summary>
    public class MesService
    {
        private readonly SettingsService _settings;

        public MesService(SettingsService settings)
        {
            _settings = settings;
        }

        public SettingsService Settings { get { return _settings; } }

        public IMesClient CreateClient()
        {
            return MesClientFactory.Create(_settings.MesMode);
        }

        public MesContext CreateContext(string userName = null)
        {
            return _settings.BuildMesContext(userName);
        }

        public bool TestConnection(out string message)
        {
            var client = CreateClient();
            string error;
            var ok = false;
            try
            {
                ok = client.TestConnection(CreateContext(), out error);
            }
            catch (System.Exception ex)
            {
                error = ex.Message;
            }
            message = ok ? "[" + client.Name + "] 连接成功" : "[" + client.Name + "] 连接失败: " + (error ?? "未知错误");
            Logger.Info("MES 连接测试: " + message);
            return ok;
        }
    }
}
