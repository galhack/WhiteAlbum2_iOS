// SPDX-License-Identifier: Apache-2.0
using Godot;
using static Wa2MacStyle;

// An in-game, noninteractive status. No modal dialog can eat the player's
// second skip press, and the underlying text stays readable at the stop.
internal partial class Wa2MacSkipNotice : Label
{
    private enum Notice { Off, Confirm, ReadOnly, Forced, Held }
    private Wa2EngineMain _game;
    private Notice _shown;
    private bool _novel;

    internal static void Install(Wa2AdvMain dialogue, Wa2EngineMain game)
    {
        if (dialogue.HasNode("MacSkipNotice")) return;
        var notice = new Wa2MacSkipNotice
        {
            Name = "MacSkipNotice", _game = game, MouseFilter = MouseFilterEnum.Ignore, Visible = false,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
        };
        notice.AddThemeFontOverride("font", Sans());
        notice.AddThemeFontSizeOverride("font_size", 17);
        notice.AddThemeColorOverride("font_color", Snow);
        var box = Box(new Color("0e2039ec"), 20, new Color(Ice, .52f));
        box.SetContentMargin(Side.Left, 23);
        box.SetContentMargin(Side.Right, 23);
        notice.AddThemeStyleboxOverride("normal", box);
        dialogue.AddChild(notice);

        if (dialogue.GetNodeOrNull<Button>("TouchMenuButton") is not Button button) return;
        button.Text = "";
        button.Modulate = Colors.White;
        button.AddThemeFontSizeOverride("font_size", 16);
        button.TooltipText = Wa2MacStyle.Text("暂停菜单", "ポーズメニュー", "Pause menu", "暫停選單") + "  (Esc)";
        button.AccessibilityName = button.TooltipText;
        button.MouseDefaultCursorShape = CursorShape.PointingHand;
        button.AddThemeStyleboxOverride("normal", Box(new Color("0e20399e"), 22, new Color(Snow, .47f)));
        button.AddThemeStyleboxOverride("hover", Box(new Color("1a3554ed"), 22, Ice));
        button.AddThemeStyleboxOverride("pressed", Box(new Color("345472"), 22, Snow));
        button.Size = new Vector2(48, 48);
        button.Position = new Vector2(1210, 21);
        button.Draw += () =>
        {
            for (int y = 18; y <= 30; y += 6)
                button.DrawLine(new Vector2(14, y), new Vector2(34, y), Snow, 1.1f, true);
        };
    }

    public override void _Process(double delta)
    {
        Notice next = Notice.Off;
        if ((_game.AwaitingUnreadSkipConfirmation || _game.ForceSkippingUnread)
            && _game.UiMgr.UiQueue.TryPeek(out var top) && top == _game.AdvMain
            && !_game.AdvMain.SelectMessageContainer.Visible && !_game.VideoPlayer.IsPlaying)
        {
            next = _game.AwaitingUnreadSkipConfirmation
                ? (_game.AllowUnreadSkip ? Notice.Confirm : Notice.ReadOnly)
                : (_game.SkipMode ? Notice.Forced : Notice.Held);
        }
        if (next == _shown && _novel == _game.NovelMode) return;
        _shown = next;
        _novel = _game.NovelMode;
        Visible = next != Notice.Off;
        if (!Visible) return;
        Text = next switch
        {
            Notice.Confirm => Wa2MacStyle.Text("已停在未读处  ·  再按「跳过」可连续快进",
                "未読で停止  ·  もう一度押すと未読もスキップ", "Unread text  ·  Press Skip again to skip all", "已停在未讀處  ·  再按「跳過」可連續快進"),
            Notice.ReadOnly => Wa2MacStyle.Text("已停在未读处  ·  当前仅跳过已读",
                "未読で停止  ·  既読のみスキップ", "Unread text  ·  Only read text can be skipped", "已停在未讀處  ·  目前僅跳過已讀"),
            Notice.Forced => Wa2MacStyle.Text("连续快进中  ·  点击画面停止",
                "全スキップ中  ·  クリックで停止", "Skipping all  ·  Click to stop", "連續快進中  ·  點擊畫面停止"),
            _ => Wa2MacStyle.Text("连续快进中  ·  松开停止", "全スキップ中  ·  離すと停止",
                "Skipping all  ·  Release to stop", "連續快進中  ·  放開停止")
        };
        Size = new Vector2(GetCombinedMinimumSize().X, 42);
        Position = new Vector2(Mathf.Round((1280 - Size.X) / 2), _novel ? 659 : 24);
    }
}
