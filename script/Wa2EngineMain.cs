// Apple port changes: external data, per-language saves and profile-specific decoding.
using Godot;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
public class BacklogEntry
{

	public string Name;
	public string Text;
	public int Segment;
	public List<VoiceInfo> VoiceInfos = new();
}
public partial class Wa2EngineMain : Control
{
	public enum Language
	{
		CN,
		JP,
		EN
	}
	public enum GameState
	{
		NONE,
		LOGO,
		OP,
		TITLE,
		GAME,

	}
	[Export]
	public Control BmpContainer;
	[Export]
	public AnimatorMgr AnimatorMgr;
	// [Export]
	// public int Mode;
	// [Export]
	// public TextureRect Texture;
	// Called when the node enters the scene tree for the first time.
	public Wa2GameSav GameSav;
	[Export]
	public SubtitleMgr SubtitleMgr;
	[Export]
	public ErrorMessage ErrorMessage;
	[Export]
	public AnimatedSprite2D Rain;
	// public int CurSelect=0;

	// public int[] GameFlags = new int[1024];
	// public int _frame;
	// public List<string> Texts = new();
	public List<BacklogEntry> Backlogs = new();
	public bool EroMode = false;
	// public int BgType = 0;
	public bool TestMode = true;
	public bool SkipMode = false;
	public bool SkipDisable = false;
	public int ReplayMode = 0;
	public bool AutoMode = false;
	public bool NovelMode = false;
	public bool ShowTouchMenu = true;
	public bool PauseOnFocusLoss = true;
	private readonly Wa2MacSkip _macSkip = OS.GetName() == "macOS" ? new() : null;
	private Dictionary<string, int> _readScriptSlots;
	public bool AwaitingUnreadSkipConfirmation => _macSkip?.AwaitingConfirmation == true;
	public bool ForceSkippingUnread => _macSkip?.Forced == true;
	internal bool AllowUnreadSkip => Prefs.GetConfig("msg_cut_optin") != 0;
	internal bool SkippingReadText => IsReferenceSeeking || _macSkip is { Running: true, Forced: false };
	private bool CanAdvanceAutomatically => (AutoMode || DemoMode) && !AwaitingUnreadSkipConfirmation && !_holdReferenceLine;
	// During a transition the previous message has already left the screen.
	private bool CanSkipCurrentText => HasReadMessage ||
		AdvMain.State is Wa2AdvMain.AdvState.END or Wa2AdvMain.AdvState.FADE_OUT or Wa2AdvMain.AdvState.NONE;
	public bool ClickedInWait;
	public int CurMessageIdx;
	public static Wa2EngineMain Engine;
	internal PackedScene MacScene { get; set; }
	internal Wa2ReferencePlayback ReferencePlayback { get; set; }
	public Wa2Var SelectVar;
	public double PressedTime = 0.0f;
	public bool IsPressed = false;
	private readonly Wa2DialogueTouch _dialogueTouch = new();
	private bool _touchStoppedSkip;
	private bool _dialogueMousePress;
	public int SelectIdx = -1;
	public int ScriptIdx;
	public int Year;
	public int Month;
	public int Day;
	public int TimeMode;
	public int StartTime;
	public bool WaitSe = false;
	public Wa2Prefs Prefs;
	public int Label;
	public bool Skipping = false;
	public bool DemoMode = false;
	public string SavPath = "user://";
	public Language Lang = Language.CN;

	[Export]
	public VideoPlayback VideoPlayer;
	[Export]
	public Node CharGroup;
	public Wa2Image[] Chars;
	[Export]
	public SubViewportContainer SubViewport;
	[Export]
	public Viewport Viewport;
	[Export]
	public Wa2AdvMain AdvMain;
	[Export]
	public Wa2UiMgr UiMgr;
	[Export]
	public Wa2SoundMgr SoundMgr;
	[Export]
	public Wa2Image BgTexture;
	[Export]
	public Wa2Image MaskTexture;
	[Export]
	public GpuParticles2D WeatherParticles;
	public WeatherInfo WeatherInfo;
	private readonly List<GpuParticles2D> ExtraWeatherParticles = new();
	private readonly List<AtlasTexture> SakuraWeatherTextures = new();
	private const float SakuraParticleTextureScale = 1.0f;
	private const int SakuraParticleColumns = 12;
	private const int SakuraParticleRows = 2;
	private const int SakuraParticleFrameCount = SakuraParticleColumns * SakuraParticleRows;
	private const float SakuraParticleFrameRate = 12.0f;
	private const int SnowLargeLayerModeExcludeLarge = 1;
	private const int SnowLargeLayerModeOnlyLarge = 2;
	private double SakuraWeatherAnimationTime = 0.0;
	private int SakuraWeatherFrame = -1;
	public bool HasPlayMovie = false;
	private bool _movieLoading = false;
	private string _movieLoadingName = "";
	private int _movieRequestId = 0;
	public GameState State = GameState.NONE;
	public Wa2WaitTimer WaitTimer = new();
	public Wa2Timer AutoTimer = new();
	public List<VoiceInfo> VoiceInfos = new();
	public bool HasReadMessage = false;
	public List<SelectItem> SelectItems = new();
	public Calender Calender = new();
	// public string FirstSentence;
	// public string CharName;
	public List<CharItem> CharItems = new();
	// public bool MessageHasRead = true;
	// public Wa2Timer SeWaitTimer = new();
	public float FrameTime { private set; get; } = 1.0f / 60;
	public float ScriptFrameTime { private set; get; } = 1.0f / 30;
	public Wa2Script Script;
	public Stack<Wa2Script> ScriptStack = new();
	public Wa2Func Func;
	public Encoding Wa2Encoding;
	public FileAccess SysSav;
	public Dictionary<int, Wa2Sprite> BmpDict = new();
	public string EffectMode = "";
	// public int TimeMode;
	// public int Label=-1;

	public BgmInfo BgmInfo = new();
	public BgInfo BgInfo = new();
	public Color FBColor = new(0.5f, 0.5f, 0.5f, 1);
	public bool IsClick;
	public int[] GameFlags = new int[0x1d];
	public double ScriptDelta = 0.0f;
	public double FrameDelta = 0.0f;
	// 1. 定义映射表（建议作为类成员，避免每次调用都重新创建）
	private static readonly Dictionary<string, string> VideoPathMap = new Dictionary<string, string>
{
    // 根目录分类
    { "mv00", "mv000.pak" }, { "mv10", "mv100.pak" }, { "mv11", "mv110.pak" },
	{ "mv12", "mv120.pak" }, { "mv13", "mv130.pak" }, { "mv14", "mv140.pak" },
	{ "mv20", "mv200.pak" }, { "mv21", "mv210.pak" }, { "mv22", "mv220.pak" },
	{ "mv23", "mv230.pak" }, { "mv24", "mv240.pak" },

    // IC 目录分类
    { "mv01", "IC/mv010.pak" },
	{ "mv02", "IC/mv020.pak" },
    
    // 特殊处理：物理文件名是大写的 MV
    { "mv07", "IC/MV070.pak" },
	{ "mv08", "IC/MV080.pak" },
	{ "mv09", "IC/MV090.pak" }
};

	// 2. 使用方法
	public string GetVideoPath(string name)
	{
		if (string.IsNullOrEmpty(name)) return "";

		// 统一转小写进行匹配，无论输入是 MV00 还是 mv00 都能找到
		string key = name.ToLower();

		if (VideoPathMap.TryGetValue(key, out string fileName))
		{
			return fileName;
		}

		return ""; // 如果没找到匹配项，返回空字符串
	}

	public Wa2EngineMain()
	{
		if (Engine == null)
		{
			Engine = this;
			Lang = Wa2GameData.Current?.Language switch
			{
				"zh-Hans" or "zh-Hant" => Language.CN,
				"en" => Language.EN,
				_ => Language.JP
			};

			// Wa2Def.LoadSliceData("res://assets/fonts/cn/本体80.png",Wa2Def.FontSliceData);
			// Wa2Def.LoadSliceData("res://assets/fonts/cn/袋影80.png",Wa2Def.FontShadowSliceData);
		}
	}
	public void SetFBColor(Color color)
	{
		FBColor = color;
		RenderingServer.GlobalShaderParameterSet("fb", FBColor);
	}
	public Color GetFBColor()
	{
		return FBColor;
	}
	// public void JumpScript(string name)
	// {
	// 	GameFlags = new int[0x1d];
	// 	ScriptStack.Clear();
	// 	Script = new Wa2Script(name);
	// 	ScriptStack.Push(Script);
	// }
	public void StopSkip() => CancelSkip(false);

	// Esc is also a way to press Skip twice on the same unread message.
	internal void StopSkipForMenu() => CancelSkip(true);

	private void CancelSkip(bool preserveConfirmation)
	{
		_macSkip?.Stop(preserveConfirmation);
		Skipping = false;
		SkipMode = false;
	}

	internal void ToggleSkip()
	{
		AutoTimer.DeActive();
		if (_macSkip == null)
		{
			SkipMode = !SkipMode && (HasReadMessage || Prefs.GetConfig("msg_cut_optin") != 0);
			return;
		}
		if (AdvMain.SelectMessageContainer.Visible || VideoPlayer.IsPlaying) return;
		StopAutoMode();
		_macSkip.Toggle(CanSkipCurrentText, AllowUnreadSkip);
		SkipMode = _macSkip.Latched;
	}

	internal void PresentMessage()
	{
		if (IsReferenceSeeking)
		{
			VisitReferenceMessage();
			return;
		}
		// Remember the state before recording this visit. Drawing an unread
		// line must not make it eligible for the very same skip operation.
		HasReadMessage = GetReadMessage(CurMessageIdx);
		if (!HasReadMessage) SetReadMessage(CurMessageIdx);
		if (_macSkip != null)
		{
			_macSkip.Present(HasReadMessage);
			SkipMode = _macSkip.Latched;
			if (_macSkip.AwaitingConfirmation) StopAutoMode();
			SoundMgr.ResolveSkippedVoice(_macSkip.AwaitingConfirmation);
		}
		else if (!HasReadMessage && Prefs.GetConfig("msg_cut_optin") == 0)
			StopSkip();
	}
	public void AddChar(CharItem item)
	{
		for (int i = 0; i < CharItems.Count; i++)
		{
			if (CharItems[i].id == item.id || CharItems[i].pos == item.pos)
			{
				CharItems.RemoveAt(i);
				break;
			}
		}
		CharItems.Add(item);

	}
	public void AddSeInfp(SeInfo seInfo)
	{

	}
	public void RemoveChar(int id)
	{
		for (int i = 0; i < CharItems.Count; i++)
		{
			if (CharItems[i].id == id)
			{
				CharItems.RemoveAt(i);
				return;
			}
		}
	}
	public void ShowSelectMessage()
	{
		if (_macSkip != null)
		{
			StopSkip();
			StopAutoMode();
		}
		// GD.Print("和纱本气度:", GameSav.GameFlags[5]);
		// GD.Print("和纱浮气度:", GameSav.GameFlags[6]);
		// GD.Print("雪菜好意度:", GameSav.GameFlags[7]);
		int idx = int.Parse(Script.ScriptName);
		SelectIdx = Script.Args[^1].Get() + 4 * Array.IndexOf(Wa2Def.SelectScript, idx) + 900;
		AdvMain.SelectMessageContainer.Show();
		for (int i = 0; i < 3; i++)
		{
			SelectMessage btn = AdvMain.SelectMessageContainer.GetChild<SelectMessage>(i);
			if (i < SelectItems.Count)
			{

				btn.TextLabel.SetText(SelectItems[i].Text);
				if ((ReadSysFlag(SelectIdx) & (1 << i)) > 0)
				{
					btn.ReadLabel.Show();
				}
				else
				{
					btn.ReadLabel.Hide();
				}
				if (SelectItems[i].V2 == ReadSysFlag(SelectItems[i].V1))
				{
					btn.Active();
				}
				else
				{

					btn.DeActive();
				}
				// btn.TextLabel.Update();
				btn.Show();
			}
			else
			{
				btn.Hide();
			}
		}
	}
	public void SetBgmFlag(int id)
	{
		WirtSysFlag(100 + id, 1);
	}
	public int GetBgmFlag(int id)
	{
		return ReadSysFlag(100 + id);
	}
	public void UpdateChar(float time)
	{
		List<int> posList = new();
		foreach (CharItem value in CharItems)
		{
			Wa2Image image = Chars[value.pos];
			image.Show();
			if (time > 0)
			{
				AnimatorMgr.AddCharFeadAnimation(image, Wa2Resource.GetChrImage(value.id, value.no), time);

			}
			else
			{
				image.SetCurTexture(Wa2Resource.GetChrImage(value.id, value.no));
			}
			posList.Add(value.pos);

		}
		for (int i = 0; i < Chars.Length; i++)
		{
			if (posList.Contains(i))
			{
				continue;
			}
			Wa2Image image = Chars[i];
			if (time > 0)
			{
				AnimatorMgr.AddCharFeadAnimation(image, null, time);
			}
			else
			{
				image.SetCurTexture(null);
				image.SetNextTexture(null);
				image.Hide();
			}

		}
	}
	public byte GetCgFlag(int idx)
	{
		SysSav.Seek((ulong)idx + 0x80000);
		return SysSav.Get8();
	}
	public void SetCgFlag(int idx, byte value)
	{
		SysSav.Seek((ulong)idx + 0x80000);
		SysSav.Store8(value);
	}
	public int ReadSysFlag(int idx)
	{

		SysSav.Seek((ulong)idx * 4 + 0x268480);
		return (int)SysSav.Get32();
	}
	public void WirtSysFlag(int idx, int value)
	{
		SysSav.Seek((ulong)idx * 4 + 0x268480);
		SysSav.Store32((uint)value);
		// Chapter completion must survive closing the app before the next manual save.
		if (idx is Wa2Progression.IntroductoryComplete or Wa2Progression.ClosingComplete)
		{
			SysSav.Flush();
			Wa2TvStorage.TryPersist();
		}
	}
	public void SetReadMessage(int idx)
	{
		if (!Wa2ReadFlags.TryLocate(ScriptIdx, idx, out ulong offset, out byte mask)) return;
		SysSav.Seek(offset);
		byte flags = SysSav.Get8();
		SysSav.Seek(offset);
		SysSav.Store8((byte)(flags | mask));
		if (_macSkip != null) SysSav.Flush();
	}

	public bool GetReadMessage(int idx)
	{
		if (!Wa2ReadFlags.TryLocate(ScriptIdx, idx, out ulong offset, out byte mask)) return false;
		SysSav.Seek(offset);
		return (SysSav.Get8() & mask) != 0;
	}
	// Normal audio and animations follow SceneTree.Paused; WMV has its own clock.
	private bool _pausedForFocusLoss;
	private bool _resumeVideoOnFocus;
	private bool _previousLowProcessorMode;
	private int _previousLowProcessorSleepUsec;
	private int _previousMaxFps;
	private bool _previousRenderLoopEnabled = true;
	private readonly List<AudioStreamPlayer> _previouslyPausedPlayers = new();

	public override void _ExitTree()
	{
		// Do not leave the application paused if its game scene is removed.
		if (_pausedForFocusLoss)
		{
			RestoreEngineLoopSettings();
			GetTree().Paused = false;
			_pausedForFocusLoss = false;
		}
		_previouslyPausedPlayers.Clear();
		SysSav?.Close();
		if (ReferenceEquals(Engine, this)) Engine = null;
	}
	public override void _Notification(int what)
	{
		// Only the visible game owns focus pauses while a reference is playing.
		if (Engine != this) return;
		if (what == NotificationApplicationFocusOut) ResetDialogueTouch();
		if (OS.GetName() == "macOS")
		{
			// macOS may deliver both an application and a window focus event.
			if (what == NotificationApplicationFocusOut ||
				what == NotificationWMWindowFocusOut)
			{
				if (PauseOnFocusLoss) PauseForFocusLoss();
			}
			else if (what == NotificationApplicationFocusIn ||
				what == NotificationWMWindowFocusIn)
				ResumeAfterFocus();
		}
		if (what == 1007)
		{
			Back();
		}
	}

	private void PauseForFocusLoss()
	{
		// Never claim ownership of a pause initiated elsewhere.
		if (!PauseOnFocusLoss || _pausedForFocusLoss || !IsInsideTree() || GetTree().Paused)
			return;

		// Godot unpauses AudioStreamPlayer streams when the tree resumes.
		// Keep streams the user had explicitly paused (e.g. radio dramas).
		_previouslyPausedPlayers.Clear();
		foreach (Node node in GetTree().Root.FindChildren("*", "AudioStreamPlayer", true, false))
		{
			if (node is AudioStreamPlayer player && player.StreamPaused)
				_previouslyPausedPlayers.Add(player);
		}

		_resumeVideoOnFocus = GodotObject.IsInstanceValid(VideoPlayer) && VideoPlayer.IsPlaying;
		if (_resumeVideoOnFocus)
			VideoPlayer.Pause();

		_pausedForFocusLoss = true;
		GetTree().Paused = true;
		ThrottleEngineLoopForBackground();
	}

	private void ResumeAfterFocus()
	{
		if (!_pausedForFocusLoss || !IsInsideTree())
			return;

		RestoreEngineLoopSettings();
		GetTree().Paused = false;
		if (_resumeVideoOnFocus &&
			GodotObject.IsInstanceValid(VideoPlayer) && VideoPlayer.IsOpen())
			VideoPlayer.Play();

		foreach (AudioStreamPlayer player in _previouslyPausedPlayers)
		{
			if (GodotObject.IsInstanceValid(player) && player.IsInsideTree())
				player.StreamPaused = true;
		}
		_previouslyPausedPlayers.Clear();
		_resumeVideoOnFocus = false;
		_pausedForFocusLoss = false;
		QueueRedraw();
	}

	private void ThrottleEngineLoopForBackground()
	{
		_previousLowProcessorMode = OS.LowProcessorUsageMode;
		_previousLowProcessorSleepUsec = OS.LowProcessorUsageModeSleepUsec;
		_previousMaxFps = Godot.Engine.MaxFps;
		_previousRenderLoopEnabled = RenderingServer.RenderLoopEnabled;

		// Stop redundant OpenGL/Metal redraws and buffer swaps while unfocused,
		// and sleep the main loop so it does not spin without VSync.
		RenderingServer.RenderLoopEnabled = false;
		OS.LowProcessorUsageMode = true;
		OS.LowProcessorUsageModeSleepUsec = 250_000;
		Godot.Engine.MaxFps = 4;
		// Keep physics cadence stable: switching it can yield negative process
		// deltas when Godot catches up after returning to the foreground.
	}

	private void RestoreEngineLoopSettings()
	{
		RenderingServer.RenderLoopEnabled = _previousRenderLoopEnabled;
		OS.LowProcessorUsageMode = _previousLowProcessorMode;
		OS.LowProcessorUsageModeSleepUsec = _previousLowProcessorSleepUsec;
		Godot.Engine.MaxFps = _previousMaxFps;
	}
	public void Back()
	{
		if (UiMgr.UiQueue.Peek() != null)
		{
			var ui = UiMgr.UiQueue.Peek();
			if (ui is BasePage)
			{
				if (!(ui as BasePage).AnimationPlayer.IsPlaying())
				{
					SoundMgr.PlaySysSe(ResourceLoader.Load<AudioStream>("res://assets/se/SE_9213.wav"));
					(ui as BasePage).Close();
				}

			}
			else if (ui == UiMgr.AdvMain && State == GameState.GAME && !AnimatorMgr.WaitAnimation() && !VideoPlayer.IsPlaying && AdvMain.State == Wa2AdvMain.AdvState.WAIT_CLICK)
			{
				UiMgr.OpenConfirm("返回主菜单\n确认吗", "", true, () =>
				{
					UiMgr.UIConfirm.Close();
					UiMgr.OpenTitleMenu();
				});
				SoundMgr.PlaySysSe(ResourceLoader.Load<AudioStream>("res://assets/se/SE_9213.wav"));
			}
		}
	}

	public override void _Ready()
	{
		// GD.Print(FrameTime);
		
		GetTree().SetQuitOnGoBack(false);
		GameSav = new(this);
		if (Wa2GameData.Current != null)
		{
			if (SavPath == "user://") SavPath = "user://saves/" + Wa2GameData.Current.SaveProfile + "/";
			DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(SavPath));
		}
		else if (OS.GetName() == "Android")
		{

			for (int i = 0; i < 100; i++)
			{
				if (System.IO.Directory.Exists(string.Format("/storage/emulated/{0}/Wa2Res/", i)))
				{
					Wa2Resource.ResPath = string.Format("/storage/emulated/{0}/Wa2Res/", i);
					DirAccess dir = DirAccess.Open(Wa2Resource.ResPath);
					dir.MakeDir("sav");
					SavPath = Wa2Resource.ResPath + "sav/";
					break;
				}
			}
			// if (Wa2Resource.ResPath == "")
			// {
			// Wa2Resource.ResPath = OS.GetSystemDir(OS.SystemDir.Documents)+"Wa2Res/";
			// }
			OS.RequestPermissions();
			// while (!OS.GetGrantedPermissions().Contains("android.permission.MANAGE_EXTERNAL_STORAGE") && (!OS.GetGrantedPermissions().Contains("android.permission.READ_EXTERNAL_STORAGE"))) ;
			// await ToSignal(GetTree(), SceneTree.SignalName.OnRequestPermissionsResult);
			// }
		}
		else
		{
			Wa2Resource.ResPath = "res://assets/";
		}

	}
	public void InitGame()
	{

		Prefs = new Wa2Prefs();
		Prefs.Init(this);
		if (!FileAccess.FileExists(SavPath + "sys.sav"))
		{
			SysSav = FileAccess.Open(SavPath + "sys.sav", FileAccess.ModeFlags.Write);
			SysSav.StoreBuffer(new byte[0x26A000]);
			SysSav.Close();
		}
		SysSav = FileAccess.Open(SavPath + "sys.sav", FileAccess.ModeFlags.ReadWrite);
		SoundMgr.Init(this);
		// if (SysSav.GetLength() < 0x26A000)
		// {
		// 	SysSav.Seek(SysSav.GetLength() - 1);
		// 	SysSav.StoreBuffer(new byte[0x26A000 - SysSav.GetLength()]);
		// }


		Func = new Wa2Func(this);
		// Script = new Wa2Script(Func);
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Wa2Encoding = Wa2GameData.Current?.TextEncoding ?? new Wa2Encoding();
		Wa2Def.LoadFontMap();
		if (Wa2GameData.Current == null)
		{
		if (!System.IO.Directory.Exists(ProjectSettings.GlobalizePath(Wa2Resource.ResPath)))
		{
			OpenErrorMessage("资源文件夹不存在,\n路径" + Wa2Resource.ResPath);
		}
		else
		{
			Wa2Resource.LoadPak("BGM.PAK");
			Wa2Resource.LoadPak("IC/BGM.PAK");
			Wa2Resource.LoadPak("IC/bak.pak");
			Wa2Resource.LoadPak("IC/grp.pak");
			Wa2Resource.LoadPak("IC/char.pak");
			Wa2Resource.LoadPak("IC/VOICE.PAK");
			Wa2Resource.LoadPak("IC/SE.PAK");
			Wa2Resource.LoadPak("bak.pak");
			if (Lang == Language.JP)
			{
				Wa2Resource.LoadPak("script.pak");
			}
			else
			{
				Wa2Resource.LoadPak("ck-gal.pak");
			}

			Wa2Resource.LoadPak("grp.pak");
			Wa2Resource.LoadPak("char.pak");
			Wa2Resource.LoadPak("VOICE.PAK");
			Wa2Resource.LoadPak("SE.PAK");
		}
		}

		// VideoPlayer.Finished += OnVideoFinished;
		if (_macSkip != null)
			_readScriptSlots = Wa2ReadFlags.ScriptSlots(Wa2Def.ScriptList, Wa2Resource.FileDic.Keys);
		AdvMain.Init(this);
		Chars = new Wa2Image[Wa2Def.CharPos.Length];
		for (int i = 0; i < Wa2Def.CharPos.Length; i++)
		{
			// Chars[i]=new Wa2Image();
			Chars[i] = CharGroup.GetChild(Wa2Def.CharOrder[i]) as Wa2Image;
			Chars[i].SetCurOffset(new Vector2(-Wa2Def.CharPos[i], 0));
			Chars[i].SetNextOffset(new Vector2(-Wa2Def.CharPos[i], 0));
			// Chars[i].ZIndex = -Wa2Def.CharPos[i] + 720;
			Chars[i].SetCenter(true);
			Chars[i].Hide();
			// GD.Print(Chars[i].GetCurOffset());
			// GD.Print(Chars[i].GetNextOffset());
			// CharGroup.AddChild(Chars[i]);
		}
		VideoPlayer.VideoEnded += OnVideoFinished;
		State = GameState.LOGO;
		// GD.Print(Time.GetTicksMsec());
		// GetTree().ChangeSceneToFile("res://scene/as/title_menu.tscn");
	}
	public void ClickAdv(bool click = false)
	{
		if (IsReferenceSeeking) return;
		if (click) _holdReferenceLine = false;
		if (click && _macSkip?.Running == true)
		{
			StopSkip();
			return;
		}
		if (click && AwaitingUnreadSkipConfirmation) StopSkip();
		// if(WaitTime){
		// 	return;
		// }
		if (WaitTimer.IsActive() || AdvMain.State == Wa2AdvMain.AdvState.PARSE_TEXT)
		{
			if (!ClickedInWait)
			{
				ClickedInWait = true;
			}
			if (CanSkip() || ClickedInWait)
			{
				if (VideoPlayer.IsPlaying)
				{
					if (!HasPlayMovie || !click)
					{
						ClickedInWait = false;
						return;
					}
					HideVideo();
				}
				AdvMain.Update();
				if (CanSkip())
				{
					AnimatorMgr.FinishAll();
					if (!WaitTimer.IsDone())
					{
						WaitTimer.Done();
						switch (WaitTimer.Type)
						{
							case Wa2WaitTimer.WaitType.WAIT_VOICE:
								// GD.Print("等待语音结束");
								SoundMgr.StopVoice(WaitTimer.Value);
								break;
							case Wa2WaitTimer.WaitType.WAIT_SE:
								// GD.Print("等待音效结束");
								SoundMgr.StopSe(WaitTimer.Value);
								break;
							case Wa2WaitTimer.WaitType.WAIT_TIMER:
								StartTime = (int)Time.GetTicksMsec() - WaitTimer.Value;
								break;
						}
					}
				}

				ClickedInWait = false;
			}
			return;
		}
		if (State == GameState.GAME && UiMgr.UiQueue.Peek() == UiMgr.AdvMain && !AdvMain.SelectMessageContainer.Visible && (AdvMain.State == Wa2AdvMain.AdvState.WAIT_CLICK || CanSkip()))
		{
			bool WaitAnime = AnimatorMgr.WaitAnimation();
			if (WaitAnime && !CanSkip())
			{
				return;
			}
			if (CanSkip())
			{
				AnimatorMgr.FinishAll();
			}
			if (AdvMain.State == Wa2AdvMain.AdvState.WAIT_CLICK)
			{
				if (!AdvMain.WaitKey)
				{
					AdvMain.State = Wa2AdvMain.AdvState.END;
				}
				else
				{
					AdvMain.State = Wa2AdvMain.AdvState.PARSE_TEXT;
				}
				if (AutoTimer.IsActive() && !AutoTimer.IsDone())
				{
					AutoTimer.DeActive();
				}
			}
			if (!AdvMain.WaitKey)
			{
				ScriptParse();
			}

		}
	}

	public void Reset(bool stop = true)
	{

		CharItems.Clear();
		SelectItems.Clear();
		VoiceInfos.Clear();
		BgmInfo = new();
		BgInfo = new();
		AdvMain.SetNovelMode(false);
		EffectMode = "";
		DemoMode = false;
		AdvMain.SetDemoMode(false);
		StartTime = (int)Time.GetTicksMsec();
		SetFBColor(new Color(0.5f, 0.5f, 0.5f, 1));
		ClickedInWait = false;
		SkipDisable = false;
		if (AwaitingUnreadSkipConfirmation) StopSkip();
		WaitTimer.DeActive();
		AdvMain.Clear();
		UpdateChar(0);
		EroMode = false;
		// CgMode = false;
		// ReplayMode = 0;
		SubViewport.Position = new Vector2(0, 0);
		AnimatorMgr.FinishAll(true);
		BgTexture.Reset();
		MaskTexture.Reset();
		AdvMain.WaitKey = false;
		AdvMain.State = Wa2AdvMain.AdvState.END;
		AdvMain.TextLabel.Modulate = new Color(1, 1, 1, 1);
		AdvMain.Mask.Modulate = new Color(1, 1, 1, 1);
		ScriptDelta = 0.0f;
		FrameDelta = 0.0f;
		foreach (int key in BmpDict.Keys)
		{
			BmpDict[key].QueueFree();
			BmpDict.Remove(key);
		}
		if (stop)
		{
			StopAutoMode();
			StopSkip();
		}
		SoundMgr.StopAll();
		AdvMain.SelectMessageContainer.Hide();
		ResetWeather();
	}
	public void OnVideoFinished()
	{
		HideVideo();
		if (GameState.LOGO == State)
		{
			State = GameState.OP;
		}
		else if (GameState.OP == State)
		{
			UiMgr.OpenTitleMenu();
		}
	}
	public void HideVideo()
	{
		_movieRequestId++;
		_movieLoading = false;
		_movieLoadingName = "";
		VideoPlayer.Close();
		VideoPlayer.Hide();
		WaitTimer.DeActive();
	}
	public void AddBackLog(BacklogEntry e)
	{
		// GD.Print(Backlogs.Count);
		if (Backlogs.Count > 50)
		{
			Backlogs.RemoveAt(0);
		}
		Backlogs.Add(e);
	}
	public void StartScript(string name, int pos = 0)
	{
		SoundMgr.StopBgm();
		Reset(true);
		Calender = new();
		GameFlags = new int[0x1d];
		Backlogs.Clear();
		ScriptStack.Clear();
		Script = new(name, pos);
		ScriptStack.Push(Script);
		SetScriptIdx(Script.ScriptName);
	}
	public void ScriptParse()
	{
		if (Script != null)
		{
			Script.ParseCmd();
		}
	}
#if TOOLS
	private Wa2Var _remoteChoiceProbe;
	private int _remoteChoiceFlag, _remoteChoiceValue, _remoteChoiceIndex;
	public void BeginPortRemoteChoiceProbe()
	{
		if (Script == null || SelectItems.Count != 0 || AdvMain.SelectMessageContainer.Visible)
			throw new InvalidOperationException("Remote choice probe requires an idle dialogue.");
		SetProcess(false);
		_remoteChoiceIndex = SelectIdx;
		_remoteChoiceProbe = Wa2Var.CreateEmpty();
		Script.Args.Add(_remoteChoiceProbe);
		for (int i = 0; i < 3; i++) SelectItems.Add(new SelectItem {
			Text = (i + 1).ToString(), V1 = 0, V2 = ReadSysFlag(0) ^ (i == 1 ? 1 : 0)
		});
		ShowSelectMessage();
		_remoteChoiceFlag = SelectIdx;
		_remoteChoiceValue = ReadSysFlag(SelectIdx);
	}
	public int EndPortRemoteChoiceProbe()
	{
		int selected = _remoteChoiceProbe.Get();
		Script.Args.Remove(_remoteChoiceProbe);
		WirtSysFlag(_remoteChoiceFlag, _remoteChoiceValue);
		SelectIdx = _remoteChoiceIndex;
		SelectItems.Clear();
		foreach (Control choice in AdvMain.SelectMessageContainer.GetChildren()) choice.Hide();
		AdvMain.SelectMessageContainer.Hide();
		AdvMain.State = Wa2AdvMain.AdvState.WAIT_CLICK;
		SetProcess(true);
		return selected;
	}
	// Editor-only diagnostics for rendered integration tests; no game text is logged.
	public Godot.Collections.Dictionary GetPortDiagnostics() => new()
	{
		["state"] = State.ToString(),
		["script"] = Script?.ScriptName ?? "",
		["position"] = Script?.ScriptPos ?? 0,
		["voice_count"] = VoiceInfos.Count,
		["dialogue_state"] = AdvMain.State.ToString(),
		["wait"] = WaitTimer.IsActive(),
		["animation_wait"] = AnimatorMgr.WaitAnimation(),
		["ui"] = UiMgr.UiQueue.Count > 0 ? UiMgr.UiQueue.Peek().Name.ToString() : "",
	};

	public bool VerifyPortSaveRoundTrip()
	{
		const int slot = 9000;
		string path = SavPath + "sav9000.sav";
		if (FileAccess.FileExists(path)) throw new System.IO.IOException("Reserved diagnostic save already exists: " + path);
		string script = Script.ScriptName;
		uint position = Script.ScriptPos;
		string text = AdvMain.TextLabel.Text;
		int original = Script.GloInts[25];
		try
		{
			Script.GloInts[25] = 12345;
			GameSav.SaveData(slot);
			Script.GloInts[25] = 0;
			GameSav.LoadData(slot);
			return Script.ScriptName == script && Script.ScriptPos == position
				&& AdvMain.TextLabel.Text == text && Script.GloInts[25] == 12345;
		}
		finally
		{
			Script.GloInts[25] = original;
			DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
		}
	}
#endif
	// Called every frame. 'delta' is the elapsed time since the previous frame.
	public void InputKeyHandling()
	{
		if (_dialogueTouch.Active && !CanUseDialogueTouch()) ResetDialogueTouch();
		if (UiMgr.UiQueue.Peek() != UiMgr.AdvMain && UiMgr.UiQueue.Peek() != UiMgr.UICalender)
		{
			if (UiMgr.UiQueue.Peek() is Wa2RemotePauseMenu) StopSkipForMenu();
			else StopSkip();
			_macSkip?.Hold(Input.IsActionPressed("Skip"), HasReadMessage, allowStart: false);
			// A menu took over mid-press; its release may never reach the game.
			IsPressed = false;
			PressedTime = 0.0;
			return;
		}
		// GD.Print("pressed:",AdvMain.IsPressed);
		if (IsPressed)
		{
			PressedTime += GetProcessDeltaTime();
		}
		bool longPressSkip = Prefs.GetConfig("checkskip") == 1 && PressedTime >= 0.6f;
		Skipping = Input.IsActionPressed("Skip") || longPressSkip;
		if (_macSkip != null)
		{
			bool allowStart = !AdvMain.SelectMessageContainer.Visible && !VideoPlayer.IsPlaying;
			if (_macSkip.Hold(Skipping, CanSkipCurrentText, allowStart, allowUnread: Skipping && AllowUnreadSkip))
				StopAutoMode();
			if (!allowStart) Skipping = false;
		}
	}
	public override void _Process(double delta)
	{
		if (IsReferenceSeeking)
		{
			ProcessReferenceSeek();
			return;
		}
		if (ReferenceSeekError.Length != 0) return;
		if (_holdReferenceLine && (AutoMode || CanSkip())) _holdReferenceLine = false;
		UpdateSakuraWeatherAnimation(delta);
		if (State == GameState.NONE)
		{
			if (OS.GetName() == "Android")
			{
				if (OS.GetGrantedPermissions().Contains("android.permission.MANAGE_EXTERNAL_STORAGE") || (OS.GetGrantedPermissions().Contains("android.permission.READ_EXTERNAL_STORAGE") && OS.GetGrantedPermissions().Contains("android.permission.WRITE_EXTERNAL_STORAGE")))
				{
					InitGame();
				}
			}
			else
			{
				InitGame();
			}

		}
		else if (State == GameState.LOGO)
		{
			if (!WaitTimer.IsActive())
			{
				PlayMovie("mv00");
			}
		}
		else if (State == GameState.OP)
		{
			if (!WaitTimer.IsActive())
			{
				if (ReadSysFlag(220) == 1)
				{
					PlayMovie("mv20");
				}
				else if (ReadSysFlag(210) == 1)
				{
					PlayMovie("mv10");
				}
				else if (ReadSysFlag(202) == 1)
				{
					PlayMovie("mv02");
				}
				else
				{
					UiMgr.OpenTitleMenu();
				}

			}
		}
		else if (State == GameState.GAME)
		{

			InputKeyHandling();
			UpdateTimer(delta);
			UpdateFrame(delta);
			CheckScript(delta);
		}
	}
	public void CheckScript(double delta)
	{
		ScriptDelta += delta;
		if (ScriptDelta >= ScriptFrameTime)
		{
			ScriptDelta -= ScriptFrameTime;

		}
		else
		{
			return;
		}
		if (!AutoTimer.IsActive() && !WaitTimer.IsActive() && !CanSkip() && !AdvMain.SelectMessageContainer.Visible
			&& (AdvMain.State is Wa2AdvMain.AdvState.END or Wa2AdvMain.AdvState.FADE_OUT
				|| (DemoMode && !AwaitingUnreadSkipConfirmation && !_holdReferenceLine && AdvMain.State == Wa2AdvMain.AdvState.WAIT_CLICK))
			&& UiMgr.UiQueue.Peek() == UiMgr.AdvMain)
		{

			bool flag = !AnimatorMgr.WaitAnimation();
			if (flag)
			{
				ScriptParse();
			}
		}
	}
	public bool CanSkip()
	{
		if (IsReferenceSeeking) return true;
		if (SkipDisable || !(SkipMode || Skipping)) return false;
		if (_macSkip != null) return _macSkip.Running && !AdvMain.SelectMessageContainer.Visible;
		return HasReadMessage || Prefs.GetConfig("msg_cut_optin") == 1;
	}
	public void AutoModeStart()
	{

		float autoTime = DemoMode ? 137 * FrameTime : Prefs.GetConfig("auto_max") * FrameTime;
		if (SoundMgr.GetVoiceRemainingTime(0) > 0)
		{
			AutoTimer.Start(SoundMgr.GetVoiceRemainingTime(0) + autoTime);
		}
		else
		{
			AutoTimer.Start(autoTime);
		}
	}
	public void UpdateFrame(double delta)
	{
		FrameDelta += delta;
		if (CanSkip())
		{
			ClickAdv();
		}
		if (FrameDelta >= FrameTime)
		{
			FrameDelta -= FrameTime;
		}
		else
		{
			return;
		}
		AdvMain.Update();
		if (AdvMain.State == Wa2AdvMain.AdvState.WAIT_CLICK && !AutoTimer.IsActive())
		{
			if (CanAdvanceAutomatically)
			{
				AutoModeStart();
			}
		}
	}
	public void UpdateTimer(double delta)
	{
		// GD.Print(EndTime - StartTime);

		if (WaitTimer.IsActive())
		{
			if (!WaitTimer.IsDone())
			{
				WaitTimer.Update((float)delta);
			}
			if (WaitTimer.IsDone())
			{
				WaitTimer.DeActive();
				ScriptParse();
			}
		}

		if (AutoTimer.IsActive() && UiMgr.UiQueue.Peek() == UiMgr.AdvMain && AdvMain.Visible)
		{
			if (!AutoTimer.IsDone() && CanAdvanceAutomatically)
			{
				AutoTimer.Update((float)delta);
			}
			else
			{
				AutoTimer.DeActive();
				if (CanAdvanceAutomatically)
				{
					ClickAdv();
				}
			}
		}
		// UpdateAnimators((float)delta);
	}
	internal bool CanUseDialogueTouch() => State == GameState.GAME && AdvMain.IsVisibleInTree()
		&& UiMgr.UiQueue.Count > 0 && UiMgr.UiQueue.Peek() == AdvMain
		&& !VideoPlayer.IsPlaying && !DemoMode && !AdvMain.SelectMessageContainer.Visible
		&& AdvMain.State is Wa2AdvMain.AdvState.WAIT_CLICK or Wa2AdvMain.AdvState.PARSE_TEXT;

	private bool InDialogueCanvas(Vector2 position)
	{
		// GUI dispatch lets buttons handle their own touches before they reach us.
		return AdvMain.GetGlobalRect().HasPoint(GetGlobalTransform() * position);
	}

	private void ResetDialogueTouch()
	{
		_dialogueTouch.Reset();
		_dialogueMousePress = false;
		IsPressed = false;
		PressedTime = 0;
	}

	public override void _Input(InputEvent input)
	{
		if (!_dialogueTouch.Active) return;
		if (!CanUseDialogueTouch()) ResetDialogueTouch();
		else if (input is InputEventScreenTouch { Pressed: true, Index: not 0 })
		{
			// Another finger may land on a button, so cancel before GUI dispatch.
			_dialogueTouch.Cancel();
			IsPressed = false;
			PressedTime = 0;
		}
	}

	private bool HandleDialogueTouch(InputEvent input)
	{
		// Godot sends the emulated mouse press before the corresponding touch.
		// Defer it across the game canvas so an eventual swipe cannot advance text.
		if (input is InputEventMouseButton { Device: -1, ButtonIndex: MouseButton.Left } mouse)
		{
			bool inDialogue = CanUseDialogueTouch() && InDialogueCanvas(mouse.Position);
			if (mouse.Pressed) _dialogueMousePress = inDialogue;
			return _dialogueTouch.Active || inDialogue;
		}
		if (input is InputEventScreenTouch { Index: 0 } touch)
		{
			if (touch.Pressed && CanUseDialogueTouch() && InDialogueCanvas(touch.Position))
			{
				// A button may have just closed an overlay on the emulated press.
				// Its following touch must not become a new dialogue tap underneath.
				if (Input.EmulateMouseFromTouch && !_dialogueMousePress) return true;
				_dialogueMousePress = false;
				_dialogueTouch.Begin(touch.Position.X, touch.Position.Y);
				_touchStoppedSkip = SkipMode;
				if (SkipMode) StopSkip();
				IsPressed = true;
				PressedTime = 0;
				return true;
			}
			if (!touch.Pressed && _dialogueTouch.Active)
			{
				if (touch.Canceled || !CanUseDialogueTouch() || _touchStoppedSkip
					|| (Prefs.GetConfig("checkskip") == 1 && PressedTime >= 0.6)) _dialogueTouch.Cancel();
				bool open = !touch.Canceled && CanUseDialogueTouch() && _dialogueTouch.Move(touch.Position.X, touch.Position.Y);
				bool tap = _dialogueTouch.End(touch.Position.X, touch.Position.Y);
				ResetDialogueTouch();
				if (open) OpenDialogueBacklog();
				else if (tap)
				{
					IsClick = true;
					ClickAdv(true);
				}
				return true;
			}
		}
		if (input is InputEventScreenDrag { Index: 0 } drag && _dialogueTouch.Active)
		{
			bool open = _dialogueTouch.Move(drag.Position.X, drag.Position.Y);
			if (_dialogueTouch.Moved)
			{
				IsPressed = false;
				PressedTime = 0;
			}
			if (open && CanUseDialogueTouch()) OpenDialogueBacklog();
			return true;
		}
		return false;
	}

	internal void OpenDialogueBacklog()
	{
		ResetDialogueTouch();
		StopSkip();
		StopAutoMode();
		AdvMain.OnBackLogButtonDown();
	}

	public override void _GuiInput(InputEvent @event)
	{
		switch (State)
		{
			case GameState.TITLE:
				break;
			case GameState.LOGO:
			case GameState.OP:
				if (@event is InputEventMouseButton && (@event as InputEventMouseButton).ButtonIndex == MouseButton.Left && @event.IsPressed())
				{
					if (VideoPlayer.IsPlaying && VideoPlayer.CurrentFrame > 0)
					{
						HideVideo();
						// WaitTimer.DeActive();
						if (GameState.LOGO == State)
						{
							State = GameState.OP;
						}
						else if (GameState.OP == State)
						{
							UiMgr.OpenTitleMenu();
						}
					}
				}
				break;
			case GameState.GAME:
				if (HandleDialogueTouch(@event))
				{
					IsClick = false;
					break;
				}
				// Only the touch itself changes the long-press state; the emulated
				// mouse events and small finger drags that accompany it must not
				// reset the timer, or long-press skip never reaches its threshold.
				if (@event is InputEventScreenTouch touch && touch.Index == 0)
				{
					IsPressed = touch.Pressed;
					if (!IsPressed)
					{
						PressedTime = 0.0;
					}
				}
				if (@event is InputEventMouseButton && (@event as InputEventMouseButton).ButtonIndex == MouseButton.Left && @event.IsPressed())
				{
					bool flag = true;
					IsClick = true;
					if (SkipMode && AdvMain.Visible)
					{
						StopSkip();
						flag = false;
					}
					if (!AdvMain.Visible && !VideoPlayer.IsPlaying && UiMgr.UiQueue.Peek() == UiMgr.AdvMain && AdvMain.State == Wa2AdvMain.AdvState.HIDE)
					{
						AdvMain.Show();
						AdvMain.State = Wa2AdvMain.AdvState.WAIT_CLICK;
						flag = false;
					}
					if (flag)
					{
						ClickAdv(true);
					}
				}
				else
				{
					IsClick = false;
				}
				break;
		}
	}
	public void StopAutoMode()
	{

		AutoMode = false;
		AutoTimer.DeActive();

	}
	public async void PlayMovie(string name)
	{
		if (_movieLoading)
		{
			if (_movieLoadingName == name)
			{
				return;
			}

			_movieRequestId++;
			_movieLoading = false;
			_movieLoadingName = "";
		}

		string videoPath = Wa2GameData.Current?.Resolve(GetVideoPath(name)) ?? Wa2Resource.ResPath + GetVideoPath(name);
		if (!FileAccess.FileExists(videoPath))
		{
			OnVideoFinished();
		}
		else
		{
			_movieLoading = true;
			_movieLoadingName = name;
			int requestId = ++_movieRequestId;
			VideoPlayer.SetVideoPath(videoPath);
			await ToSignal(VideoPlayer, VideoPlayback.SignalName.VideoLoaded);
			if (requestId != _movieRequestId || !_movieLoading || _movieLoadingName != name)
			{
				return;
			}
			if (!VideoPlayer.IsOpen())
			{
				_movieLoading = false;
				_movieLoadingName = "";
				OnVideoFinished();
				return;
			}

			_movieLoading = false;
			_movieLoadingName = "";
			WaitTimer.Start((float)VideoPlayer.GetVideoLength());
			VideoPlayer.Play();
			VideoPlayer.Show();
		}

	}
	// public void Load
	public void RenderImage(int id, int efc, bool updateChar, int type, int frame, int offset, int x, int y, float scaleX, float ScaleY)
	{
		// BgType = type;
		BgInfo.Type = type;
		AnimatorMgr.FinishAll(true);
		Texture2D NextTexture;
		Texture2D CeacheTexture = ImageTexture.CreateFromImage(Viewport.GetTexture().GetImage());
		Wa2Image targetTexture;
		if (updateChar)
		{
			targetTexture = BgTexture;
			// UpdateWeatherIndex();
		}
		else
		{
			targetTexture = MaskTexture;
		}
		if (id >= 0)
		{
			if (type == 1)
			{
				BgInfo.Path = string.Format("v{0:D6}.tga", id);
				SetCgFlag(id, 1);
			}
			else if (type == 2)
			{
				BgInfo.Path = string.Format("h{0:D6}.tga", id);
			}
			else
			{
				BgInfo.Path = string.Format("B{0:D4}{1:D1}{2:D1}.tga", id / 10, id % 10, TimeMode);
			}
			NextTexture = Wa2Resource.GetTgaImage(BgInfo.Path);
		}
		else
		{
			NextTexture = BgTexture.GetCurTexture();

		}
		if (efc >= 128)
		{
			targetTexture.SetMaskTexture(Wa2Resource.GetMaskImage(efc & 0x7f));
		}
		else
		{
			targetTexture.SetMaskTexture(null);
		}
		BgInfo.Offset = new Vector2(x - offset, y);
		BgInfo.Scale = new Vector2(scaleX, ScaleY);
		targetTexture.SetNextTexture(NextTexture);

		if (!updateChar)
		{
			// MaskTexture.SetCurTexture(CeacheTexture);
			MaskTexture.SetCurOffset(Vector2.Zero);
			MaskTexture.SetCurScale(Vector2.One);
			MaskTexture.SetNextOffset(BgInfo.Offset);
			MaskTexture.SetNextScale(BgInfo.Scale);
			AnimatorMgr.AddMaskFeadAnimation(MaskTexture, BgTexture, BgInfo, frame * FrameTime);
		}
		else
		{
			AnimatorMgr.AddBgFeadAnimation(BgTexture, frame * FrameTime, BgInfo.Offset, BgInfo.Scale);
		}
		if (updateChar)
		{
			UpdateChar(frame * FrameTime);
		}
		else
		{
			ClearChar(frame * FrameTime);
		}

	}
	public bool ClearChar(float time)
	{
		for (int i = 0; i < Chars.Length; i++)
		{
			if (Chars[i].GetCurTexture() == null)
			{
				continue;
			}
			AnimatorMgr.AddCharFeadAnimation(Chars[i], null, time);
		}
		CharItems.Clear();
		return false;
	}
	public void SetScriptIdx(string name)
	{
		if (_readScriptSlots != null)
		{
			// A load restores CurMessageIdx before resolving the script. Do
			// not reset it to line zero or inherit a caller's read bitmap.
			ScriptIdx = _readScriptSlots.GetValueOrDefault(name, -1);
			return;
		}
		int idx = Array.IndexOf(Wa2Def.ScriptList, name.ToLower());
		if (idx >= 0)
		{
			if (idx != ScriptIdx)
			{
				if (idx == 29 || idx == 30 || idx == 31)
				{
					SetReadMessage(CurMessageIdx);
				}
				else
				{
					CurMessageIdx = 0;
					ScriptIdx = idx;
				}
			}
			HasReadMessage = GetReadMessage(CurMessageIdx);
		}
	}
	public void OpenErrorMessage(string message)
	{
		ErrorMessage.Open(message);
	}
	public void InitEffect(int flag, int spdX, int spdY, int a4, int count, int a6, int a7)
	{
		byte type = (byte)flag;
		bool count_80 = (flag & 0x100) != 0;
		int mask = flag & 0xe00;
		switch (type)
		{
			case 0:
				break;
			case 1:
				break;
			case 2:
			case 3:
			case 4:
			case 5:
			case 6:
				break;
			default:
				break;
		}
	}
	public void SetWeather(int flag, int speedX, int speedY, int thrbulence, int count, int flag2, int index)
	{
		ClearExtraWeatherParticles();
		SakuraWeatherTextures.Clear();
		SakuraWeatherAnimationTime = 0.0;
		SakuraWeatherFrame = -1;
		WeatherParticles.Amount = 1;
		WeatherParticles.Material = null;
		WeatherInfo = new();
		WeatherInfo.Flag = flag;
		WeatherInfo.SpeedX = speedX;
		WeatherInfo.SpeedY = speedY;
		WeatherInfo.Thrbulence = thrbulence;
		WeatherInfo.Count = count;
		WeatherInfo.Flag2 = flag2;
		WeatherParticles.Visible = true;
		WeatherParticles.Emitting = true;
		WeatherParticles.Amount = count;
		ShaderMaterial shaderMaterial = new ShaderMaterial();
		WeatherParticles.ProcessMaterial = shaderMaterial;
		WeatherParticles.Lifetime = 20f;
		if ((flag & 0x100) != 0)
		{
			WeatherParticles.Explosiveness = 0.8f;
		}
		else
		{
			WeatherParticles.Explosiveness = 0.0f;
		}
		switch ((byte)flag)
		{
			case 0:
				Rain.Show();
				Rain.Play();
				break;
			case 1:
				{
					SetupWeatherMode1Layer(WeatherParticles, "res://assets/grp/sakura1_2.png", 0, Math.Max(1, count / 20), speedX, speedY, flag);
					int remaining = Math.Max(0, count - WeatherParticles.Amount);
					GpuParticles2D layer2 = CreateExtraWeatherParticleLayer();
					SetupWeatherMode1Layer(layer2, "res://assets/grp/sakura2.png", 1, remaining / 2, speedX, speedY, flag);
					GpuParticles2D layer3 = CreateExtraWeatherParticleLayer();
					SetupWeatherMode1Layer(layer3, "res://assets/grp/sakura3.png", 2, remaining - remaining / 2, speedX, speedY, flag);
					SetWeatherIndex(index);
					UpdateSakuraWeatherAnimation(0.0);
					break;
				}
			case 3:
				{
					int largeCount = Math.Max(1, count / 32);
					SetupSnowWeatherLayer(WeatherParticles, "res://shader/weather_mode3.gdshader", Math.Max(1, count - largeCount), speedX, speedY, flag & 0xe00, 0, SnowLargeLayerModeExcludeLarge);
					GpuParticles2D largeLayer = CreateExtraWeatherParticleLayer();
					SetupSnowWeatherLayer(largeLayer, "res://shader/weather_mode3.gdshader", largeCount, speedX, speedY, flag & 0xe00, 0, SnowLargeLayerModeOnlyLarge);
					SetWeatherIndex(index);
					break;
				}
			case 4:
				{
					AtlasTexture texture = new AtlasTexture();
					texture.Atlas = GD.Load<Texture2D>("res://assets/grp/weather.png");
					texture.Region = new Rect2(0, 32, 32, 32);
					WeatherParticles.Texture = texture;
					shaderMaterial.Shader = GD.Load<Shader>("res://shader/weather_mode4.gdshader");
					shaderMaterial.SetShaderParameter("speed_x", speedX);
					shaderMaterial.SetShaderParameter("speed_y", speedY);
					shaderMaterial.SetShaderParameter("mask", flag & 0xe00);
					SetWeatherIndex(index);
					break;
				}
			case 6:
				{
					int largeCount = Math.Max(1, count / 4);
					SetupSnowWeatherLayer(WeatherParticles, "res://shader/weather_mode6.gdshader", Math.Max(1, count - largeCount), speedX, speedY, flag & 0xe00, thrbulence, SnowLargeLayerModeExcludeLarge);
					GpuParticles2D largeLayer = CreateExtraWeatherParticleLayer();
					SetupSnowWeatherLayer(largeLayer, "res://shader/weather_mode6.gdshader", largeCount, speedX, speedY, flag & 0xe00, thrbulence, SnowLargeLayerModeOnlyLarge);
					SetWeatherIndex(index);
					break;
				}
		}

	}
	public void SetWeatherIndex(int index)
	{
		WeatherInfo.Index = index;
		if (index == 0)
		{
			WeatherInfo.Index = 0;
			ApplyWeatherParticleZIndex(0);
		}
		else if (index == 1)
		{
			WeatherInfo.Index = 1999;
			ApplyWeatherParticleZIndex(99);
		}
		else if (index == 2)
		{
			ApplyWeatherParticleZIndex(999);
		}
	}
	private void ApplyWeatherParticleZIndex(int zIndex)
	{
		if (WeatherInfo != null && ((byte)WeatherInfo.Flag) == 1 && ExtraWeatherParticles.Count == 2)
		{
			int charZIndex = CharGroup is CanvasItem charCanvasItem ? charCanvasItem.ZIndex : 1;
			int frontZIndex = Math.Max(zIndex, charZIndex + 1);
			int backZIndex = Math.Min(zIndex, charZIndex - 1);
			WeatherParticles.ZIndex = frontZIndex;
			ExtraWeatherParticles[0].ZIndex = frontZIndex;
			ExtraWeatherParticles[1].ZIndex = backZIndex;
			return;
		}
		if (WeatherInfo != null && (((byte)WeatherInfo.Flag) == 3 || ((byte)WeatherInfo.Flag) == 6) && ExtraWeatherParticles.Count == 1)
		{
			int charZIndex = CharGroup is CanvasItem charCanvasItem ? charCanvasItem.ZIndex : 1;
			WeatherParticles.ZIndex = Math.Min(zIndex, charZIndex - 1);
			ExtraWeatherParticles[0].ZIndex = Math.Max(zIndex, charZIndex + 1);
			return;
		}

		WeatherParticles.ZIndex = zIndex;
		foreach (GpuParticles2D particleLayer in ExtraWeatherParticles)
		{
			particleLayer.ZIndex = zIndex;
		}
	}
	private GpuParticles2D CreateExtraWeatherParticleLayer()
	{
		GpuParticles2D particleLayer = new()
		{
			Name = "WeatherParticlesExtra",
			Position = WeatherParticles.Position,
			ZIndex = WeatherParticles.ZIndex,
			Lifetime = WeatherParticles.Lifetime,
			Explosiveness = WeatherParticles.Explosiveness,
			Visible = WeatherParticles.Visible,
			Emitting = WeatherParticles.Emitting
		};
		WeatherParticles.GetParent().AddChild(particleLayer);
		ExtraWeatherParticles.Add(particleLayer);
		return particleLayer;
	}
	private void SetupSnowWeatherLayer(GpuParticles2D particleLayer, string shaderPath, int amount, int speedX, int speedY, int mask, int thrbulence, int largeLayerMode)
	{
		AtlasTexture texture = new()
		{
			Atlas = GD.Load<Texture2D>("res://assets/grp/weather.png"),
			Region = new Rect2(0, 32, 32, 32)
		};
		ShaderMaterial material = new()
		{
			Shader = GD.Load<Shader>(shaderPath)
		};
		// Snow shaders advance one 60 Hz simulation tick per process call.
		// Use the same clock for both depth layers; shader VELOCITY supplies
		// sub-frame motion without integrating the trajectory twice.
		particleLayer.FixedFps = 60;
		particleLayer.Interpolate = true;
		particleLayer.FractDelta = false;
		particleLayer.Texture = texture;
		particleLayer.Material = null;
		particleLayer.ProcessMaterial = material;
		particleLayer.Amount = Math.Max(1, amount);
		particleLayer.Lifetime = WeatherParticles.Lifetime;
		particleLayer.Explosiveness = WeatherParticles.Explosiveness;
		particleLayer.Visible = true;
		particleLayer.Emitting = true;
		material.SetShaderParameter("speed_x", speedX);
		material.SetShaderParameter("speed_y", speedY);
		material.SetShaderParameter("mask", mask);
		material.SetShaderParameter("large_layer_mode", largeLayerMode);
		if (thrbulence != 0)
		{
			material.SetShaderParameter("thrbulence", thrbulence);
		}
	}
	private Rect2 GetSakuraParticleRegion(Texture2D atlas, int frame)
	{
		float cellWidth = atlas.GetWidth() / (float)SakuraParticleColumns;
		float cellHeight = atlas.GetHeight() / (float)SakuraParticleRows;
		int column = frame % SakuraParticleColumns;
		int row = frame / SakuraParticleColumns;
		return new Rect2(column * cellWidth, row * cellHeight, cellWidth, cellHeight);
	}
	private void UpdateSakuraWeatherAnimation(double delta)
	{
		if (WeatherInfo == null || ((byte)WeatherInfo.Flag) != 1 || SakuraWeatherTextures.Count == 0)
		{
			return;
		}

		SakuraWeatherAnimationTime += delta;
		int frame = (int)Math.Floor(SakuraWeatherAnimationTime * SakuraParticleFrameRate) % SakuraParticleFrameCount;
		if (frame == SakuraWeatherFrame)
		{
			return;
		}

		SakuraWeatherFrame = frame;
		foreach (AtlasTexture texture in SakuraWeatherTextures)
		{
			if (texture?.Atlas == null)
			{
				continue;
			}
			texture.Region = GetSakuraParticleRegion(texture.Atlas, frame);
		}
	}
	private void SetupWeatherMode1Layer(GpuParticles2D particleLayer, string texturePath, int particleType, int amount, int speedX, int speedY, int flag)
	{
		Texture2D atlas = GD.Load<Texture2D>(texturePath);
		AtlasTexture texture = new()
		{
			Atlas = atlas,
			Region = GetSakuraParticleRegion(atlas, 0)
		};
		ShaderMaterial material = new()
		{
			Shader = GD.Load<Shader>("res://shader/weather_mode1.gdshader")
		};
		amount = Math.Max(1, amount);
		particleLayer.Texture = texture;
		particleLayer.Material = null;
		particleLayer.ProcessMaterial = material;
		particleLayer.Amount = amount;
		particleLayer.Lifetime = WeatherParticles.Lifetime;
		particleLayer.Explosiveness = WeatherParticles.Explosiveness;
		particleLayer.Visible = true;
		particleLayer.Emitting = true;
		material.SetShaderParameter("speed_x", speedX);
		material.SetShaderParameter("speed_y", speedY);
		material.SetShaderParameter("forced_type", particleType);
		material.SetShaderParameter("initial_fill_count", (flag & 0x100) != 0 ? 4 * amount / 5 : 0);
		material.SetShaderParameter("texture_scale", SakuraParticleTextureScale);
		SakuraWeatherTextures.Add(texture);
	}
	private void ClearExtraWeatherParticles()
	{
		foreach (GpuParticles2D particleLayer in ExtraWeatherParticles)
		{
			if (IsInstanceValid(particleLayer))
			{
				particleLayer.QueueFree();
			}
		}
		ExtraWeatherParticles.Clear();
		SakuraWeatherTextures.Clear();
	}
	public void ResetWeather()
	{
		ClearExtraWeatherParticles();
		SakuraWeatherAnimationTime = 0.0;
		SakuraWeatherFrame = -1;
		Rain.Hide();
		Rain.Stop();
		WeatherInfo = null;
		WeatherParticles.Amount = 1;
		WeatherParticles.Visible = false;
		WeatherParticles.Emitting = false;
		WeatherParticles.Material = null;
		WeatherParticles.ProcessMaterial = null;

	}
	public void UpdateWeatherIndex()
	{
		if (WeatherInfo == null)
		{
			return;
		}
		if ((byte)WeatherInfo.Flag == 0)
		{
			ResetWeather();
		}
		else if (WeatherInfo.Index == 2)
		{
			SetWeatherIndex(0);
		}
		else
		{
			ResetWeather();
		}
	}
	public void SetWeatherSpeedX(int val)
	{
		WeatherInfo.SpeedX = val;
		if (WeatherParticles.ProcessMaterial != null && WeatherParticles.ProcessMaterial is ShaderMaterial)
		{
			(WeatherParticles.ProcessMaterial as ShaderMaterial).SetShaderParameter("speed_x", val);
		}
		foreach (GpuParticles2D particleLayer in ExtraWeatherParticles)
		{
			if (particleLayer.ProcessMaterial is ShaderMaterial material)
			{
				material.SetShaderParameter("speed_x", val);
			}
		}

	}
	public void SetWeatherSpeedY(int val)
	{
		WeatherInfo.SpeedY = val;
		if (WeatherParticles.ProcessMaterial != null && WeatherParticles.ProcessMaterial is ShaderMaterial)
		{
			(WeatherParticles.ProcessMaterial as ShaderMaterial).SetShaderParameter("speed_y", val);
		}
		foreach (GpuParticles2D particleLayer in ExtraWeatherParticles)
		{
			if (particleLayer.ProcessMaterial is ShaderMaterial material)
			{
				material.SetShaderParameter("speed_y", val);
			}
		}

	}
	public void SetWeatherCount(int val)
	{
		WeatherInfo.Count = val;
		if (((byte)WeatherInfo.Flag) == 1 && ExtraWeatherParticles.Count == 2)
		{
			int largeCount = Math.Max(1, val / 20);
			int remaining = Math.Max(0, val - largeCount);
			WeatherParticles.Amount = largeCount;
			ExtraWeatherParticles[0].Amount = Math.Max(1, remaining / 2);
			ExtraWeatherParticles[1].Amount = Math.Max(1, remaining - remaining / 2);
		}
		else if (((byte)WeatherInfo.Flag) == 3 && ExtraWeatherParticles.Count == 1)
		{
			int largeCount = Math.Max(1, val / 32);
			WeatherParticles.Amount = Math.Max(1, val - largeCount);
			ExtraWeatherParticles[0].Amount = largeCount;
		}
		else if (((byte)WeatherInfo.Flag) == 6 && ExtraWeatherParticles.Count == 1)
		{
			int largeCount = Math.Max(1, val / 4);
			WeatherParticles.Amount = Math.Max(1, val - largeCount);
			ExtraWeatherParticles[0].Amount = largeCount;
		}
		else
		{
			WeatherParticles.Amount = val;
		}
	}
}
