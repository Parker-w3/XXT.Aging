using System;
using System.Collections.Generic;
using XXT.Domain;
using XXT.Infrastructure;

namespace XXT.Application
{
    public enum ScanMode
    {
        /// <summary>按位上料：先扫位置码，再扫产品码，产品落在指定位置。</summary>
        Single,
        /// <summary>连续顺延：先扫位置码，再连续扫描产品码，从该位置起向当前库位末尾顺延。</summary>
        Sequential
    }

    public class ScanLogEntry
    {
        public DateTime Time { get; set; }
        public string Position { get; set; }
        public string Sn { get; set; }
        public bool Success { get; set; }
        public string Message { get; set; }
        public string ResultText { get { return Success ? "成功" : "失败"; } }
        public string TimeText { get { return Time.ToString("HH:mm:ss"); } }
    }

    /// <summary>
    /// 扫码上料流程服务：先扫位置码，再扫产品码。
    ///  - 按位模式：一个位置码对应一个产品码，上料后等待下一个位置码；
    ///  - 连续模式：位置码确认后连续扫描产品码，自动从该位置起按行优先向后顺延，
    ///    跳过已占用位置，直到当前库位末尾；库位满后需重新扫描位置码。
    /// </summary>
    public class SlotScanService
    {
        private readonly AgingEngine _engine;
        private readonly SettingsService _settings;
        private readonly object _lock = new object();
        private readonly List<ScanLogEntry> _log = new List<ScanLogEntry>();
        private int _pendingIndex = -1;
        private int _activeCabinet = -1;
        /// <summary>当前待上料位置是否来自位置码（按位上料）；false 表示连续顺延的下一空位。</summary>
        private bool _pendingExact;
        private string _pendingCode = string.Empty;
        private string _lastMessage = "请扫描位置码或产品条码。";
        private bool _lastSuccess = true;

        public SlotScanService(AgingEngine engine, SettingsService settings)
        {
            _engine = engine;
            _settings = settings;
            Mode = ScanMode.Single;
        }

        /// <summary>流程状态变化（界面刷新用）。</summary>
        public event EventHandler Changed;

        public ScanMode Mode { get; private set; }
        public int PendingIndex { get { lock (_lock) return _pendingIndex; } }
        public int ActiveCabinet { get { lock (_lock) return _activeCabinet; } }
        public string PendingCode { get { lock (_lock) return _pendingCode; } }
        public string LastMessage { get { lock (_lock) return _lastMessage; } }
        public bool LastSuccess { get { lock (_lock) return _lastSuccess; } }
        public bool WaitingForProduct { get { return PendingIndex >= 0; } }

        public IList<ScanLogEntry> Log
        {
            get { lock (_lock) { var copy = _log.ToArray(); return copy; } }
        }

        public int SlotRows { get { return _settings.SlotRows; } }
        public int SlotCols { get { return _settings.SlotCols; } }
        public int SlotsPerCabinet { get { return _settings.SlotRows * _settings.SlotCols; } }

        public void SetMode(ScanMode mode)
        {
            lock (_lock)
            {
                if (Mode == mode) return;
                Mode = mode;
                _pendingIndex = -1;
                _pendingExact = false;
                _pendingCode = string.Empty;
                _lastSuccess = true;
                _lastMessage = mode == ScanMode.Single
                    ? "按位上料：请先扫描位置码，再扫描产品码。"
                    : "连续顺延：请先扫描位置码，再连续扫描产品码，系统自动顺延到当前库位末尾。";
            }
            RaiseChanged();
        }

        public void ResetPending()
        {
            lock (_lock)
            {
                _pendingIndex = -1;
                _pendingExact = false;
                _pendingCode = string.Empty;
                _lastSuccess = true;
                _lastMessage = "请扫描位置码或产品条码。";
            }
            RaiseChanged();
        }

        public void ClearLog()
        {
            lock (_lock) { _log.Clear(); }
            RaiseChanged();
        }

        public string DescribeSlot(int channelIndex)
        {
            return SlotCodeParser.Describe(channelIndex, SlotRows, SlotCols);
        }

        /// <summary>当前待上料位置描述（未确认位置时为空）。</summary>
        public string TargetText
        {
            get
            {
                var index = PendingIndex;
                return index < 0 ? string.Empty : DescribeSlot(index);
            }
        }

        /// <summary>指定库位的空闲位置数。</summary>
        public int FreeCount(int cabinetIndex)
        {
            var per = SlotsPerCabinet;
            var start = cabinetIndex * per;
            var count = 0;
            for (var i = start; i < start + per; i++)
            {
                ChannelState st;
                string sn, name;
                if (_engine.TryGetSlot(i, out st, out sn, out name) && st == ChannelState.Idle) count++;
            }
            return count;
        }

        /// <summary>设置当前关注的库位（主界面翻页时调用），用于直接扫产品码时确定连续顺延的库位。</summary>
        public void SetActiveCabinet(int cabinetIndex)
        {
            lock (_lock)
            {
                if (cabinetIndex >= 0 && cabinetIndex < Math.Max(1, _settings.CabinetCount)) _activeCabinet = cabinetIndex;
            }
        }

        /// <summary>
        /// 单扫码框自动识别（主界面扫码卡片）：
        ///   输入可解析为位置码 → 按位上料（下一件产品落在该位置）；
        ///   输入为产品条码 → 连续顺延（从当前库位/待上料位置起自动找下一个空位，成功后自动指向再下一个空位）。
        /// 产品条码上料时由引擎按条码规则自动切换库位配方并校验条码长度。
        /// </summary>
        public bool ScanAuto(string code, string operatorName, out string message)
        {
            return ScanAuto(code, operatorName, -1, out message);
        }

        public bool ScanAuto(string code, string operatorName, int preferredCabinet, out string message)
        {
            string msg = null;
            var ok = false;
            var clean = (code ?? string.Empty).Trim();
            lock (_lock)
            {
                if (clean.Length == 0)
                {
                    msg = "条码为空，请扫描位置码或产品条码。";
                    _lastSuccess = false;
                    _lastMessage = msg;
                }
                else
                {
                    SlotPosition pos;
                    string parseError;
                    var isPosition = SlotCodeParser.TryParse(clean, _settings.CabinetCount, SlotRows, SlotCols, out pos, out parseError);
                    if (isPosition)
                    {
                        // 位置码 → 按位上料
                        ChannelState state;
                        string sn, name;
                        _engine.TryGetSlot(pos.ChannelIndex, out state, out sn, out name);
                        var posText = SlotCodeParser.FormatPosition(pos.ChannelIndex, SlotRows, SlotCols);
                        if (state == ChannelState.Idle)
                        {
                            _pendingIndex = pos.ChannelIndex;
                            _pendingCode = posText;
                            _pendingExact = true;
                            _activeCabinet = pos.CabinetIndex;
                            msg = "按位上料：位置 " + DescribeSlot(pos.ChannelIndex) + "，请扫描产品码。";
                            ok = true;
                            _lastSuccess = true;
                            _lastMessage = msg;
                            AddLogLocked(posText, string.Empty, true, "位置确认（按位）→ " + DescribeSlot(pos.ChannelIndex));
                        }
                        else
                        {
                            msg = "位置 " + name + " 当前为" + DisplayNames.Of(state) + "，不能按位上料（直接扫产品码可连续顺延）。";
                            _lastSuccess = false;
                            _lastMessage = msg;
                            AddLogLocked(posText, string.Empty, false, msg);
                        }
                    }
                    else
                    {
                        // 产品条码 → 连续顺延
                        var fromPending = _pendingIndex >= 0;
                        var wasExact = fromPending && _pendingExact;
                        var target = -1;
                        var cab = -1;
                        if (fromPending)
                        {
                            target = _pendingIndex;
                            cab = target / SlotsPerCabinet;
                        }
                        else
                        {
                            if (preferredCabinet >= 0 && preferredCabinet < _settings.CabinetCount) cab = preferredCabinet;
                            else if (_activeCabinet >= 0 && _activeCabinet < _settings.CabinetCount) cab = _activeCabinet;
                            else cab = 0;
                            target = FindNextFreeLocked(cab * SlotsPerCabinet, cab);
                            if (target < 0)
                            {
                                msg = "库位 " + SettingsService.CabinetLetter(cab) + " 已无空闲位置，请先下料/复位或扫描位置码。";
                                _lastSuccess = false;
                                _lastMessage = msg;
                                AddLogLocked(string.Empty, clean, false, msg);
                            }
                        }

                        if (target >= 0)
                        {
                            var posText = SlotCodeParser.FormatPosition(target, SlotRows, SlotCols);
                            string error;
                            if (!_engine.LoadProduct(target, clean, operatorName, out error))
                            {
                                msg = string.IsNullOrEmpty(error) ? "上料失败" : error;
                                _lastSuccess = false;
                                _lastMessage = msg;
                                AddLogLocked(posText, clean, false, msg);
                            }
                            else
                            {
                                ok = true;
                                var loadedCab = target / SlotsPerCabinet;
                                var letter = SettingsService.CabinetLetter(loadedCab);
                                var recipeName = _engine.GetCabinetRecipeName(loadedCab);
                                _activeCabinet = loadedCab;
                                var next = FindNextFreeLocked(target + 1, loadedCab);
                                if (next >= 0)
                                {
                                    _pendingIndex = next;
                                    _pendingCode = SlotCodeParser.FormatPosition(next, SlotRows, SlotCols);
                                    _pendingExact = false;
                                }
                                else
                                {
                                    _pendingIndex = -1;
                                    _pendingCode = string.Empty;
                                    _pendingExact = false;
                                }
                                var recipePart = string.IsNullOrEmpty(recipeName) ? string.Empty : "；配方：" + recipeName;
                                if (wasExact)
                                {
                                    msg = "按位上料成功：" + clean + " → " + DescribeSlot(target) + recipePart + "。";
                                }
                                else if (next >= 0)
                                {
                                    msg = "连续顺延上料成功：" + clean + " → " + DescribeSlot(target) + "；下一位 " + DescribeSlot(next) + recipePart + "，请继续扫描产品码。";
                                }
                                else
                                {
                                    msg = "连续顺延上料成功：" + clean + " → " + DescribeSlot(target) + "；库位 " + letter + " 已满" + recipePart + "。";
                                }
                                _lastSuccess = true;
                                _lastMessage = msg;
                                AddLogLocked(posText, clean, true, "上料成功 → " + DescribeSlot(target) + (string.IsNullOrEmpty(recipeName) ? string.Empty : "（" + recipeName + "）"));
                            }
                        }
                    }
                }
            }
            message = msg ?? string.Empty;
            RaiseChanged();
            return ok;
        }

        // ---------------- 扫码入口 ----------------

        /// <summary>扫描/输入位置码。连续模式下若起始位置已占用，会自动顺延到该位置之后的第一个空位。</summary>
        public bool ScanPosition(string code, string operatorName, out string message)
        {
            string msg = null;
            var ok = false;
            var raw = (code ?? string.Empty).Trim();
            lock (_lock)
            {
                SlotPosition pos;
                string error;
                if (!SlotCodeParser.TryParse(raw, _settings.CabinetCount, SlotRows, SlotCols, out pos, out error))
                {
                    msg = error;
                    _lastSuccess = false;
                    _lastMessage = msg;
                    AddLogLocked(raw, string.Empty, false, msg);
                }
                else
                {
                    ChannelState state;
                    string sn, name;
                    _engine.TryGetSlot(pos.ChannelIndex, out state, out sn, out name);
                    var posText = SlotCodeParser.FormatPosition(pos.ChannelIndex, SlotRows, SlotCols);
                    var cabinet = pos.CabinetIndex;
                    var letter = SettingsService.CabinetLetter(cabinet);
                    var target = -2;
                    var prefix = string.Empty;
                    if (state == ChannelState.Idle)
                    {
                        target = pos.ChannelIndex;
                    }
                    else if (Mode == ScanMode.Sequential)
                    {
                        target = FindNextFreeLocked(pos.ChannelIndex, cabinet);
                        if (target < 0)
                        {
                            msg = "库位 " + letter + " 已无空闲位置（起始位置 " + name + " 当前为" + DisplayNames.Of(state) + "），请先复位/下料或扫描其他库位。";
                            _lastSuccess = false;
                            _lastMessage = msg;
                            AddLogLocked(posText, string.Empty, false, msg);
                        }
                        else
                        {
                            prefix = "位置 " + name + " 当前为" + DisplayNames.Of(state) + "，已自动顺延，";
                        }
                    }
                    else
                    {
                        if (state == ChannelState.Ready) msg = "位置 " + name + " 已上料产品 " + sn + "，请先下料或选择其他位置。";
                        else msg = "位置 " + name + " 当前为" + DisplayNames.Of(state) + "，不能上料（请先复位）。";
                        _lastSuccess = false;
                        _lastMessage = msg;
                        AddLogLocked(posText, string.Empty, false, msg);
                    }

                    if (target >= 0)
                    {
                        _pendingIndex = target;
                        _pendingExact = Mode == ScanMode.Single;
                        _pendingCode = posText;
                        _activeCabinet = target / SlotsPerCabinet;
                        var targetDesc = DescribeSlot(target);
                        if (Mode == ScanMode.Single)
                        {
                            msg = "位置码已确认：" + targetDesc + "，请扫描产品码。";
                        }
                        else
                        {
                            msg = prefix + "从 " + targetDesc + " 开始顺延，本库位剩余 " + FreeCountLocked(cabinet) + " 个空位，请连续扫描产品码。";
                        }
                        _lastSuccess = true;
                        _lastMessage = msg;
                        ok = true;
                        AddLogLocked(posText, string.Empty, true, (prefix.Length == 0 ? "位置确认 → " : "位置确认（自动顺延）→ ") + targetDesc);
                    }
                }
            }
            message = msg ?? string.Empty;
            RaiseChanged();
            return ok;
        }

        /// <summary>扫描/输入产品码，按当前模式上料到待上料位置。</summary>
        public bool ScanProduct(string sn, string operatorName, out string message)
        {
            string msg;
            var ok = false;
            var clean = (sn ?? string.Empty).Trim();
            lock (_lock)
            {
                if (clean.Length == 0)
                {
                    msg = "产品码为空，请扫描产品码。";
                    _lastSuccess = false;
                    _lastMessage = msg;
                }
                else if (_pendingIndex < 0)
                {
                    msg = "请先扫描位置码。";
                    _lastSuccess = false;
                    _lastMessage = msg;
                    AddLogLocked(string.Empty, clean, false, msg);
                }
                else
                {
                    var index = _pendingIndex;
                    var posText = SlotCodeParser.FormatPosition(index, SlotRows, SlotCols);
                    string error;
                    if (!_engine.LoadProduct(index, clean, operatorName, out error))
                    {
                        msg = string.IsNullOrEmpty(error) ? "上料失败" : error;
                        _lastSuccess = false;
                        _lastMessage = msg;
                        AddLogLocked(posText, clean, false, msg);
                    }
                    else
                    {
                        ok = true;
                        var cab = index / SlotsPerCabinet;
                        var letter = SettingsService.CabinetLetter(cab);
                        if (Mode == ScanMode.Single)
                        {
                            msg = "上料成功：" + clean + " → " + DescribeSlot(index) + "，请扫描下一个位置码。";
                            _pendingIndex = -1;
                            _pendingExact = false;
                            _pendingCode = string.Empty;
                        }
                        else
                        {
                            var next = FindNextFreeLocked(index + 1, cab);
                            if (next < 0)
                            {
                                msg = "上料成功：" + clean + " → " + DescribeSlot(index) + "；库位 " + letter + " 已满，请扫描新的位置码。";
                                _pendingIndex = -1;
                                _pendingExact = false;
                                _pendingCode = string.Empty;
                            }
                            else
                            {
                                _pendingIndex = next;
                                _pendingExact = false;
                                msg = "上料成功：" + clean + " → " + DescribeSlot(index) + "；下一位 " + DescribeSlot(next) + "，请继续扫描产品码。";
                            }
                        }
                        _lastSuccess = true;
                        _lastMessage = msg;
                        AddLogLocked(posText, clean, true, "上料成功 → " + DescribeSlot(index));
                    }
                }
            }
            message = msg;
            RaiseChanged();
            return ok;
        }

        // ---------------- 内部辅助 ----------------

        private int FindNextFreeLocked(int start, int cabinetIndex)
        {
            var per = SlotsPerCabinet;
            var begin = Math.Max(start, cabinetIndex * per);
            var end = (cabinetIndex + 1) * per;
            for (var i = begin; i < end; i++)
            {
                ChannelState st;
                string sn, name;
                if (_engine.TryGetSlot(i, out st, out sn, out name) && st == ChannelState.Idle) return i;
            }
            return -1;
        }

        private int FreeCountLocked(int cabinetIndex)
        {
            var per = SlotsPerCabinet;
            var start = cabinetIndex * per;
            var count = 0;
            for (var i = start; i < start + per; i++)
            {
                ChannelState st;
                string sn, name;
                if (_engine.TryGetSlot(i, out st, out sn, out name) && st == ChannelState.Idle) count++;
            }
            return count;
        }

        private void AddLogLocked(string position, string sn, bool success, string message)
        {
            _log.Insert(0, new ScanLogEntry
            {
                Time = DateTime.Now,
                Position = position ?? string.Empty,
                Sn = sn ?? string.Empty,
                Success = success,
                Message = message ?? string.Empty
            });
            while (_log.Count > 200) _log.RemoveAt(_log.Count - 1);
        }

        private void RaiseChanged()
        {
            var handler = Changed;
            if (handler == null) return;
            try { handler(this, EventArgs.Empty); } catch { }
        }
    }
}
