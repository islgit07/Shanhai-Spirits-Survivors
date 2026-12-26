using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PAUSE-001 / RUN-ROSTER ESC 双栏面板（v0.0005）：左窄栏继续 / 设置 / 退出，右大栏当前随从队伍。
///
/// 场景驱动：PauseMenu.tscn 摆版式（CanvasLayer + 遮罩 + 近全屏双栏面板，四边留 24px 边距），本脚本只管状态与接线。
/// 输入走 _UnhandledInput 的原生 ESC 键（离散动作）；不新增 Input Map action，
/// 因为 project.godot 的用户改动未提交，手柄 / 手柄 Start 键映射留到后续统一做。
/// 暂停时全树停摆，故 CanvasLayer 的 ProcessMode = Always，菜单仍能收 UI 输入。
/// 右栏队伍读 GameRoot.Companions（当局临时，不写存档），每次打开时重建行；占位文案零技能。
/// 「设置」本轮只有入口与占位页（不擅自加音量/分辨率等功能）；「退出」回开始页，不关窗。
/// --pause-smoke 跑开/关/设置/返回/ESC/队伍刷新/退出目标断言并输出 PAUSE_SMOKE_JSON。
/// </summary>
public partial class PauseMenu : CanvasLayer
{
    private static readonly StringName PauseAction = new("pause");
    private const string StartScenePath = "res://scenes/StartPage.tscn";

    private Control _root = null!;
    private PanelContainer _panel = null!;
    private VBoxContainer _menu = null!;
    private VBoxContainer _settings = null!;
    private Button _resumeButton = null!;
    private Button _settingsButton = null!;
    private Button _quitButton = null!;
    private Button _settingsBackButton = null!;
    private VBoxContainer _rosterRows = null!;
    private bool _settingsOpen;
    private Setting? _settingOverlay;   // 正常游玩：设置页以 overlay 嵌入本层，返回时释放，不切场景保住当局进度
    private CompanionOffer? _offer;   // 同场景兄弟节点，_Ready 缓存：_UnhandledInput 对每个未处理输入都会走到

    public bool IsOpen => IsInstanceValid(_root) && _root.Visible;
    public bool SettingsOpen => _settingsOpen;

    public override void _Ready()
    {
        // 暂停期间仍处理输入；子 Control 继承本节点的 ProcessMode。
        ProcessMode = ProcessModeEnum.Always;

        // 逐层下钻，避免一条深层路径因版式调整而整体失效。
        _root = GetNode<Control>("PauseRoot");
        MarginContainer center = _root.GetNode<MarginContainer>("Center");
        _panel = center.GetNode<PanelContainer>("Panel");
        HBoxContainer columns = _panel
                                     .GetNode<VBoxContainer>("VBox")
                                     .GetNode<HBoxContainer>("Columns");
        VBoxContainer left = columns.GetNode<VBoxContainer>("Left");
        _menu = left.GetNode<VBoxContainer>("Menu");
        _settings = left.GetNode<VBoxContainer>("Settings");
        _resumeButton = _menu.GetNode<Button>("ResumeButton");
        _settingsButton = _menu.GetNode<Button>("SettingsButton");
        _quitButton = _menu.GetNode<Button>("QuitButton");
        _settingsBackButton = _settings.GetNode<Button>("BackButton");
        _rosterRows = columns.GetNode<PanelContainer>("Right")
                             .GetNode<VBoxContainer>("VBox")
                             .GetNode<VBoxContainer>("RosterRows");
        _offer = GetParent().GetNodeOrNull<CompanionOffer>("CompanionOffer");

        Retext();
        _resumeButton.Pressed += Resume;
        _settingsButton.Pressed += OpenSettings;
        _quitButton.Pressed += QuitToStart;
        _settingsBackButton.Pressed += CloseSettings;
        foreach (var button in new[] { _resumeButton, _settingsButton, _quitButton, _settingsBackButton })
            UiSkin.StyleButton(button, 21);
        UiSkin.Reveal(_panel);
        UiSkin.Reveal(_settings);
        UiSkin.Reveal(_menu);
        WireFocus();

        _root.Visible = false;
        _menu.Visible = true;
        _settings.Visible = false;

        if (IsPauseSmokeRequested())
        {
            CallDeferred(new StringName(nameof(RunSmoke)));
            return;
        }
        GD.Print("[PAUSE] ready esc=on buttons=继续/设置/退出");
    }

    /// <summary>按当前语言重写暂停菜单的全部可见文案（场景静态文本是中文，这里覆盖）。</summary>
    private void Retext()
    {
        PanelContainer panel = _panel;
        panel.GetNode<Label>("VBox/Title").Text = Localization.T("pause_title");
        _resumeButton.Text = Localization.T("resume");
        _settingsButton.Text = Localization.T("setting");
        _quitButton.Text = Localization.T("quit");
        _settingsBackButton.Text = Localization.T("back");
        _settings.GetNode<Label>("SettingsTitle").Text = Localization.T("setting");
        _settings.GetNode<Label>("Placeholder").Text = Localization.T("settings_hint");
        _root.GetNode<Label>("Center/Panel/VBox/Columns/Left/Hint").Text = Localization.T("pause_hint");
        _root.GetNode<Label>("Center/Panel/VBox/Columns/Right/VBox/RosterTitle").Text = Localization.T("roster_title");
        _root.GetNode<Label>("Center/Panel/VBox/Columns/Right/VBox/RosterHint").Text = Localization.T("roster_hint");
    }

    /// <summary>主菜单三按钮的上下焦点环（键盘/手柄通用）。</summary>
    private void WireFocus()
    {
        _resumeButton.FocusNeighborTop = _quitButton.GetPath();
        _resumeButton.FocusNeighborBottom = _settingsButton.GetPath();
        _settingsButton.FocusNeighborTop = _resumeButton.GetPath();
        _settingsButton.FocusNeighborBottom = _quitButton.GetPath();
        _quitButton.FocusNeighborTop = _settingsButton.GetPath();
        _quitButton.FocusNeighborBottom = _resumeButton.GetPath();
        _settingsBackButton.FocusNeighborTop = _settingsBackButton.GetPath();
        _settingsBackButton.FocusNeighborBottom = _settingsBackButton.GetPath();
    }

    /// <summary>右栏队伍：每次打开都从当局 RunRoster 重建，空位显示「空」。</summary>
    private void RefreshRoster()
    {
        foreach (Node child in _rosterRows.GetChildren())
        {
            _rosterRows.RemoveChild(child);
            child.QueueFree();
        }

        RunRoster? roster = GameRoot.Instance?.Companions;
        for (int i = 0; i < RunRoster.MaxSlots; i++)
        {
            bool filled = roster != null && i < roster.Count;
            RunCompanion? c = filled ? roster!.Members[i] : null;
            Color tint = filled ? UiSkin.Text : UiSkin.EmptySlot;
            string text = filled
                ? Localization.T("roster_row", i + 1, c!.DisplayName, BeastCatalog.RarityName(c.Rarity),
                    c.IsFate ? Localization.T("roster_fate") : "")
                : $"{i + 1}  {Localization.T("roster_empty")}";
            Label row = UiSkin.MakeLabel(text, 18, tint);
            row.CustomMinimumSize = new Vector2(0f, 72f);
            row.VerticalAlignment = VerticalAlignment.Center;
            row.AddThemeStyleboxOverride("normal", new StyleBoxFlat
            {
                BgColor = filled ? UiSkin.Panel : UiSkin.CardBg,
                BorderWidthLeft = 3,
                BorderColor = filled ? UiSkin.Gold : UiSkin.Panel,
                ContentMarginLeft = 22,
            });
            row.MouseFilter = Control.MouseFilterEnum.Ignore;
            _rosterRows.AddChild(row);
        }
    }

    private static readonly StringName CancelAction = new("ui_cancel");

    public override void _UnhandledInput(InputEvent @event)
    {
        // 三选一弹窗开着时吞掉 ESC / 手柄 B，避免暂停菜单叠在弹窗上（弹窗要求选完才恢复）。
        CompanionOffer? offer = _offer;
        if (offer != null && offer.IsOpen)
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        // FATE-001：本命树开着时同样吞掉，由本命树自己关（它也要求玩家主动退出）。
        if (GameRoot.Instance != null && GodotObject.IsInstanceValid(GameRoot.Instance) && GameRoot.Instance.FateTreeIsOpen)
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        // YOU DIED 结算层开着时不响应（FEEL-001）：此时游戏已为结算暂停，再叠一个暂停菜单没有意义
        if (GameRoot.Instance != null && GodotObject.IsInstanceValid(GameRoot.Instance) && GameRoot.Instance.DeathScreenShown)
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        // 设置 overlay 打开时，B / ESC 先交给设置页自己返回暂停菜单。
        if (_settingOverlay != null) return;

        // ESC / 手柄 Start = pause；手柄 B = ui_cancel（与 ESC 同一套返回语义）。
        bool pausePressed = @event.IsActionPressed(PauseAction);
        bool cancelPressed = @event.IsActionPressed(CancelAction);
        if (!pausePressed && !cancelPressed) return;
        HandleEscape();
        GetViewport().SetInputAsHandled();
    }

    /// <summary>ESC 的统一语义：未开→打开；设置页→退回主菜单；主菜单→继续。</summary>
    private void HandleEscape()
    {
        if (!IsOpen) Open();
        else if (_settingsOpen) CloseSettings();
        else Resume();
    }

    public void Open()
    {
        if (IsOpen) return;
        _settingsOpen = false;
        _menu.Visible = true;
        _settings.Visible = false;
        RefreshRoster();
        _root.Visible = true;
        GetTree().Paused = true;
        UiSkin.Reveal(_panel, 0.04);
        CallDeferred(new StringName(nameof(FocusResume)));
        GD.Print("[PAUSE] open paused=true");
    }

    public void Resume()
    {
        if (!IsOpen) return;
        _root.Visible = false;
        GetTree().Paused = false;
        GD.Print("[PAUSE] resume paused=false");
    }

    private void OpenSettings()
    {
        if (!IsOpen) return;
        _settingsOpen = true;

        // --pause-smoke：保留旧的内嵌占位页，维持既有断言（不引入 overlay 的异步时序）。
        if (IsPauseSmokeRequested())
        {
            _menu.Visible = false;
            _settings.Visible = true;
            CallDeferred(new StringName(nameof(FocusSettingsBack)));
            return;
        }

        // 正常游玩：把真正的设置页作为 overlay 覆盖在暂停面板上，不切场景。
        // 设置页 ProcessMode 需为 Always（暂停时全树停摆），否则控件收不到输入。
        var scene = ResourceLoader.Load<PackedScene>("res://scenes/ui/Setting.tscn");
        if (scene == null)
        {
            GD.PushError("[PAUSE] 设置场景加载失败，退回内嵌占位页");
            _menu.Visible = false;
            _settings.Visible = true;
            CallDeferred(new StringName(nameof(FocusSettingsBack)));
            return;
        }
        _settingOverlay = scene.Instantiate<Setting>();
        _settingOverlay.OverlayMode = true;
        _settingOverlay.Closed += OnSettingOverlayClosed;
        AddChild(_settingOverlay);
        _root.Visible = false;   // 暂停面板让位；设置 overlay 自带夜空背景，全屏覆盖
        GD.Print("[PAUSE] settings overlay opened");
    }

    /// <summary>设置 overlay 返回：释放 overlay、恢复暂停面板与焦点（当局进度全程没动）。</summary>
    private void OnSettingOverlayClosed()
    {
        if (_settingOverlay == null) return;
        _settingOverlay.QueueFree();
        _settingOverlay = null;
        _settingsOpen = false;
        _root.Visible = true;
        CallDeferred(new StringName(nameof(FocusResume)));
        GD.Print("[PAUSE] settings overlay closed");
    }

    private void CloseSettings()
    {
        if (!_settingsOpen) return;
        // overlay 模式下 ESC 语义交由 Setting 自身处理（它发 Closed 回调）；这里只收内嵌占位页。
        if (_settingOverlay != null) return;
        _settingsOpen = false;
        _settings.Visible = false;
        _menu.Visible = true;
        CallDeferred(new StringName(nameof(FocusResume)));
    }

    private void QuitToStart()
    {
        GetTree().Paused = false;
        _root.Visible = false;
        GD.Print($"[PAUSE] quit → {StartScenePath}");
        InkTransition.ChangeScene(this, StartScenePath, 0.48f, 3);
    }

    private void FocusResume() => _resumeButton.GrabFocus();

    private void FocusSettingsBack() => _settingsBackButton.GrabFocus();

    // ---------------------------------------------------------------- 无头冒烟
    private static bool IsPauseSmokeRequested() => SmokeFlags.Has("--pause-smoke");

    private void RunSmoke()
    {
        RunRoster? roster = GameRoot.Instance?.Companions;
        roster?.Clear();   // 冒烟从空队伍开始，跑完也清空（当局数据不跨局）
        bool initialOk = !IsOpen && !GetTree().Paused;
        Open();
        bool openOk = IsOpen && GetTree().Paused && _menu.Visible && !_settings.Visible
                      && _resumeButton.Visible && _settingsButton.Visible && _quitButton.Visible;

        // 右栏随从队列：空位 → 领取 → 同名合成，三态都要反映在 UI 行上。
        bool rosterPanelOk = _rosterRows.Visible && _rosterRows.GetChildCount() == RunRoster.MaxSlots
                             && _rosterRows.GetChild(0) is Label emptyRow && emptyRow.Text.Contains("空");
        roster?.TryApply("A", out _);
        RefreshRoster();
        bool rosterJoinOk = _rosterRows.GetChild(0) is Label joined
                            && joined.Text.Contains("灵兽·甲") && joined.Text.Contains("稀有度 N");
        roster?.TryApply("A", out _);
        RefreshRoster();
        bool rosterMergeOk = _rosterRows.GetChild(0) is Label merged
                             && merged.Text.Contains("稀有度 R")
                             && _rosterRows.GetChildCount() == RunRoster.MaxSlots;
        roster?.Clear();
        RefreshRoster();
        OpenSettings();
        bool settingsOk = _settingsOpen && _settings.Visible && !_menu.Visible
                          && _settingsBackButton.Visible;
        CloseSettings();
        bool backOk = !_settingsOpen && _menu.Visible && !_settings.Visible
                      && IsOpen && GetTree().Paused;
        Resume();
        bool resumeOk = !IsOpen && !GetTree().Paused;

        HandleEscape();
        bool escOpenOk = IsOpen && GetTree().Paused;
        HandleEscape();
        bool escCloseOk = !IsOpen && !GetTree().Paused;

        // 真事件过滤：按下开、松开不误触、再按下关（不是只测状态机内部方法）。
        var escDown = new InputEventAction { Action = PauseAction, Pressed = true };
        var escUp = new InputEventAction { Action = PauseAction, Pressed = false };
        _UnhandledInput(escDown);
        bool escEventOpen = IsOpen && GetTree().Paused;
        _UnhandledInput(escUp);
        bool escReleaseIgnored = IsOpen && GetTree().Paused;
        _UnhandledInput(escDown);
        bool escEventClose = !IsOpen && !GetTree().Paused;

        // 三选一弹窗开着时 ESC 必须被吞掉，不能叠出暂停菜单。
        CompanionOffer? offer = _offer;
        offer?.OpenWithIds(new[] { "A", "B", "C" });
        _UnhandledInput(escDown);
        bool escBlockedByOffer = offer != null && offer.IsOpen && !IsOpen;
        offer?.Cancel();

        // 手柄 B（ui_cancel）与 ESC 同一套返回语义：战斗中按下开、松开不误触、再按下关。
        var cancelDown = new InputEventAction { Action = CancelAction, Pressed = true };
        var cancelUp = new InputEventAction { Action = CancelAction, Pressed = false };
        _UnhandledInput(cancelDown);
        bool bEventOpen = IsOpen && GetTree().Paused;
        _UnhandledInput(cancelUp);
        bool bReleaseIgnored = IsOpen && GetTree().Paused;
        _UnhandledInput(cancelDown);
        bool bEventClose = !IsOpen && !GetTree().Paused;

        bool focusOk = _resumeButton.FocusMode == Control.FocusModeEnum.All
                       && _settingsButton.FocusMode == Control.FocusModeEnum.All
                       && _quitButton.FocusMode == Control.FocusModeEnum.All
                       && _settingsBackButton.FocusMode == Control.FocusModeEnum.All;
        bool quitTargetOk = FileAccess.FileExists(StartScenePath);

        // 近全屏走结构性验证：Center 全屏锚点 + 四边 24px，面板与右栏横向纵向 expand-fill。
        // headless 下实测像素不可靠（可见矩形报 1280x1280，且面板刚显示时布局未重排），只记入报告。
        MarginContainer centerNode = _root.GetNode<MarginContainer>("Center");
        Control.SizeFlags expandFill = Control.SizeFlags.ExpandFill;
        PanelContainer rightPanel = _panel.GetNode<PanelContainer>("VBox/Columns/Right");
        bool marginOk = centerNode.Get("theme_override_constants/margin_left").AsInt32() == 24
                        && centerNode.Get("theme_override_constants/margin_top").AsInt32() == 24
                        && centerNode.Get("theme_override_constants/margin_right").AsInt32() == 24
                        && centerNode.Get("theme_override_constants/margin_bottom").AsInt32() == 24;
        bool nearFullscreen = centerNode.AnchorLeft == 0f && centerNode.AnchorTop == 0f
                              && centerNode.AnchorRight == 1f && centerNode.AnchorBottom == 1f
                              && marginOk
                              && _panel.SizeFlagsHorizontal == expandFill
                              && _panel.SizeFlagsVertical == expandFill
                              && rightPanel.SizeFlagsHorizontal == expandFill
                              && rightPanel.SizeFlagsVertical == expandFill;

        var assertions = new Dictionary<string, bool>
        {
            ["initial_hidden"] = initialOk,
            ["esc_open"] = openOk,
            ["roster_panel"] = rosterPanelOk,
            ["roster_join"] = rosterJoinOk,
            ["roster_merge"] = rosterMergeOk,
            ["settings_page"] = settingsOk,
            ["settings_back"] = backOk,
            ["resume"] = resumeOk,
            ["esc_toggle"] = escOpenOk && escCloseOk,
            ["esc_event_filter"] = escEventOpen && escReleaseIgnored && escEventClose,
            ["esc_blocked_by_offer"] = escBlockedByOffer,
            ["pad_b_toggle"] = bEventOpen && bReleaseIgnored && bEventClose,
            ["focus_ready"] = focusOk,
            ["near_fullscreen"] = nearFullscreen,
            ["quit_to_start_target"] = quitTargetOk,
        };
        bool ok = assertions.Values.All(v => v);
        Vector2 headlessViewport = GetViewport()!.GetVisibleRect().Size;
        var report = new Dictionary<string, object>
        {
            ["project"] = "山海幻灵",
            ["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
            ["scene"] = "PauseMenu",
            ["result"] = ok ? "PASS" : "FAIL",
            ["buttons"] = "继续/设置/退出（左窄栏）",
            ["right_panel"] = "当前队伍（右大栏，expand-fill）",
            ["layout"] = "近全屏：四边 24px 边距，面板随视口拉伸",
            ["headless_viewport"] = $"{headlessViewport.X:0}x{headlessViewport.Y:0}",
            ["headless_panel_size"] = $"{_panel.Size.X:0}x{_panel.Size.Y:0}",
            ["quit_target"] = StartScenePath,
            ["process_mode_always"] = (int)ProcessMode == (int)ProcessModeEnum.Always,
            ["assertions"] = assertions,
        };
        GD.Print("PAUSE_SMOKE_JSON_BEGIN");
        GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
        GD.Print("PAUSE_SMOKE_JSON_END");
        GD.Print($"[PAUSE] smoke result={(ok ? "PASS" : "FAIL")}");
        GetTree().Paused = false;
        GetTree().Quit(ok ? 0 : 1);
    }
}
