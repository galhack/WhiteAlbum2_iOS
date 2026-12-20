// SPDX-License-Identifier: Apache-2.0
using Godot;
using System;
using System.IO;
using static Wa2MacStyle;

// Shown instead of a nonfunctional home screen until a valid folder has
// been selected. No game data is copied into the app or the user's profile.
internal sealed class Wa2MacSetup
{
    private readonly Control _panel;
    private readonly Label _message;
    private readonly Button _choose;
    private readonly string _language;
    public bool Visible => _panel.Visible;
    public string BrowseTitle => T("选择游戏文件夹", "ゲームフォルダを選択", "Choose your game folder", "選擇遊戲資料夾");

    private string T(string zh, string ja, string en, string hant) => Localize(_language, zh, ja, en, hant);

    public Wa2MacSetup(Control root, Action choose)
    {
        _language = OS.GetLocaleLanguage() switch
        {
            "ja" => "ja",
            "zh" => OS.GetLocale().Contains("TW") || OS.GetLocale().Contains("HK") ? "zh-Hant" : "zh-Hans",
            _ => "en"
        };
        _panel = new Control { Name = "FirstLaunch" };
        root.AddChild(_panel);
        _panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _panel.Hide();
        _panel.Draw += () =>
        {
            _panel.DrawRect(new Rect2(0, 0, 1280, 720), new Color("06142955"));
            var card = Box(new Color("102039f7"), 14, new Color(Ice, .32f));
            card.ShadowSize = 26;
            card.ShadowColor = new Color(0, 0, 0, .3f);
            _panel.DrawStyleBox(card, new Rect2(70, 121, 622, 478));
            _panel.DrawLine(new(116, 259), new(645, 259), new Color(Ice, .28f));
        };
        Caption(_panel, "WHITE ALBUM 2", new(116, 155, 516, 28), 14, Ice, Tracked(Sans(), 4));
        Caption(_panel, BrowseTitle,
            new(114, 190, 535, 55), 35, Snow, Serif());
        var guide = Caption(_panel, T(
            "请选择 Windows 版的游戏目录。\n本篇目录中应同时包含 IC 文件夹和 .pak 文件。\n\n附加内容请选择独立的 Special Contents 目录。",
            "Windows 版のインストール先を選択してください。本編では IC フォルダと .pak ファイルがある場所を選びます。\n\n追加コンテンツは専用のフォルダを選択してください。",
            "Select the Windows installation folder containing both IC and the .pak files.\n\nFor Special Contents, select its separate folder.",
            "請選擇 Windows 版的遊戲目錄。\n本篇目錄中應同時包含 IC 資料夾和 .pak 檔案。\n\n附加內容請選擇獨立的 Special Contents 目錄。"),
            new(116, 280, 523, 140), 18, Snow);
        guide.VerticalAlignment = VerticalAlignment.Top;
        guide.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _message = Caption(_panel, "", new(116, 418, 525, 62), 15, new Color("ffd6bf"));
        _message.Name = "FolderMessage";
        _message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _message.MaxLinesVisible = 2;
        _message.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        var quit = new Button { Name = "Exit", Text = T("退出", "終了", "Quit", "退出"), Position = new(116, 504), Size = new(140, 54) };
        StyleAction(quit, 17);
        quit.Pressed += () => root.GetTree().Quit();
        _panel.AddChild(quit);
        _choose = new Button { Name = "ChooseFolder", Text = T("选择文件夹", "フォルダを選択", "Choose Folder", "選擇資料夾"),
            Position = new(386, 504), Size = new(258, 54) };
        StyleAction(_choose, 19, true);
        _choose.Pressed += choose;
        _panel.AddChild(_choose);
    }

    public void Show(Exception reason)
    {
        _panel.Show();
        _message.Text = reason switch
        {
            null => T("选好后会记住这个位置，下次可直接开始。", "選択した場所は次回から自動で使用します。",
                "Your selection will be remembered for the next launch.", "選好後會記住此位置，下次可直接開始。"),
            FileNotFoundException missing => T("缺少文件，请检查所选目录。", "ファイルが見つかりません。",
                "Missing file. Check the selected folder.", "缺少檔案，請檢查所選目錄。") + " " + Path.GetFileName(missing.FileName),
            DirectoryNotFoundException => T("找不到上次的目录，请重新选择。", "前回のフォルダが見つかりません。選び直してください。",
                "The previous folder is unavailable. Please select it again.", "找不到上次的目錄，請重新選擇。"),
            UnauthorizedAccessException => T("无法读取所选目录，请检查访问权限。", "フォルダのアクセス権を確認してください。",
                "Cannot read this folder. Check its permissions.", "無法讀取所選目錄，請檢查存取權限。"),
            _ => T("未能载入游戏。请选择完整的 Windows 游戏目录。", "Windows 版のゲームフォルダ全体を選択してください。",
                "Could not load the game. Select the complete Windows installation.", "無法載入遊戲。請選擇完整的 Windows 遊戲目錄。")
        };
        _message.TooltipText = reason?.Message ?? "";
        _choose.GrabFocus();
    }

    public void Hide() => _panel.Hide();
}
