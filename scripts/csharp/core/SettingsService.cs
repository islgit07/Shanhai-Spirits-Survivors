using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// SET-001 游戏设置：减弱动效 / 主音量 / 音效 / 音乐 / 窗口模式 / 实际分辨率 / 语言。
/// 使用 ConfigFile 持久化到 user://，无 autoload。设置逻辑不写 res://。
/// </summary>
public static class SettingsService
{
    public const string SettingsPath = "user://shanhai_settings.cfg";
    private const string Section = "audio_visual";
    private const string KeyReducedMotion = "reduced_motion";
    private const string KeyMasterVolume = "master_volume";
    private const string KeyMusicVolume = "music_volume";
    private const string KeyEffectsVolume = "effects_volume";
    private const string KeyWindowMode = "window_mode";
    private const string KeyContentScale = "content_scale";
    private const string KeyLanguage = "language";

    /// <summary>画面分辨率档位：窗口模式下同时设置窗口尺寸；全屏下设置内容分辨率。</summary>
    public static readonly Vector2I[] ResolutionOptions =
    {
        new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440),
    };
    public static readonly string[] ResolutionLabels = { "1280×720", "1600×900", "1920×1080", "2560×1440" };
    public static readonly string[] WindowModeLabels = { "窗口", "最大化", "全屏" };
    public static readonly string[] LanguageLabelsZh = { "简体中文", "English" };
    public static readonly string[] LanguageLabelsEn = { "Simplified Chinese", "English" };
    private static readonly string[] AudioBuses = { "Music", "Effects" };

    private static ConfigFile? _cache;
    private static ConfigFile Data => _cache ??= LoadOrCreate();

    private static ConfigFile LoadOrCreate()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(SettingsPath) == Error.Ok)
        {
            cfg.SetValue(Section, KeyReducedMotion, cfg.GetValue(Section, KeyReducedMotion, SystemDefaultReducedMotion()));
            cfg.SetValue(Section, KeyMasterVolume, cfg.GetValue(Section, KeyMasterVolume, 1.0f));
            cfg.SetValue(Section, KeyMusicVolume, cfg.GetValue(Section, KeyMusicVolume, 1.0f));
            cfg.SetValue(Section, KeyEffectsVolume, cfg.GetValue(Section, KeyEffectsVolume, 1.0f));
            cfg.SetValue(Section, KeyWindowMode, cfg.GetValue(Section, KeyWindowMode, 0));
            cfg.SetValue(Section, KeyContentScale, cfg.GetValue(Section, KeyContentScale, 2));
            cfg.SetValue(Section, KeyLanguage, cfg.GetValue(Section, KeyLanguage, 0));
        }
        else
        {
            cfg.SetValue(Section, KeyReducedMotion, SystemDefaultReducedMotion());
            cfg.SetValue(Section, KeyMasterVolume, 1.0f);
            cfg.SetValue(Section, KeyMusicVolume, 1.0f);
            cfg.SetValue(Section, KeyEffectsVolume, 1.0f);
            cfg.SetValue(Section, KeyWindowMode, 0);
            cfg.SetValue(Section, KeyContentScale, 2);
            cfg.SetValue(Section, KeyLanguage, 0);
        }
        return cfg;
    }

    private static bool SystemDefaultReducedMotion() => DisplayServer.AccessibilityShouldReduceAnimation() == 1;

    // ---------------------------------------------------------------- 读
    public static bool ReducedMotion => Data.GetValue(Section, KeyReducedMotion, false).AsBool();
    public static float MasterVolume => ReadVolume(KeyMasterVolume);
    public static float MusicVolume => ReadVolume(KeyMusicVolume);
    public static float EffectsVolume => ReadVolume(KeyEffectsVolume);

    private static float ReadVolume(string key)
        => Mathf.Clamp(Data.GetValue(Section, key, 1.0f).AsSingle(), 0f, 1f);

    /// <summary>窗口模式索引：0=窗口 1=最大化 2=全屏。</summary>
    public static int WindowModeIndex => Mathf.Clamp(Data.GetValue(Section, KeyWindowMode, 0).AsInt32(), 0, 2);

    /// <summary>画面分辨率档位索引（100% 内容比例的历史字段名保持兼容）。</summary>
    public static int ContentScaleIndex
        => Mathf.Clamp(Data.GetValue(Section, KeyContentScale, 2).AsInt32(), 0, ResolutionOptions.Length - 1);

    public static Vector2I SelectedResolution => ResolutionOptions[ContentScaleIndex];

    /// <summary>语言索引：0=简体中文，1=English。</summary>
    public static int LanguageIndex => Mathf.Clamp(Data.GetValue(Section, KeyLanguage, 0).AsInt32(), 0, 1);
    public static bool IsEnglish => LanguageIndex == 1;

    // ---------------------------------------------------------------- 写
    public static void SetReducedMotion(bool value)
    {
        Data.SetValue(Section, KeyReducedMotion, value);
        Save();
    }

    public static void SetMasterVolume(float value)
    {
        Data.SetValue(Section, KeyMasterVolume, Mathf.Clamp(value, 0f, 1f));
        Save();
        ApplyAudio();
    }

    public static void SetMusicVolume(float value)
    {
        Data.SetValue(Section, KeyMusicVolume, Mathf.Clamp(value, 0f, 1f));
        Save();
        ApplyAudio();
    }

    public static void SetEffectsVolume(float value)
    {
        Data.SetValue(Section, KeyEffectsVolume, Mathf.Clamp(value, 0f, 1f));
        Save();
        ApplyAudio();
    }

    public static void SetWindowMode(int index)
    {
        Data.SetValue(Section, KeyWindowMode, Mathf.Clamp(index, 0, 2));
        Save();
        ApplyWindow();
        ApplyScale();
    }

    public static void SetContentScale(int index)
    {
        Data.SetValue(Section, KeyContentScale, Mathf.Clamp(index, 0, ResolutionOptions.Length - 1));
        Save();
        ApplyScale();
    }

    public static void SetLanguage(int index)
    {
        Data.SetValue(Section, KeyLanguage, Mathf.Clamp(index, 0, 1));
        Save();
        Localization.Apply();
    }

    private static void Save()
    {
        Error err = Data.Save(SettingsPath);
        if (err != Error.Ok) GD.PushError($"[SETTINGS] 写盘失败 path={SettingsPath} err={err}");
    }

    // ---------------------------------------------------------------- 应用
    public static void Apply()
    {
        EnsureAudioBuses();
        ApplyAudio();
        ApplyWindow();
        ApplyScale();
    }

    private static void EnsureAudioBuses()
    {
        foreach (string busName in AudioBuses)
        {
            if (AudioServer.GetBusIndex(busName) >= 0) continue;
            int master = AudioServer.GetBusIndex("Master");
            if (master < 0) continue;
            AudioServer.AddBus();
            int added = AudioServer.BusCount - 1;
            AudioServer.SetBusName(added, busName);
            AudioServer.SetBusSend(added, "Master");
            AudioServer.SetBusVolumeDb(added, 0f);
        }
    }

    internal static void ApplyAudio()
    {
        SetBusVolume("Master", MasterVolume);
        SetBusVolume("Music", MusicVolume);
        SetBusVolume("Effects", EffectsVolume);
    }

    private static void SetBusVolume(string busName, float linear)
    {
        int bus = AudioServer.GetBusIndex(busName);
        if (bus < 0) return;
        float db = linear <= 0f ? -80f : Mathf.LinearToDb(linear);
        AudioServer.SetBusVolumeDb(bus, db);
        AudioServer.SetBusMute(bus, linear <= 0f);
    }

    private static void ApplyWindow()
    {
        if (Headless) return;
        DisplayServer.WindowMode mode = WindowModeIndex switch
        {
            1 => DisplayServer.WindowMode.Maximized,
            2 => DisplayServer.WindowMode.Fullscreen,
            _ => DisplayServer.WindowMode.Windowed,
        };
        DisplayServer.WindowSetMode(mode);
        if (WindowModeIndex == 0)
            DisplayServer.WindowSetSize(SelectedResolution);
    }

    private static void ApplyScale()
    {
        if (Headless) return;
        // 逻辑画布固定 1280×720（canvas_items + expand 自适应）：分辨率只改窗口尺寸，
        // 不破坏世界坐标与 HUD 排版。全屏下由系统按屏幕自适应；窗口模式按所选分辨率开窗。
        Vector2I resolution = SelectedResolution;
        if (WindowModeIndex != 0)
        {
            // 最大化 / 全屏：由窗口模式接管尺寸；恢复内容基准，避免之前窗口模式的缩放残留。
            if (Engine.GetMainLoop() is SceneTree full && full.Root != null)
                full.Root.ContentScaleFactor = 1f;
            return;
        }
        DisplayServer.WindowSetSize(resolution);
    }

    private static bool Headless => DisplayServer.GetName() == "headless";
    public static void ResetCache() => _cache = null;

    public static void ResetToDefault()
    {
        _cache = new ConfigFile();
        Save();
        Apply();
    }
}
