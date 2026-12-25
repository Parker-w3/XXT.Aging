using System.Collections.Generic;
using XXT.Domain;
using XXT.Device;
using XXT.Infrastructure;

namespace XXT.Application
{
    /// <summary>设备配置与运行实例的统一管理入口。</summary>
    public class DeviceService
    {
        private readonly IDeviceConfigRepository _repo;
        private readonly DeviceManager _manager;

        public DeviceService(IDeviceConfigRepository repo, DeviceManager manager)
        {
            _repo = repo;
            _manager = manager;
        }

        public DeviceManager Manager { get { return _manager; } }

        public IList<DeviceConfig> GetConfigs()
        {
            return _repo.GetAll();
        }

        public DeviceConfig GetConfig(long id)
        {
            foreach (var c in _repo.GetAll())
            {
                if (c.Id == id) return c;
            }
            return null;
        }

        public void Reload()
        {
            _manager.Load(_repo.GetAll());
            _manager.OpenAll();
        }

        public void SaveConfig(DeviceConfig config)
        {
            _repo.Save(config);
            Logger.Info("保存设备配置: " + config.Name + "（" + config.DriverType + " / " + config.Address + "）");
        }

        public void DeleteConfig(long id)
        {
            var cfg = GetConfig(id);
            _repo.Delete(id);
            Logger.Info("删除设备配置: " + (cfg == null ? "Id=" + id : cfg.Name));
        }

        /// <summary>当前注册表中可用的驱动类型。</summary>
        public IList<string> DriverTypes
        {
            get { return new List<string>(DeviceDriverRegistry.DriverTypes); }
        }
    }
}
