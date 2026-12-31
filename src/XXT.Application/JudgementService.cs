using System;
using System.Collections.Generic;
using System.Globalization;
using XXT.Domain;

namespace XXT.Application
{
    /// <summary>
    /// 判定服务：按「当前步骤」的限值判断实测数据（电压/电流/温度/湿度）是否越限，以及每步结束时汇总判定。
    /// 规则：限值为 0 表示该步不启用该项判定；任意一项越限即判不良（Fail）；电压/电流只在该步骤有输出设定时判定。
    /// </summary>
    public static class JudgementService
    {
        /// <summary>解析步骤适用通道：空或 * = 全部；支持 A:1-16、A:*、B:3、A1、A1-A8（分号/逗号分隔）。</summary>
        public static bool IsInScope(string scope, string channelName)
        {
            var text = (scope ?? string.Empty).Trim();
            if (text.Length == 0 || text == "*") return true;
            var name = (channelName ?? string.Empty).Trim();
            if (name.Length == 0) return true;
            var letter = char.ToUpperInvariant(name[0]);
            int number;
            if (!int.TryParse(name.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) return true;
            foreach (var raw in text.Split(new[] { ';', ',', '，', '；' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var token = raw.Trim();
                if (token.Length == 0) continue;
                if (token == "*") return true;
                var colon = token.IndexOf(':');
                if (colon > 0)
                {
                    var l = char.ToUpperInvariant(token[0]);
                    if (l != letter) continue;
                    var spec = token.Substring(colon + 1).Trim();
                    if (spec == "*") return true;
                    var dash = spec.IndexOf('-');
                    if (dash > 0)
                    {
                        int from, to;
                        if (int.TryParse(spec.Substring(0, dash).Trim(), out from) && int.TryParse(spec.Substring(dash + 1).Trim(), out to) && number >= from && number <= to) return true;
                    }
                    else
                    {
                        int single;
                        if (int.TryParse(spec, out single) && number == single) return true;
                    }
                    continue;
                }
                if (string.Equals(token, name, StringComparison.OrdinalIgnoreCase)) return true;
                var d = token.IndexOf('-');
                if (d > 0)
                {
                    var left = token.Substring(0, d).Trim();
                    var right = token.Substring(d + 1).Trim();
                    int a, b;
                    if (left.Length > 1 && right.Length > 1 && char.ToUpperInvariant(left[0]) == letter && char.ToUpperInvariant(right[0]) == letter
                        && int.TryParse(left.Substring(1), out a) && int.TryParse(right.Substring(1), out b) && number >= a && number <= b) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 单次采样越限检查（FailFast，按当前步骤限值）：返回 null 表示正常，否则返回不良原因。
        /// processTempLimit：整体工艺上限（配方最高设定温度 + 公差）；未单独设置步骤温度上限时按该上限判超温，
        /// 不按当前步骤设定温度判定，避免步骤切换/升降温过渡阶段误报故障。
        /// </summary>
        public static string CheckSample(RecipeStep step, double temp, double humidity, double voltage, double current, bool hasTemp, bool hasHum, bool hasV, bool hasI, double processTempLimit = 0)
        {
            if (step == null) return null;
            var inv = CultureInfo.InvariantCulture;
            if (hasTemp && step.SetTemperature > 0)
            {
                if (step.MinTemp > 0 && temp < step.MinTemp) return "温度 " + temp.ToString("0.0", inv) + "℃ 低于下限 " + step.MinTemp.ToString("0.0", inv) + "℃";
                if (step.MaxTemp > 0 && temp > step.MaxTemp) return "温度 " + temp.ToString("0.0", inv) + "℃ 超过上限 " + step.MaxTemp.ToString("0.0", inv) + "℃";
                // 未单独设置步骤温度上限时，按整体工艺上限判定（只要不超过配方最高设定温度 + 公差即正常）
                if (step.MaxTemp <= 0 && processTempLimit > 0 && temp > processTempLimit + 0.01)
                {
                    return "温度 " + temp.ToString("0.0", inv) + "℃ 超过工艺上限 " + processTempLimit.ToString("0.0", inv) + "℃";
                }
            }
            if (hasHum && step.SetHumidity > 0)
            {
                if (step.MinHumidity > 0 && humidity < step.MinHumidity) return "湿度 " + humidity.ToString("0.0", inv) + "%RH 低于下限 " + step.MinHumidity.ToString("0.0", inv) + "%RH";
                if (step.MaxHumidity > 0 && humidity > step.MaxHumidity) return "湿度 " + humidity.ToString("0.0", inv) + "%RH 超过上限 " + step.MaxHumidity.ToString("0.0", inv) + "%RH";
            }
            if (step.SetVoltage > 0)
            {
                if (hasV)
                {
                    if (step.MinVoltage > 0 && voltage < step.MinVoltage) return "电压 " + voltage.ToString("0.00", inv) + "V 低于下限 " + step.MinVoltage.ToString("0.00", inv) + "V";
                    if (step.MaxVoltage > 0 && voltage > step.MaxVoltage) return "电压 " + voltage.ToString("0.00", inv) + "V 超过上限 " + step.MaxVoltage.ToString("0.00", inv) + "V";
                }
                if (hasI)
                {
                    if (step.MinCurrent > 0 && current < step.MinCurrent) return "电流 " + current.ToString("0.000", inv) + "A 低于下限 " + step.MinCurrent.ToString("0.000", inv) + "A";
                    if (step.MaxCurrent > 0 && current > step.MaxCurrent) return "电流 " + current.ToString("0.000", inv) + "A 超过上限 " + step.MaxCurrent.ToString("0.000", inv) + "A";
                }
            }
            return null;
        }

        /// <summary>步骤结束时汇总检查：该步极值是否越限、该步是否要求已点亮。</summary>
        public static string CheckFinal(RecipeStep step, double minV, double maxV, double minI, double maxI, double minHum, double maxHum, bool hasV, bool hasI, bool hasHum, bool lit)
        {
            if (step == null) return null;
            var inv = CultureInfo.InvariantCulture;
            if (hasV)
            {
                if (step.MinVoltage > 0 && minV < step.MinVoltage) return "电压最低 " + minV.ToString("0.00", inv) + "V 低于下限 " + step.MinVoltage.ToString("0.00", inv) + "V";
                if (step.MaxVoltage > 0 && maxV > step.MaxVoltage) return "电压最高 " + maxV.ToString("0.00", inv) + "V 超过上限 " + step.MaxVoltage.ToString("0.00", inv) + "V";
            }
            if (hasI)
            {
                if (step.MinCurrent > 0 && minI < step.MinCurrent) return "电流最低 " + minI.ToString("0.000", inv) + "A 低于下限 " + step.MinCurrent.ToString("0.000", inv) + "A";
                if (step.MaxCurrent > 0 && maxI > step.MaxCurrent) return "电流最高 " + maxI.ToString("0.000", inv) + "A 超过上限 " + step.MaxCurrent.ToString("0.000", inv) + "A";
            }
            if (hasHum)
            {
                if (step.MinHumidity > 0 && minHum < step.MinHumidity) return "湿度最低 " + minHum.ToString("0.0", inv) + "%RH 低于下限 " + step.MinHumidity.ToString("0.0", inv) + "%RH";
                if (step.MaxHumidity > 0 && maxHum > step.MaxHumidity) return "湿度最高 " + maxHum.ToString("0.0", inv) + "%RH 超过上限 " + step.MaxHumidity.ToString("0.0", inv) + "%RH";
            }
            if (step.RequireLit && !lit) return "产品未点亮（未收到点亮成功应答）";
            return null;
        }
    }
}
