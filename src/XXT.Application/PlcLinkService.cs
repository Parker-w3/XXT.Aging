using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using XXT.Device;
using XXT.Domain;
using XXT.Infrastructure;

namespace XXT.Application
{
    /// <summary>
    /// 上位机 ↔ PLC 联动（西门子 S7 协议，先以 SimS7Plc 仿真）：
    /// 1) 将配方设定值（温度/湿度/电压/电流/段号/剩余时间）与上下限写入 PLC 映射寄存器，由 PLC 执行报警/保护；
    /// 2) 轮询 PLC 报警字并按位表解析成报警记录（来源 PLC），供界面显示与历史查询。
    /// 映射 JSON 结构（写在 PLC 设备 Parameters 中）：
    /// {"db":1,"setpoints":{"temp":{"byte":0,"type":"Real"},"voltage":{"byte":8,"type":"Real"},...},
    ///  "limits":{"minVoltage":{"byte":20,"type":"Real"},...},
    ///  "alarms":{"db":10,"byte":0,"bits":[{"bit":0,"code":"E101","level":"Error","text":"超温保护"}]}}
    /// </summary>
    public class PlcLinkService
    {
        private readonly DeviceManager _devices;
        private readonly SettingsService _settings;
        private readonly AlarmService _alarms;
        private readonly object _sync = new object();
        private readonly HashSet<string> _activeCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _commFault;
        private IDevice _plc;
        private string _mappingSignature = string.Empty;
        private JObject _mapping;
        private long _pushCount;
        private long _readCount;
        private string _lastError = string.Empty;
        private string _lastPushSummary = string.Empty;

        public PlcLinkService(DeviceManager devices, SettingsService settings, AlarmService alarms)
        {
            _devices = devices;
            _settings = settings;
            _alarms = alarms;
        }

        public string LastError { get { lock (_sync) return _lastError; } }
        public string LastPushSummary { get { lock (_sync) return _lastPushSummary; } }
        public long PushCount { get { lock (_sync) return _pushCount; } }
        public long ReadCount { get { lock (_sync) return _readCount; } }
        public IList<string> ActiveAlarmCodes { get { lock (_sync) return _activeCodes.ToList(); } }

        private IDevice ResolvePlc()
        {
            var list = _devices.DevicesOf(DeviceCategory.Plc).Where(d => d.State != DeviceState.Offline).ToList();
            if (list.Count == 0) return null;
            return list.FirstOrDefault(d => d.DriverType != null && (d.DriverType.Equals("S7Plc", StringComparison.OrdinalIgnoreCase) || d.DriverType.Equals("SimS7Plc", StringComparison.OrdinalIgnoreCase)))
                   ?? list[0];
        }

        private JObject ResolveMapping(IDevice plc)
        {
            if (plc == null) return null;
            var raw = plc.Parameters ?? string.Empty;
            var sig = plc.ConfigId + "|" + raw;
            if (_mapping != null && _mappingSignature == sig) return _mapping;
            _mappingSignature = sig;
            try { _mapping = string.IsNullOrWhiteSpace(raw) ? null : JObject.Parse(raw); }
            catch { _mapping = null; }
            if (_mapping != null && _mapping["setpoints"] == null && _mapping["limits"] == null && _mapping["alarms"] == null) _mapping = null;
            return _mapping;
        }

        /// <summary>下发设定值与上下限到 PLC（启动/换段时调用；写后回读校验由驱动保证）。</summary>
        public bool PushRecipe(Recipe recipe, RecipeStep step, int stepIndex, int remainSeconds)
        {
            lock (_sync)
            {
                _plc = ResolvePlc();
                var map = ResolveMapping(_plc);
                if (_plc == null || map == null || recipe == null) return false;
                var db = GetInt(map, "db", 1);
                var inv = CultureInfo.InvariantCulture;
                var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                if (step != null)
                {
                    values["temp"] = step.SetTemperature;
                    values["humidity"] = step.SetHumidity;
                    values["voltage"] = step.SetVoltage;
                    values["current"] = step.SetCurrent;
                    values["step"] = stepIndex + 1;
                    values["remain"] = Math.Max(0, remainSeconds);
                }
                // 限值按当前步骤下发（每个步骤可有不同限值；旧配方已归一化到步骤）
                var limitStep = step != null ? step : (recipe.Steps != null && recipe.Steps.Count > 0 ? recipe.Steps[0] : null);
                values["minVoltage"] = limitStep != null ? limitStep.MinVoltage : recipe.MinVoltage;
                values["maxVoltage"] = limitStep != null ? limitStep.MaxVoltage : recipe.MaxVoltage;
                values["minCurrent"] = limitStep != null ? limitStep.MinCurrent : recipe.MinCurrent;
                values["maxCurrent"] = limitStep != null ? limitStep.MaxCurrent : recipe.MaxCurrent;
                values["minTemp"] = limitStep != null ? limitStep.MinTemp : recipe.MinTemp;
                values["maxTemp"] = limitStep != null ? limitStep.MaxTemp : recipe.MaxTemp;
                values["minHumidity"] = limitStep != null ? limitStep.MinHumidity : recipe.MinHumidity;
                values["maxHumidity"] = limitStep != null ? limitStep.MaxHumidity : recipe.MaxHumidity;

                var retries = _settings.CommRetries;
                var ok = true;
                var written = 0;
                foreach (var section in new[] { "setpoints", "limits" })
                {
                    var obj = map[section] as JObject;
                    if (obj == null) continue;
                    foreach (var prop in obj.Properties())
                    {
                        double v;
                        if (!values.TryGetValue(prop.Name, out v)) continue;
                        var def = prop.Value as JObject;
                        if (def == null) continue;
                        var b = GetInt(def, "byte", -1);
                        if (b < 0) continue;
                        var type = GetStr(def, "type") ?? "Real";
                        var args = "db=" + db + ";byte=" + b + ";type=" + type + ";value=" + v.ToString("0.###", inv);
                        var success = false;
                        string message = null;
                        for (var attempt = 0; attempt <= retries && !success; attempt++)
                        {
                            success = _plc.Execute("WRITE", args, out message);
                        }
                        if (success) written++;
                        else
                        {
                            ok = false;
                            _lastError = "PLC 写入失败(" + prop.Name + "): " + message;
                            Logger.Warn(_lastError);
                        }
                    }
                }
                _pushCount++;
                _lastPushSummary = "已下发 PLC " + written + " 项（DB" + db + "，步骤 " + (stepIndex + 1) + "）";
                if (!ok && !_commFault)
                {
                    _commFault = true;
                    try { _alarms.Raise(AlarmLevel.Warning, "PLC 通讯", "PLC 参数下发失败：" + _lastError); } catch { }
                }
                else if (ok && _commFault)
                {
                    _commFault = false;
                    Logger.Info("PLC 参数下发已恢复。");
                }
                return ok;
            }
        }

        /// <summary>轮询 PLC 报警字：新置位 → 产生报警记录（来源 PLC）；恢复 → 记录日志。</summary>
        public void PollAlarms()
        {
            lock (_sync)
            {
                _plc = ResolvePlc();
                var map = ResolveMapping(_plc);
                if (_plc == null || map == null) return;
                var alarms = map["alarms"] as JObject;
                if (alarms == null) return;
                var bits = alarms["bits"] as JArray;
                if (bits == null || bits.Count == 0) return;
                var db = GetInt(alarms, "db", 10);
                var startByte = GetInt(alarms, "byte", 0);
                var maxBit = 0;
                foreach (var t in bits.OfType<JObject>()) maxBit = Math.Max(maxBit, GetInt(t, "bit", 0));
                var len = Math.Max(1, maxBit / 8 + 1);
                var retries = _settings.CommRetries;
                string message = null;
                var ok = false;
                for (var attempt = 0; attempt <= retries && !ok; attempt++)
                {
                    ok = _plc.Execute("READ", "db=" + db + ";byte=" + startByte + ";len=" + len, out message);
                }
                if (!ok)
                {
                    _lastError = "PLC 报警读取失败: " + message;
                    if (!_commFault)
                    {
                        _commFault = true;
                        try { _alarms.Raise(AlarmLevel.Warning, "PLC 通讯", "PLC 报警字读取失败：" + message); } catch { }
                    }
                    return;
                }
                _readCount++;
                if (_commFault)
                {
                    _commFault = false;
                    Logger.Info("PLC 通讯已恢复。");
                }
                var hex = ExtractHex(message);
                if (hex == null) return;
                foreach (var t in bits.OfType<JObject>())
                {
                    var bit = GetInt(t, "bit", -1);
                    if (bit < 0) continue;
                    var byteIndex = bit / 8;
                    var mask = 1 << (bit % 8);
                    var on = byteIndex < hex.Length && (hex[byteIndex] & mask) != 0;
                    var code = GetStr(t, "code") ?? ("B" + bit);
                    if (on)
                    {
                        if (_activeCodes.Add(code))
                        {
                            var level = ParseLevel(GetStr(t, "level"));
                            var text = GetStr(t, "text") ?? ("PLC 报警位 " + bit);
                            try { _alarms.Raise(level, "PLC", "[" + code + "] " + text); } catch { }
                        }
                    }
                    else
                    {
                        if (_activeCodes.Remove(code))
                        {
                            Logger.Info("PLC 报警已恢复: [" + code + "] " + (GetStr(t, "text") ?? string.Empty));
                        }
                    }
                }
            }
        }

        /// <summary>PLC 通讯是否正常（界面状态用）。</summary>
        public bool CommOk { get { lock (_sync) return !_commFault; } }

        private static byte[] ExtractHex(string message)
        {
            if (string.IsNullOrEmpty(message)) return null;
            var idx = message.IndexOf("HEX:", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;
            var text = message.Substring(idx + 4).Trim();
            if (text.Length % 2 != 0) return null;
            var bytes = new byte[text.Length / 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                byte b;
                if (!byte.TryParse(text.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b)) return null;
                bytes[i] = b;
            }
            return bytes;
        }

        private static AlarmLevel ParseLevel(string text)
        {
            if (string.Equals(text, "Error", StringComparison.OrdinalIgnoreCase)) return AlarmLevel.Error;
            if (string.Equals(text, "Warning", StringComparison.OrdinalIgnoreCase)) return AlarmLevel.Warning;
            return AlarmLevel.Info;
        }

        private static string GetStr(JObject o, string key)
        {
            if (o == null) return null;
            var t = o[key];
            return t == null || t.Type == JTokenType.Null ? null : t.ToString();
        }

        private static int GetInt(JObject o, string key, int def)
        {
            if (o == null) return def;
            var t = o[key];
            if (t == null || t.Type == JTokenType.Null) return def;
            int v;
            return int.TryParse(t.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def;
        }
    }
}
