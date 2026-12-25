using System;
using XXT.Domain;

namespace XXT.Mes
{
    /// <summary>MES 客户端工厂：按配置的模式创建对应协议实现。</summary>
    public static class MesClientFactory
    {
        public static IMesClient Create(MesMode mode)
        {
            switch (mode)
            {
                case MesMode.Simulated: return new SimulatedMesClient();
                case MesMode.Rest: return new RestMesClient();
                case MesMode.Soap: return new SoapMesClient();
                case MesMode.Sajet: return new SajetMesClient();
                default: return new NullMesClient();
            }
        }

        public static bool TryParseMode(string text, out MesMode mode)
        {
            return Enum.TryParse(text, true, out mode);
        }
    }
}
