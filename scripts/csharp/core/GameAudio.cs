using Godot;
using System.Collections.Generic;
using System.Linq;

namespace ShanhaiSpiritsSurvivors;

// 同一个窗口只挂一套播放器，切菜单时保留播放位置，不依赖 autoload。
public partial class GameAudio : Node
{
    private readonly Dictionary<string, AudioStreamOggVorbis> _clips = new();
    private readonly Dictionary<string, ulong> _next = new();
    private readonly AudioStreamPlayer[] _voices = new AudioStreamPlayer[8];
    private AudioStreamPlayer _front = null!, _back = null!;
    private Tween? _fade;
    private string _track = "";
    private static readonly NodePath PathInTree = new("Score");

    public static GameAudio ConnectScene(Node owner, string track)
    {
        Window root = owner.GetTree().Root;
        var audio = root.GetNodeOrNull<GameAudio>(PathInTree);
        if (audio == null)
        {
            audio = new GameAudio { Name = "Score", ProcessMode = ProcessModeEnum.Always };
            var instance = audio;
            Callable.From(() => { root.AddChild(instance); instance.Music(track); }).CallDeferred();
        }
        else audio.Music(track);
        return audio;
    }

    public static void Cue(Node owner, string key) => owner.GetTree().Root.GetNodeOrNull<GameAudio>(PathInTree)?.PlayCue(key);

    public override void _Ready()
    {
        SettingsService.Apply();
        foreach (string id in new[] { "mist", "hearth", "siege", "tap", "hit", "hurt", "pet", "night", "dawn", "soul", "fall" })
        {
            string path = $"res://assets/audio/{id}.ogg";
            var clip = ResourceLoader.Exists(path) ? GD.Load<AudioStreamOggVorbis>(path) : AudioStreamOggVorbis.LoadFromFile(path);
            if (clip == null) { GD.PushError($"[AUDIO] {path}"); continue; }
            clip.Loop = id is "mist" or "hearth" or "siege";
            _clips[id] = clip;
        }
        _front = Player("Music"); _back = Player("Music");
        for (int i = 0; i < _voices.Length; i++) _voices[i] = Player("Effects");
        if (SmokeFlags.Has("--audio-smoke")) Callable.From(TestAudio).CallDeferred();
    }

    private AudioStreamPlayer Player(string bus)
    {
        var p = new AudioStreamPlayer { Bus = bus };
        AddChild(p);
        return p;
    }

    public void Music(string key)
    {
        if (_track == key || !_clips.TryGetValue(key, out var clip)) return;
        _fade?.Kill();
        (_front, _back) = (_back, _front);
        _track = key;
        _front.Stream = clip;
        _front.VolumeLinear = 0;
        _front.Play();
        _fade = CreateTween().SetParallel().SetPauseMode(Tween.TweenPauseMode.Process).SetIgnoreTimeScale(true);
        _fade.TweenProperty(_front, "volume_linear", .36f, 1.1);
        _fade.TweenProperty(_back, "volume_linear", 0f, .9);
        _fade.Chain().TweenCallback(Callable.From(_back.Stop));
    }

    public void PlayCue(string key)
    {
        ulong now = Time.GetTicksMsec();
        if (!_clips.TryGetValue(key, out var clip) || now < _next.GetValueOrDefault(key)) return;
        foreach (var voice in _voices)
        {
            if (voice.Playing) continue;
            _next[key] = now + (key == "hit" ? 110UL : 70UL);
            voice.Stream = clip;
            voice.VolumeDb = key switch { "hit" => -17, "tap" or "soul" => -19, _ => -11 };
            voice.Play();
            break;
        }
    }

    private async void TestAudio()
    {
        bool ok = _clips.Count == 11 && _clips.Values.All(c => c.GetLength() > .1) && _clips.Values.Count(c => c.Loop) == 3;
        foreach (string id in new[] { "mist", "hearth", "siege" })
        {
            Music(id);
            await ToSignal(GetTree().CreateTimer(1.25), SceneTreeTimer.SignalName.Timeout);
            ok &= _front.Playing && _front.Stream == _clips.GetValueOrDefault(id) && !_back.Playing && _front.VolumeLinear > .3f;
        }
        foreach (var pair in _clips) if (!pair.Value.Loop) PlayCue(pair.Key);
        ok &= _voices.All(v => v.Playing);
        foreach (var voice in _voices) voice.Stop();
        _front.Stop();
        await ToSignal(GetTree().CreateTimer(.25), SceneTreeTimer.SignalName.Timeout);
        GD.Print($"[AUDIO] clips={_clips.Count} result={(ok ? "PASS" : "FAIL")}");
        GetTree().Quit(ok ? 0 : 1);
    }
}
