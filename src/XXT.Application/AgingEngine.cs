using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json.Linq;
using XXT.Device;
using XXT.Device.Can;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.Mes;

namespace XXT.Application
{
    /// <summary>
    /// 老化流程引擎：按配方步骤驱动设备（温箱/电源/电子负载），采集温度、判定结果并落库，
    /// 同时对接 MES 完成条码校验与结果上传。仿真模式下使用虚拟温度模型做时间压缩演示；
    /// 现场模式下读取真实设备指标并下发设定值。
    /// </summary>
    public class AgingEngine : IDisposable
    {
        /// <summary>演示模式时间压缩倍数：演示时 120 虚拟秒折算 1 个采集周期，以便快速看到完整流程。</summary>
        public const int DemoTimeScale = 120;
        /// <summary>每个通道保留的温度采样点数上限（卡片取最近 40 点，详情弹窗用全量）。</summary>
        private const int MaxHistoryPoints = 360;

        private readonly object _tickLock = new object();
        private readonly AlarmService _alarms;
        private readonly ITestRecordRepository _records;
        private readonly IRecipeRepository _recipeRepo;
        private readonly SettingsService _settings;
        private readonly DeviceManager _devices;
        private readonly MesService _mes;
        private readonly ProductCsvRecorder _productCsv;
        private readonly PlcLinkService _plc;
        private readonly Random _rnd = new Random();
        private readonly List<TrendPoint> _trend = new List<TrendPoint>();
        private readonly List<string> _logs = new List<string>();
        private readonly List<RunLogItem> _runLogs = new List<RunLogItem>();
        private readonly object _logsLock = new object();
        private long[] _cabinetRecipeIds = new long[0];

        private ChannelRuntime[] _channels;
        private Timer _timer;
        private Timer _sampleTimer;
        private DateTime _lastCsvSample = DateTime.MinValue;
        private bool _started;
        private int _tickIndex;
        private int _snSeq;
        private int _totalToday;
        private int _passToday;
        private int _failToday;
        private double _avgTemp = 25.0;
        private List<Recipe> _recipeCache = new List<Recipe>();

        private int _cabinetCount;
        private int _slotRows;
        private int _slotCols;
        private int _slotsPerCabinet;

        public AgingEngine(ITestRecordRepository records, IRecipeRepository recipeRepo, AlarmService alarms, DeviceManager devices, SettingsService settings, MesService mes)
        {
            _records = records;
            _recipeRepo = recipeRepo;
            _alarms = alarms;
            _devices = devices;
            _settings = settings;
            _mes = mes;
            _productCsv = new ProductCsvRecorder(settings);
            _plc = new PlcLinkService(devices, settings, alarms);

            BuildChannels();

            Logger.LogWritten += OnLogWritten;
            RefreshRecipeCache();
            EnsureCabinetRecipeAssignments();
            RefreshCounts();
        }

        public event EventHandler<EngineSnapshot> SnapshotUpdated;

        /// <summary>最近一次手动启动失败的原因（界面提示用）。</summary>
        public string LastStartError { get; private set; }

        public int ChannelCount { get { var ch = _channels; return ch == null ? 0 : ch.Length; } }
        public int CabinetCount { get { return _cabinetCount; } }
        public int SlotRows { get { return _slotRows; } }
        public int SlotCols { get { return _slotCols; } }
        public int SlotsPerCabinet { get { return _slotsPerCabinet; } }
        public bool Simulation { get { return _settings.Simulation; } }
        /// <summary>上位机 ↔ PLC 联动服务（设定值/限值下发 + PLC 报警字解析）。</summary>
        public PlcLinkService Plc { get { return _plc; } }

        // ---------------- 布局与生命周期 ----------------

        /// <summary>按设置重建通道布局（库位数 × 每库位行数 × 列数）。布局变化会重置全部通道。</summary>
        public void ReloadLayout()
        {
            lock (_tickLock)
            {
                BuildChannels();
            }
            Logger.Info("通道布局已更新：" + _cabinetCount + " 库位 × " + _slotRows + " 行 × " + _slotCols + " 列 = " + ChannelCount + " 个通道。");
        }

        private void BuildChannels()
        {
            var cabinets = _settings.CabinetCount;
            var rows = _settings.SlotRows;
            var cols = _settings.SlotCols;
            var perCabinet = rows * cols;
            var total = _settings.ChannelCount;
            _cabinetCount = cabinets;
            _slotRows = rows;
            _slotCols = cols;
            _slotsPerCabinet = perCabinet;

            try { _productCsv.CloseAll(); } catch { }
            _outVolt.Clear();
            _outCurr.Clear();
            _outLoad.Clear();
            _outTemp.Clear();
            _outPowerMeta.Clear();
            _outLoadMeta.Clear();
            _tempEnabled.Clear();

            var channels = new ChannelRuntime[total];
            for (var i = 0; i < total; i++)
            {
                var cabinetIndex = i / perCabinet;
                var slot = i % perCabinet;
                var letter = SettingsService.CabinetLetter(cabinetIndex);
                channels[i] = new ChannelRuntime
                {
                    Index = i,
                    Name = letter + (slot + 1),
                    Cabinet = "库位 " + letter,
                    CabinetIndex = cabinetIndex,
                    Row = slot / cols,
                    Col = slot % cols,
                    State = ChannelState.Idle,
                    CurrentTemp = 25.0,
                    TargetTemp = 25.0,
                    Message = "待机",
                    NextActionTick = 2 + _rnd.Next(6)
                };
            }
            _channels = channels;
            _cabinetRecipeIds = new long[cabinets];
            EnsureCabinetRecipeAssignments();
        }

        public void Start()
        {
            lock (_tickLock)
            {
                if (_started) return;
                _started = true;
                _timer = new Timer(OnTimer, null, 800, _settings.RefreshIntervalMs);
                StartSampleTimerLocked();
            }
            Logger.Info("老化流程引擎已启动（刷新周期 " + _settings.RefreshIntervalMs + " ms，产品数据 CSV 采样间隔 " + _settings.CsvSampleIntervalMs + " ms，" + (_settings.Simulation ? "仿真模式" : "现场模式") + "）。");
        }

        public void Stop()
        {
            lock (_tickLock)
            {
                _started = false;
                if (_timer != null)
                {
                    _timer.Dispose();
                    _timer = null;
                }
                if (_sampleTimer != null)
                {
                    _sampleTimer.Dispose();
                    _sampleTimer = null;
                }
                try { _productCsv.CloseAll(); } catch { }
            }
        }

        private void StartSampleTimerLocked()
        {
            if (_sampleTimer != null)
            {
                try { _sampleTimer.Dispose(); } catch { }
                _sampleTimer = null;
            }
            if (!_started) return;
            var interval = Math.Max(50, _settings.CsvSampleIntervalMs);
            _sampleTimer = new Timer(OnSampleTimer, null, interval, interval);
        }

        /// <summary>系统设置保存后立即应用新的 CSV 采样间隔（重启采样定时器）。</summary>
        public void ReloadCsvSampling()
        {
            lock (_tickLock)
            {
                _lastCsvSample = DateTime.MinValue;
                if (_started) StartSampleTimerLocked();
            }
            Logger.Info("产品数据 CSV 采集间隔已更新为 " + _settings.CsvSampleIntervalMs + " ms。");
        }

        private void OnTimer(object state)
        {
            TickOnce();
        }

        private void OnSampleTimer(object state)
        {
            try
            {
                lock (_tickLock)
                {
                    // 采样间隔可能短于流程刷新周期：先单独刷新 CAN 回读，保证产品数据新鲜
                    try { _devices.PollCategory(DeviceCategory.CanBus); } catch { }
                    SampleProductCsv(DateTime.Now, false);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("产品数据 CSV 定时采样异常: " + ex.Message);
            }
        }

        /// <summary>立即采集一次所有运行中通道的产品数据（自检/手动触发用，不受采样间隔限制）。</summary>
        public int SampleProductDataNow()
        {
            lock (_tickLock)
            {
                try { _devices.PollCategory(DeviceCategory.CanBus); } catch { }
                return SampleProductCsv(DateTime.Now, true);
            }
        }

        /// <summary>单步推进（供定时器与离线快照/自检工具共用）。</summary>
        public void TickOnce()
        {
            EngineSnapshot snapshot;
            lock (_tickLock)
            {
                _tickIndex++;
                if (_tickIndex == 1 || _tickIndex % 30 == 0) RefreshRecipeCache();
                try { _devices.PollAll(); }
                catch (Exception ex) { Logger.Warn("设备轮询异常: " + ex.Message); }

                var now = DateTime.Now;
                foreach (var channel in _channels)
                {
                    StepChannel(channel, now);
                }
                SyncCabinetOutputs();
                try { PollCanChannels(now); } catch (Exception ex) { Logger.Warn("CAN 轮询异常: " + ex.Message); }
                try { _plc.PollAlarms(); } catch (Exception ex) { Logger.Warn("PLC 报警轮询异常: " + ex.Message); }
                UpdateTrend(now);
                try { SampleProductCsv(now, false); } catch (Exception ex) { Logger.Warn("产品数据 CSV 采样异常: " + ex.Message); }
                if (_tickIndex % 5 == 0) RefreshCounts();
                snapshot = BuildSnapshot(now);
            }

            var handler = SnapshotUpdated;
            if (handler != null)
            {
                try { handler(this, snapshot); } catch { }
            }
        }

        // ---------------- 通道状态机 ----------------

        private void StepChannel(ChannelRuntime c, DateTime now)
        {
            switch (c.State)
            {
                case ChannelState.Idle:
                    c.NextActionTick--;
                    if (_settings.AutoDemo && _settings.Simulation && c.NextActionTick <= 0)
                    {
                        TryAutoStart(c);
                    }
                    break;

                case ChannelState.Ready:
                    c.NextActionTick--;
                    if (_settings.AutoDemo && _settings.Simulation && c.NextActionTick <= 0)
                    {
                        TryAutoStart(c);
                    }
                    break;

                case ChannelState.Running:
                    if (c.PowerStarting) StepPowerStarting(c, now);
                    else StepRunning(c, now);
                    break;

                case ChannelState.Paused:
                    // 暂停：工艺计时、采样与 CAN 轮询全部冻结，等待继续或停止
                    break;

                case ChannelState.Pass:
                case ChannelState.Fail:
                case ChannelState.Fault:
                    c.NextActionTick--;
                    if (_settings.AutoDemo && _settings.Simulation && c.NextActionTick <= 0)
                    {
                        ResetInternal(c, c.State == ChannelState.Fault ? "故障恢复，重新待机" : "测试完成，等待下一轮");
                    }
                    break;
            }
        }

        private void TryAutoStart(ChannelRuntime c)
        {
            if (_recipeCache.Count == 0)
            {
                c.NextActionTick = 20;
                return;
            }
            // 让通道陆续启动，避免同一秒全部占满
            if (_rnd.NextDouble() > 0.22 && c.NextActionTick > -10)
            {
                c.NextActionTick = 1;
                return;
            }
            var recipe = _recipeCache[_rnd.Next(_recipeCache.Count)];
            var sn = c.State == ChannelState.Ready && !string.IsNullOrEmpty(c.Sn) ? c.Sn : GenerateSn(c);
            string workOrder = string.Empty, mesModel = string.Empty, error;
            var reuseScanCheck = c.State == ChannelState.Ready && c.MesVerified && !_settings.GetBool("MesCheckOnStart", false) &&
                                 string.Equals(c.MesVerifiedSn, sn, StringComparison.OrdinalIgnoreCase);
            if (!reuseScanCheck && !MesPrecheck(sn, "自动", "启动校验", out workOrder, out mesModel, out error))
            {
                Logger.Warn("通道 " + c.Name + " 自动启动被拦截: " + error);
                c.NextActionTick = 20;
                return;
            }
            if (reuseScanCheck) workOrder = c.WorkOrder ?? string.Empty;
            StartInternal(c, sn, recipe, "自动开始老化", "自动", workOrder);
        }

        /// <summary>上电启动阶段：等待输出到位（回读/稳定），到位后才开始工艺计时与温度采样。</summary>
        private void StepPowerStarting(ChannelRuntime c, DateTime now)
        {
            if (c.PowerStartTicksLeft > 0)
            {
                c.PowerStartTicksLeft--;
                c.Message = "正在启动：上电准备中…";
                return;
            }
            c.PowerStarting = false;
            c.StartTime = now;
            c.Progress = 0;
            c.Message = (string.IsNullOrEmpty(c.StepName) ? "老化" : c.StepName) + "中";
            Logger.Info("通道 " + c.Name + " 上电到位，开始工艺计时（" + c.Sn + "）。");
        }

        private void StepRunning(ChannelRuntime c, DateTime now)
        {
            if (c.ElapsedSeconds >= c.DurationSeconds)
            {
                Finish(c, now);
                return;
            }

            // 步骤定位（到边界时切换并记录日志、下发 PLC、递增步骤序号供 CAN 进入动作去重）
            var step = CurrentStep(c);
            if (step != null && step.Index != c.StepIndex)
            {
                // 上一步结束：按上一步的限值汇总判定（每步限值可不同）
                var prevStep = c.Steps != null && c.StepIndex >= 0 && c.StepIndex < c.Steps.Count ? c.Steps[c.StepIndex] : null;
                var prevReason = FinalizeStep(c, prevStep, IsChamberActive(c));
                if (!string.IsNullOrEmpty(prevReason))
                {
                    FailChannel(c, now, "步骤 " + (prevStep.Index + 1) + " " + prevStep.Name + "：" + prevReason);
                    return;
                }
                c.StepIndex = step.Index;
                c.StepName = step.Name;
                c.StepSerial++;
                Logger.Info("通道 " + c.Name + " 进入步骤 " + (step.Index + 1) + "/" + c.Steps.Count + " " + step.Name +
                            "（设定 " + step.SetTemperature.ToString("0.0") + "℃ / 湿度 " + step.SetHumidity.ToString("0.0") + "%RH / " +
                            step.SetVoltage.ToString("0.0") + "V / " + step.SetCurrent.ToString("0.0") + "A）");
                try { _plc.PushRecipe(c.Recipe, step.Source, c.StepIndex, RemainingVirtualSeconds(c, c.StepIndex)); } catch { }
            }
            c.ElapsedSeconds++;

            var chamberActive = IsChamberActive(c);
            if (_settings.Simulation && chamberActive)
            {
                // 虚拟温度模型：向当前步骤设定温度逼近 + 轻微噪声
                var target = step == null ? c.TargetTemp : step.SetTemperature;
                var diff = target - c.CurrentTemp;
                c.CurrentTemp += Math.Sign(diff) * Math.Min(Math.Abs(diff), 5.0);
                c.CurrentTemp += (_rnd.NextDouble() - 0.5) * 0.3;

                // 偶发超温尖峰：用于演示判定为不良的场景
                if (_settings.GetBool("DemoFaultInjection", true) && _rnd.NextDouble() < 0.0008 && c.ElapsedSeconds > 5)
                {
                    c.CurrentTemp = target + c.Tolerance + 0.8 + _rnd.NextDouble();
                    c.Message = "温度超出上限";
                }
            }
            else if (chamberActive)
            {
                double measured;
                string readError;
                if (!TryReadChamberTemp(c, out measured, out readError))
                {
                    FaultInternal(c, "温度采集失败: " + readError, AlarmLevel.Error);
                    return;
                }
                c.CurrentTemp = measured;
            }

            if (chamberActive)
            {
                c.CurrentTemp = Math.Round(c.CurrentTemp, 2);
                c.History.Add(c.CurrentTemp);
                c.HistoryTimes.Add(now);
                while (c.History.Count > MaxHistoryPoints)
                {
                    c.History.RemoveAt(0);
                    if (c.HistoryTimes.Count > 0) c.HistoryTimes.RemoveAt(0);
                }
                c.SumTemp += c.CurrentTemp;
                c.SampleCount++;
                if (c.CurrentTemp > c.MaxTemp) c.MaxTemp = c.CurrentTemp;
                if (c.CurrentTemp < c.MinTemp) c.MinTemp = c.CurrentTemp;
                if (step != null)
                {
                    step.CountTemp++;
                    if (c.CurrentTemp > step.MaxTemp) step.MaxTemp = c.CurrentTemp;
                    if (c.CurrentTemp < step.MinTemp) step.MinTemp = c.CurrentTemp;
                }
            }
            c.Progress = Math.Min(99.9, c.ElapsedSeconds * 100.0 / c.DurationSeconds);

            // 硬超温保护：超过工艺上限 + 5℃ 立即停止并报警（仅接入温箱时）
            if (chamberActive)
            {
                var hardLimit = StepSetTemp(c, step) + c.Tolerance + 5.0;
                if (c.CurrentTemp > hardLimit)
                {
                    c.CurrentTemp = Math.Round(c.CurrentTemp, 2);
                    FaultInternal(c, "超温保护动作: 实测 " + c.CurrentTemp.ToString("0.0") + "℃ 超过上限 " + hardLimit.ToString("0.0") + "℃", AlarmLevel.Error);
                    return;
                }
            }

            // 实测电参数/湿度采集 + 限值判定（任意一项越限立即判不良）
            UpdateMeasurements(c, step, chamberActive);
            if (step != null && step.Source != null)
            {
                var violation = JudgementService.CheckSample(step.Source, c.CurrentTemp, c.MeasuredHumidity, c.MeasuredVoltage, c.MeasuredCurrent,
                    chamberActive && c.SampleCount > 0, c.HasHumidity, c.HasVoltage, c.HasCurrent, c.Tolerance);
                if (!string.IsNullOrEmpty(violation))
                {
                    FailChannel(c, now, "步骤 " + (step.Index + 1) + " " + step.Name + "：" + violation);
                    return;
                }
            }

            if (c.Message != "温度超出上限")
            {
                c.Message = (step == null ? "老化" : step.Name) + "中";
            }
        }

        private void Finish(ChannelRuntime c, DateTime now)
        {
            FinishInternal(c, now, null);
        }

        /// <summary>判定不良：立即结束通道、记录不良原因、报警并上传 MES（限值越限/CAN 重试失败等）。</summary>
        private void FailChannel(ChannelRuntime c, DateTime now, string reason)
        {
            if (c == null || c.State != ChannelState.Running) return;
            c.FailReason = reason ?? "判定不良";
            Logger.Warn("通道 " + c.Name + "（" + c.Sn + "）判定不良: " + c.FailReason);
            try { _alarms.Raise(AlarmLevel.Warning, "通道 " + c.Name, "通道 " + c.Name + "（" + c.Sn + "）判定不良：" + c.FailReason); } catch { }
            FinishInternal(c, now, c.FailReason);
        }

        private void FinishInternal(ChannelRuntime c, DateTime now, string forcedFailReason)
        {
            var chamberActive = IsChamberActive(c);
            var avg = c.SampleCount > 0 ? c.SumTemp / c.SampleCount : c.CurrentTemp;
            var maxTemp = c.MaxTemp == double.MinValue ? c.CurrentTemp : c.MaxTemp;
            var minTemp = c.MinTemp == double.MaxValue ? c.CurrentTemp : c.MinTemp;

            var failReasons = new List<string>();
            if (!string.IsNullOrEmpty(forcedFailReason)) failReasons.Add(forcedFailReason);
            else if (!string.IsNullOrEmpty(c.FailReason)) failReasons.Add(c.FailReason);

            var tempOk = true;
            if (chamberActive)
            {
                var limit = StepMaxSetTemp(c) + c.Tolerance;
                tempOk = maxTemp <= limit + 0.01 && !c.TempExceeded && maxTemp < limit + 5.0;
                if (!tempOk && failReasons.Count == 0)
                {
                    failReasons.Add("温度最高 " + maxTemp.ToString("0.0") + "℃ 超过上限 " + limit.ToString("0.0") + "℃");
                }
            }

            // 最后一步结束汇总判定（按该步骤限值：电压/电流/湿度极值 + 该步是否要求已点亮）
            var lastStep = c.Steps != null && c.StepIndex >= 0 && c.StepIndex < c.Steps.Count ? c.Steps[c.StepIndex] : null;
            var finalReason = FinalizeStep(c, lastStep, chamberActive);
            if (!string.IsNullOrEmpty(finalReason) && !failReasons.Contains(finalReason)) failReasons.Add(finalReason);

            var pass = tempOk && failReasons.Count == 0;
            c.State = pass ? ChannelState.Pass : ChannelState.Fail;
            c.PowerStarting = false;
            c.EndTime = now;
            if (pass)
            {
                c.Progress = 100;
                c.ElapsedSeconds = c.DurationSeconds;
                c.StepIndex = Math.Max(0, c.Steps.Count - 1);
                c.StepName = c.Steps.Count > 0 ? c.Steps[c.Steps.Count - 1].Name : c.StepName;
                c.Message = "老化完成，判定良品";
            }
            else
            {
                c.FailReason = string.Join("；", failReasons.ToArray());
                c.Message = "判定不良：" + c.FailReason;
                if (c.ElapsedSeconds > c.DurationSeconds) c.ElapsedSeconds = c.DurationSeconds;
            }
            c.NextActionTick = 8;

            // 离开步骤的 CAN 指令（下电等，尽力发送，不影响判定）
            try { SendCanExitActions(c); } catch { }

            // 记录最终一行（含完成状态与终值），保留 CSV 路径用于 MES 文件上传后关闭文件
            try { WriteCsvSample(c, now); } catch { }
            var csvPath = c.CsvFilePath ?? string.Empty;
            CloseCsv(c);
            c.CsvColumns = null;

            var minutes = (int)Math.Max(1, Math.Round(c.VirtualTotalSeconds / 60.0));
            var record = new TestRecord
            {
                Sn = c.Sn,
                Model = c.Model,
                RecipeName = c.RecipeName,
                Channel = c.Name,
                StartTime = c.StartTime,
                EndTime = now,
                Result = pass ? TestResult.Pass : TestResult.Fail,
                MaxTemp = Math.Round(maxTemp, 1),
                MinTemp = Math.Round(minTemp, 1),
                AvgTemp = Math.Round(avg, 1),
                DurationMinutes = minutes,
                Operator = c.Operator ?? "自动",
                AvgVoltage = c.CountV > 0 ? Math.Round(c.SumVoltage / c.CountV, 3) : 0,
                AvgCurrent = c.CountI > 0 ? Math.Round(c.SumCurrent / c.CountI, 3) : 0,
                FailReason = pass ? string.Empty : c.FailReason,
                ExtraJson = BuildRecordExtra(c, pass),
                CsvPath = csvPath,
                Remark = "共 " + c.Steps.Count + " 步" + (_settings.Simulation ? " · 仿真压缩 ×" + DemoTimeScale : string.Empty)
            };

            // MES 结果上传（按配置：测试数据 / 过站 / 数据文件）
            string mesStatus = TryMesUpload(c, record, csvPath);
            if (!string.IsNullOrEmpty(mesStatus)) record.Remark += " · " + mesStatus;
            c.LastRecord = record;
            c.LastCsvPath = csvPath;
            c.LastMesStatus = mesStatus;

            try
            {
                _records.Add(record);
            }
            catch (Exception ex)
            {
                Logger.Error("测试记录写库失败: " + ex.Message);
            }

            RefreshCounts();
            if (pass) Logger.Info("通道 " + c.Name + " 完成: " + c.Sn + " 判定良品，平均温度 " + avg.ToString("0.0") + "℃，记录已保存。");
            else Logger.Warn("通道 " + c.Name + " 完成: " + c.Sn + " 判定不良（" + c.FailReason + "），记录已保存。");
        }

        private string BuildRecordExtra(ChannelRuntime c, bool pass)
        {
            try
            {
                var jo = new JObject();
                jo["lit"] = c.LitState ?? string.Empty;
                jo["hasVoltage"] = c.HasVoltage;
                jo["hasCurrent"] = c.HasCurrent;
                jo["maxVoltage"] = c.MaxVoltage == double.MinValue ? 0 : Math.Round(c.MaxVoltage, 3);
                jo["minVoltage"] = c.MinVoltage == double.MaxValue ? 0 : Math.Round(c.MinVoltage, 3);
                jo["maxCurrent"] = c.MaxCurrent == double.MinValue ? 0 : Math.Round(c.MaxCurrent, 3);
                jo["minCurrent"] = c.MinCurrent == double.MaxValue ? 0 : Math.Round(c.MinCurrent, 3);
                jo["failReason"] = pass ? string.Empty : (c.FailReason ?? string.Empty);
                return jo.ToString(Newtonsoft.Json.Formatting.None);
            }
            catch { return string.Empty; }
        }

        /// <summary>按步骤限值汇总本步极值与点亮要求：返回 null 表示本步通过，否则返回不良原因。</summary>
        private static string FinalizeStep(ChannelRuntime c, StepRuntime step, bool chamberActive)
        {
            if (c == null || step == null || step.Source == null) return null;
            var reason = JudgementService.CheckFinal(step.Source,
                step.MinVoltage == double.MaxValue ? 0 : step.MinVoltage, step.MaxVoltage == double.MinValue ? 0 : step.MaxVoltage,
                step.MinCurrent == double.MaxValue ? 0 : step.MinCurrent, step.MaxCurrent == double.MinValue ? 0 : step.MaxCurrent,
                step.MinHumidity == double.MaxValue ? 0 : step.MinHumidity, step.MaxHumidity == double.MinValue ? 0 : step.MaxHumidity,
                step.CountV > 0, step.CountI > 0, step.CountHum > 0, c.LitState == "已点亮");
            if (!string.IsNullOrEmpty(reason)) return reason;
            // 本步骤温度汇总：最高温度不得超过「本步设定温度 + 配方温度公差」
            if (chamberActive && step.SetTemperature > 0 && step.CountTemp > 0)
            {
                var limit = step.SetTemperature + c.Tolerance;
                if (step.MaxTemp > limit + 0.01)
                {
                    var inv = CultureInfo.InvariantCulture;
                    return "温度最高 " + step.MaxTemp.ToString("0.0", inv) + "℃ 超过上限 " + limit.ToString("0.0", inv)
                           + "℃（设定 " + step.SetTemperature.ToString("0.0", inv) + "℃ + 公差 " + c.Tolerance.ToString("0.0", inv) + "℃）";
                }
            }
            return null;
        }

        private void FaultInternal(ChannelRuntime c, string message, AlarmLevel level)
        {
            c.State = ChannelState.Fault;
            c.Message = message;
            c.NextActionTick = 25;
            try { WriteCsvSample(c, DateTime.Now); } catch { }
            CloseCsv(c);
            c.CsvColumns = null;
            Logger.Warn("通道 " + c.Name + "（" + c.Sn + "）故障: " + message);
            try
            {
                _alarms.Raise(level, "通道 " + c.Name, "通道 " + c.Name + "（" + c.Sn + "）" + message);
            }
            catch { }
        }

        private StepRuntime CurrentStep(ChannelRuntime c)
        {
            if (c.Steps == null || c.Steps.Count == 0) return null;
            for (var i = 0; i < c.Steps.Count; i++)
            {
                if (c.ElapsedSeconds < c.Steps[i].EndAt) return c.Steps[i];
            }
            return c.Steps[c.Steps.Count - 1];
        }

        /// <summary>当前步骤的设定温度（步骤未填温度时回退到配方目标温度）。</summary>
        private static double StepSetTemp(ChannelRuntime c, StepRuntime step)
        {
            if (step != null && step.SetTemperature > 0) return step.SetTemperature;
            return c.TargetTemp > 0 ? c.TargetTemp : 25;
        }

        /// <summary>整个配方所有步骤中的最高设定温度（仅用于整段结束时复核温度上限，配方目标温度不参与覆盖步骤）。</summary>
        private static double StepMaxSetTemp(ChannelRuntime c)
        {
            if (c.Steps == null || c.Steps.Count == 0) return c.TargetTemp > 0 ? c.TargetTemp : 25;
            var max = double.MinValue;
            foreach (var s in c.Steps) if (s.SetTemperature > max) max = s.SetTemperature;
            return max > 0 ? max : (c.TargetTemp > 0 ? c.TargetTemp : 25);
        }

        private void StartInternal(ChannelRuntime c, string sn, Recipe recipe, string message, string operatorName, string workOrder)
        {
            var clone = recipe.Clone();
            clone.NormalizeLegacy();
            var factor = _settings.Simulation ? DemoTimeScale : 1;
            var steps = new List<StepRuntime>();
            var virtualTotal = 0;
            var source = clone.Steps ?? new List<RecipeStep>();

            if (source.Count > 0)
            {
                // 段循环展开：某步骤配置 LoopStartSeq + LoopCount(>1) 时，把 [LoopStartSeq..该步骤] 块重复 LoopCount 次（上限 2000 步）
                var expanded = new List<RecipeStep>();
                for (var i = 0; i < source.Count && expanded.Count < 2000; i++)
                {
                    var s = source[i];
                    expanded.Add(s);
                    var loops = Math.Max(0, s.LoopCount);
                    if (loops > 1 && s.LoopStartSeq >= 1 && s.LoopStartSeq <= s.Seq)
                    {
                        var startIdx = source.FindIndex(x => x.Seq == s.LoopStartSeq);
                        if (startIdx < 0) startIdx = i;
                        for (var rep = 1; rep < loops && expanded.Count < 2000; rep++)
                        {
                            for (var k = startIdx; k <= i && expanded.Count < 2000; k++) expanded.Add(source[k]);
                        }
                    }
                }
                var cursor = 0;
                foreach (var s in expanded)
                {
                    var duration = Math.Max(1, s.DurationSeconds);
                    virtualTotal += duration;
                    var compressed = Math.Max(1, (int)Math.Round(duration / (double)factor));
                    steps.Add(new StepRuntime
                    {
                        Index = steps.Count,
                        SourceSeq = s.Seq,
                        Source = s,
                        Name = string.IsNullOrEmpty(s.Name) ? "步骤 " + (steps.Count + 1) : s.Name,
                        StartAt = cursor,
                        EndAt = cursor + compressed,
                        DurationSeconds = compressed,
                        SourceDurationSeconds = duration,
                        SetTemperature = s.SetTemperature > 0 ? s.SetTemperature : clone.TargetTemp,
                        SetHumidity = s.SetHumidity,
                        SetVoltage = s.SetVoltage,
                        SetCurrent = s.SetCurrent,
                        LoadOn = s.LoadOn,
                        ChannelScope = s.ChannelScope ?? string.Empty,
                        CanEnable = s.CanEnable,
                        CanActions = ParseCanActions(s.CanActionsJson)
                    });
                    cursor += compressed;
                }
            }
            else
            {
                var duration = Math.Max(30, clone.TotalMinutes * 60);
                virtualTotal = duration;
                var compressed = Math.Max(10, (int)Math.Round(duration / (double)factor));
                var synthetic = new RecipeStep
                {
                    Seq = 1, Name = "恒温老化", DurationSeconds = duration, SetTemperature = clone.TargetTemp, SetVoltage = 24, SetCurrent = 2, LoadOn = true,
                    MinVoltage = clone.MinVoltage, MaxVoltage = clone.MaxVoltage, MinCurrent = clone.MinCurrent, MaxCurrent = clone.MaxCurrent,
                    MinTemp = clone.MinTemp, MaxTemp = clone.MaxTemp, MinHumidity = clone.MinHumidity, MaxHumidity = clone.MaxHumidity,
                    RequireLit = clone.RequireLit, CanActionsJson = clone.CanActionsJson
                };
                steps.Add(new StepRuntime
                {
                    Index = 0,
                    SourceSeq = 1,
                    Source = synthetic,
                    Name = "恒温老化",
                    StartAt = 0,
                    EndAt = compressed,
                    DurationSeconds = compressed,
                    SourceDurationSeconds = duration,
                    SetTemperature = clone.TargetTemp,
                    SetVoltage = 24,
                    SetCurrent = 2,
                    LoadOn = true,
                    CanEnable = true,
                    CanActions = ParseCanActions(synthetic.CanActionsJson)
                });
            }

            c.Sn = sn;
            c.Recipe = clone;
            c.RecipeName = clone.Name;
            c.Model = string.IsNullOrEmpty(clone.Model) ? (c.Model ?? string.Empty) : clone.Model;
            c.TargetTemp = clone.TargetTemp;
            c.Tolerance = clone.Tolerance;
            c.Steps = steps;
            c.StepIndex = 0;
            c.StepName = steps[0].Name;
            c.VirtualTotalSeconds = virtualTotal;
            c.DurationSeconds = steps[steps.Count - 1].EndAt;
            c.StartTime = DateTime.Now;
            c.EndTime = null;
            c.ElapsedSeconds = 0;
            c.Progress = 0;
            c.SumTemp = 0;
            c.SampleCount = 0;
            c.MaxTemp = double.MinValue;
            c.MinTemp = double.MaxValue;
            c.TempExceeded = false;
            c.MeasuredVoltage = 0; c.MeasuredCurrent = 0; c.MeasuredHumidity = 0;
            c.HasVoltage = false; c.HasCurrent = false; c.HasHumidity = false;
            c.SumVoltage = 0; c.SumCurrent = 0; c.CountV = 0; c.CountI = 0; c.CountHum = 0;
            c.MinVoltage = double.MaxValue; c.MaxVoltage = double.MinValue;
            c.MinCurrent = double.MaxValue; c.MaxCurrent = double.MinValue;
            c.MinHumidity = double.MaxValue; c.MaxHumidity = double.MinValue;
            c.LitState = string.Empty;
            c.FailReason = string.Empty;
            c.CanFailCount = 0;
            c.StepSerial = 1;
            c.CanActions = new List<RecipeCanAction>();
            foreach (var st in steps) if (st.CanActions != null) c.CanActions.AddRange(st.CanActions);
            c.CanEnterSent.Clear();
            c.CanPeriodicLast.Clear();
            c.CanLog.Clear();
            c.LastRecord = null;
            c.LastCsvPath = string.Empty;
            c.LastMesStatus = string.Empty;
            c.WorkOrder = workOrder ?? string.Empty;
            c.State = ChannelState.Running;
            c.Operator = operatorName ?? "自动";
            c.PowerStarting = true;
            c.PowerStartTicksLeft = Math.Max(0, _settings.GetInt("PowerStartTicks", 1));
            c.Message = "正在启动：上电准备中…";
            CloseCsv(c);
            c.CsvColumns = null;
            c.CsvFailed = false;
            c.History.Clear();
            c.HistoryTimes.Clear();
            c.History.Add(c.CurrentTemp);
            c.HistoryTimes.Add(c.StartTime);

            Logger.Info("通道 " + c.Name + " 开始上电启动: " + sn + " / " + recipe.Name + "（" + steps.Count + " 步，目标 " + c.TargetTemp.ToString("0.0") + "℃，上电到位后开始计时" +
                        (_settings.Simulation ? "，仿真时间压缩 ×" + DemoTimeScale : string.Empty) + "）");
            try { _plc.PushRecipe(clone, steps[0].Source, 0, virtualTotal); } catch { }
        }

        private void ResetInternal(ChannelRuntime c, string message)
        {
            c.State = ChannelState.Idle;
            c.Sn = string.Empty;
            c.Recipe = null;
            c.RecipeName = string.Empty;
            c.Model = string.Empty;
            c.Steps = null;
            c.StepIndex = 0;
            c.StepName = string.Empty;
            c.WorkOrder = string.Empty;
            c.MesVerified = false;
            c.MesVerifiedSn = string.Empty;
            c.MesVerifiedBy = string.Empty;
            c.Progress = 0;
            c.ElapsedSeconds = 0;
            c.DurationSeconds = 0;
            c.VirtualTotalSeconds = 0;
            c.SumTemp = 0;
            c.SampleCount = 0;
            c.MaxTemp = double.MinValue;
            c.MinTemp = double.MaxValue;
            c.TargetTemp = 25;
            c.Tolerance = 3;
            c.TempExceeded = false;
            c.CurrentTemp = 25.0;
            c.MeasuredVoltage = 0; c.MeasuredCurrent = 0; c.MeasuredHumidity = 0;
            c.HasVoltage = false; c.HasCurrent = false; c.HasHumidity = false;
            c.SumVoltage = 0; c.SumCurrent = 0; c.CountV = 0; c.CountI = 0; c.CountHum = 0;
            c.MinVoltage = double.MaxValue; c.MaxVoltage = double.MinValue;
            c.MinCurrent = double.MaxValue; c.MaxCurrent = double.MinValue;
            c.MinHumidity = double.MaxValue; c.MaxHumidity = double.MinValue;
            c.LitState = string.Empty;
            c.FailReason = string.Empty;
            c.CanFailCount = 0;
            c.StepSerial = 0;
            c.CanActions = new List<RecipeCanAction>();
            c.CanEnterSent.Clear();
            c.CanPeriodicLast.Clear();
            c.Operator = string.Empty;
            c.EndTime = null;
            c.PowerStarting = false;
            c.PowerStartTicksLeft = 0;
            CloseCsv(c);
            c.CsvColumns = null;
            c.CsvFailed = false;
            c.History.Clear();
            c.HistoryTimes.Clear();
            c.Message = message ?? "待机";
            c.NextActionTick = 2 + _rnd.Next(8);
        }

        // ---------------- 设备输出同步 ----------------

        private sealed class OutputGroup
        {
            public IDevice Device;
            public string ChannelKey = string.Empty;
            public double Volt;
            public double Curr;
            public bool Load;
        }

        // 电源/负载按「设备 + 通道回路」分组缓存上一拍已成功下发的值（多路电源可逐通道独立设定）
        private readonly Dictionary<string, double> _outVolt = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, double> _outCurr = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, bool> _outLoad = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, IDevice> _outPowerMeta = new Dictionary<string, IDevice>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, IDevice> _outLoadMeta = new Dictionary<string, IDevice>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, double> _outTemp = new Dictionary<int, double>();
        private readonly HashSet<int> _tempEnabled = new HashSet<int>();

        /// <summary>
        /// 输出仲裁与时序下发：
        /// 温箱：每库位一台，按运行通道取最高设定温度；
        /// 电源/负载：按设备+通道回路分组（共享单输出电源取 max；多路/独立电源按通道分别下发）。
        /// 只有回读成功才更新缓存，失败下一拍自动重试；库位无运行通道时温箱停止、电源归零、负载关闭。
        /// </summary>
        private void SyncCabinetOutputs()
        {
            if (_channels == null) return;
            var cabinets = _cabinetCount;
            if (cabinets <= 0) return;
            var desiredTemp = new double[cabinets];
            var tempActive = new bool[cabinets];
            var powerGroups = new Dictionary<string, OutputGroup>(StringComparer.OrdinalIgnoreCase);
            var loadGroups = new Dictionary<string, OutputGroup>(StringComparer.OrdinalIgnoreCase);

            foreach (var c in _channels)
            {
                // 暂停通道保持当前输出（温度/供电不中断），避免暂停期间环境跌落
                if (c.State != ChannelState.Running && c.State != ChannelState.Paused) continue;
                var step = CurrentStep(c);
                if (step == null) continue;
                var cab = c.CabinetIndex;
                if (cab < 0 || cab >= cabinets) continue;
                if (!tempActive[cab]) { tempActive[cab] = true; desiredTemp[cab] = step.SetTemperature; }
                else if (step.SetTemperature > desiredTemp[cab]) desiredTemp[cab] = step.SetTemperature;

                var pdev = PickDeviceForChannel(DeviceCategory.DcPower, c);
                if (pdev != null)
                {
                    var scope = pdev.ResolveChannelScope(c.Name);
                    var key = GroupKey(pdev, scope);
                    OutputGroup g;
                    if (!powerGroups.TryGetValue(key, out g))
                    {
                        g = new OutputGroup { Device = pdev, ChannelKey = scope };
                        powerGroups[key] = g;
                        _outPowerMeta[key] = pdev;
                    }
                    if (step.SetVoltage > g.Volt) g.Volt = step.SetVoltage;
                    if (step.SetCurrent > g.Curr) g.Curr = step.SetCurrent;
                }

                var ldev = PickDeviceForChannel(DeviceCategory.ElectronicLoad, c);
                if (ldev != null)
                {
                    var scope = ldev.ResolveChannelScope(c.Name);
                    var key = GroupKey(ldev, scope);
                    OutputGroup g;
                    if (!loadGroups.TryGetValue(key, out g))
                    {
                        g = new OutputGroup { Device = ldev, ChannelKey = scope };
                        loadGroups[key] = g;
                        _outLoadMeta[key] = ldev;
                    }
                    g.Load = g.Load || step.LoadOn;
                }
            }

            // 温箱按库位（未接入温箱/关闭温控时跳过）
            for (var cab = 0; cab < cabinets; cab++)
            {
                if (!_settings.ChamberEnabled) continue;
                if (!_settings.Simulation && !_devices.DevicesOf(DeviceCategory.TemperatureChamber).Any(d => d.State != DeviceState.Offline
                    && !(d.DriverType ?? string.Empty).StartsWith("Sim", StringComparison.OrdinalIgnoreCase))) continue;
                var letter = SettingsService.CabinetLetter(cab);
                if (tempActive[cab])
                {
                    double prev;
                    if (!_outTemp.TryGetValue(cab, out prev) || Math.Abs(desiredTemp[cab] - prev) > 0.05)
                    {
                        if (!_tempEnabled.Contains(cab))
                        {
                            Logger.Info("库位 " + letter + " 温箱输出使能: 目标 " + desiredTemp[cab].ToString("0.0") + "℃");
                        }
                        if (Send(cab, DeviceCategory.TemperatureChamber, "SETTEMP", desiredTemp[cab].ToString("0.0", CultureInfo.InvariantCulture), "目标温度"))
                        {
                            _outTemp[cab] = desiredTemp[cab];
                            _tempEnabled.Add(cab);
                        }
                    }
                }
                else if (_tempEnabled.Contains(cab))
                {
                    if (Send(cab, DeviceCategory.TemperatureChamber, "STOP", null, "温箱停止"))
                    {
                        _tempEnabled.Remove(cab);
                        _outTemp[cab] = 25.0;
                        Logger.Info("库位 " + letter + " 无运行通道，温箱已停止（回常温）。");
                    }
                }
            }

            // 电源按分组
            foreach (var kv in powerGroups)
            {
                var key = kv.Key;
                var g = kv.Value;
                double prevV, prevC;
                if (!_outVolt.TryGetValue(key, out prevV) || Math.Abs(g.Volt - prevV) > 0.001)
                {
                    if (SendDevice(g.Device, g.ChannelKey, "SETVOLTAGE", g.Volt.ToString("0.00", CultureInfo.InvariantCulture), "电压"))
                    {
                        _outVolt[key] = g.Volt;
                    }
                }
                if (!_outCurr.TryGetValue(key, out prevC) || Math.Abs(g.Curr - prevC) > 0.001)
                {
                    if (SendDevice(g.Device, g.ChannelKey, "SETCURRENT", g.Curr.ToString("0.00", CultureInfo.InvariantCulture), "电流"))
                    {
                        _outCurr[key] = g.Curr;
                    }
                }
            }

            // 已无运行通道的电源回路：电压/电流归零（成功后清理缓存）
            var stalePower = new List<string>();
            foreach (var kv in _outVolt) if (!powerGroups.ContainsKey(kv.Key)) stalePower.Add(kv.Key);
            foreach (var kv in _outCurr) if (!powerGroups.ContainsKey(kv.Key) && !stalePower.Contains(kv.Key)) stalePower.Add(kv.Key);
            foreach (var key in stalePower)
            {
                double v, c;
                _outVolt.TryGetValue(key, out v);
                _outCurr.TryGetValue(key, out c);
                IDevice dev;
                if (!_outPowerMeta.TryGetValue(key, out dev) || dev == null)
                {
                    _outVolt.Remove(key);
                    _outCurr.Remove(key);
                    continue;
                }
                var route = RouteOf(key);
                var cleared = true;
                if (Math.Abs(v) > 0.001)
                {
                    if (SendDevice(dev, route, "SETVOLTAGE", "0", "电压归零")) _outVolt[key] = 0;
                    else cleared = false;
                }
                if (cleared && Math.Abs(c) > 0.001)
                {
                    if (SendDevice(dev, route, "SETCURRENT", "0", "电流归零")) _outCurr[key] = 0;
                    else cleared = false;
                }
                if (cleared)
                {
                    _outVolt.Remove(key);
                    _outCurr.Remove(key);
                    _outPowerMeta.Remove(key);
                    Logger.Info("设备 " + dev.Name + " 无运行通道，输出电压/电流已归零。");
                }
            }

            // 电子负载按分组
            foreach (var kv in loadGroups)
            {
                var key = kv.Key;
                var g = kv.Value;
                bool prev;
                if (!_outLoad.TryGetValue(key, out prev)) prev = false;
                if (prev != g.Load)
                {
                    if (SendDevice(g.Device, g.ChannelKey, g.Load ? "ON" : "OFF", null, "电子负载"))
                    {
                        _outLoad[key] = g.Load;
                    }
                }
            }

            // 已无运行通道的负载回路：关闭
            var staleLoad = new List<string>();
            foreach (var kv in _outLoad) if (kv.Value && !loadGroups.ContainsKey(kv.Key)) staleLoad.Add(kv.Key);
            foreach (var key in staleLoad)
            {
                IDevice dev;
                if (!_outLoadMeta.TryGetValue(key, out dev) || dev == null)
                {
                    _outLoad[key] = false;
                    continue;
                }
                if (SendDevice(dev, RouteOf(key), "OFF", null, "电子负载关闭"))
                {
                    _outLoad[key] = false;
                    Logger.Info("设备 " + dev.Name + " 无运行通道，电子负载已关闭。");
                }
            }
        }

        private static string GroupKey(IDevice device, string scope)
        {
            return device.ConfigId.ToString(CultureInfo.InvariantCulture) + "|" + (scope ?? string.Empty);
        }

        private static string RouteOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            var idx = key.IndexOf('|');
            return idx < 0 ? string.Empty : key.Substring(idx + 1);
        }

        private IDevice PickDevice(DeviceCategory category, int cabinetIndex)
        {
            var list = _devices.DevicesOf(category);
            if (list.Count == 0) return null;
            return list[cabinetIndex % list.Count];
        }

        /// <summary>
        /// 按通道选择电源/负载：优先使用 Parameters 中显式绑定该通道（channels / channelMap / channel）的设备
        /// （支持一个库位多台电源、每通道独立电源或一台多路电源对应多个通道）；否则沿用按库位取模的共享设备规则。
        /// </summary>
        private IDevice PickDeviceForChannel(DeviceCategory category, ChannelRuntime c)
        {
            var list = _devices.DevicesOf(category);
            if (list.Count == 0) return null;
            foreach (var d in list)
            {
                if (DeviceBindsChannel(d, c.Name)) return d;
            }
            return list[c.CabinetIndex % list.Count];
        }

        private static bool DeviceBindsChannel(IDevice device, string channelName)
        {
            if (device == null || string.IsNullOrEmpty(channelName)) return false;
            var raw = device.Parameters;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            if (raw.IndexOf("channels", StringComparison.OrdinalIgnoreCase) < 0
                && raw.IndexOf("channelMap", StringComparison.OrdinalIgnoreCase) < 0
                && raw.IndexOf("channel", StringComparison.OrdinalIgnoreCase) < 0) return false;
            try
            {
                var jo = JObject.Parse(raw);
                var arr = jo["channels"] as JArray;
                if (arr != null)
                {
                    foreach (var t in arr)
                    {
                        if (string.Equals(t.ToString(), channelName, StringComparison.OrdinalIgnoreCase)) return true;
                    }
                }
                var map = jo["channelMap"] as JObject;
                if (map != null && map[channelName] != null) return true;
                var single = jo["channel"];
                if (single != null && string.Equals(single.ToString(), channelName, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }
            return false;
        }

        private bool HasDevice(DeviceCategory category, int cabinetIndex)
        {
            var device = PickDevice(category, cabinetIndex);
            return device != null && device.State != DeviceState.Fault;
        }

        private bool Send(int cabinetIndex, DeviceCategory category, string command, string args, string what)
        {
            var device = PickDevice(category, cabinetIndex);
            if (device == null)
            {
                if (!_settings.Simulation)
                {
                    Logger.Warn("库位 " + SettingsService.CabinetLetter(cabinetIndex) + " 未配置 " + DisplayNames.Of(category) + " 设备，" + what + "指令未下发。");
                }
                // 仿真模式未配置设备时按成功处理，避免每拍重复重试
                return _settings.Simulation;
            }
            return SendDevice(device, null, command, args, what);
        }

        /// <summary>设备指令可靠层：失败重试（DeviceRetryCount）+ 电源设定回读校验（支持回读的设备）。</summary>
        private bool SendDevice(IDevice device, string channelKey, string command, string args, string what)
        {
            if (device == null) return false;
            var retries = _settings.CommRetries;
            string message = null;
            var ok = false;
            for (var attempt = 0; attempt <= retries && !ok; attempt++)
            {
                message = null;
                ok = string.IsNullOrEmpty(channelKey)
                    ? device.Execute(command, args, out message)
                    : device.ExecuteForChannel(channelKey, command, args, out message);
            }
            if (!ok)
            {
                Logger.Warn("设备 " + device.Name + " 下发 " + command + " " + (args ?? string.Empty) + " 失败（重试 " + retries + " 次）: " + message);
                if (!_settings.Simulation)
                {
                    try { _alarms.Raise(AlarmLevel.Warning, "设备通讯", device.Name + " 指令 " + command + " 执行失败: " + message); } catch { }
                }
                return false;
            }
            // 电源设定回读校验（如驱动支持 Readback：仿真电源 / SCPI 电源）
            if (device.Category == DeviceCategory.DcPower && (command == "SETVOLTAGE" || command == "SETCURRENT"))
            {
                string payload;
                try
                {
                    if (device.Readback(channelKey, out payload))
                    {
                        double rb, target;
                        if (TryParseReadback(payload, command == "SETVOLTAGE" ? "V" : "I", out rb) &&
                            double.TryParse(args, NumberStyles.Float, CultureInfo.InvariantCulture, out target))
                        {
                            double tol;
                            if (!double.TryParse(_settings.Get("PowerReadbackTolerance", "0.25"), NumberStyles.Float, CultureInfo.InvariantCulture, out tol)) tol = 0.25;
                            if (Math.Abs(rb - target) > tol)
                            {
                                Logger.Warn("设备 " + device.Name + " " + command + " 回读不符：目标 " + args + "，回读 " + rb.ToString("0.00", CultureInfo.InvariantCulture) + "（" + payload + "）");
                                return false;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Warn("设备 " + device.Name + " 回读异常: " + ex.Message);
                    return false;
                }
            }
            return true;
        }

        private static bool TryParseReadback(string payload, string field, out double value)
        {
            value = 0;
            if (string.IsNullOrEmpty(payload)) return false;
            foreach (var part in payload.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                if (kv.Length == 2 && string.Equals(kv[0].Trim(), field, StringComparison.OrdinalIgnoreCase))
                {
                    return double.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
                }
            }
            return false;
        }

        private bool TryReadChamberTemp(ChannelRuntime c, out double temperature, out string error)
        {
            temperature = 0;
            error = null;
            var device = PickDevice(DeviceCategory.TemperatureChamber, c.CabinetIndex);
            if (device == null)
            {
                error = "未配置温箱设备";
                return false;
            }
            if (device.State == DeviceState.Fault)
            {
                error = device.Name + " 通讯故障";
                return false;
            }
            var metric = device.GetMetrics().FirstOrDefault(m => m.Name == "温度");
            if (metric == null || !double.TryParse(metric.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out temperature))
            {
                error = device.Name + " 无有效温度数据";
                return false;
            }
            return true;
        }

        // ---------------- 温箱接入判定 / 实测采集 / CAN 指令轮询 ----------------

        /// <summary>当前通道是否接入温控箱：关闭 ChamberEnabled 或现场未配置温箱时不要求温箱、不判定温度。</summary>
        private bool IsChamberActive(ChannelRuntime c)
        {
            if (!_settings.ChamberEnabled) return false;
            if (_settings.Simulation) return true;
            try
            {
                return _devices.DevicesOf(DeviceCategory.TemperatureChamber).Any(d => d.State != DeviceState.Offline
                    && !(d.DriverType ?? string.Empty).StartsWith("Sim", StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }

        /// <summary>采集本拍实测电压/电流/湿度并更新统计（采集模块优先，其次 CAN 回读信号，再次温箱湿度）。</summary>
        private void UpdateMeasurements(ChannelRuntime c, StepRuntime step, bool chamberActive)
        {
            var hasV = false;
            var hasI = false;
            double v = 0, i = 0;
            try
            {
                var acq = PickDeviceForChannel(DeviceCategory.PowerMeter, c);
                if (acq != null && acq.State != DeviceState.Offline && acq.State != DeviceState.Fault)
                {
                    string payload;
                    if (acq.Readback(c.Name, out payload))
                    {
                        double tv, ti;
                        if (TryParseReadback(payload, "V", out tv)) { v = tv; hasV = true; }
                        if (TryParseReadback(payload, "I", out ti)) { i = ti; hasI = true; }
                    }
                }
            }
            catch { }
            if (!hasV || !hasI)
            {
                try
                {
                    foreach (var sig in CollectCanSignals(c))
                    {
                        if (sig == null) continue;
                        if (!hasV && sig.Name != null && sig.Name.IndexOf("电压", StringComparison.OrdinalIgnoreCase) >= 0) { v = sig.Value; hasV = true; }
                        else if (!hasI && sig.Name != null && sig.Name.IndexOf("电流", StringComparison.OrdinalIgnoreCase) >= 0) { i = sig.Value; hasI = true; }
                    }
                }
                catch { }
            }
            c.HasVoltage = hasV;
            c.HasCurrent = hasI;
            if (hasV)
            {
                c.MeasuredVoltage = v;
                c.SumVoltage += v;
                c.CountV++;
                if (v > c.MaxVoltage) c.MaxVoltage = v;
                if (v < c.MinVoltage) c.MinVoltage = v;
                if (step != null)
                {
                    step.CountV++;
                    if (v > step.MaxVoltage) step.MaxVoltage = v;
                    if (v < step.MinVoltage) step.MinVoltage = v;
                }
            }
            if (hasI)
            {
                c.MeasuredCurrent = i;
                c.SumCurrent += i;
                c.CountI++;
                if (i > c.MaxCurrent) c.MaxCurrent = i;
                if (i < c.MinCurrent) c.MinCurrent = i;
                if (step != null)
                {
                    step.CountI++;
                    if (i > step.MaxCurrent) step.MaxCurrent = i;
                    if (i < step.MinCurrent) step.MinCurrent = i;
                }
            }
            c.HasHumidity = false;
            if (chamberActive)
            {
                try
                {
                    var chamber = PickDevice(DeviceCategory.TemperatureChamber, c.CabinetIndex);
                    var metric = chamber == null ? null : chamber.GetMetrics().FirstOrDefault(m => m.Name == "湿度");
                    double h;
                    if (metric != null && double.TryParse(metric.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out h))
                    {
                        c.MeasuredHumidity = h;
                        c.HasHumidity = true;
                        c.CountHum++;
                        if (h > c.MaxHumidity) c.MaxHumidity = h;
                        if (h < c.MinHumidity) c.MinHumidity = h;
                        if (step != null)
                        {
                            step.CountHum++;
                            if (h > step.MaxHumidity) step.MaxHumidity = h;
                            if (h < step.MinHumidity) step.MinHumidity = h;
                        }
                    }
                }
                catch { }
            }
        }

        private IDevice FindMatrixDevice(ChannelRuntime c)
        {
            try
            {
                var list = _devices.DevicesOf(DeviceCategory.Other)
                    .Where(d => d.DriverType != null && d.DriverType.IndexOf("Matrix", StringComparison.OrdinalIgnoreCase) >= 0)
                    .ToList();
                if (list.Count == 0) return null;
                return list[c.CabinetIndex % list.Count];
            }
            catch { return null; }
        }

        /// <summary>
        /// 继电器矩阵 + CAN 指令轮询：每拍对所有运行中通道依次选通→发送/等待应答→断开。
        /// 同一库位一个 CAN 口经继电器逐台切换，应答帧按"当前选通通道"归属。
        /// 通讯失败重试 CommRetries 次仍无应答 → 直接判不良（FailOnTimeout=true 的指令）。
        /// </summary>
        private void PollCanChannels(DateTime now)
        {
            if (_channels == null) return;
            var retries = _settings.CommRetries;
            foreach (var c in _channels)
            {
                if (c.State != ChannelState.Running || c.PowerStarting) continue;
                if (c.Recipe == null) continue;
                var step = CurrentStep(c);
                if (step == null || !step.CanEnable) continue;
                if (!JudgementService.IsInScope(step.ChannelScope, c.Name)) continue;
                var actions = step.CanActions;
                if (actions == null || actions.Count == 0) continue;
                var canDev = PickDevice(DeviceCategory.CanBus, c.CabinetIndex) as CanBusDevice;
                if (canDev == null)
                {
                    if (_settings.Simulation) continue;
                    FailChannel(c, now, "未配置 CAN 总线设备");
                    continue;
                }
                var matrix = FindMatrixDevice(c);
                if (matrix != null)
                {
                    var selected = false;
                    string selMsg = null;
                    for (var attempt = 0; attempt <= retries && !selected; attempt++)
                    {
                        selected = matrix.ExecuteForChannel(c.Name, "SELECT", c.Name, out selMsg);
                    }
                    if (!selected)
                    {
                        FailChannel(c, now, "CAN 选通矩阵切换失败（重试 " + retries + " 次）" + (string.IsNullOrEmpty(selMsg) ? string.Empty : "：" + selMsg));
                        continue;
                    }
                }
                try
                {
                    var failed = false;
                    foreach (var action in actions)
                    {
                        var timing = (action.Timing ?? "Enter").Trim();
                        var isEnter = timing.Equals("Enter", StringComparison.OrdinalIgnoreCase);
                        var isPeriodic = timing.Equals("Periodic", StringComparison.OrdinalIgnoreCase);
                        if (!isEnter && !isPeriodic) continue;
                        var key = action.Seq + "@" + c.StepSerial;
                        if (isEnter && c.CanEnterSent.Contains(key)) continue;
                        string info;
                        var ok = SendCanAction(c, canDev, action, retries, out info);
                        AddCanLog(c, now, action, ok, info);
                        if (!ok)
                        {
                            c.CanFailCount++;
                            if (action.MarkLit) c.LitState = "点亮失败";
                            Logger.Warn("通道 " + c.Name + " 步骤 " + (step.Index + 1) + " CAN 指令 " + (action.Name ?? action.FrameId) + " 失败（重试 " + retries + " 次）: " + info);
                            if (action.FailOnTimeout)
                            {
                                FailChannel(c, now, "步骤 " + (step.Index + 1) + " CAN 通讯失败：" + (string.IsNullOrEmpty(action.Name) ? action.FrameId : action.Name) + "（重试 " + retries + " 次）" + (string.IsNullOrEmpty(info) ? string.Empty : " - " + info));
                                failed = true;
                                break;
                            }
                            if (isEnter) c.CanEnterSent.Add(key);
                            continue;
                        }
                        if (isEnter) c.CanEnterSent.Add(key);
                        if (action.MarkLit) c.LitState = "已点亮";
                    }
                    if (failed) continue;
                }
                finally
                {
                    if (matrix != null)
                    {
                        string ignore;
                        try { matrix.Execute("OPENALL", null, out ignore); } catch { }
                    }
                }
            }
        }

        private static void AddCanLog(ChannelRuntime c, DateTime now, RecipeCanAction action, bool ok, string info)
        {
            if (c == null) return;
            var label = action == null ? "CAN" : (string.IsNullOrEmpty(action.Name) ? (action.FrameId ?? "CAN") : action.Name);
            var frame = action == null ? string.Empty : ((action.FrameId ?? string.Empty) + (string.IsNullOrEmpty(action.DataHex) ? string.Empty : " " + action.DataHex));
            var text = (info ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
            if (text.Length > 96) text = text.Substring(0, 96) + "…";
            var line = now.ToString("HH:mm:ss") + " " + label + (frame.Length > 0 ? " [" + frame + "]" : string.Empty) + " → " + (ok ? (text.Length == 0 ? "成功" : text) : "失败：" + (text.Length == 0 ? "无应答" : text));
            c.CanLog.Add(line);
            while (c.CanLog.Count > 12) c.CanLog.RemoveAt(0);
        }

        /// <summary>发送单条 CAN 指令（按 CommRetries 额外重试）；info 成功时为应答/发送说明，失败时为最后错误。</summary>
        private bool SendCanAction(ChannelRuntime c, CanBusDevice canDev, RecipeCanAction action, int retries, out string info)
        {
            info = null;
            var frameId = (action.FrameId ?? string.Empty).Trim();
            if (frameId.Length == 0) { info = "未配置帧 ID"; return false; }
            if (frameId.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) frameId = frameId.Substring(2);
            var args = (action.Extended ? "X" : string.Empty) + frameId + ":" + (action.DataHex ?? string.Empty);
            var expect = !string.IsNullOrWhiteSpace(action.ExpectRxId);
            var timeout = action.TimeoutMs > 0 ? action.TimeoutMs : _settings.GetInt("CanResponseTimeoutMs", 200);
            for (var attempt = 0; attempt <= retries; attempt++)
            {
                string message;
                bool ok;
                if (expect)
                {
                    string raw;
                    ok = canDev.SendAndWait(c.Name, args, action.ExpectRxId, action.ExpectMask, action.ExpectValue, timeout, out raw, out message);
                }
                else
                {
                    ok = canDev.ExecuteForChannel(c.Name, "SEND", args, out message);
                }
                if (ok) { info = message; return true; }
                info = message;
            }
            return false;
        }

        private void SendCanExitActions(ChannelRuntime c)
        {
            if (c == null || c.Recipe == null) return;
            var step = CurrentStep(c);
            if (step == null || step.CanActions == null || step.CanActions.Count == 0) return;
            var exits = step.CanActions.Where(a => a != null && string.Equals((a.Timing ?? string.Empty).Trim(), "Exit", StringComparison.OrdinalIgnoreCase)).ToList();
            if (exits.Count == 0) return;
            var canDev = PickDevice(DeviceCategory.CanBus, c.CabinetIndex) as CanBusDevice;
            if (canDev == null) return;
            var matrix = FindMatrixDevice(c);
            string ignore;
            try
            {
                if (matrix != null) matrix.ExecuteForChannel(c.Name, "SELECT", c.Name, out ignore);
                foreach (var a in exits)
                {
                    string info;
                    var ok = SendCanAction(c, canDev, a, 1, out info);
                    AddCanLog(c, DateTime.Now, a, ok, info);
                }
            }
            finally
            {
                if (matrix != null) { try { matrix.Execute("OPENALL", null, out ignore); } catch { } }
            }
        }

        private static List<RecipeCanAction> ParseCanActions(string json)
        {
            var list = new List<RecipeCanAction>();
            if (string.IsNullOrWhiteSpace(json)) return list;
            try
            {
                var arr = JArray.Parse(json);
                var seq = 0;
                foreach (var t in arr.OfType<JObject>())
                {
                    var a = t.ToObject<RecipeCanAction>();
                    if (a == null) continue;
                    seq++;
                    if (a.Seq <= 0) a.Seq = seq;
                    list.Add(a);
                }
            }
            catch (Exception ex) { Logger.Warn("解析配方 CAN 指令失败: " + ex.Message); }
            return list;
        }

        private int RemainingVirtualSeconds(ChannelRuntime c, int stepIndex)
        {
            if (c == null || c.Steps == null || stepIndex < 0 || stepIndex >= c.Steps.Count) return 0;
            var total = 0;
            for (var i = stepIndex; i < c.Steps.Count; i++) total += Math.Max(1, c.Steps[i].SourceDurationSeconds);
            return total;
        }

        // ---------------- MES 对接 ----------------

        private bool MesPrecheck(string sn, string operatorName, string stage, out string workOrder, out string model, out string error)
        {
            workOrder = string.Empty;
            model = string.Empty;
            error = null;
            if (_settings.MesMode == MesMode.Disabled) return true;
            var lenient = !_settings.GetBool("MesBlockOnError", false);
            try
            {
                var client = _mes.CreateClient();
                var ctx = _mes.CreateContext(operatorName, stage);

                SnCheckResult snResult;
                string e;
                if (client.CheckSn(ctx, sn, out snResult, out e))
                {
                    if (snResult != null && !snResult.Pass)
                    {
                        error = "MES 条码校验未通过: " + (snResult.Message ?? "未知原因");
                        return false;
                    }
                    if (snResult != null)
                    {
                        workOrder = snResult.WorkOrder ?? string.Empty;
                        model = snResult.Model ?? string.Empty;
                    }
                }
                else if (!lenient)
                {
                    error = "MES 条码校验失败: " + (e ?? "通讯异常");
                    return false;
                }
                else Logger.Warn("[MES] 条码校验通讯异常，按放行策略继续: " + e);

                // 补查工单/机型（尽力而为：CheckSn 未返回工单或机型时调用 GetWorkOrder，失败不阻断已通过条码校验的产品）
                if (_settings.GetBool("MesFetchWorkOrder", true) && (string.IsNullOrEmpty(workOrder) || string.IsNullOrEmpty(model)))
                {
                    WorkOrderInfo order;
                    string orderError;
                    if (client.GetWorkOrder(ctx, sn, out order, out orderError) && order != null)
                    {
                        if (string.IsNullOrEmpty(workOrder)) workOrder = order.WorkOrder ?? string.Empty;
                        if (string.IsNullOrEmpty(model)) model = order.Model ?? string.Empty;
                    }
                    else if (!string.IsNullOrEmpty(orderError))
                    {
                        Logger.Warn("[MES] 补查工单未返回（继续流程）: " + orderError);
                    }
                }

                if (_settings.GetBool("MesCheckPrevious", true))
                {
                    PreviousProcessResult prev;
                    if (client.CheckPreviousProcess(ctx, sn, out prev, out e))
                    {
                        if (prev != null && !prev.Pass)
                        {
                            error = "MES 前工序校验未通过: " + (prev.Message ?? "前工序未完成");
                            return false;
                        }
                    }
                    else if (!lenient)
                    {
                        error = "MES 前工序校验失败: " + (e ?? "通讯异常");
                        return false;
                    }
                    else Logger.Warn("[MES] 前工序校验通讯异常，按放行策略继续: " + e);
                }

                if (_settings.GetBool("MesCheckUser", false))
                {
                    CertificateResult cert;
                    if (client.CheckUserCertification(ctx, operatorName, out cert, out e))
                    {
                        if (cert != null && !cert.Authorized)
                        {
                            error = "MES 人员认证未通过: " + (cert.Message ?? "无作业资质");
                            return false;
                        }
                    }
                    else if (!lenient)
                    {
                        error = "MES 人员认证失败: " + (e ?? "通讯异常");
                        return false;
                    }
                    else Logger.Warn("[MES] 人员认证通讯异常，按放行策略继续: " + e);
                }
                return true;
            }
            catch (Exception ex)
            {
                if (lenient)
                {
                    Logger.Warn("[MES] 校验异常，按放行策略继续: " + ex.Message);
                    return true;
                }
                error = "MES 校验异常: " + ex.Message;
                return false;
            }
        }

        private string TryMesUpload(ChannelRuntime c, TestRecord record, string csvPath)
        {
            if (_settings.MesMode == MesMode.Disabled) return string.Empty;
            var uploadData = _settings.GetBool("MesAutoUpload", true);
            var passStation = _settings.GetBool("MesPassStation", true);
            var uploadFile = _settings.GetBool("MesUploadFile", true);
            if (!uploadData && !passStation && !uploadFile) return string.Empty;
            try
            {
                var client = _mes.CreateClient();
                var ctx = _mes.CreateContext(record.Operator, "完成上传");
                var pass = record.Result == TestResult.Pass;
                var data = new AgingTestData
                {
                    Sn = record.Sn,
                    WorkOrder = c.WorkOrder ?? string.Empty,
                    Model = record.Model,
                    Station = ctx.Station,
                    Operator = record.Operator,
                    Result = pass ? "PASS" : "FAIL",
                    StartTime = record.StartTime,
                    EndTime = record.EndTime
                };
                data.Items.Add(new AgingTestItem { Name = "平均温度", Value = record.AvgTemp.ToString("0.0"), Unit = "℃", Result = pass ? "PASS" : "FAIL" });
                data.Items.Add(new AgingTestItem { Name = "最高温度", Value = record.MaxTemp.ToString("0.0"), Unit = "℃", Result = pass ? "PASS" : "FAIL" });
                data.Items.Add(new AgingTestItem { Name = "最低温度", Value = record.MinTemp.ToString("0.0"), Unit = "℃", Result = pass ? "PASS" : "FAIL" });
                data.Items.Add(new AgingTestItem { Name = "老化时长", Value = record.DurationMinutes.ToString(), Unit = "min", Result = "PASS" });

                var failures = new List<string>();
                if (uploadData)
                {
                    string error;
                    if (!client.UploadTestData(ctx, data, out error))
                    {
                        var detail = "通道 " + c.Name + " 条码 " + record.Sn + " 测试数据上传失败: " + (error ?? "未知错误");
                        failures.Add("测试数据上传失败");
                        Logger.Warn("[MES] " + detail);
                        try { _alarms.Raise(AlarmLevel.Warning, "MES", detail); } catch { }
                    }
                }
                if (passStation && !string.IsNullOrEmpty(c.WorkOrder))
                {
                    string error;
                    PassStationResult passResult;
                    if (client.CompletePassStation(ctx, record.Sn, c.WorkOrder, out passResult, out error) &&
                        (passResult == null || passResult.Success))
                    {
                        Logger.Info("[MES] 通道 " + c.Name + " 已调用过站接口: " + record.Sn + " / " + c.WorkOrder);
                    }
                    else
                    {
                        var detail = "通道 " + c.Name + " 条码 " + record.Sn + " MES 过站失败: " + (error ?? ((passResult == null ? null : passResult.Message) ?? "未知错误"));
                        failures.Add("过站失败");
                        Logger.Warn("[MES] " + detail);
                        try { _alarms.Raise(AlarmLevel.Warning, "MES", detail); } catch { }
                    }
                }
                if (uploadFile)
                {
                    string error;
                    string fileName = record.Sn + "_aging.txt";
                    byte[] bytes = null;
                    if (!string.IsNullOrEmpty(csvPath) && File.Exists(csvPath))
                    {
                        try
                        {
                            bytes = File.ReadAllBytes(csvPath);
                            fileName = Path.GetFileName(csvPath);
                        }
                        catch (Exception ex)
                        {
                            Logger.Warn("[MES] 读取产品 CSV 失败，改上传摘要文件: " + ex.Message);
                        }
                    }
                    if (bytes == null)
                    {
                        bytes = Encoding.UTF8.GetBytes("SN=" + record.Sn + ",Result=" + data.Result + ",AvgTemp=" + record.AvgTemp.ToString("0.0"));
                    }
                    if (!client.UploadFile(ctx, new UploadFileInfo { Sn = record.Sn, WorkOrder = c.WorkOrder ?? string.Empty, FileName = fileName, Content = bytes, Result = data.Result }, out error))
                    {
                        var detail = "通道 " + c.Name + " 条码 " + record.Sn + " MES 文件上传失败: " + (error ?? "未知错误");
                        failures.Add("文件上传失败");
                        Logger.Warn("[MES] " + detail);
                        try { _alarms.Raise(AlarmLevel.Warning, "MES", detail); } catch { }
                    }
                }
                if (failures.Count == 0) return "MES已上传";
                return "MES上传失败(" + string.Join("、", failures.ToArray()) + ")";
            }
            catch (Exception ex)
            {
                Logger.Warn("通道 " + c.Name + " MES 上传异常: " + ex.Message);
                try { _alarms.Raise(AlarmLevel.Warning, "MES", "通道 " + c.Name + " 条码 " + record.Sn + " MES 上传异常: " + ex.Message); } catch { }
                return "MES上传失败";
            }
        }

        // ---------------- 对外操作接口 ----------------

        public bool StartChannel(int index, string sn, long recipeId, string operatorName)
        {
            if (index < 0 || index >= ChannelCount) return false;
            lock (_tickLock)
            {
                var c = _channels[index];
                if (c.State != ChannelState.Idle && c.State != ChannelState.Ready)
                {
                    LastStartError = c.State == ChannelState.Disabled ? "位置已禁用，请先右键「位置启用」"
                        : (c.State == ChannelState.NoProduct ? "位置标记为无产品，请先右键「位置启用」"
                        : (c.State == ChannelState.Paused ? "通道已暂停，请先继续或停止测试" : "通道当前非空闲状态"));
                    return false;
                }
                if (recipeId <= 0)
                {
                    EnsureCabinetRecipeAssignments();
                    recipeId = GetCabinetRecipeIdLocked(c.CabinetIndex);
                }
                var recipe = recipeId > 0 ? _recipeRepo.GetById(recipeId) : null;
                if (recipe == null) { LastStartError = "配方不存在或库位未选择配方"; return false; }
                var cleanSn = string.IsNullOrWhiteSpace(sn) ? string.Empty : sn.Trim();
                var fromScan = c.State == ChannelState.Ready;
                if (fromScan)
                {
                    if (cleanSn.Length == 0) cleanSn = c.Sn;
                    else if (!string.Equals(cleanSn, c.Sn, StringComparison.OrdinalIgnoreCase))
                    {
                        LastStartError = "位置 " + c.Name + " 已上料产品 " + c.Sn + "，不能改用其他条码启动";
                        return false;
                    }
                }
                if (cleanSn.Length == 0) cleanSn = GenerateSn(c);
                string workOrder = string.Empty, mesModel = string.Empty, error;
                var op = operatorName ?? "操作员";
                var reuseScanCheck = fromScan && c.MesVerified &&
                                     string.Equals(c.MesVerifiedSn, cleanSn, StringComparison.OrdinalIgnoreCase) &&
                                     string.Equals(c.MesVerifiedBy ?? string.Empty, operatorName ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
                                     !_settings.GetBool("MesCheckOnStart", false);
                if (reuseScanCheck)
                {
                    workOrder = c.WorkOrder ?? string.Empty;
                }
                else if (!MesPrecheck(cleanSn, op, "启动校验", out workOrder, out mesModel, out error))
                {
                    LastStartError = error;
                    Logger.Warn("通道 " + c.Name + " 手动启动被拦截: " + error);
                    return false;
                }
                if (!string.IsNullOrEmpty(mesModel) && string.IsNullOrEmpty(c.Model)) c.Model = mesModel;
                StartInternal(c, cleanSn, recipe, fromScan ? "扫码上料，开始老化" : "手动开始老化", operatorName, workOrder);
                LastStartError = null;
                return true;
            }
        }

        /// <summary>启动指定库位内所有「已扫码上料（有条码）」的通道（库位启动按钮）。</summary>
        public bool StartCabinet(int cabinetIndex, long recipeId, string operatorName, out int startedCount, out string error)
        {
            startedCount = 0;
            error = null;
            if (cabinetIndex < 0 || cabinetIndex >= CabinetCount || _channels == null)
            {
                error = "库位不存在";
                return false;
            }
            lock (_tickLock)
            {
                if (recipeId <= 0)
                {
                    EnsureCabinetRecipeAssignments();
                    recipeId = GetCabinetRecipeIdLocked(cabinetIndex);
                }
                if (recipeId <= 0 || _recipeRepo.GetById(recipeId) == null)
                {
                    error = "配方不存在或库位未选择配方";
                    return false;
                }
                var letter = SettingsService.CabinetLetter(cabinetIndex);
                var candidates = new List<ChannelRuntime>();
                foreach (var c in _channels)
                {
                    if (c.CabinetIndex == cabinetIndex && c.State == ChannelState.Ready && !string.IsNullOrEmpty(c.Sn)) candidates.Add(c);
                }
                if (candidates.Count == 0)
                {
                    error = "库位 " + letter + " 当前没有已上料（有条码）的通道，请先扫码上料。";
                    return false;
                }
                foreach (var c in candidates)
                {
                    if (StartChannel(c.Index, null, recipeId, operatorName)) startedCount++;
                    else if (error == null) error = "通道 " + c.Name + " 启动失败：" + (LastStartError ?? "未知原因");
                }
                if (startedCount > 0)
                {
                    Logger.Info("库位 " + letter + " 一键启动：已启动 " + startedCount + " / " + candidates.Count + " 个有条码通道。");
                    return true;
                }
                if (error == null) error = "库位 " + letter + " 启动失败。";
                return false;
            }
        }

        public bool StopChannel(int index)
        {
            if (index < 0 || index >= ChannelCount) return false;
            lock (_tickLock)
            {
                var c = _channels[index];
                if (c.State != ChannelState.Running && c.State != ChannelState.Paused && c.State != ChannelState.Fault) return false;
                Logger.Warn("通道 " + c.Name + " 手动停止: " + c.Sn);
                ResetInternal(c, "手动停止");
                return true;
            }
        }

        /// <summary>暂停单个通道：冻结工艺计时/采样/CAN 轮询，保留输出与已运行进度。</summary>
        public bool PauseChannel(int index)
        {
            if (index < 0 || index >= ChannelCount) return false;
            lock (_tickLock)
            {
                var c = _channels[index];
                if (c.State != ChannelState.Running) return false;
                c.State = ChannelState.Paused;
                c.Message = "已暂停";
                Logger.Info("通道 " + c.Name + " 已暂停（" + c.Sn + "，已运行 " + c.ElapsedSeconds + " 秒）。");
                return true;
            }
        }

        /// <summary>继续单个已暂停通道：恢复工艺计时与轮询。</summary>
        public bool ResumeChannel(int index)
        {
            if (index < 0 || index >= ChannelCount) return false;
            lock (_tickLock)
            {
                var c = _channels[index];
                if (c.State != ChannelState.Paused) return false;
                c.State = ChannelState.Running;
                c.Message = c.PowerStarting ? "正在启动：上电准备中…" : ((string.IsNullOrEmpty(c.StepName) ? "老化" : c.StepName) + "中");
                Logger.Info("通道 " + c.Name + " 继续运行（" + c.Sn + "）。");
                return true;
            }
        }

        /// <summary>暂停整个库位：把库位内所有运行中通道置为暂停，返回暂停数量。</summary>
        public int PauseCabinet(int cabinetIndex, out int pausedCount)
        {
            pausedCount = 0;
            if (cabinetIndex < 0 || cabinetIndex >= CabinetCount || _channels == null) return 0;
            lock (_tickLock)
            {
                foreach (var c in _channels)
                {
                    if (c.CabinetIndex != cabinetIndex || c.State != ChannelState.Running) continue;
                    c.State = ChannelState.Paused;
                    c.Message = "已暂停";
                    pausedCount++;
                }
                if (pausedCount > 0) Logger.Info("库位 " + SettingsService.CabinetLetter(cabinetIndex) + " 已暂停 " + pausedCount + " 个通道。");
                return pausedCount;
            }
        }

        /// <summary>继续整个库位：把库位内所有已暂停通道恢复为运行，返回恢复数量。</summary>
        public int ResumeCabinet(int cabinetIndex, out int resumedCount)
        {
            resumedCount = 0;
            if (cabinetIndex < 0 || cabinetIndex >= CabinetCount || _channels == null) return 0;
            lock (_tickLock)
            {
                foreach (var c in _channels)
                {
                    if (c.CabinetIndex != cabinetIndex || c.State != ChannelState.Paused) continue;
                    c.State = ChannelState.Running;
                    c.Message = c.PowerStarting ? "正在启动：上电准备中…" : ((string.IsNullOrEmpty(c.StepName) ? "老化" : c.StepName) + "中");
                    resumedCount++;
                }
                if (resumedCount > 0) Logger.Info("库位 " + SettingsService.CabinetLetter(cabinetIndex) + " 已继续运行 " + resumedCount + " 个通道。");
                return resumedCount;
            }
        }

        /// <summary>停止整个库位：把库位内所有运行/暂停/故障通道复位为空闲，返回停止数量。</summary>
        public int StopCabinet(int cabinetIndex, out string error)
        {
            error = null;
            if (cabinetIndex < 0 || cabinetIndex >= CabinetCount || _channels == null) { error = "库位不存在"; return 0; }
            var count = 0;
            lock (_tickLock)
            {
                foreach (var c in _channels)
                {
                    if (c.CabinetIndex != cabinetIndex) continue;
                    if (c.State != ChannelState.Running && c.State != ChannelState.Paused && c.State != ChannelState.Fault) continue;
                    Logger.Warn("库位 " + SettingsService.CabinetLetter(cabinetIndex) + " 一键停止：通道 " + c.Name + "（" + c.Sn + "）");
                    ResetInternal(c, "库位停止");
                    count++;
                }
                if (count > 0)
                {
                    Logger.Info("库位 " + SettingsService.CabinetLetter(cabinetIndex) + " 已停止 " + count + " 个通道。");
                }
                else
                {
                    error = "库位 " + SettingsService.CabinetLetter(cabinetIndex) + " 当前没有运行或暂停的通道";
                }
            }
            return count;
        }

        public bool ResetChannel(int index)
        {
            if (index < 0 || index >= ChannelCount) return false;
            lock (_tickLock)
            {
                var c = _channels[index];
                ResetInternal(c, "手动复位");
                return true;
            }
        }

        /// <summary>清除单个不良：仅把处于「不良」的通道复位为空闲（不影响测试记录）。</summary>
        public bool ClearFailChannel(int index, out string error)
        {
            error = null;
            if (index < 0 || index >= ChannelCount) { error = "位置超出当前布局范围"; return false; }
            lock (_tickLock)
            {
                var c = _channels[index];
                if (c.State != ChannelState.Fail) { error = "位置 " + c.Name + " 当前不是不良状态"; return false; }
                ResetInternal(c, "已清除不良");
                Logger.Info("位置 " + c.Name + " 已清除不良状态。");
                return true;
            }
        }

        /// <summary>清除所有不良：把所有处于「不良」的通道复位为空闲，返回清除数量。</summary>
        public int ClearAllFail(out string error)
        {
            error = null;
            var count = 0;
            lock (_tickLock)
            {
                if (_channels == null) return 0;
                foreach (var c in _channels)
                {
                    if (c.State != ChannelState.Fail) continue;
                    ResetInternal(c, "已清除不良");
                    count++;
                }
                if (count > 0) Logger.Info("已清除所有不良：共 " + count + " 个通道。");
                else error = "当前没有不良通道";
            }
            return count;
        }

        /// <summary>设置当前位置无产品：非运行状态下标记为「无产品」（不参与自动启动/库位启动，扫码前需先启用）。</summary>
        public bool SetNoProduct(int index, out string error)
        {
            error = null;
            if (index < 0 || index >= ChannelCount) { error = "位置超出当前布局范围"; return false; }
            lock (_tickLock)
            {
                var c = _channels[index];
                if (c.State == ChannelState.Running || c.State == ChannelState.Paused) { error = "位置 " + c.Name + " 正在运行或暂停中，不能设置为无产品"; return false; }
                ResetInternal(c, "无产品");
                c.LastRecord = null;
                c.LastCsvPath = string.Empty;
                c.LastMesStatus = string.Empty;
                c.CanLog.Clear();
                c.State = ChannelState.NoProduct;
                c.Message = "无产品";
                Logger.Info("位置 " + c.Name + " 已设置为无产品。");
                return true;
            }
        }

        /// <summary>位置禁用：非运行状态下标记为「已禁用」（不参与启动与扫码上料，需先启用）。</summary>
        public bool SetDisabled(int index, out string error)
        {
            error = null;
            if (index < 0 || index >= ChannelCount) { error = "位置超出当前布局范围"; return false; }
            lock (_tickLock)
            {
                var c = _channels[index];
                if (c.State == ChannelState.Running || c.State == ChannelState.Paused) { error = "位置 " + c.Name + " 正在运行或暂停中，不能禁用"; return false; }
                ResetInternal(c, "位置已禁用");
                c.LastRecord = null;
                c.LastCsvPath = string.Empty;
                c.LastMesStatus = string.Empty;
                c.CanLog.Clear();
                c.State = ChannelState.Disabled;
                c.Message = "位置已禁用";
                Logger.Info("位置 " + c.Name + " 已禁用。");
                return true;
            }
        }

        /// <summary>位置启用：把「无产品/已禁用」恢复为空闲可上料状态。</summary>
        public bool EnableChannel(int index, out string error)
        {
            error = null;
            if (index < 0 || index >= ChannelCount) { error = "位置超出当前布局范围"; return false; }
            lock (_tickLock)
            {
                var c = _channels[index];
                if (c.State != ChannelState.NoProduct && c.State != ChannelState.Disabled)
                {
                    error = "位置 " + c.Name + " 当前无需启用（" + DisplayNames.Of(c.State) + "）";
                    return false;
                }
                ResetInternal(c, "待机");
                Logger.Info("位置 " + c.Name + " 已启用。");
                return true;
            }
        }

        /// <summary>手动上传 MES：把该通道最近一次完成的测试记录重新上传到 MES（测试数据/过站/文件按配置）。</summary>
        public bool ManualMesUpload(int index, string operatorName, out string message)
        {
            message = null;
            if (index < 0 || index >= ChannelCount) { message = "位置超出当前布局范围"; return false; }
            lock (_tickLock)
            {
                var c = _channels[index];
                if (_settings.MesMode == MesMode.Disabled) { message = "MES 未启用，请先在系统设置中配置 MES 模式"; return false; }
                if (c.LastRecord == null) { message = "位置 " + c.Name + " 暂无测试记录可上传"; return false; }
                var status = TryMesUpload(c, c.LastRecord, c.LastCsvPath ?? string.Empty);
                if (string.IsNullOrEmpty(status)) { message = "未启用任何 MES 上传项（上传数据/过站/文件均关闭）"; return false; }
                c.LastMesStatus = status;
                message = status;
                Logger.Info("位置 " + c.Name + " 手动上传 MES（" + (operatorName ?? string.Empty) + "）：" + status + "（条码 " + c.LastRecord.Sn + "）");
                return status == "MES已上传";
            }
        }

        /// <summary>扫码上料：把产品条码预置到指定位置（位置空闲时进入「已上料」状态，等待启动测试）。</summary>
        public bool LoadProduct(int index, string sn, string operatorName, out string error)
        {
            error = null;
            if (index < 0 || index >= ChannelCount) { error = "位置超出当前布局范围"; return false; }
            var clean = (sn ?? string.Empty).Trim();
            if (clean.Length == 0) { error = "产品条码为空"; return false; }
            lock (_tickLock)
            {
                RefreshRecipeCache();
                var c = _channels[index];
                if (c.State == ChannelState.Ready)
                {
                    if (string.Equals(c.Sn, clean, StringComparison.OrdinalIgnoreCase)) return true;
                    error = "位置 " + c.Name + " 已上料产品 " + c.Sn + "，请先下料";
                    return false;
                }
                if (c.State != ChannelState.Idle)
                {
                    error = c.State == ChannelState.Disabled
                        ? "位置 " + c.Name + " 已禁用，请先右键「位置启用」"
                        : (c.State == ChannelState.NoProduct
                            ? "位置 " + c.Name + " 标记为无产品，请先右键「位置启用」"
                            : "位置 " + c.Name + " 当前为" + DisplayNames.Of(c.State) + "，不能上料");
                    return false;
                }
                foreach (var other in _channels)
                {
                    if (other.Index == index || other.State == ChannelState.Idle) continue;
                    if (!string.IsNullOrEmpty(other.Sn) && string.Equals(other.Sn, clean, StringComparison.OrdinalIgnoreCase))
                    {
                        error = "产品码 " + clean + " 已在 " + other.Cabinet + " " + other.Name + "（" + DisplayNames.Of(other.State) + "），不能重复上料";
                        return false;
                    }
                }
                // 条码规则：产品条码包含某配方规则 → 所在库位自动切换到该配方；并按配方条码长度校验
                var matchedRecipe = FindRecipeByBarcodeLocked(clean);
                var activeRecipe = matchedRecipe ?? GetCabinetRecipeLocked(c.CabinetIndex);
                if (activeRecipe != null)
                {
                    if (activeRecipe.BarcodeLength > 0 && clean.Length != activeRecipe.BarcodeLength)
                    {
                        error = "条码长度不符：配方「" + activeRecipe.Name + "」要求 " + activeRecipe.BarcodeLength + " 位，实际 " + clean.Length + " 位";
                        Logger.Warn("位置 " + c.Name + " 扫码上料被条码长度校验拦截: " + error);
                        return false;
                    }
                    if (matchedRecipe != null && GetCabinetRecipeIdLocked(c.CabinetIndex) != matchedRecipe.Id)
                    {
                        if (_cabinetRecipeIds == null || _cabinetRecipeIds.Length != _cabinetCount) _cabinetRecipeIds = new long[_cabinetCount];
                        _cabinetRecipeIds[c.CabinetIndex] = matchedRecipe.Id;
                        foreach (var ch in _channels)
                        {
                            if (ch.CabinetIndex != c.CabinetIndex) continue;
                            ch.AssignedRecipeId = matchedRecipe.Id;
                            ch.AssignedRecipeName = matchedRecipe.Name ?? string.Empty;
                        }
                        Logger.Info("库位 " + SettingsService.CabinetLetter(c.CabinetIndex) + " 条码 " + clean + " 包含配方规则「" + matchedRecipe.BarcodeRule + "」，已自动切换到配方：" + matchedRecipe.Name);
                    }
                }
                // 扫码上料时与 MES 交互：判断条码是否有效/属于本站、前工序与人员资质（按配置），不通过则拦截上料
                var workOrder = string.Empty;
                var mesModel = string.Empty;
                var scanChecked = false;
                if (_settings.MesMode != MesMode.Disabled && _settings.GetBool("MesCheckOnScan", true))
                {
                    string mesError;
                    if (!MesPrecheck(clean, operatorName ?? "操作员", "扫码校验", out workOrder, out mesModel, out mesError))
                    {
                        error = string.IsNullOrEmpty(mesError) ? "MES 校验未通过，不能上料" : mesError;
                        Logger.Warn("位置 " + c.Name + " 扫码上料被 MES 拦截: " + error);
                        return false;
                    }
                    scanChecked = true;
                }
                c.Sn = clean;
                c.State = ChannelState.Ready;
                c.Message = "已上料，待启动";
                c.Recipe = null;
                c.RecipeName = string.Empty;
                c.Model = string.IsNullOrEmpty(mesModel) ? string.Empty : mesModel;
                c.Steps = null;
                c.StepIndex = 0;
                c.StepName = string.Empty;
                c.WorkOrder = workOrder ?? string.Empty;
                c.MesVerified = scanChecked;
                c.MesVerifiedSn = scanChecked ? clean : string.Empty;
                c.MesVerifiedBy = scanChecked ? (operatorName ?? string.Empty) : string.Empty;
                c.Progress = 0;
                c.ElapsedSeconds = 0;
                c.DurationSeconds = 0;
                c.NextActionTick = 4 + _rnd.Next(8);
                c.History.Clear();
                c.HistoryTimes.Clear();
                c.LastRecord = null;
                c.LastCsvPath = string.Empty;
                c.LastMesStatus = string.Empty;
                c.CanLog.Clear();
                Logger.Info("位置 " + c.Name + " 扫码上料: " + clean + "（操作员 " + (string.IsNullOrEmpty(operatorName) ? "操作员" : operatorName) + "）" +
                            (scanChecked ? "，MES 校验通过" + (string.IsNullOrEmpty(c.WorkOrder) ? string.Empty : "，工单 " + c.WorkOrder) : string.Empty));
                return true;
            }
        }

        /// <summary>下料：移除已上料但尚未开始测试的产品。</summary>
        public bool UnloadProduct(int index, out string error)
        {
            error = null;
            if (index < 0 || index >= ChannelCount) { error = "位置超出当前布局范围"; return false; }
            lock (_tickLock)
            {
                var c = _channels[index];
                if (c.State != ChannelState.Ready)
                {
                    error = "位置 " + c.Name + " 当前为" + DisplayNames.Of(c.State) + "，不能下料";
                    return false;
                }
                var sn = c.Sn;
                c.Sn = string.Empty;
                c.State = ChannelState.Idle;
                c.Message = "待机";
                c.WorkOrder = string.Empty;
                c.MesVerified = false;
                c.MesVerifiedSn = string.Empty;
                c.MesVerifiedBy = string.Empty;
                c.NextActionTick = 2 + _rnd.Next(8);
                Logger.Info("位置 " + c.Name + " 下料: " + sn);
                return true;
            }
        }

        /// <summary>读取指定位置的运行状态与条码（扫码流程用）。</summary>
        public bool TryGetSlot(int index, out ChannelState state, out string sn, out string name)
        {
            if (index < 0 || index >= ChannelCount)
            {
                state = ChannelState.Idle;
                sn = string.Empty;
                name = string.Empty;
                return false;
            }
            lock (_tickLock)
            {
                var c = _channels[index];
                state = c.State;
                sn = c.Sn ?? string.Empty;
                name = c.Name;
                return true;
            }
        }

        /// <summary>离线验收/自检用：让若干通道直接处于运行中状态（含步骤进度与历史曲线）。</summary>
        public void PreloadDemo()
        {
            lock (_tickLock)
            {
                RefreshRecipeCache();
                var n = _channels.Length;
                if (_recipeCache.Count == 0 || n == 0) return;

                var runningCount = n <= 1 ? n : Math.Max(1, n - 2);
                var fractions = new[] { 0.18, 0.35, 0.52, 0.66, 0.76, 0.88 };
                for (var i = 0; i < runningCount && i < n; i++)
                {
                    var c = _channels[i];
                    var recipe = _recipeCache[i % _recipeCache.Count];
                    StartInternal(c, GenerateSn(c), recipe, "恒温老化中", "自动", string.Empty);
                    var fraction = fractions[i % fractions.Length];
                    var elapsed = Math.Max(1, (int)(c.DurationSeconds * fraction));
                    c.ElapsedSeconds = elapsed;
                    var step = CurrentStep(c);
                    c.StepIndex = step == null ? 0 : step.Index;
                    c.StepName = step == null ? string.Empty : step.Name;
                    var target = step == null ? c.TargetTemp : step.SetTemperature;
                    c.CurrentTemp = Math.Round(target - 0.6 + _rnd.NextDouble() * 1.3, 2);
                    c.MaxTemp = step == null ? c.TargetTemp + 1.4 : step.SetTemperature + 1.4;
                    c.MinTemp = step == null ? c.TargetTemp - 1.1 : step.SetTemperature - 1.1;
                    c.SumTemp = c.CurrentTemp * Math.Max(1, elapsed);
                    c.SampleCount = Math.Max(1, elapsed);
                    c.Progress = elapsed * 100.0 / c.DurationSeconds;
                    c.PowerStarting = false;
                    c.Message = (step == null ? "老化" : step.Name) + "中";

                    c.History.Clear();
                    c.HistoryTimes.Clear();
                    var historyBase = DateTime.Now.AddSeconds(-34 * 3);
                    for (var j = 0; j < 34; j++)
                    {
                        var settle = 1 - Math.Exp(-(j + 1) / 6.0);
                        var sample = 30.0 + (target - 30.0) * settle + Math.Sin(j * 0.75 + i) * 0.35 * settle;
                        c.History.Add(Math.Round(sample, 2));
                        c.HistoryTimes.Add(historyBase.AddSeconds(j * 3));
                    }
                    c.History[c.History.Count - 1] = c.CurrentTemp;
                }

                // 展示多种状态：倒数第二个待机、最后一个良品
                if (n >= 3) ResetInternal(_channels[n - 2], "待机");
                if (n >= 2)
                {
                    var pass = _channels[n - 1];
                    var recipe = _recipeCache[0];
                    StartInternal(pass, "XXT" + DateTime.Now.ToString("yyMMdd") + pass.Name + "01", recipe, "老化完成", "自动", string.Empty);
                    pass.ElapsedSeconds = pass.DurationSeconds;
                    var lastStep = CurrentStep(pass);
                    pass.StepIndex = lastStep == null ? 0 : lastStep.Index;
                    pass.StepName = lastStep == null ? string.Empty : lastStep.Name;
                    var target = lastStep == null ? pass.TargetTemp : lastStep.SetTemperature;
                    pass.CurrentTemp = lastStep == null ? recipe.TargetTemp : lastStep.SetTemperature;
                    pass.MaxTemp = (lastStep == null ? recipe.TargetTemp : lastStep.SetTemperature) + 1.1;
                    pass.MinTemp = (lastStep == null ? recipe.TargetTemp : lastStep.SetTemperature) - 1.0;
                    pass.SumTemp = pass.CurrentTemp * pass.DurationSeconds;
                    pass.SampleCount = Math.Max(1, pass.DurationSeconds);
                    pass.Progress = 100;
                    pass.State = ChannelState.Pass;
                    pass.PowerStarting = false;
                    pass.Message = "老化完成，判定良品";
                    pass.NextActionTick = 60;
                    pass.History.Clear();
                    pass.HistoryTimes.Clear();
                    var passBase = DateTime.Now.AddSeconds(-34 * 3);
                    for (var j = 0; j < 34; j++)
                    {
                        var settle = 1 - Math.Exp(-(j + 1) / 6.0);
                        pass.History.Add(Math.Round(30.0 + (target - 30.0) * settle + Math.Sin(j * 0.7) * 0.3 * settle, 2));
                        pass.HistoryTimes.Add(passBase.AddSeconds(j * 3));
                    }
                    pass.History[pass.History.Count - 1] = pass.CurrentTemp;
                    pass.EndTime = DateTime.Now;
                }

                var running = _channels.Where(x => x.State == ChannelState.Running || x.State == ChannelState.Paused).ToList();
                _avgTemp = running.Count > 0 ? running.Average(x => x.CurrentTemp) : 25.0;
            }
        }

        // ---------------- 内部辅助 ----------------

        private string GenerateSn(ChannelRuntime c)
        {
            _snSeq++;
            return "XXT" + DateTime.Now.ToString("yyMMdd") + c.Name + (_snSeq % 1000).ToString("000");
        }

        private void RefreshRecipeCache()
        {
            try
            {
                _recipeCache = _recipeRepo.GetAll(true).Where(r => r.Enabled).ToList();
            }
            catch (Exception ex)
            {
                Logger.Warn("读取配方缓存失败: " + ex.Message);
            }
            EnsureCabinetRecipeAssignments();
        }

        // ---------------- 库位配方选择与条码规则 ----------------

        /// <summary>确保每个库位都有有效配方（默认第一个启用配方），并把所选配方同步到库位内所有通道的「已分配配方」。</summary>
        private void EnsureCabinetRecipeAssignments()
        {
            if (_cabinetCount <= 0) return;
            if (_cabinetRecipeIds == null || _cabinetRecipeIds.Length != _cabinetCount) _cabinetRecipeIds = new long[_cabinetCount];
            if (_recipeCache == null) _recipeCache = new List<Recipe>();
            for (var cab = 0; cab < _cabinetCount; cab++)
            {
                var id = _cabinetRecipeIds[cab];
                Recipe recipe = id > 0 ? _recipeCache.FirstOrDefault(r => r.Id == id) : null;
                if (recipe == null)
                {
                    recipe = _recipeCache.FirstOrDefault();
                    _cabinetRecipeIds[cab] = recipe == null ? 0 : recipe.Id;
                }
                if (_channels == null) continue;
                foreach (var c in _channels)
                {
                    if (c.CabinetIndex != cab) continue;
                    c.AssignedRecipeId = recipe == null ? 0 : recipe.Id;
                    c.AssignedRecipeName = recipe == null ? string.Empty : (recipe.Name ?? string.Empty);
                }
            }
        }

        private long GetCabinetRecipeIdLocked(int cabinetIndex)
        {
            if (cabinetIndex < 0 || cabinetIndex >= _cabinetCount || _cabinetRecipeIds == null) return 0;
            return _cabinetRecipeIds[cabinetIndex];
        }

        private Recipe GetCabinetRecipeLocked(int cabinetIndex)
        {
            var id = GetCabinetRecipeIdLocked(cabinetIndex);
            return id > 0 && _recipeCache != null ? _recipeCache.FirstOrDefault(r => r.Id == id) : null;
        }

        /// <summary>当前库位选择的配方 Id（0 表示暂无启用配方）。</summary>
        public long GetCabinetRecipeId(int cabinetIndex)
        {
            lock (_tickLock)
            {
                EnsureCabinetRecipeAssignments();
                return GetCabinetRecipeIdLocked(cabinetIndex);
            }
        }

        /// <summary>当前库位选择的配方名称。</summary>
        public string GetCabinetRecipeName(int cabinetIndex)
        {
            lock (_tickLock)
            {
                EnsureCabinetRecipeAssignments();
                var r = GetCabinetRecipeLocked(cabinetIndex);
                return r == null ? string.Empty : (r.Name ?? string.Empty);
            }
        }

        /// <summary>为库位选择配方，并把该配方同步到库位内所有通道（运行/暂停中的通道保持当前配方，下次启动生效）。</summary>
        public bool SetCabinetRecipe(int cabinetIndex, long recipeId, out string error)
        {
            error = null;
            if (cabinetIndex < 0 || cabinetIndex >= CabinetCount) { error = "库位不存在"; return false; }
            lock (_tickLock)
            {
                RefreshRecipeCache();
                var recipe = _recipeCache.FirstOrDefault(r => r.Id == recipeId);
                if (recipe == null) { error = "配方不存在或未启用"; return false; }
                if (_cabinetRecipeIds == null || _cabinetRecipeIds.Length != _cabinetCount) _cabinetRecipeIds = new long[_cabinetCount];
                _cabinetRecipeIds[cabinetIndex] = recipe.Id;
                var synced = 0;
                if (_channels != null)
                {
                    foreach (var c in _channels)
                    {
                        if (c.CabinetIndex != cabinetIndex) continue;
                        c.AssignedRecipeId = recipe.Id;
                        c.AssignedRecipeName = recipe.Name ?? string.Empty;
                        synced++;
                    }
                }
                Logger.Info("库位 " + SettingsService.CabinetLetter(cabinetIndex) + " 选择配方：" + recipe.Name + "，已同步到 " + synced + " 个通道。");
                return true;
            }
        }

        /// <summary>按条码规则匹配启用配方：条码包含配方 BarcodeRule（忽略大小写），规则更长者优先。</summary>
        private Recipe FindRecipeByBarcodeLocked(string sn)
        {
            if (string.IsNullOrEmpty(sn) || _recipeCache == null) return null;
            Recipe best = null;
            var bestLen = -1;
            var bestExact = false;
            foreach (var r in _recipeCache)
            {
                if (r == null || !r.Enabled) continue;
                var rule = (r.BarcodeRule ?? string.Empty).Trim();
                if (rule.Length == 0) continue;
                if (sn.IndexOf(rule, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var exact = r.BarcodeLength <= 0 || sn.Length == r.BarcodeLength;
                if (rule.Length > bestLen || (rule.Length == bestLen && exact && !bestExact))
                {
                    best = r;
                    bestLen = rule.Length;
                    bestExact = exact;
                }
            }
            return best;
        }

        private void RefreshCounts()
        {
            try
            {
                var today = _records.Query(DateTime.Today, DateTime.Today, null, null);
                _totalToday = today.Count;
                _passToday = today.Count(r => r.Result == TestResult.Pass);
                _failToday = today.Count(r => r.Result == TestResult.Fail);
            }
            catch
            {
                // 统计失败不影响主流程
            }
        }

        private void UpdateTrend(DateTime now)
        {
            var running = _channels.Where(c => c.State == ChannelState.Running || c.State == ChannelState.Paused).ToList();
            if (running.Count > 0)
            {
                _avgTemp = running.Average(c => c.CurrentTemp);
            }
            else
            {
                _avgTemp = _avgTemp * 0.9 + 25.0 * 0.1;
            }
            _trend.Add(new TrendPoint { Time = now, Temperature = Math.Round(_avgTemp, 2) });
            if (_trend.Count > 60) _trend.RemoveAt(0);
        }

        private ChannelSnapshot BuildChannelSnapshot(ChannelRuntime c)
        {
            var stepText = string.Empty;
            if (c.State == ChannelState.Running && !c.PowerStarting && c.Steps != null && c.Steps.Count > 0)
            {
                stepText = Localization.T("步骤 ", "Step ") + (Math.Min(c.StepIndex, c.Steps.Count - 1) + 1) + "/" + c.Steps.Count + " " + c.StepName;
            }
            else if (c.State == ChannelState.Running && c.PowerStarting)
            {
                stepText = Localization.T("正在启动", "Starting");
            }
            else if (c.State == ChannelState.Paused)
            {
                stepText = c.Steps != null && c.Steps.Count > 0
                    ? Localization.T("已暂停 · 步骤 ", "Paused · Step ") + (Math.Min(c.StepIndex, c.Steps.Count - 1) + 1) + "/" + c.Steps.Count + " " + c.StepName
                    : Localization.T("已暂停", "Paused");
            }
            return new ChannelSnapshot
            {
                Index = c.Index,
                Name = c.Name,
                Cabinet = c.Cabinet,
                CabinetIndex = c.CabinetIndex,
                Row = c.Row,
                Col = c.Col,
                PositionCode = SlotCodeParser.FormatPosition(c.Index, _slotRows, _slotCols),
                SlotText = Localization.T("第 ", "Row ") + (c.Row + 1) + Localization.T(" 行 第 ", " Col ") + (c.Col + 1) + Localization.T(" 列", ""),
                State = c.State,
                StateText = c.State == ChannelState.Running && c.PowerStarting ? Localization.T("正在启动", "Starting") : DisplayNames.Of(c.State),
                PowerStarting = c.PowerStarting,
                Sn = c.Sn ?? string.Empty,
                RecipeName = !string.IsNullOrEmpty(c.RecipeName) ? c.RecipeName : (c.AssignedRecipeName ?? string.Empty),
                Model = c.Model ?? string.Empty,
                TargetTemp = (c.State == ChannelState.Idle || c.State == ChannelState.Ready || c.State == ChannelState.NoProduct || c.State == ChannelState.Disabled) ? 0 : StepSetTemp(c, CurrentStep(c)),
                CurrentTemp = Math.Round(c.CurrentTemp, 1),
                Progress = Math.Round(c.Progress, 1),
                ElapsedSeconds = c.ElapsedSeconds,
                DurationSeconds = c.DurationSeconds,
                ElapsedText = FormatDuration(c.ElapsedSeconds) + " / " + FormatDuration(c.DurationSeconds),
                Message = c.Message ?? string.Empty,
                StepIndex = c.StepIndex,
                StepCount = c.Steps == null ? 0 : c.Steps.Count,
                StepName = c.StepName ?? string.Empty,
                StepText = stepText,
                WorkOrder = c.WorkOrder ?? string.Empty,
                MeasuredVoltage = Math.Round(c.MeasuredVoltage, 3),
                MeasuredCurrent = Math.Round(c.MeasuredCurrent, 3),
                MeasuredHumidity = Math.Round(c.MeasuredHumidity, 1),
                HasMeasuredVoltage = c.HasVoltage,
                HasMeasuredCurrent = c.HasCurrent,
                HasMeasuredHumidity = c.HasHumidity,
                LitText = !string.IsNullOrEmpty(c.LitState) ? c.LitState : (c.Recipe != null && (c.Recipe.RequireLit || (c.CanActions != null && c.CanActions.Count > 0)) ? "未点亮" : string.Empty),
                FailReason = c.FailReason ?? string.Empty,
                LastMesStatus = c.LastMesStatus ?? string.Empty,
                History = c.History.Skip(Math.Max(0, c.History.Count - 40)).ToList()
            };
        }

        /// <summary>读取单个产品的详细数据（基本数据、温度曲线、步骤、历史测试记录），供详情弹窗使用。</summary>
        public ChannelDetail GetChannelDetail(int index)
        {
            lock (_tickLock)
            {
                if (_channels == null || index < 0 || index >= _channels.Length) return null;
                var c = _channels[index];
                var detail = new ChannelDetail { Channel = BuildChannelSnapshot(c) };
                var avg = c.SampleCount > 0 ? c.SumTemp / c.SampleCount : c.CurrentTemp;
                var maxTemp = c.MaxTemp == double.MinValue ? 0 : c.MaxTemp;
                var minTemp = c.MinTemp == double.MaxValue ? 0 : c.MinTemp;
                detail.MaxTemp = Math.Round(maxTemp, 1);
                detail.MinTemp = Math.Round(minTemp, 1);
                detail.AvgTemp = Math.Round(avg, 1);
                detail.Tolerance = c.Tolerance;
                var curStep = CurrentStep(c);
                var curSet = StepSetTemp(c, curStep);
                detail.UpperLimit = Math.Round(curSet + c.Tolerance, 1);
                detail.HardLimit = Math.Round(curSet + c.Tolerance + 5.0, 1);
                detail.SampleCount = c.SampleCount;
                detail.StartTime = c.StartTime == default(DateTime) ? (DateTime?)null : c.StartTime;
                detail.EndTime = c.EndTime;
                detail.Operator = c.Operator ?? string.Empty;
                detail.CabinetLetter = SettingsService.CabinetLetter(c.CabinetIndex);
                detail.SlotText = Localization.T("第 ", "Row ") + (c.Row + 1) + Localization.T(" 行 第 ", " Col ") + (c.Col + 1) + Localization.T(" 列", "");
                detail.PositionCode = SlotCodeParser.FormatPosition(c.Index, _slotRows, _slotCols);

                var step = CurrentStep(c);
                RecipeStep firstStep = c.Recipe != null && c.Recipe.Steps != null && c.Recipe.Steps.Count > 0 ? c.Recipe.Steps[0] : null;
                detail.SetVoltage = step != null ? step.SetVoltage : (firstStep != null ? firstStep.SetVoltage : 0);
                detail.SetCurrent = step != null ? step.SetCurrent : (firstStep != null ? firstStep.SetCurrent : 0);
                detail.LoadOn = step != null ? step.LoadOn : (firstStep != null && firstStep.LoadOn);

                for (var i = 0; i < c.History.Count; i++)
                {
                    var t = i < c.HistoryTimes.Count ? c.HistoryTimes[i] : (detail.StartTime ?? DateTime.Now);
                    detail.Points.Add(new TrendPoint { Time = t, Temperature = Math.Round(c.History[i], 1) });
                }

                if (c.Steps != null)
                {
                    for (var i = 0; i < c.Steps.Count; i++)
                    {
                        var s = c.Steps[i];
                        var status = Localization.T("未开始", "Pending");
                        if (c.State == ChannelState.Pass || c.State == ChannelState.Fail || c.State == ChannelState.Fault)
                        {
                            if (c.ElapsedSeconds >= s.EndAt) status = Localization.T("已完成", "Done");
                            else if (c.ElapsedSeconds > s.StartAt) status = Localization.T("已中断", "Abort");
                        }
                        else if (c.State == ChannelState.Running || c.State == ChannelState.Paused)
                        {
                            if (c.PowerStarting) status = Localization.T("待启动", "Ready");
                            else if (c.ElapsedSeconds >= s.EndAt) status = Localization.T("已完成", "Done");
                            else if (s.Index == c.StepIndex) status = c.State == ChannelState.Paused ? Localization.T("已暂停", "Paused") : Localization.T("进行中", "Running");
                        }
                        detail.Steps.Add(new ChannelStepInfo
                        {
                            Index = s.Index + 1,
                            Name = s.Name,
                            DurationSeconds = s.SourceDurationSeconds > 0 ? s.SourceDurationSeconds : s.DurationSeconds,
                            DurationText = FormatDuration(s.SourceDurationSeconds > 0 ? s.SourceDurationSeconds : s.DurationSeconds),
                            SetTemperature = Math.Round(s.SetTemperature, 1),
                            SetHumidity = Math.Round(s.SetHumidity, 1),
                            SetVoltage = Math.Round(s.SetVoltage, 1),
                            SetCurrent = Math.Round(s.SetCurrent, 2),
                            LoadOn = s.LoadOn,
                            LoadText = Localization.T(s.LoadOn ? "是" : "否", s.LoadOn ? "Yes" : "No"),
                            Status = status
                        });
                    }
                }

                if (!string.IsNullOrEmpty(c.Sn))
                {
                    try
                    {
                        var records = _records.Query(null, null, c.Sn, null);
                        foreach (var r in records)
                        {
                            if (string.Equals(r.Sn, c.Sn, StringComparison.OrdinalIgnoreCase) && detail.Records.Count < 20) detail.Records.Add(r);
                        }
                    }
                    catch { }
                }
                detail.CanSignals = CollectCanSignals(c);
                detail.CanLog = new List<string>(c.CanLog);
                try
                {
                    var canDevices = _devices.DevicesOf(DeviceCategory.CanBus);
                    if (canDevices.Count > 0)
                    {
                        detail.CanStatusText = string.Join(" / ", canDevices.Select(d => d.Name + "（" + DisplayNames.Of(d.State) + "）"));
                    }
                    else
                    {
                        detail.CanStatusText = _settings.Simulation ? Localization.T("未配置 CAN 设备（使用仿真回读）", "CAN device not configured (using simulation)") : Localization.T("未配置 CAN 设备", "CAN device not configured");
                    }
                }
                catch { detail.CanStatusText = string.Empty; }
                return detail;
            }
        }

        /// <summary>汇总该通道的 CAN 产品回读数据：优先取真实/仿真 CAN 设备的解码信号；未配置设备且为仿真模式时生成仿真数据。</summary>
        private IList<CanSignalValue> CollectCanSignals(ChannelRuntime c)
        {
            var result = new List<CanSignalValue>();
            try
            {
                var canDevices = _devices.DevicesOf(DeviceCategory.CanBus);
                foreach (var d in canDevices)
                {
                    var dev = d as CanBusDevice;
                    if (dev == null || dev.State == DeviceState.Offline) continue;
                    var list = dev.GetChannelSignals(c.Name, c.Index, c.CurrentTemp);
                    if (list == null || list.Count == 0) continue;
                    foreach (var item in list)
                    {
                        if (result.Count >= 24) break;
                        result.Add(item);
                    }
                    if (result.Count > 0) break;
                }
                if (result.Count == 0 && _settings.Simulation)
                {
                    var sim = CanSimulation.CreateSignals(c.Name, c.Index, c.CurrentTemp);
                    foreach (var item in sim)
                    {
                        if (result.Count >= 24) break;
                        result.Add(item);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("读取 CAN 回读数据失败: " + ex.Message);
            }
            return result;
        }

        // ---------------- 产品数据 CSV 采集 ----------------

        /// <summary>CSV 固定列（其余列由 CAN 回读信号动态追加）.</summary>
        private static readonly string[] CsvFixedHeaders =
        {
            "采集时间", "通道", "条码", "配方", "步骤", "运行秒", "状态",
            "实测温度(℃)", "目标温度(℃)", "设定电压(V)", "设定电流(A)", "负载",
            "实测湿度(%RH)", "实测电压(V)", "实测电流(A)", "点亮状态", "不良原因"
        };

        /// <summary>采样到点后的采集：遍历运行中通道（含上电启动阶段），每通道写入一行产品数据。</summary>
        private int SampleProductCsv(DateTime now, bool force)
        {
            if (!force)
            {
                var interval = _settings.CsvSampleIntervalMs;
                if (_lastCsvSample != DateTime.MinValue && (now - _lastCsvSample).TotalMilliseconds < interval * 0.8) return 0;
            }
            if (_channels == null) return 0;
            var wrote = 0;
            foreach (var c in _channels)
            {
                if (c.State != ChannelState.Running) continue;
                try { if (WriteCsvSample(c, now)) wrote++; } catch (Exception ex) { Logger.Warn("通道 " + c.Name + " CSV 写入异常: " + ex.Message); }
            }
            _lastCsvSample = now;
            return wrote;
        }

        private static string CsvColumnLabel(CanSignalValue s)
        {
            var unit = (s.Unit ?? string.Empty).Trim();
            return string.IsNullOrEmpty(unit) ? (s.Name ?? string.Empty) : (s.Name + "(" + unit + ")");
        }

        /// <summary>当前通道可用的 CAN 信号列（名称+单位）：取已配置 CAN 设备定义；仿真模式或未配置时用标准仿真定义。</summary>
        private List<CanSignalValue> CollectCanSchema(ChannelRuntime c)
        {
            var result = new List<CanSignalValue>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var d in _devices.DevicesOf(DeviceCategory.CanBus))
                {
                    var dev = d as CanBusDevice;
                    if (dev == null) continue;
                    var schema = dev.GetSignalSchema();
                    if (schema == null) continue;
                    foreach (var item in schema)
                    {
                        if (item == null || string.IsNullOrEmpty(item.Name) || !seen.Add(item.Name)) continue;
                        result.Add(item);
                    }
                }
            }
            catch { }
            if (result.Count == 0 && _settings.Simulation)
            {
                foreach (var item in CanSimulation.CreateSchema())
                {
                    if (item == null || string.IsNullOrEmpty(item.Name) || !seen.Add(item.Name)) continue;
                    result.Add(item);
                }
            }
            return result;
        }

        private bool EnsureCsvFile(ChannelRuntime c)
        {
            if (!string.IsNullOrEmpty(c.CsvFilePath)) return true;
            if (c.CsvFailed) return false;
            try
            {
                var schema = CollectCanSchema(c);
                c.CsvColumns = schema;
                var headers = new List<string>(CsvFixedHeaders);
                foreach (var s in schema) headers.Add(CsvColumnLabel(s));
                var started = c.StartTime == default(DateTime) ? DateTime.Now : c.StartTime;
                var path = _productCsv.BuildFilePath(c.Name, c.Sn, started);
                string error;
                if (!_productCsv.Open(c.Index, path, headers, out error))
                {
                    c.CsvFailed = true;
                    Logger.Warn("通道 " + c.Name + " 产品数据 CSV 创建失败: " + error);
                    return false;
                }
                c.CsvFilePath = path;
                Logger.Info("通道 " + c.Name + " 产品数据 CSV: " + path);
                return true;
            }
            catch (Exception ex)
            {
                c.CsvFailed = true;
                Logger.Warn("通道 " + c.Name + " 产品数据 CSV 创建异常: " + ex.Message);
                return false;
            }
        }

        /// <summary>写入一行产品数据（固定列 + 当前 CAN 回读信号值）；首次调用时创建 CSV 文件与表头。</summary>
        private bool WriteCsvSample(ChannelRuntime c, DateTime now)
        {
            if (!EnsureCsvFile(c)) return false;
            try
            {
                var step = CurrentStep(c);
                var stateText = c.PowerStarting ? "正在启动" : DisplayNames.Of(c.State);
                var fields = new List<string>(CsvFixedHeaders.Length + (c.CsvColumns == null ? 0 : c.CsvColumns.Count))
                {
                    now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
                    c.Name ?? string.Empty,
                    c.Sn ?? string.Empty,
                    c.RecipeName ?? string.Empty,
                    c.PowerStarting ? "正在启动" : (c.StepName ?? string.Empty),
                    c.ElapsedSeconds.ToString(CultureInfo.InvariantCulture),
                    stateText,
                    c.CurrentTemp.ToString("0.00", CultureInfo.InvariantCulture),
                    (step == null ? c.TargetTemp : step.SetTemperature).ToString("0.0", CultureInfo.InvariantCulture),
                    (step == null ? 0.0 : step.SetVoltage).ToString("0.00", CultureInfo.InvariantCulture),
                    (step == null ? 0.0 : step.SetCurrent).ToString("0.00", CultureInfo.InvariantCulture),
                    step != null && step.LoadOn ? "开" : "关",
                    c.HasHumidity ? c.MeasuredHumidity.ToString("0.0", CultureInfo.InvariantCulture) : string.Empty,
                    c.HasVoltage ? c.MeasuredVoltage.ToString("0.00", CultureInfo.InvariantCulture) : string.Empty,
                    c.HasCurrent ? c.MeasuredCurrent.ToString("0.000", CultureInfo.InvariantCulture) : string.Empty,
                    c.LitState ?? string.Empty,
                    c.FailReason ?? string.Empty
                };
                if (c.CsvColumns != null && c.CsvColumns.Count > 0)
                {
                    var signals = CollectCanSignals(c);
                    foreach (var col in c.CsvColumns)
                    {
                        CanSignalValue found = null;
                        for (var i = 0; i < signals.Count; i++)
                        {
                            if (string.Equals(signals[i].Name, col.Name, StringComparison.OrdinalIgnoreCase)) { found = signals[i]; break; }
                        }
                        if (found == null)
                        {
                            fields.Add(string.Empty);
                        }
                        else
                        {
                            fields.Add(string.IsNullOrEmpty(found.ValueText)
                                ? found.Value.ToString("0.###", CultureInfo.InvariantCulture)
                                : found.ValueText);
                        }
                    }
                }
                string error;
                if (!_productCsv.Append(c.Index, fields, out error))
                {
                    c.CsvFailed = true;
                    Logger.Warn("通道 " + c.Name + " 产品数据 CSV 写入失败: " + error);
                    CloseCsv(c);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.Warn("通道 " + c.Name + " 产品数据 CSV 写入异常: " + ex.Message);
                return false;
            }
        }

        private void CloseCsv(ChannelRuntime c)
        {
            if (c == null) return;
            if (!string.IsNullOrEmpty(c.CsvFilePath))
            {
                try { _productCsv.Close(c.Index); } catch { }
                c.CsvFilePath = string.Empty;
            }
        }

        /// <summary>不推进流程，直接获取当前时刻的引擎快照（界面刷新/扫码窗口用）。</summary>
        public EngineSnapshot CurrentSnapshot()
        {
            lock (_tickLock)
            {
                return BuildSnapshot(DateTime.Now);
            }
        }

        private EngineSnapshot BuildSnapshot(DateTime now)
        {
            var snapshot = new EngineSnapshot
            {
                Time = now,
                RunningCount = _channels.Count(c => c.State == ChannelState.Running || c.State == ChannelState.Paused)
            };
            snapshot.TotalToday = _totalToday;
            snapshot.PassToday = _passToday;
            snapshot.FailToday = _failToday;
            snapshot.YieldPercent = _totalToday == 0 ? 0 : _passToday * 100.0 / _totalToday;
            snapshot.AvgTemp = Math.Round(_avgTemp, 1);
            snapshot.Simulation = _settings.Simulation;
            try
            {
                snapshot.DeviceCount = _devices.Devices.Count;
                snapshot.OnlineDevices = _devices.OnlineCount;
            }
            catch { }
            try
            {
                snapshot.UnackAlarms = _alarms.UnacknowledgedCount();
            }
            catch { }

            foreach (var c in _channels)
            {
                snapshot.Channels.Add(BuildChannelSnapshot(c));
            }
            snapshot.Trend = _trend.Select(p => new TrendPoint { Time = p.Time, Temperature = p.Temperature }).ToList();
            lock (_logsLock)
            {
                snapshot.RecentLogs = _logs.Skip(Math.Max(0, _logs.Count - 8)).ToList();
                snapshot.RecentRunLogs = _runLogs.Skip(Math.Max(0, _runLogs.Count - 200)).Reverse().ToList();
            }
            return snapshot;
        }

        private static string FormatDuration(int seconds)
        {
            if (seconds < 0) seconds = 0;
            var ts = TimeSpan.FromSeconds(seconds);
            return ts.TotalHours >= 1 ? string.Format("{0:00}:{1:00}:{2:00}", (int)ts.TotalHours, ts.Minutes, ts.Seconds) : string.Format("{0:00}:{1:00}", ts.Minutes, ts.Seconds);
        }

        private void OnLogWritten(string line)
        {
            var item = ParseRunLog(line);
            lock (_logsLock)
            {
                _logs.Add(line);
                if (_logs.Count > 80) _logs.RemoveAt(0);
                _runLogs.Add(item);
                if (_runLogs.Count > 200) _runLogs.RemoveAt(0);
            }
        }

        /// <summary>把 Logger 文本行解析为带类别的运行日志（报警红 / 警告橙 / 成功绿 / 信息蓝灰）。</summary>
        private static RunLogItem ParseRunLog(string line)
        {
            var text = line ?? string.Empty;
            var time = DateTime.Now.ToString("HH:mm:ss");
            var tag = "INF";
            if (text.StartsWith("["))
            {
                var i = text.IndexOf(']');
                if (i > 1)
                {
                    time = text.Substring(1, i - 1);
                    var rest = text.Substring(i + 1).TrimStart();
                    if (rest.StartsWith("["))
                    {
                        var j = rest.IndexOf(']');
                        if (j > 0)
                        {
                            tag = rest.Substring(1, j - 1);
                            text = rest.Substring(j + 1).TrimStart();
                        }
                    }
                }
            }
            string kind;
            if (tag == "ERR" || ContainsAny(text, "报警", "不良", "故障", "失败", "超温", "拦截", "异常", "错误", "急停", "缺相", "保护"))
                kind = "ALARM";
            else if (tag == "WRN" || ContainsAny(text, "警告", "未配置", "重试", "不符"))
                kind = "WARN";
            else if (ContainsAny(text, "良品", "完成", "成功", "已上料", "已启动", "已继续", "已暂停", "已停止", "已清除", "已启用", "已禁用", "已切换", "选择配方", "已导出", "已导入", "保存配方", "登录成功", "上电到位", "开始上电"))
                kind = "OK";
            else
                kind = "INFO";
            return new RunLogItem
            {
                TimeText = time,
                Kind = kind,
                Tag = kind == "ALARM" ? "报警" : (kind == "WARN" ? "警告" : (kind == "OK" ? "成功" : "信息")),
                Message = text
            };
        }

        private static bool ContainsAny(string text, params string[] keywords)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (var k in keywords)
            {
                if (text.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        public void Dispose()
        {
            Logger.LogWritten -= OnLogWritten;
            Stop();
            try { _productCsv.Dispose(); } catch { }
        }

        private class StepRuntime
        {
            public int Index;
            /// <summary>对应配方原始步骤序号（1 起；循环展开后同一步骤的多个副本序号相同）。</summary>
            public int SourceSeq;
            public RecipeStep Source;
            public string Name;
            public int StartAt;
            public int EndAt;
            public int DurationSeconds;
            /// <summary>工艺原始时长（秒，仿真压缩前）。</summary>
            public int SourceDurationSeconds;
            public double SetTemperature;
            public double SetHumidity;
            public double SetVoltage;
            public double SetCurrent;
            public bool LoadOn;
            public string ChannelScope = string.Empty;
            public bool CanEnable = true;
            /// <summary>本步骤 CAN 指令（来自步骤 CanActionsJson；进入/周期/离开本步时发送）。</summary>
            public List<RecipeCanAction> CanActions = new List<RecipeCanAction>();
            /// <summary>本步骤实测统计（步骤结束时按本步骤限值汇总判定）。</summary>
            public double MinVoltage = double.MaxValue;
            public double MaxVoltage = double.MinValue;
            public double MinCurrent = double.MaxValue;
            public double MaxCurrent = double.MinValue;
            public double MinHumidity = double.MaxValue;
            public double MaxHumidity = double.MinValue;
            public int CountV;
            public int CountI;
            public int CountHum;
            /// <summary>本步骤实测温度统计（步骤结束时按本步设定温度 + 配方温度公差复核）。</summary>
            public double MinTemp = double.MaxValue;
            public double MaxTemp = double.MinValue;
            public int CountTemp;
        }

        private class ChannelRuntime
        {
            public int Index;
            public string Name;
            public string Cabinet;
            public int CabinetIndex;
            public int Row;
            public int Col;
            public ChannelState State;
            public string Sn = string.Empty;
            public Recipe Recipe;
            public string RecipeName = string.Empty;
            /// <summary>库位当前选择并同步到通道的配方（Idle/Ready 时卡片显示用；运行中仍用 RecipeName）。</summary>
            public long AssignedRecipeId;
            public string AssignedRecipeName = string.Empty;
            public string Model = string.Empty;
            public string WorkOrder = string.Empty;
            /// <summary>扫码上料阶段是否已通过 MES 校验（启动时可沿用结果）。</summary>
            public bool MesVerified;
            public string MesVerifiedSn = string.Empty;
            public string MesVerifiedBy = string.Empty;
            public double TargetTemp = 25;
            public double Tolerance = 3;
            public double CurrentTemp = 25;
            public double Progress;
            public int ElapsedSeconds;
            public int DurationSeconds;
            public int VirtualTotalSeconds;
            public int NextActionTick;
            public double SumTemp;
            public int SampleCount;
            public double MaxTemp = double.MinValue;
            public double MinTemp = double.MaxValue;
            public bool TempExceeded;
            public DateTime StartTime;
            public string Operator;
            public string Message = string.Empty;
            public List<StepRuntime> Steps;
            public int StepIndex;
            public string StepName = string.Empty;
            public DateTime? EndTime;
            /// <summary>正在上电启动：输出就绪前不计时（界面显示"正在启动"）。</summary>
            public bool PowerStarting;
            public int PowerStartTicksLeft;
            /// <summary>当前测试对应的产品数据 CSV 文件（首次采样时创建，结束/复位时关闭）。</summary>
            public string CsvFilePath = string.Empty;
            /// <summary>CSV 中 CAN 回读信号列（名称+单位），首次创建文件时确定。</summary>
            public List<CanSignalValue> CsvColumns;
            /// <summary>本通道 CSV 创建失败标记，避免每个采样周期重复报错。</summary>
            public bool CsvFailed;
            /// <summary>实测电压/电流/湿度与统计（采集模块或 CAN 回读；限值判定用）。</summary>
            public double MeasuredVoltage;
            public double MeasuredCurrent;
            public double MeasuredHumidity;
            public bool HasVoltage;
            public bool HasCurrent;
            public bool HasHumidity;
            public double SumVoltage;
            public double SumCurrent;
            public double MinVoltage = double.MaxValue;
            public double MaxVoltage = double.MinValue;
            public double MinCurrent = double.MaxValue;
            public double MaxCurrent = double.MinValue;
            public double MinHumidity = double.MaxValue;
            public double MaxHumidity = double.MinValue;
            public int CountV;
            public int CountI;
            public int CountHum;
            /// <summary>点亮状态：空=未点亮/未启用；"已点亮"；"点亮失败"。</summary>
            public string LitState = string.Empty;
            public string FailReason = string.Empty;
            public int CanFailCount;
            public int StepSerial;
            public List<RecipeCanAction> CanActions = new List<RecipeCanAction>();
            public readonly HashSet<string> CanEnterSent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<int, DateTime> CanPeriodicLast = new Dictionary<int, DateTime>();
            public readonly List<double> History = new List<double>();
            public readonly List<DateTime> HistoryTimes = new List<DateTime>();
            /// <summary>最近一次完成的测试记录与 CSV 路径（手动上传 MES 用；下次启动新产品时清空）。</summary>
            public TestRecord LastRecord;
            public string LastCsvPath = string.Empty;
            public string LastMesStatus = string.Empty;
            /// <summary>最近 CAN 指令交互留存（最多 6 条；本次循环未交互时仍保留上次数据）。</summary>
            public readonly List<string> CanLog = new List<string>();
        }
    }
}
