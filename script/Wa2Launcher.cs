// SPDX-License-Identifier: Apache-2.0
using Godot;
using System;
using System.IO;

public partial class Wa2Launcher : Control
{
    private LineEdit _directory;
    private OptionButton _language;
    private CheckButton _showTouchMenu;
    private Wa2MacLauncher _mac;
    private PackedScene _macScene;
    private (string Path, string Language) _macEdition;
    internal Wa2ReferenceMenu ReferenceMenu { get; private set; }
    private Label _status;
    private Wa2AssetLoader _loader;
    private Wa2LaunchOptions _options;
    internal static readonly string[] LanguageCodes = { "ja", "zh-Hans", "en", "zh-Hant" };

    public override void _Ready()
    {
        string storageWarning = Wa2TvStorage.Restore();
        Callable.From(() => { Wa2RemoteNavigation.Ensure(GetTree().Root); Wa2TvStorage.Ensure(GetTree().Root); }).CallDeferred();
        Theme = Wa2UiMetrics.CreateTheme();
        if (Wa2MacStyle.Enabled)
        {
            _mac = new Wa2MacLauncher(this, Play, OpenReferences, Browse, SaveMacSettings);
            _directory = _mac.DirectoryField;
            _language = _mac.LanguagePicker;
            _showTouchMenu = _mac.ShowCorner;
            _status = _mac.Status;
        }
        else BuildStandardControls();
        string documents = OS.GetName() is "iOS" or "tvOS" ? ProjectSettings.GlobalizePath("user://") : OS.GetSystemDir(OS.SystemDir.Documents);
        string defaultDirectory = Path.Combine(documents, "Wa2Res");
        var config = new ConfigFile();
        if (config.Load("user://launcher.cfg") == Error.Ok)
        {
            defaultDirectory = config.GetValue("game", "directory", defaultDirectory).AsString();
            if (OS.GetName() is "iOS" or "tvOS")
                defaultDirectory = Path.Combine(documents, Path.GetFileName(defaultDirectory.TrimEnd(Path.DirectorySeparatorChar)));
        }
        if (_mac != null) _mac.PauseOnFocusLoss.ButtonPressed = config.GetValue("game", "pause_on_focus_loss", true).AsBool();
        if (_showTouchMenu != null) _showTouchMenu.ButtonPressed = config.GetValue("game", "show_touch_menu", true).AsBool();
        try
        {
            var args = OS.GetCmdlineUserArgs();
            _options = Wa2LaunchOptions.Parse(args, defaultDirectory);
            _directory.Text = _options.ResourceDirectory;
            if (_mac != null)
            {
                if (!PrepareMac(config, args, documents)) return;
                _mac.Refresh(playMusic: !_options.AutoStart);
            }
            else
            {
                string language = args.Length > 0 ? _options.Language : config.GetValue("game", "language", _options.Language).AsString();
                _language.Selected = Math.Max(0, Array.IndexOf(LanguageCodes, language));
                _status.Text = "Choose the main game folder (including IC/) or the separate Special Contents folder.\n选择包含 IC/ 的本体目录，或独立的 Special Contents 目录。存档按版本和语言分别保存。";
            }
            if (Wa2TvStorage.IsEnabled) _status.Text += "\n使用 Mac 导入 Wa2Res／Wa2SC。方向键选择，Select 确认，Menu 打开游戏菜单。";
            if (storageWarning.Length > 0) _status.Text += "\n" + storageWarning;
            if (_options.AutoStart) Callable.From(Play).CallDeferred();
        }
        catch (Exception ex) { ShowError(ex); }
    }

    private void BuildStandardControls()
    {
        bool embedded = Wa2UiMetrics.Embedded;
        int fontSize = Wa2UiMetrics.FontSize;
        var buttonSize = Wa2UiMetrics.ButtonSize;
        var margin = new MarginContainer();
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (string edge in new[] { "left", "top", "right", "bottom" }) margin.AddThemeConstantOverride("margin_" + edge, 40);
        AddChild(margin);
        var box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        box.AddThemeConstantOverride("separation", 16);
        margin.AddChild(box);
        var title = new Label { Text = "WHITE ALBUM 2 · Apple", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", fontSize + 12);
        box.AddChild(title);
        box.AddChild(new Label { Text = "Game data folder / 游戏资源目录 / ゲームデータ" });
        // On iOS the data lives in the app's Documents folder; typing a path only
        // raises a keyboard that covers half of a landscape iPhone.
        _directory = new LineEdit { Editable = !embedded };
        box.AddChild(_directory);
        if (embedded)
        {
            var editions = new HBoxContainer();
            box.AddChild(editions);
            foreach (var edition in new[] { ("Main / 本体", "Wa2Res"), ("Special Contents", "Wa2SC") })
            {
                var button = new Button { Text = edition.Item1, SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    CustomMinimumSize = buttonSize };
                button.Pressed += () => _directory.Text = Path.Combine(ProjectSettings.GlobalizePath("user://"), edition.Item2);
                editions.AddChild(button);
            }
        }
        var browse = new Button { Text = "Choose folder / 选择目录", CustomMinimumSize = buttonSize };
        browse.Pressed += Browse;
        box.AddChild(browse);
        // Sandboxed apps cannot read folders picked outside their container.
        if (embedded) browse.Hide();
        if (Wa2TvStorage.IsEnabled) _directory.Hide();
        _language = new OptionButton { CustomMinimumSize = buttonSize };
        foreach (string name in new[] { "日本語", "简体中文 · CK-GAL", "English · translation required", "繁體中文 · 需语言包" }) _language.AddItem(name);
        box.AddChild(_language);
        if (OS.GetName() is "iOS" or "macOS")
        {
            _showTouchMenu = new CheckButton { Name = "ShowTouchMenu", Text = "Show corner menu / 显示右上角菜单",
                ButtonPressed = true, CustomMinimumSize = buttonSize };
            box.AddChild(_showTouchMenu);
        }
        // Play and the licence viewer share a row so the launcher fits 720 px at phone font sizes.
        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 16);
        box.AddChild(actions);
        var play = new Button { Text = "Play / 开始游戏 / 開始", CustomMinimumSize = buttonSize, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        play.Pressed += Play;
        actions.AddChild(play);
        var licenses = new Button { Text = "Licenses / 开源许可", CustomMinimumSize = buttonSize };
        actions.AddChild(licenses);
        var licensePanel = new Wa2LicensePanel();
        licenses.Pressed += () => licensePanel.Open(licenses);
        _status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _status.AddThemeFontSizeOverride("font_size", Wa2UiMetrics.SmallFontSize);
        box.AddChild(_status);
        AddChild(licensePanel);
    }

    public void CloseMacSettings() => _mac?.CloseSettings();

    public override void _Input(InputEvent input)
    {
        if (_mac?.SettingsOpen == true && !_language.GetPopup().Visible && input.IsActionPressed("ui_cancel"))
        {
            CloseMacSettings();
            GetViewport().SetInputAsHandled();
        }
    }

    private Error SaveLauncherSettings(string directory, string language)
    {
        var config = new ConfigFile();
        if (_mac != null) config.Load("user://launcher.cfg");
        config.SetValue("game", "directory", directory);
        config.SetValue("game", "language", language);
        if (_showTouchMenu != null) config.SetValue("game", "show_touch_menu", _showTouchMenu.ButtonPressed);
        if (_mac != null) config.SetValue("game", "pause_on_focus_loss", _mac.PauseOnFocusLoss.ButtonPressed);
        return config.Save("user://launcher.cfg");
    }

    private void ShowError(Exception error)
    {
        if (_mac != null) _mac.ShowError(error);
        else _status.Text = error.Message;
    }

    private bool PrepareMac(ConfigFile config, string[] args, string documents)
    {
        bool HasOption(string key) => Array.Exists(args, a => a == key || a.StartsWith(key + "=", StringComparison.Ordinal));
        bool explicitFolder = HasOption("--resources");
        bool saved = !explicitFolder && config.HasSectionKey("game", "directory");
        bool firstLaunch = !saved && !explicitFolder;
        try
        {
            if (firstLaunch && !Directory.Exists(_directory.Text))
            {
                string special = Path.Combine(documents, "Wa2SC");
                if (Directory.Exists(special)) _directory.Text = special;
            }
            string language = HasOption("--language") || Array.IndexOf(args, "jp") >= 0 ? _options.Language
                : saved && config.HasSectionKey("game", "language") ? config.GetValue("game", "language").AsString()
                : DetectLanguage(_directory.Text);
            _language.Selected = Math.Max(0, Array.IndexOf(LanguageCodes, language));
            new Wa2GameData(_directory.Text, language).ValidateFiles();
            return true;
        }
        catch (Exception error)
        {
            _mac.ShowSetup(firstLaunch && error is DirectoryNotFoundException ? null : error);
            return false;
        }
    }

    // Prefer the installed Chinese patch on a fresh profile. A saved or
    // explicitly requested language always wins on subsequent launches.
    private static string DetectLanguage(string path)
    {
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException(path);
        bool special = !Directory.Exists(Wa2GameData.Resolve(path, "IC"));
        bool Installed(string file) => File.Exists(Wa2GameData.Resolve(path, file));
        return Installed(Wa2Content.ScriptArchive(special, "zh-Hans")) && Installed("fon.pak") ? "zh-Hans" : "ja";
    }

    private Error SaveMacSettings(string directory, string language)
    {
        // Check the actual archive indexes as well as filenames before
        // remembering a new folder. Never write into the installation.
        MountData(directory, language);
        return SaveLauncherSettings(directory, language);
    }

    private void OnFolderSelected(string path)
    {
        if (_mac?.SetupOpen != true)
        {
            _directory.Text = path;
            _mac?.Refresh();
            return;
        }
        try
        {
            string language = DetectLanguage(path);
            Error result = SaveMacSettings(path, language);
            if (result != Error.Ok) throw new IOException($"Cannot save launcher settings: {result}");
            _directory.Text = path;
            _language.Selected = Array.IndexOf(LanguageCodes, language);
            _mac.CompleteSetup();
        }
        catch (Exception error) { _mac.ShowSetup(error); }
    }

    private void Browse()
    {
        var dialog = new FileDialog { Name = "GameFolderPicker", FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true, Title = _mac?.BrowseTitle ?? "Choose WHITE ALBUM 2 data" };
        if (_mac != null && Directory.Exists(_directory.Text)) dialog.CurrentDir = _directory.Text;
        AddChild(dialog);
        dialog.DirSelected += path => { dialog.QueueFree(); OnFolderSelected(path); };
        dialog.Canceled += dialog.QueueFree;
        dialog.PopupCenteredRatio(0.8f);
    }

    private Wa2GameData MountData(string directory = null, string language = null)
    {
        var data = new Wa2GameData(directory ?? _directory.Text, language ?? LanguageCodes[_language.Selected]);
        data.Mount();
        // Validate the selected fonts before loading scenes with external dependencies.
        if (!Wa2Resource.FileDic.ContainsKey("本体80.tga") || !Wa2Resource.FileDic.ContainsKey("袋影80.tga"))
            throw new InvalidDataException("Selected font archive is missing the dialogue font atlas.");
        if (_loader == null)
        {
            _loader = new Wa2AssetLoader();
            ResourceLoader.AddResourceFormatLoader(_loader, true);
        }
        return data;
    }

    private void OpenReferences()
    {
        try
        {
            if (MountData().IsSpecialContents) throw new InvalidDataException("参考存档需要本篇资源目录。");
            if (ReferenceMenu == null)
            {
                ReferenceMenu = new Wa2ReferenceMenu { Name = "ReferenceMenu" };
                AddChild(ReferenceMenu);
            }
            _mac.ShowReferenceBrowser(true);
            ReferenceMenu.Open(null);
        }
        catch (Exception ex)
        {
            ReferenceMenu?.Hide();
            _mac.ShowReferenceBrowser(false);
            ShowError(ex);
        }
    }

    internal void CloseReferences() => _mac.ShowReferenceBrowser(false);

    internal void StartReplay(Wa2ReferenceHit hit) =>
        _mac.StartReplay(ReferenceMenu, () => Wa2ReferencePlayback.Begin(ReferenceMenu, hit));

    // The original game and its replays instantiate the same template. Keep its
    // archive-backed resources alive across transitions, scoped to this edition.
    internal PackedScene MacScene()
    {
        var data = Wa2GameData.Current;
        var edition = (data.Directory, data.Language);
        if (_macScene != null && _macEdition == edition) return _macScene;
        var mode = _macScene == null ? ResourceLoader.CacheMode.Reuse : ResourceLoader.CacheMode.IgnoreDeep;
        _macEdition = edition;
        _macScene = null;
        return _macScene = ResourceLoader.Load<PackedScene>("res://main.tscn", cacheMode: mode);
    }

    internal void ConfigureGame(Wa2EngineMain game)
    {
        game.ShowTouchMenu = _showTouchMenu?.ButtonPressed ?? true;
        if (_mac != null)
        {
            game.MacScene = _macScene;
            game.PauseOnFocusLoss = _mac.PauseOnFocusLoss.ButtonPressed;
        }
    }

    private void Play()
    {
        Wa2EngineMain game = null;
        try
        {
            if (_options?.SaveProbePhase != null && !OS.IsDebugBuild())
                throw new InvalidOperationException("--verify-save requires a debug build.");
            var data = MountData();
            var scene = _mac != null ? MacScene() : ResourceLoader.Load<PackedScene>("res://main.tscn");
            if (scene == null) throw new InvalidDataException("Cannot load game scene. Check the engine log.");
            game = scene.Instantiate<Wa2EngineMain>();
            ConfigureGame(game);
            GetTree().Root.AddChild(game);
            GetTree().CurrentScene = game;
            Error saveError = SaveLauncherSettings(data.Directory, data.Language);
            if (saveError != Error.Ok) throw new IOException($"Cannot save launcher settings: {saveError}");
            if (!string.IsNullOrEmpty(_options?.StartScript))
            {
                game.InitGame();
                game.StartScript(_options.StartScript);
                game.UiMgr.OpenGame();
                GD.Print($"WA2 smoke: mounted {data.Language}, starting {_options.StartScript}, {Wa2Resource.FileDic.Count} resources.");
                if (_options.SaveProbePhase != null)
                    game.AddChild(new Wa2SavePersistenceProbe { Game = game, Phase = _options.SaveProbePhase });
            }
            else if (data.IsSpecialContents)
            {
                game.InitGame();
                game.UiMgr.OpenTitleMenu();
            }
            Hide();
        }
        catch (Exception ex)
        {
            if (game != null)
            {
                GetTree().CurrentScene = this;
                if (ReferenceEquals(Wa2EngineMain.Engine, game)) Wa2EngineMain.Engine = null;
                game.QueueFree();
            }
            Show();
            _mac?.Refresh();
            ShowError(ex);
            GD.PrintErr("WA2 launch failed: " + ex);
            if (_loader != null) { ResourceLoader.RemoveResourceFormatLoader(_loader); _loader.Dispose(); _loader = null; }
        }
    }
}
