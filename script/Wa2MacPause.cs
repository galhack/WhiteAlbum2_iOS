// SPDX-License-Identifier: Apache-2.0
using Godot;
using System;
using static Wa2MacStyle;

// A presentation for the existing pause actions. Standard Godot buttons keep
// keyboard selection, disabled states and accessibility names intact.
internal sealed class Wa2MacPause
{
    public Control Body { get; } = new Control
    {
        Name = "PausePanel", CustomMinimumSize = new Vector2(694, 536),
        MouseFilter = Control.MouseFilterEnum.Stop
    };

    private readonly Button _resume, _history, _skip, _auto, _hideText;
    private readonly Wa2EngineMain _game;
    private readonly Action _close;
    private Wa2ReferenceMenu _references;
    private readonly string _regularSkip = Text("跳过已读", "既読スキップ", "Skip read text", "跳過已讀");

    public Wa2MacPause(CenterContainer center, Wa2EngineMain game, Action close)
    {
        _game = game;
        _close = close;
        center.AddChild(Body);
        Body.Draw += DrawPanel;
        Caption(Body, "PAUSE", new Rect2(48, 28, 244, 22), 13, Ice, Tracked(Sans(), 5));
        Caption(Body, Text("游戏暂停", "一時停止", "Paused", "遊戲暫停"), new Rect2(44, 49, 355, 56),
            37, Snow, Tracked(Serif(), 3));
        _resume = Item(0, "Resume", Text("继续游戏", "ゲームに戻る", "Resume", "繼續遊戲"), null);
        _history = Item(1, "Backlog", Text("对话历史", "バックログ", "Backlog", "對話歷史"), game.AdvMain.OnBackLogButtonDown);
        Item(2, "Save", Text("存档", "セーブ", "Save", "存檔"), game.UiMgr.OpenSaveMenu);
        Item(3, "Load", Text("读档", "ロード", "Load", "讀檔"), game.UiMgr.OpenLoadMenu);
        _auto = Item(4, "Auto", Text("自动播放", "オート再生", "Auto play", "自動播放"), game.AdvMain.OnAutoButtonDown);
        _skip = Item(5, "Skip", _regularSkip, game.AdvMain.OnSkipButtonDown);
        Item(6, "Options", Text("游戏设置", "環境設定", "Settings", "遊戲設定"), game.UiMgr.OpenOptionsMenu);
        _hideText = Item(7, "HideText", Text("隐藏文字", "メッセージを隠す", "Hide text", "隱藏文字"), game.AdvMain.OnOffButtonDown);
        _history.TooltipText = Text("剧情中上滚查看对话历史", "上にスクロールして履歴を表示", "Scroll up in dialogue for history", "劇情中上捲查看對話歷史");
        if (Wa2GameData.Current?.IsSpecialContents == true)
            Item(8, "Title", Text("返回标题", "タイトルへ", "Back to title", "返回標題"), ReturnToTitle);
        else
        {
            Item(8, "Reference", Text("参考存档", "シーン回想", "Story archive", "參考存檔"), OpenReferences);
            if (game.ReferencePlayback is { } playback)
                Item(9, "EndReference", Text("结束回看", "回想を終了", "End replay", "結束回看"), playback.End);
            else Item(9, "Title", Text("返回标题", "タイトルへ", "Back to title", "返回標題"), ReturnToTitle);
        }
        Wa2MacMenuMusic.BindButtons(Body, game);
        Caption(Body, "Esc", new Rect2(528, 455, 46, 37), 15, Ice, align: HorizontalAlignment.Center);
        Caption(Body, Text("继续", "再開", "Resume", "繼續"), new Rect2(585, 453, 68, 42), 15, Muted);
    }

    private void OpenReferences()
    {
        if (_references == null)
        {
            _references = new Wa2ReferenceMenu { Name = "ReferenceMenu" };
            _game.UiMgr.AddChild(_references);
        }
        _references.Open(_game);
    }

    private void ReturnToTitle()
    {
        _game.UiMgr.OpenConfirm(Text("返回标题画面？", "タイトルに戻りますか？", "Return to the title screen?", "返回標題畫面？"), "", true, () =>
        {
            _game.UiMgr.UIConfirm.Close();
            _game.SoundMgr.StopAll();
            _game.UiMgr.OpenTitleMenu();
        });
    }

    public void Open()
    {
        bool selecting = _game.AdvMain.SelectMessageContainer.Visible;
        _skip.Text = _game.AwaitingUnreadSkipConfirmation && _game.AllowUnreadSkip
            ? Text("跳过未读", "未読もスキップ", "Skip unread text", "跳過未讀") : _regularSkip;
        _history.Disabled = _game.Backlogs.Count == 0;
        _auto.Disabled = selecting;
        _skip.Disabled = selecting || (_game.AwaitingUnreadSkipConfirmation && !_game.AllowUnreadSkip);
        _hideText.Disabled = selecting || _game.AdvMain.State != Wa2AdvMain.AdvState.WAIT_CLICK;
        _resume.GrabFocus();
    }

    private void DrawPanel()
    {
        var sheet = Box(new Color("102139f5"), 13, new Color(Ice, .3f));
        sheet.ShadowSize = 32;
        sheet.ShadowColor = new Color(0, 0, 0, .28f);
        Body.DrawStyleBox(sheet, new Rect2(Vector2.Zero, Body.Size));
        foreach (int y in new[] { 119, 429 })
            Body.DrawLine(new Vector2(46, y), new Vector2(648, y), new Color(Ice, .25f));
        Body.DrawStyleBox(Box(new Color(Ice, .04f), 5, new Color(Ice, .32f)), new Rect2(528, 460, 46, 28));
        // A short hand-drawn staff echoes the piano in the music room.
        for (int i = 0; i < 5; i++)
            Body.DrawLine(new Vector2(455, 55 + i * 6), new Vector2(647, 55 + i * 6), new Color(Ice, .13f));
        foreach (var note in new[] { new Vector2(480, 76), new Vector2(519, 70), new Vector2(568, 61), new Vector2(620, 67) })
        {
            Body.DrawSetTransform(note, -.38f, new Vector2(1.45f, 1));
            Body.DrawCircle(Vector2.Zero, 3.3f, new Color(Ice, .76f), true, -1, true);
            Body.DrawSetTransform(Vector2.Zero);
            Body.DrawLine(note + new Vector2(4, -1), note + new Vector2(4, -22), new Color(Ice, .76f), 1.15f, true);
        }
    }

    private Button Item(int index, string name, string text, Action action)
    {
        var item = new Button
        {
            Name = name, Text = text, Alignment = HorizontalAlignment.Left,
            Position = index >= 8 ? new Vector2(index == 8 ? 46 : 267, 445) : new Vector2(46 + index % 2 * 310, 140 + index / 2 * 71),
            Size = new Vector2(index >= 8 ? 204 : 292, 57), MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        var normal = Box(new Color(Ice, index == 9 ? 0 : index == 8 ? .10f : .055f), 6);
        var selected = Box(new Color(Ice, .18f), 6, new Color(Ice, .7f));
        var pressed = Box(new Color(Ice, .3f), 6);
        foreach (var style in new[] { normal, selected, pressed }) style.SetContentMargin(Side.Left, 60);
        item.AddThemeStyleboxOverride("normal", normal);
        var hover = Box(new Color(Ice, .13f), 6);
        hover.SetContentMargin(Side.Left, 60);
        item.AddThemeStyleboxOverride("hover", hover);
        item.AddThemeStyleboxOverride("focus", selected);
        item.AddThemeStyleboxOverride("pressed", pressed);
        item.AddThemeStyleboxOverride("disabled", normal);
        item.AddThemeFontSizeOverride("font_size", index >= 8 ? 18 : 20);
        item.AddThemeColorOverride("font_color", index >= 8 ? Ice : Snow);
        item.AddThemeColorOverride("font_focus_color", Colors.White);
        item.AddThemeColorOverride("font_hover_color", Colors.White);
        item.AddThemeColorOverride("font_pressed_color", Ice);
        item.AddThemeColorOverride("font_disabled_color", new Color(Muted, .45f));
        item.Draw += () => DrawSymbol(item, name);
        item.Pressed += () => { if (name != "Reference") _close(); action?.Invoke(); };
        Body.AddChild(item);
        return item;
    }

    private static void DrawSymbol(Button button, string name)
    {
        Color tone = button.Disabled ? new Color(Ice, .32f) : button.HasFocus() ? Snow : Ice;
        Vector2 P(float x, float y) => new Vector2(30 + x, 28 + y);
        void Line(float x, float y, float x2, float y2) => button.DrawLine(P(x,y), P(x2,y2), tone, 1.2f, true);
        void Path(params Vector2[] points) => button.DrawPolyline(points, tone, 1.2f, true);
        void Arc(float r, float start, float end) => button.DrawArc(P(0,0), r, start, end, 32, tone, 1.2f, true);
        switch (name)
        {
            case "Resume":
                Path(P(-6,-9), P(9,0), P(-6,9), P(-6,-9));
                break;
            case "Backlog":
                Arc(9, -2.75f, 2.55f);
                Path(P(-9,-9), P(-9,-3), P(-3,-3));
                Path(P(0,-5), P(0,0), P(4,3));
                break;
            case "Save":
            case "Load":
                float d = name == "Save" ? 1 : -1;
                Path(P(-9,3), P(-9,9), P(9,9), P(9,3));
                Line(0,-9,0,3);
                Path(P(-5,-3+d), P(0,-3+6*d), P(5,-3+d));
                break;
            case "Auto":
                Arc(9, -2.42f, -.21f);
                Arc(9, .72f, 2.94f);
                Path(P(3,-3), P(9,-2), P(10,-8));
                Path(P(-3,3), P(-9,2), P(-10,8));
                button.DrawColoredPolygon(new[] { P(-2,-4), P(4,0), P(-2,4) }, tone);
                break;
            case "Skip":
                for (int x = -8; x <= 0; x += 8) Path(P(x,-8), P(x+8,0), P(x,8));
                break;
            case "Options":
                for (int y = -7; y <= 7; y += 7)
                {
                    float x = y == 0 ? 4 : -4;
                    Line(-10,y,x-2,y);
                    Line(x+2,y,10,y);
                    button.DrawCircle(P(x,y), 2.2f, tone, false, 1.1f, true);
                }
                break;
            case "HideText":
                Path(P(-6,-5), P(-8,-3.5f), P(-11,0), P(-8,3.5f), P(-4,6), P(0,7), P(3,6.4f));
                Path(P(6,5), P(8,3.5f), P(11,0), P(8,-3.5f), P(4,-6), P(0,-7), P(-3,-6.4f));
                Arc(3.5f, 1.6f, 3.1f);
                Line(-9,-9,9,9);
                break;
            case "Reference":
            case "EndReference":
                Path(P(-7,10), P(-7,-9), P(7,-9), P(7,10), P(0,5), P(-7,10));
                Line(-3,-4,3,-4);
                break;
            case "Title":
                Path(P(-11,0), P(0,-9), P(11,0));
                Path(P(-8,-2), P(-8,9), P(-2,9), P(-2,3), P(2,3), P(2,9), P(8,9), P(8,-2));
                break;
        }
    }
}
