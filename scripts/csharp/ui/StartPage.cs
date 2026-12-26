using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// 开始页（主菜单）：键鼠双通道。
/// 鼠标点击按钮；或 ↑/↓ 切换焦点、Enter/Space 确认（走 Godot 内置 ui_* 动作，不新增映射）。
/// 五个按钮：开始 / 养成 / 设置 / 图鉴 / 退出。
/// 「开始」先进本命选择页 SpiritSelect.tscn，选完再进 Main.tscn；「养成」进升级界面 UpgradeScreen.tscn；
/// 「设置」进 Setting.tscn（写来源 meta）、「图鉴」进 Library.tscn。
/// --smoke 时也走这条链（选择页会自动选第一只），整条链路无头可验证。
/// 节点在 StartPage.tscn 里摆好，脚本连接焦点、动效、跳转与版本号。
/// </summary>
public partial class StartPage : Control
{
    /// <summary>「开始」按钮先跳到本命选择页；选完由 SpiritSelect 跳进游戏场景。</summary>
    [Export] private string _gameScenePath = "res://scenes/ui/SpiritSelect.tscn";
    /// <summary>「养成」按钮跳到升级界面（v0.0005 随从系统第 3 块）。</summary>
    [Export] private string _upgradeScenePath = "res://scenes/ui/UpgradeScreen.tscn";
    /// <summary>「设置」按钮跳到设置页（v0.0014+）。</summary>
    private const string _settingScenePath = "res://scenes/ui/Setting.tscn";
    /// <summary>「图鉴」按钮跳到怪物图鉴（v0.0014+）。</summary>
    private const string _libraryScenePath = "res://scenes/ui/Library.tscn";

    private Button[] _buttons = null!;

    public override void _Ready()
    {
        InkFilter.Ensure(this);
        GameAudio.ConnectScene(this, "mist");
        var menu = GetNode<VBoxContainer>("Menu");
        _buttons = new[]
        {
            menu.GetNode<Button>("Start"), menu.GetNode<Button>("Upgrade"),
            menu.GetNode<Button>("Setting"), menu.GetNode<Button>("Library"),
            menu.GetNode<Button>("Exit"),
        };

        // 语言：所有可见文案按当前语言写入（不依赖场景静态文本）。
        _buttons[0].Text = Localization.T("start");
        _buttons[1].Text = Localization.T("upgrade");
        _buttons[2].Text = Localization.T("setting");
        _buttons[3].Text = Localization.T("library");
        _buttons[4].Text = Localization.T("exit");
        if (GetNodeOrNull<Label>("Title") is Label title) title.Text = Localization.T("title");
        if (GetNodeOrNull<Label>("Help") is Label help) help.Text = Localization.T("start_help");

        _buttons[0].Pressed += OnStart;
        _buttons[1].Pressed += OnUpgrade;
        _buttons[2].Pressed += OnSetting;
        _buttons[3].Pressed += OnLibrary;
        _buttons[4].Pressed += OnExit;

        // 上下焦点链（首尾循环），让键盘导航不依赖几何推断。
        int n = _buttons.Length;
        for (int i = 0; i < n; i++)
        {
            _buttons[i].FocusMode = Control.FocusModeEnum.All;
            _buttons[i].FocusNeighborTop = _buttons[(i + n - 1) % n].GetPath();
            _buttons[i].FocusNeighborBottom = _buttons[(i + 1) % n].GetPath();
        }

        // 版本号 Label：拼上 project.godot 里的 application/config/version
        var version = ProjectSettings.GetSetting("application/config/version", "dev").AsString();
        if (string.IsNullOrEmpty(version)) version = "dev";
        GetNode<Label>("Label").Text = Localization.T("version_prefix") + version;

        // 仅 --smoke 生效：开始页自动进游戏，让 GameRoot 接管无头冒烟并自行退出。
        // 延迟一帧：_Ready 期间场景树正在 add/remove children，直接切场景会让新场景的
        // 建图撞上 "Parent node is busy adding/removing children"。
        if (IsSmokeRequested())
        {
            CallDeferred(new StringName(nameof(OnStart)));
            return;
        }

        UiSkin.Reveal(GetNode<Label>("Title"));
        for (int i = 0; i < n; i++)
        {
            UiSkin.StyleButton(_buttons[i], 28, 1.05f);
            UiSkin.Reveal(_buttons[i], 0.045 * i);
        }
        _buttons[0].GrabFocus();

        var motes = GetNode<GpuParticles2D>("Fireflies");
        if (UiSkin.ReducedMotion)
        {
            motes.Visible = false;
            motes.Emitting = false;
            return;
        }
        void PlaceMotes() => motes.Position = Size * new Vector2(0.54f, 0.7f);
        Resized += PlaceMotes;
        PlaceMotes();
        var moon = GetNode<TextureRect>("Moon");
        moon.OffsetTransformEnabled = true;
        moon.OffsetTransformPivotRatio = new Vector2(0.6f, 0.55f);
        moon.CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out)
            .TweenProperty(moon, "offset_transform_scale", Vector2.One * 1.035f, 8.0);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // ESC / 手柄 B（ui_cancel）在开始页 = 退出游戏（与「退出」按钮一致）。
        if (@event.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            OnExit();
        }
    }

    private static bool IsSmokeRequested() => SmokeFlags.Has("--smoke");

    private void OnStart()
    {
        GetTree().ChangeSceneToFile(_gameScenePath);
    }

    private void OnUpgrade()
    {
        GD.Print($"[START] 养成 → {_upgradeScenePath}");
        GetTree().ChangeSceneToFile(_upgradeScenePath);
    }

    private void OnSetting()
    {
        GetTree().ChangeSceneToFile(_settingScenePath);
    }

    private void OnLibrary()
    {
        GetTree().ChangeSceneToFile(_libraryScenePath);
    }

    private void OnExit()
    {
        GetTree().Quit();
    }
}
