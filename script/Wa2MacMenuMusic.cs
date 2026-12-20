// SPDX-License-Identifier: Apache-2.0
using Godot;
using System;
using System.IO;
using System.Text;

// Before the game is mounted the launcher reads two optional sounds directly.
// Calling Wa2SoundMgr.PlayBgm would mark a track as unlocked.
internal partial class Wa2MacMenuMusic : AudioStreamPlayer
{
    private Tween _fade;
    private AudioStreamOggVorbis _loop;
    private float _level;
    private bool _leaving;

    private const float ClickLevel = 0.18f;
    private AudioStreamPlayer _click;
    private string _clickDirectory;

    internal void AttachLauncher(Control root)
    {
        _click = BindButtons(root, root);
        // Like the game's music player, play the A segment once, then repeat B.
        Finished += () =>
        {
            if (_leaving || _loop == null) return;
            Stream = _loop;
            Play();
        };
    }

    // Only bind controls in the new Mac panels, never the game's own buttons.
    // Share one player per scene so rapid clicks cannot stack.
    internal static AudioStreamPlayer BindButtons(Control panel, Node scene)
    {
        var player = scene.GetNodeOrNull<AudioStreamPlayer>("MenuClick");
        if (player == null)
        {
            player = new AudioStreamPlayer { Name = "MenuClick", MaxPolyphony = 1 };
            scene.AddChild(player);
            if (scene is Wa2EngineMain)
            {
                player.Bus = "SE";
                player.VolumeLinear = ClickLevel;
                player.Stream = Wa2Resource.GetSeStream(9213);
            }
            if (scene is Control owner)
                owner.VisibilityChanged += () => { if (!owner.Visible) player.Stop(); };
        }
        void Click()
        {
            if (player.Stream == null || player.VolumeLinear <= 0) return;
            if (scene is Wa2EngineMain { Prefs: { } prefs })
            {
                bool Off(string key) => prefs.ConfigFile.GetValue("DEFAULT", key, 1).AsInt32() == 0;
                if (Off("all_sound") || Off("se") || Off("all_vol") || Off("se_vol")) return;
            }
            player.Play();
        }
        foreach (BaseButton button in panel.FindChildren("*", "BaseButton", true, false))
            button.ButtonDown += Click;
        return player;
    }

    internal void Configure(string directory, string profile, bool playMusic)
    {
        _click.VolumeLinear = 0;
        try
        {
            using var settings = new ConfigFile();
            string ini = "user://saves/" + profile + "/SYSTEM.ini";
            if (Godot.FileAccess.FileExists(ini) && settings.Load(ini) != Error.Ok) { ReleaseMusic(); return; }
            int Setting(string key, int fallback) =>
                Math.Clamp(settings.GetValue("DEFAULT", key, fallback).AsInt32(), 0, 256);
            // Match Wa2Prefs without changing either of the game's shared buses.
            float master = Setting("all_sound", 1) == 0 ? 0 : Setting("all_vol", 195) / 256f;
            float se = Setting("se", 1) == 0 ? 0 : Setting("se_vol", 195) / 256f;
            _click.VolumeLinear = ClickLevel * master * se;
            if (_clickDirectory != directory)
            {
                ReleaseMusic();
                _clickDirectory = directory;
                _click.Stream = null;
                byte[] wav = ReadClip(directory, "SE.PAK", "SE_9213.WAV");
                if (wav != null && wav.AsSpan().StartsWith("RIFF"u8))
                    _click.Stream = AudioStreamWav.LoadFromBuffer(wav);
            }
            float level = playMusic && Setting("bgm", 1) != 0
                ? 0.18f * master * (Setting("bgm_vol", 134) / 256f) : 0;
            if (level <= 0) { ReleaseMusic(); return; }
            if (Playing && _level == level) return;

            if (!Playing)
            {
                // POWDER SNOW PIANO ～kazusa～. The original title plays track 31.
                var intro = ReadPiano(directory, "BGM_033_A.OGG") ?? ReadPiano(directory, "BGM_033.OGG");
                if (intro == null) return;
                _loop = ReadPiano(directory, "BGM_033_B.OGG") ?? intro;
                _loop.Loop = true;
                Stream = intro;
                VolumeDb = -80;
                Play();
            }
            _level = level;
            _fade?.Kill();
            _fade = CreateTween();
            _fade.TweenProperty(this, "volume_linear", level, 1.4).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // The launcher must still work for a missing or incomplete install.
            ReleaseMusic();
        }
    }

    private static AudioStreamOggVorbis ReadPiano(string directory, string name)
    {
        byte[] data = ReadClip(directory, "BGM.PAK", name);
        return data != null && data.AsSpan().StartsWith("OggS"u8)
            ? AudioStreamOggVorbis.LoadFromBuffer(data) : null;
    }

    internal void Leave(Control home, Action next)
    {
        if (_leaving) return;
        if (!Playing && !_click.Playing) { next(); return; }
        _leaving = true;
        home.ProcessMode = ProcessModeEnum.Disabled;
        _fade?.Kill();
        _fade = CreateTween();
        _fade.TweenProperty(this, "volume_linear", 0f, 0.15);
        _fade.TweenCallback(Callable.From(() =>
        {
            _fade = null;
            ReleaseMusic();
            _click.Stop();
            home.ProcessMode = ProcessModeEnum.Inherit;
            _leaving = false;
            next();
        }));
    }

    private void ReleaseMusic()
    {
        _fade?.Kill();
        _loop = null;
        Stop();
        Stream = null;
        _fade = null;
    }

    private static byte[] ReadClip(string directory, string archive, string clip)
    {
        if (string.IsNullOrWhiteSpace(directory)) return null;
        foreach (var relative in new[] { Path.Combine("IC", archive), archive })
        {
            try
            {
                byte[] bytes = ReadEntry(Wa2GameData.Resolve(directory, relative), clip);
                if (bytes != null) return bytes;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    // Only read the requested entry. Keep the global file table and caches untouched.
    private static byte[] ReadEntry(string path, string clip)
    {
        if (!File.Exists(path)) return null;
        using var file = File.OpenRead(path);
        using var reader = new BinaryReader(file);
        if (reader.ReadUInt32() != 0x0043414C) return null;
        uint count = reader.ReadUInt32();
        long tableEnd = 8L + count * 40L;
        if (count > 4096 || tableEnd > file.Length) return null;
        for (int i = 0; i < count; i++)
        {
            byte[] name = reader.ReadBytes(32);
            for (int j = 0; j < name.Length && name[j] != 0; j++) name[j] ^= 0xff;
            uint size = reader.ReadUInt32(), offset = reader.ReadUInt32();
            if (!Encoding.ASCII.GetString(name).TrimEnd('\0').Equals(clip, StringComparison.OrdinalIgnoreCase)) continue;
            if (size < 4 || size > 8 * 1024 * 1024 || offset < tableEnd || (long)offset + size > file.Length) return null;
            file.Position = offset;
            byte[] bytes = reader.ReadBytes((int)size);
            return bytes.Length == size ? bytes : null;
        }
        return null;
    }
}
