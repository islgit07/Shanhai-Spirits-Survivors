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
    private InkOpening _opening = null!;
    private Label _openingTitle = null!;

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

        _opening = GetNode<InkOpening>("Opening");
        _openingTitle = GetNode<Label>("OpeningTitle");
        _opening.Finished += RevealMenu;

        // 仅 --smoke 生效：开始页自动进游戏，让 GameRoot 接管无头冒烟并自行退出。
        // 延迟一帧：_Ready 期间场景树正在 add/remove children，直接切场景会让新场景的
        // 建图撞上 "Parent node is busy adding/removing children"。
        if (IsSmokeRequested())
        {
            CallDeferred(new StringName(nameof(OnStart)));
            return;
        }

        Label titleLabel = GetNode<Label>("Title");
        Label helpLabel = GetNode<Label>("Help");
        Label versionLabel = GetNode<Label>("Label");
        titleLabel.Visible = false;
        menu.Visible = false;
        helpLabel.Visible = false;
        versionLabel.Visible = false;
        for (int i = 0; i < n; i++)
        {
            UiSkin.StyleButton(_buttons[i], 28, 1.05f);
        }

        var motes = GetNode<GpuParticles2D>("Fireflies");
        if (UiSkin.ReducedMotion)
        {
            motes.Visible = false;
            motes.Emitting = false;
            GetNode<InkDropBackdrop>("InkDrops").SetStill();
            _opening.Skip();
            return;
        }
        void PlaceMotes() => motes.Position = Size * new Vector2(0.54f, 0.7f);
        Resized += PlaceMotes;
        PlaceMotes();
        _openingTitle.Visible = true;
        _openingTitle.Modulate = new Color(_openingTitle.Modulate, 0f);
        Tween openingText = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        openingText.TweenInterval(1.20);
        openingText.TweenProperty(_openingTitle, "modulate:a", 0.88f, 1.10);
        _opening.Start();
    }

    private void RevealMenu()
    {
        if (!IsInstanceValid(this)) return;
        Label title = GetNode<Label>("Title");
        VBoxContainer menu = GetNode<VBoxContainer>("Menu");
        Label help = GetNode<Label>("Help");
        Label versionLabel = GetNode<Label>("Label");
        title.Visible = true;
        menu.Visible = true;
        help.Visible = true;
        versionLabel.Visible = true;
        UiSkin.Reveal(title, 0.05);
        for (int i = 0; i < _buttons.Length; i++) UiSkin.Reveal(_buttons[i], 0.08 * i);
        UiSkin.Reveal(help, 0.18);
        UiSkin.Reveal(versionLabel, 0.18);
        _buttons[0].GrabFocus();

        _openingTitle.Visible = false;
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
        InkTransition.ChangeScene(this, _gameScenePath, 0.50f, 0);
    }

    private void OnUpgrade()
    {
        GD.Print($"[START] 养成 → {_upgradeScenePath}");
        InkTransition.ChangeScene(this, _upgradeScenePath, 0.46f, 1);
    }

    private void OnSetting()
    {
        InkTransition.ChangeScene(this, _settingScenePath, 0.42f, 3);
    }

    private void OnLibrary()
    {
        InkTransition.ChangeScene(this, _libraryScenePath, 0.46f, 1);
    }

    private void OnExit()
    {
        InkTransition.Quit(this);
    }
}
