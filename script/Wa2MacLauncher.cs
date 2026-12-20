// SPDX-License-Identifier: Apache-2.0
using Godot;
using System;
using System.IO;
using static Wa2MacStyle;

// The game canvas is a fixed 1280x720. Keep launch, settings and notices
// separate so one press of Return is enough on subsequent launches.
internal sealed class Wa2MacLauncher
{
    public readonly LineEdit DirectoryField = new() { Name = "DataDirectory" };
    public readonly OptionButton LanguagePicker = new() { Name = "Language" };
    public readonly CheckButton ShowCorner = new() { Name = "ShowTouchMenu", ButtonPressed = true };
    public readonly CheckButton PauseOnFocusLoss = new() { Name = "PauseOnFocusLoss", ButtonPressed = true };
    public Label Status { get; }
    public bool SettingsOpen => _settings.Visible;
    public bool SetupOpen => _setup.Visible;
    public string BrowseTitle => SetupOpen ? _setup.BrowseTitle : T("选择游戏资源目录", "ゲームデータの場所を選択", "Choose WHITE ALBUM 2 data", "選擇遊戲資源目錄");

    private readonly Func<string, string, Error> _save;
    private readonly Control _home, _settings;
    private readonly Wa2MacSetup _setup;
    private readonly TextureRect _art;
    private readonly Wa2MacMenuMusic _music = new() { Name = "MenuPiano" };
    private readonly Button _play, _reference, _preferences, _exit, _licenses, _browse, _done, _cancel;
    private readonly Label _subtitle, _profile, _folderCaption, _languageCaption, _title, _guide;
    private readonly Font _album = Tracked(new SystemFont { FontNames = new[] { "Baskerville", "Times New Roman" } }, 1);
    private readonly Font _number = new SystemFont { FontNames = new[] { "Baskerville", "Times New Roman" }, FontItalic = true };
    private readonly Font _serif = Serif();
    private readonly string[] _names = { "日本語", "简体中文", "English", "繁體中文" };
    private (string Path, int Language, bool ShowMenu, bool Pause) _before;
    private string Code => Wa2Launcher.LanguageCodes[Math.Max(0, LanguagePicker.Selected)];
    private string T(string zh, string ja, string en, string hant = null) => Localize(Code, zh, ja, en, hant);

    public Wa2MacLauncher(Control root, Action play, Action reference, Action browse, Func<string, string, Error> save)
    {
        _save = save;
        _art = new TextureRect
        {
            Name = "MusicRoom",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        root.AddChild(_art);
        _art.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        root.AddChild(_music);
        _home = Layer(root, "Home");
        _home.Draw += DrawTitle;
        _subtitle = Caption(_home, "", new Rect2(20, 218, 442, 36), 19, Ice, _serif, HorizontalAlignment.Center);
        _play = MenuItem("Play", 295, () => _music.Leave(_home, play));
        _reference = MenuItem("Reference", 361, reference);
        _preferences = MenuItem("LauncherSettings", 427, OpenSettings);
        _exit = MenuItem("Quit", 493, () => _music.Leave(_home, () => root.GetTree().Quit()));
        _profile = Caption(_home, "", new Rect2(44, 640, 223, 38), 15, new Color("d3e1f5"));
        var licenses = new Wa2LicensePanel { Name = "LicensePanel" };
        _licenses = ActionButton(_home, "Licenses", new Rect2(288, 640, 136, 38), () => licenses.Open(_licenses), 15);
        _licenses.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        _licenses.AddThemeColorOverride("font_color", new Color("d3e1f5"));

        _settings = Layer(root, "Preferences");
        _settings.Draw += DrawSettings;
        _settings.Hide();
        var body = new Control { Name = "LauncherPanel", Position = new Vector2(68, 64), Size = new Vector2(604, 592) };
        _settings.AddChild(body);
        Caption(body, "PREFERENCES", new Rect2(42, 25, 480, 25), 13, Ice, Tracked(Sans(), 4));
        _title = Caption(body, "", new Rect2(40, 49, 510, 52), 35, Snow, _serif);
        _folderCaption = Caption(body, "", new Rect2(42, 125, 512, 28), 17, Snow);
        DirectoryField.Position = new Vector2(42, 164);
        DirectoryField.Size = new Vector2(393, 46);
        DirectoryField.CaretBlink = true;
        DirectoryField.ClearButtonEnabled = true;
        DirectoryField.AddThemeFontSizeOverride("font_size", 16);
        DirectoryField.AddThemeColorOverride("font_color", Snow);
        DirectoryField.AddThemeColorOverride("caret_color", Ice);
        DirectoryField.AddThemeColorOverride("selection_color", new Color("426183"));
        var field = Box(new Color("0c192cb0"), 5, new Color(Ice, .28f));
        field.SetContentMargin(Side.Left, 13);
        field.SetContentMargin(Side.Right, 13);
        DirectoryField.AddThemeStyleboxOverride("normal", field);
        DirectoryField.AddThemeStyleboxOverride("focus", Box(Colors.Transparent, 5, Ice));
        DirectoryField.TextChanged += _ => ClearError();
        body.AddChild(DirectoryField);
        _browse = ActionButton(body, "Browse", new Rect2(447, 164, 115, 46), browse, 16);
        _guide = Caption(body, "", new Rect2(42, 216, 520, 28), 14, Muted);
        _languageCaption = Caption(body, "", new Rect2(42, 258, 220, 46), 17, Snow);
        LanguagePicker.Position = new Vector2(270, 258);
        LanguagePicker.Size = new Vector2(292, 46);
        LanguagePicker.FitToLongestItem = false;
        foreach (var name in _names) LanguagePicker.AddItem(name);
        StyleAction(LanguagePicker, 16);
        LanguagePicker.Alignment = HorizontalAlignment.Center;
        var popup = LanguagePicker.GetPopup();
        popup.AddThemeStyleboxOverride("panel", Box(new Color("16263f"), 5, new Color(Ice, .32f)));
        popup.AddThemeStyleboxOverride("hover", Box(new Color(Ice, .16f), 3));
        popup.AddThemeConstantOverride("v_separation", 13);
        popup.AddThemeFontOverride("font", Sans());
        popup.AddThemeFontSizeOverride("font_size", 17);
        LanguagePicker.ItemSelected += _ => Refresh();
        body.AddChild(LanguagePicker);
        AddToggle(body, ShowCorner, 328);
        AddToggle(body, PauseOnFocusLoss, 388);
        Status = Caption(body, "", new Rect2(42, 449, 520, 54), 15, new Color("ffd6bf"));
        Status.Name = "LauncherStatus";
        Status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Status.MaxLinesVisible = 2;
        Status.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _cancel = ActionButton(body, "Cancel", new Rect2(42, 510, 160, 48), CloseSettings);
        _done = ActionButton(body, "Done", new Rect2(324, 510, 238, 48), Apply, 18, true);
        _setup = new Wa2MacSetup(root, browse);
        root.AddChild(licenses);
        _music.AttachLauncher(root);
        root.VisibilityChanged += () => { if (root.Visible) Refresh(); };
        _play.GrabFocus();
    }

    private static Control Layer(Control root, string name)
    {
        var layer = new Control { Name = name };
        root.AddChild(layer);
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return layer;
    }

    private static Button ActionButton(Control parent, string name, Rect2 rect, Action action, int size = 18, bool primary = false)
    {
        var button = new Button { Name = name, Position = rect.Position, Size = rect.Size };
        StyleAction(button, size, primary);
        button.Pressed += action;
        parent.AddChild(button);
        return button;
    }

    private static void AddToggle(Control parent, CheckButton toggle, int y)
    {
        toggle.Position = new Vector2(42, y);
        toggle.Size = new Vector2(520, 48);
        toggle.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        toggle.AddThemeFontSizeOverride("font_size", 17);
        toggle.AddThemeColorOverride("font_color", Snow);
        toggle.AddThemeColorOverride("font_pressed_color", Snow);
        toggle.AddThemeColorOverride("font_focus_color", Ice);
        toggle.AddThemeStyleboxOverride("focus", Box(new Color(Ice, .08f), 5, new Color(Ice, .5f)));
        parent.AddChild(toggle);
    }

    private Button MenuItem(string name, float y, Action action)
    {
        var item = ActionButton(_home, name, new Rect2(38, y, 398, 56), action, 25);
        item.AddThemeFontOverride("font", Tracked(_serif, 5));
        foreach (var key in new[] { "normal", "focus", "pressed", "hover" })
            item.AddThemeStyleboxOverride(key, new StyleBoxEmpty());
        item.AddThemeColorOverride("font_color", new Color("dbe7fc"));
        item.AddThemeColorOverride("font_focus_color", Colors.White);
        item.AddThemeColorOverride("font_pressed_color", Ice);
        item.AddThemeColorOverride("font_outline_color", new Color("08112e8f"));
        item.AddThemeConstantOverride("outline_size", 2);
        // The translucent horizontal light is behind the label; geometry is
        // fixed so hovering from the edge never moves the actual hit target.
        var bar = new TextureRect
        {
            ShowBehindParent = true, Texture = Band(new Color(Ice, .22f)), Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize
        };
        item.AddChild(bar);
        bar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var line = Band(new Color(Ice, .64f));
        bar.Draw += () =>
        {
            foreach (float edge in new[] { 0f, 55f }) bar.DrawTextureRect(line, new Rect2(0, edge, 398, 1), false);
            foreach (float x in new[] { 74f, 324f }) Crystal(bar, new Vector2(x, 28), 4, Ice);
        };
        // Merely opening a window below a stationary cursor must never
        // change the default keyboard action from Play to Quit.
        item.GuiInput += input =>
        {
            if (input is InputEventMouseMotion motion && !motion.Relative.IsZeroApprox() && !item.HasFocus())
                item.GrabFocus();
        };
        item.FocusEntered += () => bar.Show();
        item.FocusExited += () => bar.Hide();
        return item;
    }

    private static GradientTexture2D Band(Color tint)
    {
        var fade = new Gradient();
        fade.SetColor(0, new Color(tint, 0));
        fade.SetColor(1, new Color(tint, 0));
        fade.AddPoint(.5f, tint);
        return new GradientTexture2D { Gradient = fade, Width = 400, Height = 1 };
    }

    private static void Crystal(CanvasItem canvas, Vector2 center, float radius, Color color)
    {
        canvas.DrawColoredPolygon(new[] { center + Vector2.Left * radius, center + Vector2.Up * radius,
            center + Vector2.Right * radius, center + Vector2.Down * radius }, color);
    }

    private void DrawTitle()
    {
        const string album = "WHITE ALBUM";
        const int size = 44;
        float width = _album.GetStringSize(album, fontSize: size).X;
        float left = 237 - (width + 52) / 2;
        _home.DrawString(_album, new Vector2(left, 193), album, fontSize: size, modulate: Snow);
        _home.DrawString(_number, new Vector2(left + width + 8, 194), "2", fontSize: 74, modulate: Ice);
        foreach (float direction in new[] { 1f, -1f })
        {
            var mid = new Vector2(237, 235);
            _home.DrawLine(mid + new Vector2(direction * 91, 0), mid + new Vector2(direction * 158, 0), new Color(Ice, .5f));
            Crystal(_home, mid + new Vector2(direction * 88, 0), 2.5f, Ice);
        }
        var center = new Vector2(237, 102);
        for (int i = 0; i < 6; i++)
        {
            var ray = Vector2.Up.Rotated(i * Mathf.Tau / 6);
            _home.DrawLine(center, center + ray * 22, Ice, 1.2f, true);
            foreach (float sign in new[] { -1f, 1f })
                _home.DrawLine(center + ray * 10, center + ray * 10 + ray.Rotated(sign * .86f) * 8, Ice, 1.1f, true);
            _home.DrawCircle(center + ray * 24, 1.3f, Snow, true, -1, true);
        }
        Crystal(_home, center, 4, Snow);
        _home.DrawLine(new Vector2(43, 630), new Vector2(412, 630), new Color(Ice, .26f));
    }

    private void DrawSettings()
    {
        _settings.DrawRect(new Rect2(0, 0, 1280, 720), new Color("07132677"));
        var panel = Box(new Color("102039f7"), 14, new Color(Ice, .28f));
        panel.ShadowColor = new Color(0, 0, 0, .35f);
        panel.ShadowSize = 28;
        _settings.DrawStyleBox(panel, new Rect2(68, 64, 604, 592));
        foreach (float y in new[] { 174f, 381f, 446f })
            _settings.DrawLine(new Vector2(110, y), new Vector2(630, y), new Color(Ice, .19f));
    }

    internal void StartReplay(Control browser, Action begin) => _music.Leave(browser, begin);

    public void Refresh(bool playMusic = true)
    {
        bool katakana = Code is "ja" or "en";
        _subtitle.AddThemeFontSizeOverride("font_size", katakana ? 17 : 19);
        _subtitle.AddThemeFontOverride("font", Tracked(_serif, katakana ? 1 : 6));
        _subtitle.Position = new Vector2(katakana ? 17 : 20, 218);
        _subtitle.Text = katakana ? "ホワイトアルバム" : "白色相簿";
        _play.Text = T("开始游戏", "ゲーム開始", "Start Game", "開始遊戲");
        _reference.Text = T("参考存档", "シーン回想", "Story archive", "參考存檔");
        _preferences.Text = T("启动设置", "起動設定", "Preferences", "啟動設定");
        _exit.Text = T("退出游戏", "終了する", "Quit", "結束遊戲");
        _licenses.Text = T("开源许可", "ライセンス", "Licenses", "開源授權");
        _title.Text = _preferences.Text;
        _folderCaption.Text = T("游戏资源目录", "ゲームデータの場所", "Game data folder", "遊戲資源目錄");
        _languageCaption.Text = T("游戏语言", "言語", "Language", "遊戲語言");
        ShowCorner.Text = T("显示右上角菜单", "右上にメニューを表示", "Show corner menu", "顯示右上角選單");
        PauseOnFocusLoss.Text = T("切到后台时暂停", "非アクティブ時に一時停止", "Pause in the background", "切到背景時暫停");
        _browse.Text = T("选择目录", "参照", "Browse", "選擇目錄");
        _done.Text = T("完成", "完了", "Done", "完成");
        _cancel.Text = T("取消", "キャンセル", "Cancel", "取消");
        _guide.Text = Code is "en" or "zh-Hant"
            ? T("", "", "Requires a translation pack in languages/en.cfg.", "需提供繁體中文翻譯包及 languages/zh-Hant.cfg。")
            : T("本篇请选择包含 IC 文件夹的目录。附加内容请选择独立目录。", "本編は IC を含むフォルダ、追加コンテンツは専用フォルダを選択。", "");
        string folder = DirectoryField.Text.Trim();
        bool main = !SetupOpen && Directory.Exists(folder) &&
            Directory.Exists(Wa2GameData.Resolve(Path.GetFullPath(folder), "IC"));
        string profile = Wa2Content.SaveProfile(!main, Code);
        if (!SettingsOpen && !SetupOpen) _music.Configure(folder, profile, main && playMusic);
        string cover = main ? Wa2MacCover.ForLatestSave(ProjectSettings.GlobalizePath(
            "user://saves/" + profile)) : Wa2MacCover.Default;
        string asset = $"res://assets/mac/{cover}.png";
        if (_art.Texture?.ResourcePath != asset)
            _art.Texture = GD.Load<Texture2D>(asset) ?? GD.Load<Texture2D>("res://assets/mac/music_room.png");
        string edition = main
            ? T("本篇", "本編", "Main", "本篇")
            : File.Exists(Path.Combine(folder, "script.pak")) ? T("附加内容", "追加コンテンツ", "Special", "附加內容")
            : T("请选择目录", "要設定", "Setup needed", "請選擇目錄");
        _reference.Visible = main || !File.Exists(Path.Combine(folder, "script.pak"));
        _profile.Text = edition + "    ·    " + _names[Math.Max(0, LanguagePicker.Selected)];
        _profile.TooltipText = folder;
        ClearError();
    }

    public void ShowSetup(Exception reason)
    {
        _settings.Hide();
        _home.Hide();
        _setup.Show(reason);
        Refresh(playMusic: false);
    }

    public void CompleteSetup()
    {
        _setup.Hide();
        ReturnHome(_play);
    }

    internal void ShowReferenceBrowser(bool show)
    {
        _home.Visible = !show;
        if (!show) _reference.GrabFocus();
    }

    private void OpenSettings()
    {
        if (SettingsOpen) return;
        _before = (DirectoryField.Text, LanguagePicker.Selected, ShowCorner.ButtonPressed, PauseOnFocusLoss.ButtonPressed);
        _home.Hide();
        _settings.Show();
        _browse.GrabFocus();
    }

    public void CloseSettings()
    {
        if (!SettingsOpen) return;
        DirectoryField.Text = _before.Path;
        LanguagePicker.Selected = _before.Language;
        ShowCorner.ButtonPressed = _before.ShowMenu;
        PauseOnFocusLoss.ButtonPressed = _before.Pause;
        ReturnHome(_preferences);
    }

    private void Apply()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(DirectoryField.Text)) throw new DirectoryNotFoundException();
            string directory = Path.GetFullPath(DirectoryField.Text.Trim());
            if (!Directory.Exists(directory)) throw new DirectoryNotFoundException();
            if (_save(directory, Code) != Error.Ok) throw new IOException(T("无法保存设置", "設定を保存できません", "Could not save settings", "無法儲存設定"));
            DirectoryField.Text = directory;
            ReturnHome(_play);
        }
        catch (Exception error) { ShowError(error); }
    }

    private void ReturnHome(Button focus)
    {
        _settings.Hide();
        _home.Show();
        Refresh();
        focus.GrabFocus();
    }

    private void ClearError()
    {
        if (Status == null) return;
        Status.Text = "";
        Status.TooltipText = "";
    }

    public void ShowError(Exception error)
    {
        OpenSettings();
        Status.Text = error switch
        {
            DirectoryNotFoundException => T("找不到该目录，请重新选择。", "フォルダが見つかりません。", "Choose an existing folder.", "找不到該目錄，請重新選擇。"),
            FileNotFoundException missing => T("缺少游戏文件，请检查资源目录。", "必要なファイルがありません。", "Missing game file.", "缺少遊戲檔案，請檢查資源目錄。") + " " + Path.GetFileName(missing.FileName),
            InvalidDataException when Code is "en" or "zh-Hant" && !File.Exists(Path.Combine(DirectoryField.Text, "languages", Code + ".cfg")) => _guide.Text,
            _ => error.Message
        };
        Status.TooltipText = error.Message;
    }
}
