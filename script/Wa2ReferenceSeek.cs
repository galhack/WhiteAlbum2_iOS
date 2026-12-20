// SPDX-License-Identifier: Apache-2.0
using Godot;
using System;
using System.Collections.Generic;
using System.IO;

public partial class Wa2EngineMain
{
    public bool IsReferenceSeeking { get; private set; }
    public bool ReferenceReached { get; private set; }
    public string ReferenceSeekError { get; private set; } = "";
    private string _referenceScene;
    private long _referenceEnd;
    private int _referenceMessage, _referenceSteps;
    private Queue<int> _referenceChoices;
    private ReferenceRoute _referenceRoute;
    private ulong _referenceDeadline;
    private bool _holdReferenceLine, _referenceVisited;

    public void BeginReferenceSeek(string scene, int message, long position)
    {
        ReferenceReached = _holdReferenceLine = _referenceVisited = false;
        ReferenceSeekError = "";
        try
        {
            if (OS.GetName() != "macOS" || Engine != this || SysSav == null ||
                SavPath == "user://" || SavPath.StartsWith("user://saves/", StringComparison.Ordinal))
                throw new InvalidOperationException("参考存档需要独立的回看环境。");
            if (string.IsNullOrEmpty(scene) || !_readScriptSlots.ContainsKey(scene) || message < 0)
                throw new InvalidDataException("找不到对应的章节。");
            _referenceScene = scene;
            _referenceMessage = message;
            _referenceEnd = position;
            _referenceSteps = 0;
            _referenceDeadline = Time.GetTicksMsec() + 15000;
            StartScript(scene);
            UiMgr.OpenGame();
            if (!Script.HasReferenceLine(message, position))
                throw new InvalidDataException("目标台词与游戏脚本不一致。");
            _referenceRoute = new ReferenceRoute(this);
            IsReferenceSeeking = true;
        }
        catch (Exception e) { FailReference(e); }
    }

    private void FailReference(Exception error)
    {
        _referenceRoute = null;
        IsReferenceSeeking = ReferenceReached = false;
        ReferenceSeekError = error is InvalidDataException or InvalidOperationException
            ? error.Message : "无法定位这段剧情。";
        GD.PushWarning($"Reference seek {_referenceScene} / {_referenceMessage}: {error.GetType().Name}");
    }

    internal void CountReferenceInstruction()
    {
        if (++_referenceSteps > 80000000 || ((_referenceSteps & 1023) == 0 && Time.GetTicksMsec() > _referenceDeadline))
            throw new InvalidDataException("定位剧情超时。");
    }

    internal bool ReferenceCall(uint op, List<Wa2Var> args, out bool result)
    {
        if (_referenceRoute != null)
        {
            result = _referenceRoute.Call(op, args);
            return true;
        }
        result = true;
        switch (op)
        {
            case 0x00: // Loading another scene cannot satisfy this request.
            case 0xc5:
                throw new InvalidDataException("当前路线未经过目标台词。");
            case 0xc1: // No movie playback while the search overlay is open.
                SoundMgr.StopAll();
                return true;
            case 0xcc:
                Script.PushInt(5, 3, 60000);
                return true;
            default:
                return false;
        }
    }

    private void VisitReferenceMessage()
    {
        _referenceVisited = Script.ScriptName == _referenceScene && Script.ScriptPos == _referenceEnd &&
            CurMessageIdx == _referenceMessage;
        if (!_referenceVisited) SoundMgr.ResolveSkippedVoice(false);
    }

    private void ProcessReferenceSeek()
    {
        try
        {
            ulong until = Time.GetTicksMsec() + 9;
            do
            {
                if (_referenceRoute != null)
                {
                    if (_referenceRoute.Step()) _referenceRoute = null;
                    continue;
                }
                if (Time.GetTicksMsec() > _referenceDeadline || Script == null || Script.AtReferenceEnd)
                    throw new InvalidDataException("当前路线未经过目标台词。");
                ScriptParse();
                AnimatorMgr.FinishAll(true);
                WaitTimer.DeActive();
                if (AdvMain.SelectMessageContainer.Visible)
                {
                    if (!_referenceChoices.TryDequeue(out int choice) || choice >= SelectItems.Count ||
                        SelectItems[choice].V2 != ReadSysFlag(SelectItems[choice].V1))
                        throw new InvalidDataException("此分支尚不满足剧情条件。");
                    AdvMain.OnSelectMessageButtonDown(choice);
                }
                if (AdvMain.State == Wa2AdvMain.AdvState.PARSE_TEXT)
                {
                    if (_referenceVisited) AdvMain.ParseMode = 2;
                    AdvMain.Update();
                }
                if (_referenceVisited)
                {
                    if (AdvMain.State != Wa2AdvMain.AdvState.WAIT_CLICK || !AdvMain.IsVisibleInTree())
                        throw new InvalidDataException("目标台词未能正常显示。");
                    IsReferenceSeeking = false;
                    StopSkip();
                    StopAutoMode();
                    _holdReferenceLine = true;
                    SoundMgr.PlayBgm(BgmInfo.Id, BgmInfo.Loop != 0, BgmInfo.Volume);
                    SoundMgr.ResolveSkippedVoice(true);
                    ReferenceReached = true;
                    return;
                }
            } while (Time.GetTicksMsec() < until);
        }
        catch (Exception e) { FailReference(e); }
    }

    // Run the original VM without rendering to discover a valid sequence of
    // choices. Every trial begins with the flags actually computed by its
    // predecessor. Only the selected scene needs graphics and audio playback.
    private sealed class ReferenceRoute
    {
        private sealed record Entry(string Scene, int[] Flags, int System, int[] Choices, Entry Caller = null);
        private readonly Wa2EngineMain _game;
        private readonly Stack<Entry> _pending = new();
        private readonly Dictionary<string, Wa2Script> _scripts = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, bool> _canLead = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _tried = new();
        private readonly List<int> _enabled = new();
        private readonly List<int> _path = new();
        private Entry _entry;
        private int _options, _system;
        private bool _found;

        internal ReferenceRoute(Wa2EngineMain game)
        {
            _game = game;
            string scene = game._referenceScene;
            string first = scene[0] switch
            {
                '1' => "1001", '2' => "2001", '3' => "3001",
                '5' => scene.StartsWith("51", StringComparison.Ordinal) ? "5100" : "5000",
                _ => throw new InvalidDataException("此脚本没有对应的章节入口。")
            };
            _scripts[scene] = game.Script;
            // Original system flags 0/1/3/4/5 record IC/CC/ending/Coda progress.
            // Try a first playthrough before the optional replay-only branches.
            int[] profiles = first switch
            {
                "1001" => [0, 1, 11],
                "2001" => [11, 59, 1],
                "3001" => [59, 11],
                _ => [59]
            };
            for (int i = profiles.Length - 1; i >= 0; i--)
                _pending.Push(new Entry(first, new int[game.GameFlags.Length], profiles[i], []));
        }

        private Wa2Script Template(string scene)
        {
            if (!_scripts.TryGetValue(scene, out var script)) _scripts[scene] = script = new Wa2Script(scene);
            return script;
        }

        // Reject whole side stories that never lead back to the requested
        // scene. A graph edge alone never establishes that a line is reachable.
        private bool CanLead(string scene)
        {
            if (scene == _game._referenceScene) return true;
            if (_canLead.TryGetValue(scene, out var known)) return known;
            _canLead[scene] = false;
            foreach (string next in Template(scene).ReferenceLinks())
                if (_game._readScriptSlots.ContainsKey(next) && CanLead(next)) return _canLead[scene] = true;
            return false;
        }

        internal bool Step()
        {
            if (!_pending.TryPop(out _entry) || _tried.Count > 30000)
                throw new InvalidDataException("没有找到可到达目标台词的路线。");
            string key = $"{_entry.Scene}:{_entry.System}:{string.Join(',', _entry.Flags)}:{string.Join(',', _entry.Choices)}";
            if (!_tried.Add(key)) return false;
            _options = 0;
            _enabled.Clear();
            _path.Clear();
            _system = _entry.System;
            _game.Script = Template(_entry.Scene).NewReferenceTrial();
            _game.ScriptStack.Clear();
            _game.ScriptStack.Push(_game.Script);
            _game.GameFlags = (int[])_entry.Flags.Clone();
            _game.Script.ParseCmd();
            if (!_found) return false;

            // Some scenes (3014_2/3) are subroutines. Re-enter through the
            // actual SCall so return resumes the caller after the final line.
            var start = _entry.Caller ?? _entry;
            _game.StartScript(start.Scene);
            _game.GameFlags = start.Flags;
            _game._referenceChoices = new Queue<int>(start == _entry ? [] : start.Choices);
            foreach (int choice in _path) _game._referenceChoices.Enqueue(choice);
            for (int i = 0; i <= 5; i++)
                _game.WirtSysFlag(i, (start.System >> i) & 1);
            return true;
        }

        private int Flag(int id) => id is >= 0 and <= 5 ? (_system >> id) & 1 : 0;

        internal bool Call(uint op, List<Wa2Var> args)
        {
            Wa2Script script = _game.Script;
            switch (op)
            {
                case 0x00: // SLoad
                case 0x01: // SCall: interludes return to their parent
                    string next = args[0].Get();
                    if (_entry.Scene == _game._referenceScene) return op == 0x01;
                    if (op == 0x01 && next != _game._referenceScene) return true;
                    if (CanLead(next))
                    {
                        Entry caller = op == 0x01 ? _entry with { Choices = [.. _path] } : null;
                        _pending.Push(new Entry(next, _game.GameFlags, _system, [], caller));
                    }
                    return false;
                case 0x82: case 0x83: case 0x85:
                    _found = script.ScriptName == _game._referenceScene && script.ScriptPos == _game._referenceEnd
                        && args[1].Get() == _game._referenceMessage;
                    return !_found;
                case 0xc5:
                    return false;
                case 0xc6:
                    script.PushInt(5, 3, Flag(args[0].Get()));
                    break;
                case 0xc7:
                    int id = args[0].Get();
                    if (id is >= 0 and <= 5) _system = (_system & ~(1 << id)) | ((int)args[1].Get() << id);
                    break;
                case 0xcc: script.PushInt(5, 3, 60000); break;
                case 0xcd: case 0xed: case 0xee: script.PushInt(5, 3, 1); break;
                case 0xce: case 0xde: script.PushInt(5, 3, 0); break;
                case 0xd0: // Match ShowSelectMessage's availability check.
                    if (args[2].Get() == Flag(args[1].Get())) _enabled.Add(_options);
                    _options++;
                    break;
                case 0xd1:
                    if (_enabled.Count == 0) return false;
                    int selected;
                    if (_path.Count < _entry.Choices.Length) selected = _entry.Choices[_path.Count];
                    else
                    {
                        selected = _enabled[0];
                        for (int i = _enabled.Count - 1; i > 0; i--)
                            _pending.Push(_entry with { Choices = [.. _path, _enabled[i]] });
                    }
                    if (!_enabled.Contains(selected)) return false;
                    args[^1].Set(selected);
                    _path.Add(selected);
                    _enabled.Clear();
                    _options = 0;
                    break;
                case >= 0x06 and <= 0x11:
                    return _game.Func.FuncDic[op](args);
            }
            return true;
        }
    }
}

public partial class Wa2Script
{
    internal bool HasReferenceLine(int message, long position)
    {
        if (position < ScriptPos + 40 || position > _bnrbuffer.Length || position % 4 != 0) return false;
        int end = (int)position;
        uint At(int offset) => BitConverter.ToUInt32(_bnrbuffer, end + offset);
        return At(-40) == 3 && At(-32) == 5 && At(-28) == 3 && At(-24) == message &&
            At(-20) == 5 && At(-16) == 3 && At(-8) == 4 && At(-4) is 0x82 or 0x83 or 0x85;
    }

    internal bool AtReferenceEnd => Exit || ScriptPos >= _bnrbuffer.Length;

    internal IEnumerable<string> ReferenceLinks()
    {
        uint Word(int p) => BitConverter.ToUInt32(_bnrbuffer, p);
        for (int i = (int)Points[0]; i + 28 <= _bnrbuffer.Length; i += 4)
            if (Word(i) == 3 && Word(i + 8) == 5 && Word(i + 12) == 3 &&
                Word(i + 20) == 4 && Word(i + 24) <= 1 && Word(i + 4) < Texts.Count)
                yield return Texts[(int)Word(i + 4)];
    }

    private Wa2Script(Wa2Script source)
    {
        _engine = source._engine;
        _bnrbuffer = source._bnrbuffer;
        ScriptName = source.ScriptName;
        Points = source.Points;
        Texts = source.Texts;
        ScriptPos = Points[0];
    }

    internal Wa2Script NewReferenceTrial() => new(this);
}
