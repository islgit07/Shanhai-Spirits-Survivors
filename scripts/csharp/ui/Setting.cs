using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace SET-001 设置页（用户拍板：控制说明 / 减弱动效 / 音量 / 画面大小 / 版本关于）。
/// 场景摆骨架（Moon 主题 + 夜空 + 标题 + Panel/Rows + 返回），脚本往 Rows 生成各设置行。
/// 所有改动即时写 SettingsService（ConfigFile → user://），下次进入仍生效。
///
/// 返回来源用 SceneTree meta 传递（零 autoload/零静态游戏状态）：
/// - 从开始页进：返回 StartPage；
/// - 从暂停菜单进：返回 Main 并自动重开暂停菜单（meta 交回 PauseMenu 消费）。
/// --settings-smoke 跑「默认值→逐项改→落盘往返→焦点链→返回目标」断言并输出 SETTINGS_SMOKE_JSON。
/// </summary>
public partial class Setting : Control
{
    /// <summary>设置页关闭时发出（overlay 模式下由宿主 PauseMenu 接，恢复暂停菜单）。</summary>
    [Signal] public delegate void ClosedEventHandler();

    private const string StartScenePath = "res://scenes/StartPage.tscn";

    /// <summary>
    /// overlay 模式：作为暂停菜单的子界面嵌入，返回时发 Closed 信号并自我释放，不切场景（保住当局进度）。
    /// 独立模式（默认）：从开始页 ChangeScene 进来，返回时切回开始页。
    /// </summary>
    public bool OverlayMode { get; set; }

    private VBoxContainer _rows = null!;
    private Button _back = null!;
    private Label _hint = null!;

    private CheckButton _reduced = null!;
    private HSlider _volume = null!;
    private Label _volumeValue = null!;
    private HSlider _effectsVolume = null!;
    private Label _effectsValue = null!;
    private HSlider _musicVolume = null!;
    private Label _musicValue = null!;
    private OptionButton _windowMode = null!;
    private OptionButton _contentScale = null!;
    private OptionButton _language = null!;
    private readonly List<Control> _focusables = new();

    public override void _Ready()
    {
        InkFilter.Ensure(this);
        // overlay 模式：暂停时全树停摆，必须 Always 才能收到 UI 输入（与 PauseMenu 同口径）。
        if (OverlayMode) ProcessMode = ProcessModeEnum.Always;

        _rows = GetNode<VBoxContainer>("Panel/Margin/Rows");
        _back = GetNode<Button>("Back");
        _hint = GetNode<Label>("Hint");
        GetNode<Label>("Title").Text = Localization.T("settings_title");
        _back.Text = Localization.T("back");

        BuildHeader();
        BuildReducedMotion();
        BuildVolume();
        BuildEffectsVolume();
        BuildMusicVolume();
        BuildWindowMode();
        BuildContentScale();
        BuildLanguage();

        _back.Pressed += OnBack;
        UiSkin.StyleButton(_back);
        UiSkin.StyleLabel(_hint, 15, UiSkin.SubtleText);
        _hint.Text = "";

        // 焦点链：所有可交互控件（含返回）串成上下环，键盘/手柄通用。
        _focusables.Add(_back);
        for (int i = 0; i < _focusables.Count; i++)
        {
            int n = _focusables.Count;
            _focusables[i].FocusNeighborTop = _focusables[(i + n - 1) % n].GetPath();
            _focusables[i].FocusNeighborBottom = _focusables[(i + 1) % n].GetPath();
        }

        // 应用一次已存设置（音量/窗口/缩放）；减弱动效由 UiSkin 每次读取。
        SettingsService.Apply();

        // overlay 实例是冒烟里自测用的第二个副本，不能再触发一次冒烟（否则递归爆炸）。
        if (!OverlayMode && SmokeFlags.Has("--settings-smoke"))
        {
            CallDeferred(new StringName(nameof(RunSmoke)));
            return;
        }
        _reduced.GrabFocus();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // ESC / 手柄 B（ui_cancel）返回：overlay 回暂停菜单，独立模式回开始页。
        if (@event.IsActionPressed("ui_cancel"))
        {
            OnBack();
            GetViewport().SetInputAsHandled();
        }
    }

    // ---------------------------------------------------------------- 控件构造
    private void BuildHeader()
    {
        Label l = UiSkin.MakeLabel(Localization.T("settings_header"), 21, UiSkin.Gold);
        l.MouseFilter = Control.MouseFilterEnum.Ignore;
        _rows.AddChild(l);
    }

    private HBoxContainer MakeRow(string labelText, out Label label, int labelWidth = 210)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        label = UiSkin.MakeLabel(labelText, 18, UiSkin.Text);
        label.CustomMinimumSize = new Vector2(labelWidth, 0);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.MouseFilter = Control.MouseFilterEnum.Ignore;
        row.AddChild(label);
        return row;
    }

    private void BuildReducedMotion()
    {
        HBoxContainer row = MakeRow(Localization.T("reduced_motion"), out _);
        _reduced = new CheckButton { ButtonPressed = SettingsService.ReducedMotion };
        _reduced.FocusMode = Control.FocusModeEnum.All;
        _reduced.Toggled += pressed =>
        {
            SettingsService.SetReducedMotion(pressed);
            _hint.Text = Localization.T(pressed ? "reduced_on" : "reduced_off");
        };
        _focusables.Add(_reduced);
        row.AddChild(_reduced);
        _rows.AddChild(row);
    }

    private void BuildVolume()
    {
        HBoxContainer row = MakeRow(Localization.T("master_volume"), out _);
        _volume = new HSlider
        {
            MinValue = 0f,
            MaxValue = 100f,
            Step = 1f,
            Value = SettingsService.MasterVolume * 100f,
            CustomMinimumSize = new Vector2(360f, 0f),
        };
        _volume.FocusMode = Control.FocusModeEnum.All;
        _volumeValue = UiSkin.MakeLabel($"{_volume.Value:0}%", 18, UiSkin.Gold);
        _volumeValue.CustomMinimumSize = new Vector2(64f, 0f);
        _volumeValue.VerticalAlignment = VerticalAlignment.Center;
        _volume.ValueChanged += v =>
        {
            SettingsService.SetMasterVolume((float)v / 100f);
            _volumeValue.Text = $"{v:0}%";
        };
        _focusables.Add(_volume);
        row.AddChild(_volume);
        row.AddChild(_volumeValue);
        _rows.AddChild(row);
    }

    private void BuildEffectsVolume()
    {
        HBoxContainer row = MakeRow(Localization.T("effects_volume"), out _);
        _effectsVolume = MakeVolumeSlider(SettingsService.EffectsVolume, SettingsService.SetEffectsVolume, out _effectsValue);
        _focusables.Add(_effectsVolume);
        row.AddChild(_effectsVolume);
        row.AddChild(_effectsValue);
        _rows.AddChild(row);
    }

    private void BuildMusicVolume()
    {
        HBoxContainer row = MakeRow(Localization.T("music_volume"), out _);
        _musicVolume = MakeVolumeSlider(SettingsService.MusicVolume, SettingsService.SetMusicVolume, out _musicValue);
        _focusables.Add(_musicVolume);
        row.AddChild(_musicVolume);
        row.AddChild(_musicValue);
        _rows.AddChild(row);
    }

    private HSlider MakeVolumeSlider(float initial, System.Action<float> setter, out Label valueLabel)
    {
        var slider = new HSlider
        {
            MinValue = 0f, MaxValue = 100f, Step = 1f, Value = initial * 100f,
            CustomMinimumSize = new Vector2(360f, 0f),
        };
        slider.FocusMode = Control.FocusModeEnum.All;
        valueLabel = UiSkin.MakeLabel($"{slider.Value:0}%", 18, UiSkin.Gold);
        valueLabel.CustomMinimumSize = new Vector2(64f, 0f);
        valueLabel.VerticalAlignment = VerticalAlignment.Center;
        Label captured = valueLabel;
        slider.ValueChanged += v =>
        {
            setter((float)v / 100f);
            captured.Text = $"{v:0}%";
        };
        return slider;
    }

    private void BuildWindowMode()
    {
        HBoxContainer row = MakeRow(Localization.T("window_mode"), out _);
        _windowMode = new OptionButton { CustomMinimumSize = new Vector2(360f, 0f) };
        _windowMode.FocusMode = Control.FocusModeEnum.All;
        for (int i = 0; i < SettingsService.WindowModeLabels.Length; i++)
            _windowMode.AddItem(Localization.T($"window_mode_{i}"), i);
        _windowMode.Selected = SettingsService.WindowModeIndex;
        _windowMode.ItemSelected += index => SettingsService.SetWindowMode((int)index);
        _focusables.Add(_windowMode);
        row.AddChild(_windowMode);
        _rows.AddChild(row);
    }

    private void BuildContentScale()
    {
        HBoxContainer row = MakeRow(Localization.T("resolution"), out _);
        _contentScale = new OptionButton { CustomMinimumSize = new Vector2(360f, 0f) };
        _contentScale.FocusMode = Control.FocusModeEnum.All;
        for (int i = 0; i < SettingsService.ResolutionLabels.Length; i++)
            _contentScale.AddItem(SettingsService.ResolutionLabels[i], i);
        _contentScale.Selected = SettingsService.ContentScaleIndex;
        _contentScale.ItemSelected += index => SettingsService.SetContentScale((int)index);
        _focusables.Add(_contentScale);
        row.AddChild(_contentScale);
        _rows.AddChild(row);
    }

    private void BuildLanguage()
    {
        HBoxContainer row = MakeRow(Localization.T("language"), out _);
        _language = new OptionButton { CustomMinimumSize = new Vector2(360f, 0f) };
        _language.FocusMode = Control.FocusModeEnum.All;
        string[] labels = Localization.IsEnglish
            ? SettingsService.LanguageLabelsEn : SettingsService.LanguageLabelsZh;
        for (int i = 0; i < labels.Length; i++)
            _language.AddItem(labels[i], i);
        _language.Selected = SettingsService.LanguageIndex;
        _language.ItemSelected += index =>
        {
            SettingsService.SetLanguage((int)index);
            // 语言切换后重建本页文本：独立模式回到开始页（下次进入设置即新语言）。
            if (!OverlayMode) InkTransition.ChangeScene(this, StartScenePath, 0.42f, 2);
        };
        _focusables.Add(_language);
        row.AddChild(_language);
        _rows.AddChild(row);
    }

    // ---------------------------------------------------------------- 返回
    private void OnBack()
    {
        if (OverlayMode)
        {
            // 暂停菜单里打开的：发信号让宿主恢复暂停界面，再自我释放——不切场景，当局进度保留。
            EmitSignal(SignalName.Closed);
            return;
        }
        InkTransition.ChangeScene(this, StartScenePath, 0.42f, 2);
    }

    // ---------------------------------------------------------------- 无头冒烟
    private void RunSmoke()
    {
        SettingsService.ResetToDefault();
        bool defaultsOk = !SettingsService.ReducedMotion
                          && Mathf.IsEqualApprox(SettingsService.MasterVolume, 1f)
                          && Mathf.IsEqualApprox(SettingsService.EffectsVolume, 1f)
                          && Mathf.IsEqualApprox(SettingsService.MusicVolume, 1f)
                          && SettingsService.WindowModeIndex == 0
                          && SettingsService.ContentScaleIndex == 2
                          && SettingsService.LanguageIndex == 0;

        // 逐项改 → 落盘 → 清缓存重读，验证 ConfigFile 往返。
        SettingsService.SetReducedMotion(true);
        SettingsService.SetMasterVolume(0.4f);
        SettingsService.SetEffectsVolume(0.55f);
        SettingsService.SetMusicVolume(0.7f);
        SettingsService.SetWindowMode(2);
        SettingsService.SetContentScale(3);
        SettingsService.SetLanguage(1);
        _reduced.ButtonPressed = SettingsService.ReducedMotion;
        _volume.Value = SettingsService.MasterVolume * 100f;
        _effectsVolume.Value = SettingsService.EffectsVolume * 100f;
        _musicVolume.Value = SettingsService.MusicVolume * 100f;
        _windowMode.Selected = SettingsService.WindowModeIndex;
        _contentScale.Selected = SettingsService.ContentScaleIndex;
        _language.Selected = SettingsService.LanguageIndex;
        SettingsService.ResetCache();

        bool roundTripOk = SettingsService.ReducedMotion
                           && Mathf.IsEqualApprox(SettingsService.MasterVolume, 0.4f, 0.01f)
                           && Mathf.IsEqualApprox(SettingsService.EffectsVolume, 0.55f, 0.01f)
                           && Mathf.IsEqualApprox(SettingsService.MusicVolume, 0.7f, 0.01f)
                           && SettingsService.WindowModeIndex == 2
                           && SettingsService.ContentScaleIndex == 3
                           && SettingsService.LanguageIndex == 1;
        bool uiReflectOk = _reduced.ButtonPressed && Mathf.IsEqualApprox(_volume.Value, 40f, 1f)
                           && Mathf.IsEqualApprox(_effectsVolume.Value, 55f, 1f)
                           && Mathf.IsEqualApprox(_musicVolume.Value, 70f, 1f)
                           && _windowMode.Selected == 2 && _contentScale.Selected == 3
                           && _language.Selected == 1;

        bool focusOk = _focusables.Count == 8
                       && _focusables.All(c => c.FocusMode == Control.FocusModeEnum.All)
                       && _focusables.All(c => c.FocusNeighborBottom != c.GetPath())
                       && _focusables.All(c => c.FocusNeighborTop != c.GetPath());
        bool controlsOk = _rows.GetChildCount() == 8   // 标题 + 7 设置行（无控制说明/关于）
                          && _rows.GetChildren().All(c => !(c is Label l && l.Text.Contains("控制")));
        bool resolutionOk = _contentScale.GetItemText(2) == "1920×1080"
                            && _contentScale.GetItemText(3) == "2560×1440";
        bool backOk = FileAccess.FileExists(StartScenePath);

        // overlay 模式（暂停菜单嵌入）：实例化一份设 OverlayMode，断言暂停下仍可处理输入且有 Closed 信号。
        var overlayScene = ResourceLoader.Load<PackedScene>("res://scenes/ui/Setting.tscn");
        var overlay = overlayScene.Instantiate<Setting>();
        overlay.OverlayMode = true;
        AddChild(overlay);
        bool overlayOk = overlay.OverlayMode
                         && overlay.ProcessMode == ProcessModeEnum.Always
                         && overlay.HasSignal(SignalName.Closed);
        bool overlayClosed = false;
        overlay.Closed += () => overlayClosed = true;
        overlay._UnhandledInput(new InputEventAction { Action = "ui_cancel", Pressed = true });
        bool overlayCancelOk = overlayClosed;
        overlay.QueueFree();

        // 还原默认值，冒烟不留脏配置。
        SettingsService.ResetToDefault();
        bool restoredOk = !SettingsService.ReducedMotion
                          && Mathf.IsEqualApprox(SettingsService.MasterVolume, 1f)
                          && Mathf.IsEqualApprox(SettingsService.EffectsVolume, 1f)
                          && Mathf.IsEqualApprox(SettingsService.MusicVolume, 1f);

        var assertions = new Dictionary<string, bool>
        {
            ["defaults"] = defaultsOk,
            ["config_round_trip"] = roundTripOk,
            ["ui_reflects_settings"] = uiReflectOk && resolutionOk,
            ["focus_chain"] = focusOk,
            ["all_sections_present"] = controlsOk,
            ["back_targets_exist"] = backOk,
            ["pause_overlay_mode"] = overlayOk && overlayCancelOk,
            ["smoke_restores_defaults"] = restoredOk,
        };
        bool ok = assertions.Values.All(v => v);
        var report = new Dictionary<string, object>
        {
            ["project"] = "山海幻灵",
            ["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
            ["scene"] = "Setting",
            ["result"] = ok ? "PASS" : "FAIL",
            ["settings"] = "减弱动效 / 主音量 / 音效音量 / 音乐音量 / 窗口模式 / 分辨率 / 语言",
            ["persistence"] = "ConfigFile → user://shanhai_settings.cfg",
            ["assertions"] = assertions,
        };
        GD.Print("SETTINGS_SMOKE_JSON_BEGIN");
        GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
        GD.Print("SETTINGS_SMOKE_JSON_END");
        GD.Print($"[SETTING] smoke result={(ok ? "PASS" : "FAIL")}");
        GetTree().Quit(ok ? 0 : 1);
    }
}
