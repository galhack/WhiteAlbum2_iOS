// SPDX-License-Identifier: Apache-2.0
using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using static Wa2MacStyle;

internal partial class Wa2ReferenceMenu : Control
{
    private const int PerPage = Wa2ReferenceSearch.Limit;
    private const int SuggestDelayMs = 160;
    private readonly Button[] _routes = new Button[Wa2ReferenceCatalog.Routes.Length];
    private readonly Button[] _rows = new Button[PerPage];
    private readonly Label[] _headings = new Label[PerPage], _snippets = new Label[PerPage];
    private Label _count, _page, _caption, _source, _quote, _speaker, _status, _position;
    private Button _play, _prev, _next, _prevPage, _nextPage;
    private LineEdit _search;
    private Wa2EngineMain _game;
    private Task<Wa2ReferenceCatalog> _loading;
    private Wa2ReferenceCatalog _catalog;
    private CancellationTokenSource _request;
    private Task<List<Wa2ReferenceHit>> _suggestions;
    private ulong _suggestAt;
    private bool _approximate;
    private List<Wa2ReferenceHit> _results = new();
    private int _route, _selected, _line;
    private float _pan;
    private (string Path, string Language) _edition;
    internal Wa2ReferenceCatalog Catalog => _catalog;
    public bool ReadyToBrowse => _catalog != null;
    private Wa2ReferenceHit Current => new(_results[_selected].Scene, _line);
    public string SelectedKey => _results.Count > 0 ? Current.Key : "";

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = Wa2UiMetrics.CreateTheme();
        MouseFilter = MouseFilterEnum.Stop;
        Caption(this, "参考存档", new Rect2(86, 56, 260, 58), 35, Snow, Tracked(Serif(), 3));
        _count = Caption(this, "", new Rect2(266, 66, 290, 42), 15, Muted);
        _search = new LineEdit {
            Name = "Search", Position = new(545, 64), Size = new(480, 44),
            PlaceholderText = "搜索剧情、人物、台词或场景编号", ClearButtonEnabled = true
        };
        _search.AddThemeFontSizeOverride("font_size", 17);
        var style = Box(new Color("0a192d"), 6, new Color(Ice, .32f));
        style.SetContentMargin(Side.Left, 15);
        style.SetContentMargin(Side.Right, 12);
        _search.AddThemeStyleboxOverride("normal", style);
        _search.AddThemeStyleboxOverride("focus", Box(Colors.Transparent, 6, Ice));
        _search.TextChanged += _ => Filter();
        AddChild(_search);
        ActionButton("Close", "返回  Esc", new(1054, 64, 140, 44), Close);
        for (int i = 0; i < _routes.Length; i++)
        {
            int n = i;
            _routes[i] = Choice("Route" + i, Wa2ReferenceCatalog.Routes[i], new(82, 147 + i * 37, 193, 34), () => {
                _route = n;
                _search.Text = "";
                Filter();
            });
        }
        for (int i = 0; i < PerPage; i++)
        {
            int row = i;
            var item = Choice("Scene" + i, "", new(307, 149 + i * 71, 391, 65), () => Select(_selected / PerPage * PerPage + row));
            _rows[i] = item;
            _headings[i] = Caption(item, "", new(16, 4, 354, 31), 18, Snow);
            _snippets[i] = Caption(item, "", new(16, 32, 354, 26), 14, Muted);
            foreach (var label in new[] { _headings[i], _snippets[i] }) label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        }
        _prevPage = ActionButton("PreviousPage", "上一页", new(307, 587, 94, 38), () => Turn(-1));
        _page = Caption(this, "", new Rect2(406, 584, 192, 42), 15, Muted, align: HorizontalAlignment.Center);
        _nextPage = ActionButton("NextPage", "下一页", new(604, 587, 94, 38), () => Turn(1));
        _source = Caption(this, "", new(750, 149, 446, 31), 15, Ice);
        _caption = Caption(this, "", new(748, 187, 448, 53), 25, Snow, Serif());
        _caption.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _speaker = Caption(this, "", new(770, 268, 395, 33), 16, Ice);
        _quote = Caption(this, "", new(770, 310, 401, 151), 19, Snow);
        _quote.VerticalAlignment = VerticalAlignment.Top;
        _quote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _quote.MaxLinesVisible = 5;
        _quote.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _prev = ActionButton("PreviousLine", "上一句", new(749, 492, 98, 39), () => MoveLine(-1));
        _position = Caption(this, "", new(850, 492, 242, 39), 15, Muted, align: HorizontalAlignment.Center);
        _next = ActionButton("NextLine", "下一句", new(1096, 492, 98, 39), () => MoveLine(1));
        _play = ActionButton("PlayReference", "从这里回看", new(749, 563, 445, 58), Play, true);
        _status = Caption(this, "", new(82, 636, 1112, 33), 14, Muted);
        Wa2MacMenuMusic.BindButtons(this, GetTree().CurrentScene);
        Hide();
    }

    public override void _Draw()
    {
        DrawRect(new(0, 0, 1280, 720), new Color("020c1ce8"));
        DrawStyleBox(Box(new Color("102139"), 15, new Color(Ice, .33f)), new(48, 32, 1184, 656));
        DrawLine(new(82, 129), new(1195,129), new Color(Ice, .24f));
        foreach (int x in new[]{291, 720}) DrawLine(new(x, 150), new(x, 624), new Color(Ice, .16f));
        DrawStyleBox(Box(new Color("192e47"), 9), new(748, 254, 446, 218));
    }

    private Button ActionButton(string name, string title, Rect2 r, Action action, bool primary = false)
    {
        var b = new Button { Name = name, Text = title, Position = r.Position, Size = r.Size };
        StyleAction(b, primary ? 20 : 16, primary);
        b.Pressed += action;
        AddChild(b);
        return b;
    }

    private Button Choice(string name, string text, Rect2 r, Action choose)
    {
        var b = ActionButton(name, text, r, choose);
        b.Alignment = HorizontalAlignment.Left;
        b.ToggleMode = true;
        b.AddThemeFontSizeOverride("font_size", 17);
        var empty = new StyleBoxEmpty();
        b.AddThemeStyleboxOverride("focus", empty);
        foreach (var key in new[] { "normal", "hover", "pressed", "hover_pressed" })
        {
            float alpha = key == "normal" ? .015f : key == "hover" ? .10f : .18f;
            var box = Box(new Color(Ice, alpha), 5, key.Contains("pressed") ? new Color(Ice, .47f) : null);
            box.SetContentMargin(Side.Left, 14);
            b.AddThemeStyleboxOverride(key, box);
        }
        return b;
    }

    internal void Open(Wa2EngineMain game)
    {
        _game = game;
        var data = Wa2GameData.Current;
        var edition = (data.Directory, data.Language);
        if (_edition != edition)
        {
            CancelSuggestions();
            _approximate = false;
            _edition = edition;
            _loading = null;
            _catalog = game?.ReferencePlayback?.Catalog;
            _results.Clear();
            _route = _selected = _line = 0;
            _search.Text = "";
            if (_catalog != null) Filter();
        }
        if (game != null)
        {
            game.UiMgr.MoveChild(this, -1);
            game.UiMgr.UiQueue.Push(this);
        }
        Show();
        if (_catalog != null) { Refresh(); return; }
        Refresh();
        _status.Text = "正在整理剧情目录…";
        if (_loading == null)
        {
            string titles = Godot.FileAccess.GetFileAsString("res://assets/mac/scene_titles.txt");
            var reader = Wa2Resource.CaptureScriptReader();
            var encoding = data.TextEncoding;
            _loading = Task.Run(() => Wa2ReferenceScripts.Create(titles, encoding, reader));
        }
    }

    private void Close()
    {
        if (!Visible) return;
        if (_game == null)
        {
            Hide();
            ((Wa2Launcher)GetParent()).CloseReferences();
            return;
        }
        _game.UiMgr.ReturnScene();
        if (_game.UiMgr.UiQueue.TryPeek(out var previous))
            (previous.FindChild("Reference", true, false) as Button)?.GrabFocus();
    }

    internal void ResumeOrigin()
    {
        Close();
        if (_game != null && _game.UiMgr.UiQueue.TryPeek(out var top) && top is Wa2RemotePauseMenu pause)
            pause.Close();
    }

    internal void ReportError(string reason) => _status.Text = reason;

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (_loading is { IsCompleted: true })
        {
            var task = _loading;
            _loading = null;
            try { _catalog = task.GetAwaiter().GetResult(); Filter(); }
            catch (Exception e)
            {
                _status.Text = e is InvalidDataException ? e.Message : "无法读取剧情，请检查本篇资源目录。";
                GD.PushWarning(e.Message);
            }
        }
        if (_request == null || _search.HasImeText()) return;
        if (_suggestions == null)
        {
            if (Time.GetTicksMsec() < _suggestAt) return;
            // Capture plain data on the main thread. A worker never reads
            // Godot controls or changes the selected dialogue.
            var catalog = _catalog;
            int route = _route;
            string text = _search.Text;
            var token = _request.Token;
            _suggestions = Task.Run(() => catalog.Suggest(route, text, token), token);
        }
        if (!_suggestions.IsCompleted) return;
        var done = _suggestions;
        CancelSuggestions();
        try { _results = done.GetAwaiter().GetResult(); }
        catch (Exception e)
        {
            GD.PushWarning(e.Message);
            Refresh();
            _status.Text = "近似查找暂时不可用，仍可搜索原文和编号。";
            return;
        }
        _approximate = _results.Count != 0;
        Select(0);
    }

    private void CancelSuggestions()
    {
        _request?.Cancel();
        _request?.Dispose();
        _request = null;
        _suggestions = null;
    }

    public override void _ExitTree() => CancelSuggestions();

    private void Filter()
    {
        CancelSuggestions();
        _approximate = false;
        if (_catalog == null) return;
        _search.PlaceholderText = _catalog.HasTranscript ? "搜索剧情、人物、台词或场景编号" : "搜索剧情标题或场景编号";
        _results = _catalog.Find(_route, _search.Text, exactOnly: true);
        if (_results.Count == 0 && Wa2ReferenceSearch.CanSuggest(_search.Text))
        {
            _suggestAt = Time.GetTicksMsec() + SuggestDelayMs;
            _request = new CancellationTokenSource();
        }
        Select(0);
    }

    private void Select(int index)
    {
        _selected = Math.Clamp(index, 0, Math.Max(0, _results.Count - 1));
        _line = _results.Count == 0 ? 0 : _results[_selected].Index;
        Refresh();
    }

    private void Turn(int direction)
    {
        int page = _selected / PerPage + direction;
        if (page >= 0 && page * PerPage < _results.Count) Select(page * PerPage);
    }

    private void MoveLine(int delta)
    {
        if (_results.Count == 0) return;
        _line = Math.Clamp(_line + delta, 0, Current.Scene.Lines.Count - 1);
        RefreshBody();
    }

    private void Refresh()
    {
        int page = _selected / PerPage;
        int pages = (_results.Count + PerPage - 1) / PerPage;
        _count.Text = _catalog == null || _request != null ? "" : $"{_results.Count:N0} " +
            (string.IsNullOrWhiteSpace(_search.Text) ? "个剧情片段" : _approximate ? "条近似匹配" : "条匹配");
        for (int i = 0; i < _routes.Length; i++) _routes[i].SetPressedNoSignal(i == _route);
        for (int i = 0; i < PerPage; i++)
        {
            int n = page * PerPage + i;
            _rows[i].Visible = n < _results.Count;
            if (!_rows[i].Visible) continue;
            var hit = _results[n];
            _rows[i].SetPressedNoSignal(_selected == n);
            _rows[i].AccessibilityName = hit.Scene.Title;
            _headings[i].Text = hit.Scene.Title;
            _snippets[i].Text = _search.Text.Length == 0
                ? string.Join("   ·   ", Array.FindAll(new[] { Wa2ReferenceCatalog.Routes[hit.Scene.Route], hit.Point.DateLabel, hit.Scene.Id }, x => x.Length > 0))
                : hit.Lead >= 0 ? $"{hit.Scene.Lines[hit.Lead].Caption}  …  {hit.Point.Caption}" : hit.Point.Caption;
        }
        _prevPage.Disabled = page == 0;
        _nextPage.Disabled = page + 1 >= pages;
        _page.Text = pages == 0 ? "" : $"{page + 1}  /  {pages}";
        RefreshBody();
    }

    private void RefreshBody()
    {
        bool empty = _results.Count == 0;
        _play.Disabled = empty;
        _prev.Disabled = empty || _line == 0;
        _next.Disabled = empty || _line + 1 == Current.Scene.Lines.Count;
        _status.Text = _catalog?.HasTranscript == false ? "此版本暂时没有台词预览，可按路线、标题和编号回看。"
            : _game?.ReferencePlayback != null ? "在当前窗口切换剧情。按 Esc 可再次选择片段或结束回看。"
            : _game == null ? "在当前窗口回看。按 Esc 选择「结束回看」可返回启动菜单。"
            : "在当前窗口回看。按 Esc 选择「结束回看」可回到原剧情，正常存档和已读进度不变。";
        if (empty)
        {
            _caption.Text = _catalog == null ? "正在读取目录…" : _request != null ? "正在查找相近台词…" : "没有找到匹配的剧情";
            if (_catalog?.HasTranscript == true && _request == null)
                _status.Text = "试试缩短台词，或换成你最确定的几个字。";
            _speaker.Text = _quote.Text = _position.Text = _source.Text = "";
            return;
        }
        if (_approximate && _catalog.HasTranscript)
        {
            var match = _results[_selected];
            _status.Text = match.Lead >= 0 && _line == match.Index
                ? $"未找到完全匹配的原文。另一处匹配在前面第 {match.Index - match.Lead} 句，可用「上一句」查看。"
                : "未找到完全匹配的原文。仅显示相近的台词或标题，请核对后再回看。";
        }
        var hit = Current;
        var line = hit.Point;
        _source.Text = Wa2ReferenceCatalog.Routes[hit.Scene.Route] + "     /     " + hit.Scene.Id +
            (line.Date > 0 ? "     /     " + line.DateLabel : "");
        _caption.Text = hit.Scene.Title;
        _speaker.Text = line.Text.Length == 0 ? "剧情定位" : line.Speaker.Length > 0 ? line.Speaker
            : line.Text.StartsWith('「') || line.Text.StartsWith('『') ? "对白" : "旁白";
        _quote.Text = line.Text.Length > 0 ? line.Text : "此处没有对应的文字预览，可直接进入游戏回看。";
        _position.Text = $"第 {_line + 1} 句  /  共 {hit.Scene.Lines.Count} 句";
    }

    private void Play()
    {
        if (_play.Disabled || _results.Count == 0) return;
        if (_game?.ReferencePlayback is { } playback)
        {
            ResumeOrigin();
            playback.Jump(Current);
        }
        else if (GetParent() is Wa2Launcher launcher) launcher.StartReplay(Current);
        else Wa2ReferencePlayback.Begin(this, Current);
    }

    internal bool Handle(InputEvent input)
    {
        if (!CanProcess()) return true;
        if (input.IsActionPressed("ui_cancel")) { Close(); return true; }
        if (input is InputEventKey { Pressed: true } key)
        {
            if ((key.MetaPressed || key.CtrlPressed) && key.Keycode == Key.F) { _search.GrabFocus(); _search.SelectAll(); return true; }
            if (key.Keycode is Key.Up or Key.Down)
            {
                Select(_selected + (key.Keycode == Key.Up ? -1 : 1));
                if (!_search.HasFocus()) _play.GrabFocus();
                return true;
            }
            if (key.Keycode is Key.Pageup or Key.Pagedown) { Turn(key.Keycode == Key.Pageup ? -1 : 1); return true; }
            if (_search.HasFocus()) return false;
            if (key.Keycode == Key.Enter && GetViewport().GuiGetFocusOwner() is not Button) { Play(); return true; }
            if (key.Keycode is Key.Left or Key.Right) { MoveLine(key.Keycode == Key.Left ? -1 : 1); return true; }
        }
        int step = 0;
        if (input is InputEventMouseButton { Pressed: true } wheel)
            step = wheel.ButtonIndex == MouseButton.WheelUp ? -1 : wheel.ButtonIndex == MouseButton.WheelDown ? 1 : 0;
        if (input is InputEventPanGesture pan)
        {
            _pan += pan.Delta.Y;
            if (Math.Abs(_pan) >= 1) { step = Math.Sign(_pan); _pan = 0; }
        }
        if (step == 0) return false;
        if (input is InputEventMouse mouse && mouse.Position.X >= 720 || input is InputEventPanGesture gesture && gesture.Position.X >= 720)
            MoveLine(step);
        else Select(_selected + step);
        return true;
    }
}
