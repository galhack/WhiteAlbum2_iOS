using Godot;
using System;
using System.Collections.Generic;
[GlobalClass]
public partial class Wa2SoundMgr : Node
{
	const int MAX_SE_CHANNELS = 10;
	const int MAX_VOICE_CHANNELS = 10;
	private Wa2BgmAudio _bgmAudio = new();
	private AudioStreamPlayer _sysSeAudio = new();
	private Wa2VoiceAudio[] _voiceAudios;
	private (VoiceInfo Clip, bool Loop)? _skippedVoice;
	public Wa2SeAudio[] SeAudios { private set; get; }
	private Wa2EngineMain _engine;
	public int BgmId { private set; get; }
	public Wa2Audio GetVoicePlayer(int idx)
	{
		return _voiceAudios[idx];
	}
	public void Init(Wa2EngineMain e)
	{
		_engine = e;
	}
	public void SetVoiceVolume(int idx, int volume, int frame)
	{
		_voiceAudios[idx].SetVolume(volume, frame * _engine.FrameTime);

	}
	public void StopVoice(int idx, float time = 0.0f)
	{
		if (idx == 0) _skippedVoice = null;
		bool isCharVoice = Array.IndexOf(Wa2Def.EroChar, _voiceAudios[idx].Chr) >= 0;
		if (isCharVoice)
		{
			for (int i = 0; i < MAX_VOICE_CHANNELS; i++)
			{
				if (i != idx && _voiceAudios[i].Chr == _voiceAudios[idx].Chr && _voiceAudios[i].Stream != null)
				{
					_voiceAudios[i].Playing = true;
				}
			}
		}
		_voiceAudios[idx].StopStream(time);
		_voiceAudios[idx].Chr = -1;

	}
	public void StopAll()
	{
		for (int i = 0; i < MAX_VOICE_CHANNELS; i++)
		{
			StopVoice(i, 0);

		}
		StopBgm();
		for (int i = 0; i < MAX_SE_CHANNELS; i++)
		{
			SeAudios[i].StopSound(0);
		}
	}
	public float GetVoiceRemainingTime(int idx)
	{
		Wa2Audio audio = _voiceAudios[idx];
		if (audio.Stream == null)
		{
			return 0;
		}
		return (float)audio.Stream.GetLength() - audio.GetPlaybackPosition();
	}
	public void SetSeVolume(int channel, int volume, float time)
	{
		if (channel >= MAX_SE_CHANNELS)
		{
			return;
		}
		SeAudios[channel].SetVolume(volume, time);
	}
	public void PlayVoiceMessage(int idx)
	{
		Wa2VoiceAudio audio = _voiceAudios[0];
		audio.PlaySound(Wa2Resource.GetOggStream(string.Format("9500_000{0:D1}_{1:D2}.ogg", idx, idx + 1)), false, 255);
		_engine.SubtitleMgr.ListenVoice(9500, idx, audio);

	}
	public void PlayVoice(int label, int id, int chr, int volume = 256, bool loop = false, int channel = 0, bool remember = true)
	{
		bool isCharVoice = Array.IndexOf(Wa2Def.EroChar, chr) >= 0;
		Wa2VoiceAudio audio = _voiceAudios[channel];
		audio.Chr = chr;
		if (isCharVoice)
		{
			for (int i = 0; i < MAX_VOICE_CHANNELS; i++)
			{
				if (i != channel && _voiceAudios[i].Chr == chr && _voiceAudios[i].Stream != null)
				{
					_voiceAudios[i].Playing = false;
				}
				if (i != channel && _voiceAudios[i].Chr != chr && _voiceAudios[i].Stream != null && _voiceAudios[i].Playing == false)
				{
					_voiceAudios[i].Playing = true;
				}

			}
		}

		if (label == -1)
		{
			label = _engine.Label;
		}
		GD.Print("chr:", channel);
		// A replay must not append its clips to the dialogue currently on screen.
		if (channel == 0) _skippedVoice = null;
		if (channel == 0 && remember)
		{
			_engine.VoiceInfos.Add(new()
			{
				Id = id,
				Chr = chr,
				Label = label,
				Volume = volume
			});
		}
		if (_engine.Prefs.CanPlayCharVoice(chr) || channel != 0)
		{
			if (!_engine.CanSkip() || (_engine.DemoMode && !_engine.IsReferenceSeeking) || channel != 0)
			{
				if (_engine.EroMode && Array.IndexOf(Wa2Def.EroChar, chr) < 0 && _engine.Prefs.GetConfig("ero_voice") == 1)
				{
					return;
				}
				audio.PlaySound(Wa2Resource.GetVoiceStream(label, id, chr), false, volume);
				(audio.Stream as AudioStreamOggVorbis).Loop = loop;
				_engine.SubtitleMgr.ListenVoice(label, id, audio);
			}
			else if (remember && _engine.SkippingReadText)
			{
				// The voice command precedes the message and its read flag.
				_skippedVoice = (_engine.VoiceInfos[^1], loop);
			}
		}
	}

	internal void ResolveSkippedVoice(bool stoppedAtUnread)
	{
		if (_skippedVoice is not { } voice) return;
		_skippedVoice = null;
		var clip = voice.Clip;
		if (stoppedAtUnread && _engine.VoiceInfos.Contains(clip))
			PlayVoice(clip.Label, clip.Id, clip.Chr, clip.Volume, voice.Loop, remember: false);
	}

	public void PlayBgm(int id, bool loopFlag = true, int volume = 255)
	{
		if (_engine.IsReferenceSeeking) return;
		if (id < 0)
		{
			return;
		}
		BgmId = id;
		Wa2EngineMain.Engine.WirtSysFlag(100 + id, 1);
		// Single-file tracks use the same stream for intro and loop; only split
		// _A/_B tracks need a second archive read.
		AudioStream intro = Wa2Resource.GetBgmStream(id, false);
		bool split = !Wa2Resource.FileDic.ContainsKey(string.Format("bgm_{0:D3}.ogg", id));
		_bgmAudio.PlaySound(intro, loopFlag, 0, volume);
		_bgmAudio.SetLoopStream(split ? Wa2Resource.GetBgmStream(id, true) : intro);
	}
	public void StopBgm(float time = 0.0f)
	{
		_bgmAudio.StopStream(time);
		Wa2EngineMain.Engine.BgmInfo.Id = -1;
		BgmId = -1;
	}
	public float GetVoiceTime()
	{
		Wa2Audio audio = _voiceAudios[0];
		if (audio.Stream == null)
		{
			return 0;
		}
		return (float)audio.Stream.GetLength() - audio.GetPlaybackPosition();
	}
	public float GetSeTime(int channel)
	{
		if (SeAudios[channel].Stream == null)
		{
			return 0;
		}
		return (float)SeAudios[channel].Stream.GetLength() - SeAudios[channel].GetPlaybackPosition();
	}
	public static Wa2SoundMgr Instance => Wa2EngineMain.Engine?.SoundMgr;
	public void OnVoiceFinished(int idx)
	{
		StopVoice(idx, 0);
	}
	public override void _Ready()
	{
		_bgmAudio.Bus = "BGM";
		_sysSeAudio.Bus = "SE";
		_sysSeAudio.Stream = new AudioStreamPolyphonic();
		_bgmAudio.Name = "BgmAudio";
		_sysSeAudio.Name = "SysSeAudio";
		AddChild(_bgmAudio);
		AddChild(_sysSeAudio);
		SeAudios = new Wa2SeAudio[MAX_SE_CHANNELS];
		_voiceAudios = new Wa2VoiceAudio[MAX_VOICE_CHANNELS];
		for (int i = 0; i < MAX_SE_CHANNELS; i++)
		{
			Wa2SeAudio audio = new();
			audio.Bus = "SE";
			audio.Name = "SeAudio" + i;
			SeAudios[i] = audio;
			AddChild(audio);
		}
		for (int i = 0; i < MAX_VOICE_CHANNELS; i++)
		{
			Wa2VoiceAudio audio = new();
			audio.Bus = "VOICE";
			audio.Name = "VoiceAudio" + i;
			_voiceAudios[i] = audio;
			int idx = i;
			_voiceAudios[i].Finished += () => OnVoiceFinished(idx);
			AddChild(audio);
		}
		_sysSeAudio.Play();
	}
	public void PlaySysSe(AudioStream stream)
	{
		AudioStreamPlaybackPolyphonic playBack = (AudioStreamPlaybackPolyphonic)_sysSeAudio.GetStreamPlayback();
		if (stream != null)
		{
			playBack.PlayStream(stream);
		}
	}
	public void PlaySe(int channel, int id, bool loopFlag = false, float time = 0.0f, int volume = 255)
	{
		if (_engine.IsReferenceSeeking && !loopFlag) return;
		// GD.Print("播放音效2");
		SeAudios[channel].PlaySound(id, loopFlag, time, volume);
		_engine.SubtitleMgr.ListenSe(id, SeAudios[channel]);
	}
	// public void PlaySe(SeInfo seInfo)
	// {
	// 	PlaySe(seInfo.Channel, seInfo.Id, seInfo.Loop, seInfo.Time, seInfo.Volume);
	// }
	public void StopSe(int channel, float time = 0.0f)
	{
		if (channel >= MAX_SE_CHANNELS)
		{
			return;
		}
		SeAudios[channel].StopSound(time);
	}
	public int GetLoopSeAudioCount()
	{
		int r = 0;
		foreach (Wa2SeAudio audio in SeAudios)
		{
			if (audio.Loop && audio.Id >= 0)
			{
				r++;
			}
		}
		return r;
	}

}
