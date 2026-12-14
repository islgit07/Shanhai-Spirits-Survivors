using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace SET-001 游戏设置（用户拍板：控制说明 / 减弱动效 / 音量 / 画面大小，ConfigFile 持久化）。
/// 沿用项目 public static 工具范式（ArtBank / SaveGame / SpiritCatalog）：零 autoload、零静态可变游戏状态，
/// 只有一份「设置缓存」+ 立即落盘（与 SaveGame 同口径）。
///
/// 写入路径 user://shanhai_settings.cfg（导出构建 res:// 只读）；
/// 音量走 Godot 内置 Master bus——当前项目无音频资源，但滑条真实改总线 dB，将来接音频即生效，不是空壳。
/// 窗口模式 / 画面缩放只在本机生效，不动 project.godot（避免污染工程配置与自检）。
/// headless 冒烟下 DisplayServer 无窗口，Apply() 自动跳过窗口类 API，只写配置，不报错。
/// </summary>
public static class SettingsService
{
    public const string SettingsPath = "user://shanhai_settings.cfg";
    private const string Section = "audio_visual";
    private const string KeyReducedMotion = "reduced_motion";
    private const string KeyMasterVolume = "master_volume";
    private const string KeyWindowMode = "window_mode";
    private const string KeyContentScale = "content_scale";
    private const string KeyLanguage = "language";

    /// <summary>画面缩放档位（索引 → 倍率），设置页 OptionButton 与之一一对应。</summary>
    public static readonly float[] ScaleSteps = { 0.75f, 1.0f, 1.25f, 1.5f };
    public static readonly string[] ScaleLabels = { "小 (75%)", "标准 (100%)", "大 (125%)", "特大 (150%)" };
    public static readonly string[] WindowModeLabels = { "窗口", "最大化", "全屏" };
    /// <summary>语言选项（索引 → 显示名）；文案在设置页按当前语言本地化。</summary>
    public static readonly string[] LanguageLabelsZh = { "简体中文", "English" };
    public static readonly string[] LanguageLabelsEn = { "Simplified Chinese", "English" };

    private static ConfigFile? _cache;

    private static ConfigFile Data => _cache ??= LoadOrCreate();

    private static ConfigFile LoadOrCreate()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(SettingsPath) == Error.Ok)
        {
            // 已存在：缺字段用默认值补齐，不覆盖用户已有选择。
            cfg.SetValue(Section, KeyReducedMotion, cfg.GetValue(Section, KeyReducedMotion, SystemDefaultReducedMotion()));
            cfg.SetValue(Section, KeyMasterVolume, cfg.GetValue(Section, KeyMasterVolume, 1.0f));
            cfg.SetValue(Section, KeyWindowMode, cfg.GetValue(Section, KeyWindowMode, 0));
            cfg.SetValue(Section, KeyContentScale, cfg.GetValue(Section, KeyContentScale, 1));
            cfg.SetValue(Section, KeyLanguage, cfg.GetValue(Section, KeyLanguage, 0));
        }
        else
        {
            // 首次进入：减弱动效跟随系统无障碍开关，其余为默认值。
            cfg.SetValue(Section, KeyReducedMotion, SystemDefaultReducedMotion());
            cfg.SetValue(Section, KeyMasterVolume, 1.0f);
            cfg.SetValue(Section, KeyWindowMode, 0);
            cfg.SetValue(Section, KeyContentScale, 1);
            cfg.SetValue(Section, KeyLanguage, 0);
        }
        return cfg;
    }

    private static bool SystemDefaultReducedMotion() => DisplayServer.AccessibilityShouldReduceAnimation() == 1;

    // ---------------------------------------------------------------- 读
    public static bool ReducedMotion => Data.GetValue(Section, KeyReducedMotion, false).AsBool();
    public static float MasterVolume => Mathf.Clamp(Data.GetValue(Section, KeyMasterVolume, 1.0f).AsSingle(), 0f, 1f);

    /// <summary>窗口模式索引：0=窗口 1=最大化 2=全屏。</summary>
    public static int WindowModeIndex => Mathf.Clamp(Data.GetValue(Section, KeyWindowMode, 0).AsInt32(), 0, 2);

    /// <summary>画面缩放档位索引（对应 ScaleSteps / ScaleLabels）。</summary>
    public static int ContentScaleIndex => Mathf.Clamp(Data.GetValue(Section, KeyContentScale, 1).AsInt32(), 0, ScaleSteps.Length - 1);

    /// <summary>语言索引：0=简体中文，1=English。</summary>
    public static int LanguageIndex => Mathf.Clamp(Data.GetValue(Section, KeyLanguage, 0).AsInt32(), 0, 1);
    public static bool IsEnglish => LanguageIndex == 1;

    // ---------------------------------------------------------------- 写（每次立即落盘）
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

    public static void SetWindowMode(int index)
    {
        Data.SetValue(Section, KeyWindowMode, Mathf.Clamp(index, 0, 2));
        Save();
        ApplyWindow();
    }

    public static void SetContentScale(int index)
    {
        Data.SetValue(Section, KeyContentScale, Mathf.Clamp(index, 0, ScaleSteps.Length - 1));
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

    // ---------------------------------------------------------------- 应用（启动 / 改动时调用）
    public static void Apply()
    {
        ApplyAudio();
        ApplyWindow();
        ApplyScale();
    }

    internal static void ApplyAudio()
    {
        // Master bus 是 Godot 内置总线，永远存在；无音频资源时改它无害，将来接音频自动生效。
        int bus = AudioServer.GetBusIndex("Master");
        if (bus < 0) return;
        float linear = MasterVolume;
        // 0 → 静音（Godot dB 下限 -80）；其余按线性→dB 换算，避免直接把 0~1 当 dB。
        float db = linear <= 0f ? -80f : Mathf.LinearToDb(linear);
        AudioServer.SetBusVolumeDb(bus, db);
    }

    private static void ApplyWindow()
    {
        if (Headless) return;   // 无头冒烟无窗口可设
        DisplayServer.WindowSetMode(WindowModeIndex switch
        {
            1 => DisplayServer.WindowMode.Maximized,
            2 => DisplayServer.WindowMode.Fullscreen,
            _ => DisplayServer.WindowMode.Windowed,
        });
    }

    private static void ApplyScale()
    {
        if (Headless) return;
        // 根节点 content_scale_factor：只缩放 UI 布局，不改逻辑分辨率；窗口/全屏下都生效。
        // 由设置页在 _Ready 调用 Apply（此时场景树已就绪），启动时机同理。
        if (Engine.GetMainLoop() is SceneTree tree && tree.Root != null)
            tree.Root.ContentScaleFactor = ScaleSteps[ContentScaleIndex];
    }

    private static bool Headless => DisplayServer.GetName() == "headless";

    /// <summary>冒烟/测试用：丢弃缓存并强制下次重新读档（验证落盘往返）。</summary>
    public static void ResetCache() => _cache = null;

    /// <summary>冒烟用：写入一份默认配置并立即落盘，保证每次冒烟从确定状态起步。</summary>
    public static void ResetToDefault()
    {
        _cache = new ConfigFile();
        Save();
        Apply();
    }
}
