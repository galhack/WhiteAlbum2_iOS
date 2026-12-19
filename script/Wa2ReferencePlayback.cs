// SPDX-License-Identifier: Apache-2.0
using Godot;
using System;
using System.IO;
using static Wa2MacStyle;

// A reference is a game scene in the existing viewport. Keep the source
// suspended so even an unsaved choice or an interrupted line can be restored.
internal partial class Wa2ReferencePlayback : Control
{
    internal static string Folder
    {
        get
        {
            string local = ProjectSettings.GlobalizePath("user://reference");
            if (File.Exists(Path.Combine(local, "index.json"))) return local;
            return OS.HasFeature("editor") ? ProjectSettings.GlobalizePath("res://build/WA2Reference")
                : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()), "..", "Resources", "WA2Reference"));
        }
    }

    private Control _origin;
    private Wa2ReferenceMenu _browser;
    private Wa2EngineMain _game;
    private Label _status;
    private bool _ending;
    private ProcessModeEnum _previousMode;
    private readonly float[] _volumes = new float[4];
    internal Wa2ReferenceCatalog Catalog => _browser.Catalog;

    internal static void Begin(Wa2ReferenceMenu browser, Wa2ReferenceHit hit)
    {
        var tree = browser.GetTree();
        var origin = (Control)tree.CurrentScene;
        var panel = new Wa2ReferencePlayback {
            Name = "ReferencePlayback", _origin = origin, _browser = browser, _previousMode = origin.ProcessMode
        };
        for (int i = 0; i < panel._volumes.Length; i++) panel._volumes[i] = AudioServer.GetBusVolumeDb(i);
        origin.Hide();
        origin.ProcessMode = ProcessModeEnum.Disabled;
        try
        {
            // Legacy nodes bind to Engine during construction and _Ready.
            Wa2EngineMain.Engine = null;
            var scene = origin is Wa2Launcher start ? start.MacScene() : (origin as Wa2EngineMain)?.MacScene;
            if (scene == null) throw new InvalidDataException("找不到游戏场景。");
            var game = panel._game = scene.Instantiate<Wa2EngineMain>();
            game.ReferencePlayback = panel;
            game.SavPath = "user://reference/saves/" + Wa2GameData.Current.SaveProfile + "/";
            if (origin is Wa2Launcher launcher) launcher.ConfigureGame(game);
            else if (origin is Wa2EngineMain main)
            {
                game.MacScene = scene;
                game.ShowTouchMenu = main.ShowTouchMenu;
                game.PauseOnFocusLoss = main.PauseOnFocusLoss;
            }
            tree.Root.AddChild(game);
            tree.CurrentScene = game;
            var layer = new CanvasLayer { Name = "ReferenceOverlay", Layer = 110 };
            game.AddChild(layer);
            layer.AddChild(panel);
            panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            game.InitGame();
            panel.Jump(hit);
        }
        catch (Exception e)
        {
            GD.PushWarning(e.Message);
            panel.Restore("无法开始回看，请检查本篇资源和存档目录。");
            if (panel.GetParent() == null) panel.QueueFree();
        }
    }

    internal void Jump(Wa2ReferenceHit hit)
    {
        _status.Text = "正在定位剧情…";
        Show();
        _game.BeginReferenceSeek(hit.Scene.Id, hit.Point.Message, hit.Point.Position);
    }

    public override void _Ready()
    {
        AddChild(new ColorRect { Color = new Color("102139"), Size = new Vector2(1280,720) });
        Caption(this, "参考存档", new(240, 241, 800, 70), 37, Snow, Serif(), HorizontalAlignment.Center);
        _status = Caption(this, "", new(140, 320, 1000, 48), 19, Ice, align: HorizontalAlignment.Center);
        var cancel = new Button { Name = "CloseReference", Position = new(552,418), Size = new(176,46), Text = "返回目录" };
        StyleAction(cancel);
        cancel.Pressed += Cancel;
        AddChild(cancel);
        Wa2MacMenuMusic.BindButtons(this, _game);
    }

    internal void Cancel() => Restore(_game.ReferenceSeekError);
    internal void End() => Restore(null);

    private void Restore(string error)
    {
        if (_ending) return;
        _ending = true;
        Hide();
        if (_game != null)
        {
            _game.ProcessMode = ProcessModeEnum.Disabled;
            _game.Hide();
            _game.QueueFree();
        }
        var main = _origin as Wa2EngineMain;
        Wa2EngineMain.Engine = main;
        _origin.GetTree().CurrentScene = _origin;
        if (main != null) main.SetFBColor(main.GetFBColor());
        for (int i = 0; i < _volumes.Length; i++) AudioServer.SetBusVolumeDb(i, _volumes[i]);
        _origin.ProcessMode = _previousMode;
        _origin.Show();
        if (error == null) _browser.ResumeOrigin();
        else _browser.ReportError(error);
    }

    public override void _Process(double delta)
    {
        if (_ending) return;
        if (_game.ReferenceSeekError.Length != 0)
        {
            _status.Text = _game.ReferenceSeekError;
            return;
        }
        if (!_game.ReferenceReached) return;
        if (Visible) Hide();
        if (_game.State == Wa2EngineMain.GameState.TITLE) End();
    }
}
