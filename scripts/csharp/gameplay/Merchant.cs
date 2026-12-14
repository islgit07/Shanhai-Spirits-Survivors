using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace SHOP-001 白天商人 NPC（v0.0019）：白天站在篝火旁（初始就在场），靠近显示与篝火同款的按键提示
/// （E / 手柄 A）→ 按下进入对话界面；天黑（夜晚开始）立刻沿远离玩家方向跑出视野并隐藏；天亮后回摊位。
/// 提示复用 HUD 的同一个 PromptRoot（不会与篝火同时抢占：商人与篝火按靠近距离二选一）。
/// 纯 Node2D + 场景节点（白纹 + 颜色），不参与碰撞、不阻挡移动与战斗。
/// </summary>
public partial class Merchant : Node2D
{
    [Export] public Vector2 PromptOffset { get; set; } = new(0f, -1.05f);
    [Export] public Control? PromptRoot { get; set; }

    private Master? _player;
    private Vector2 _home;
    private bool _visibleState;      // 当前白天是否在场
    private bool _fleeing;           // 天黑后逃跑中
    private bool _playerInRange;
    private float _phase;
    private Label _promptKey = null!;
    private Label _promptHint = null!;
    private Label _nameLabel = null!;
    private Node2D _visual = null!;
    private bool _lastPrompt;        // 上一帧是否占用 HUD 提示（释放时恢复）
    private bool _tutorialPulse;

    /// <summary>商人是否在场（白天可见、天黑跑走隐藏；冒烟断言）。</summary>
    public bool Present => _visibleState;

    /// <summary>交互提示是否正在显示。</summary>
    public bool PromptVisible => PromptRoot != null && IsInstanceValid(PromptRoot) && PromptRoot.Visible && _visibleState && _playerInRange;

    public string PromptKeyText => _promptKey != null ? _promptKey.Text : "";
    public string PromptHintText => _promptHint != null ? _promptHint.Text : "";

    /// <summary>玩家按下了交互键（E / 手柄 A）且商人在场、玩家靠近 → GameRoot 打开对话。</summary>
    [Signal] public delegate void InteractRequestedEventHandler();

    private static readonly StringName InteractAction = new("interact");

    public override void _Ready()
    {
        _visual = GetNode<Node2D>("Visual");
        _nameLabel = GetNodeOrNull<Label>("NameLabel");
        _home = GlobalPosition;
        PromptRoot ??= GetNodeOrNull<Control>("../Hud/Root/PromptRoot");
        if (PromptRoot != null)
        {
            _promptKey = PromptRoot.GetNode<Label>("KeyBox/KeyLabel");
            _promptHint = PromptRoot.GetNode<Label>("HintLabel");
            UiSkin.StyleLabel(_promptKey, 20, UiSkin.Gold);
            UiSkin.StyleLabel(_promptHint, 15, UiSkin.Text);
            PromptRoot.Visible = false;
        }
        SetPresent(true);
        if (SmokeFlags.Has("--merchant-smoke")) CallDeferred(new StringName(nameof(RunSmoke)));
    }

    /// <summary>绑定主角（GameRoot 调用一次）。</summary>
    public void Bind(Master player)
    {
        _player = player;
        SetHome(GameDefs.CampfirePos + GameDefs.MerchantHomeOffset);
    }

    public void SetHome(Vector2 pos)
    {
        _home = pos;
        if (_visibleState && !_fleeing) GlobalPosition = _home;
    }

    /// <summary>重置为白天：回到摊位、显示。</summary>
    public void ResetToDay() => SetPresent(true);

    /// <summary>天亮：回到摊位、面向玩家、显示（逃跑中立刻收回）。</summary>
    public void ArriveHome()
    {
        _fleeing = false;
        GlobalPosition = _home;
        SetVisibleRecursive(true);
        _visibleState = true;
        _playerInRange = false;
        SetPhysicsProcess(true);
        FacePlayer();
    }

    /// <summary>天黑：立刻沿远离玩家方向跑出视野并隐藏。</summary>
    public void FleeAway()
    {
        if (!_visibleState && _fleeing) return;
        _visibleState = false;
        _playerInRange = false;
        ReleasePrompt();
        if (_player == null || !IsInstanceValid(_player))
        {
            GlobalPosition = _home;
            SetVisibleRecursive(false);
            return;
        }
        Vector2 away = _home - _player.GlobalPosition;
        if (away.LengthSquared() < 0.01f) away = Vector2.Down;
        away = away.Normalized();
        _fleeDir = away;
        _fleeing = true;
        SetPhysicsProcess(true);
    }

    private Vector2 _fleeDir;

    private void SetPresent(bool present)
    {
        _fleeing = false;
        _visibleState = present;
        GlobalPosition = _home;
        SetVisibleRecursive(present);
        FacePlayer();
        if (present) SetPhysicsProcess(true);
    }

    private void SetVisibleRecursive(bool on)
    {
        Visible = on;
        if (_visual != null) _visual.Visible = on;
        if (_nameLabel != null) _nameLabel.Visible = on;
    }

    private void FacePlayer()
    {
        if (_player != null && IsInstanceValid(_player))
        {
            float dx = _player.GlobalPosition.X - GlobalPosition.X;
            if (_visual != null) _visual.Scale = new Vector2(dx >= 0f ? 1f : -1f, 1f);
        }
        if (_nameLabel != null) _nameLabel.Text = Localization.T("merchant_name");
    }

    /// <summary>玩家是否离商人足够近（靠近提示 + 互斥篝火提示只用最近的一方）。</summary>
    public bool IsPlayerNear()
    {
        if (_player == null || !IsInstanceValid(_player) || _player.Dead) return false;
        return _player.GlobalPosition.DistanceTo(GlobalPosition) <= GameDefs.MerchantInteractRadius;
    }

    /// <summary>Player 是否在商人范围内（GameRoot / Campfire 用来互斥 ShowPrompt）。</summary>
    public bool PlayerInRange => _visibleState && IsPlayerNear();

    public override void _PhysicsProcess(double delta)
    {
        if (_player == null || !IsInstanceValid(_player)) return;
        float dt = (float)delta;
        if (_fleeing)
        {
            // 跑出玩家视野：速度很快，超过隐藏距离即隐藏（出视野）。
            GlobalPosition += _fleeDir * GameDefs.MerchantFleeSpeed * dt;
            if (GlobalPosition.DistanceTo(_player.GlobalPosition) >= GameDefs.MerchantFleeHideDist)
            {
                _fleeing = false;
                SetVisibleRecursive(false);
                SetPhysicsProcess(false);
            }
            return;
        }
        if (!_visibleState) return;

        _phase += dt;
        _playerInRange = IsPlayerNear();
        // 交互提示由 GameRoot 统一裁决（篝火与商人互斥，谁近谁显示），这里只负责商人的状态。
        if (_visual != null) _visual.Position = new Vector2(0f, Mathf.Sin(_phase * 2.2f) * 0.035f);
    }

    /// <summary>GameRoot 调用：让 HUD 提示显示在商人头顶（玩家靠近商人且篝火未占用提示时）。</summary>
    public void ShowPrompt()
    {
        if (PromptRoot == null) return;
        _promptKey.Text = InputDevice.InteractPrompt;
        _promptHint.Text = Localization.T("merchant_prompt");
        PromptRoot.Visible = true;
        Vector2 size = PromptRoot.Size;
        Vector2 anchor = GetViewport().GetCanvasTransform() * (GlobalPosition + PromptOffset);
        PromptRoot.Position = new Vector2(anchor.X - size.X * 0.5f, anchor.Y - size.Y);
        _lastPrompt = true;
    }

    public void ClearPromptState() => _lastPrompt = false;

    /// <summary>若 HUD 提示当前由商人占用，则收起（玩家离开 / 对话打开 / 天黑）。</summary>
    public void HidePromptIfOwned()
    {
        if (!_lastPrompt || PromptRoot == null) { _lastPrompt = false; return; }
        _lastPrompt = false;
        if (PromptRoot.Visible && _promptHint != null && _promptHint.Text == Localization.T("merchant_prompt"))
            PromptRoot.Visible = false;
    }

    private void ReleasePrompt()
    {
        _lastPrompt = false;
    }

    /// <summary>是否有新手指引脉冲（用于提示商人）。</summary>
    public void SetTutorialPulse(bool on) => _tutorialPulse = on;

    // ---------------------------------------------------------------- 无头冒烟（--merchant-smoke）
    private async void RunSmoke()
    {
        try { await RunSmokeSteps(); }
        catch (System.Exception e)
        {
            GD.PushError($"[SHOP] smoke aborted: {e.Message}");
            GetTree().Quit(1);
        }
    }

    private async System.Threading.Tasks.Task RunSmokeSteps()
    {
        SceneTree tree = GetTree();
        GameRoot? root = GameRoot.Instance;
        Master? player = root?.Player;
        MerchantDialogue? dlg = root?.MerchantDialogueNode;
        if (root == null || player == null || dlg == null)
        {
            GD.PushError("[SHOP] merchant-smoke 缺少 GameRoot / Player / Dialogue");
            tree.Quit(1);
            return;
        }
        int soulsSnapshot = SaveGame.Data.Souls;
        root.DismissLevelOffersForSmoke = true;

        // 1) 开局：商人在场、就在篝火旁
        bool startOk = Present && Visible && GlobalPosition == GameDefs.CampfirePos + GameDefs.MerchantHomeOffset
                       && !dlg.IsOpen;

        // 2) 提示：站在商人旁，提示显示；最近用键鼠是 E，手柄是 A
        player.GlobalPosition = GlobalPosition + new Vector2(0.6f, 0.4f);
        player.ResetMotion();
        await SmokeFlags.WaitPhysicsFrames(this, 4);
        InputDevice.SetForSmoke(false);
        await SmokeFlags.WaitPhysicsFrames(this, 2);
        bool keyPromptOk = PromptVisible && PromptKeyText == GameDefs.PromptKeyInteract
                           && PromptHintText.Contains("对话");
        InputDevice.SetForSmoke(true);
        await SmokeFlags.WaitPhysicsFrames(this, 2);
        bool padPromptOk = PromptVisible && PromptKeyText == GameDefs.PromptPadInteract;
        InputDevice.SetForSmoke(false);

        // 3) 按交互键打开对话（暂停、每日 4 件货）
        Input.ActionPress("interact");
        await SmokeFlags.WaitPhysicsFrames(this, 2);
        Input.ActionRelease("interact");
        bool openOk = dlg.IsOpen && tree.Paused && dlg.HasStockToday;
        // 今日货单：4 件不重样；同日固定
        string today = MerchantDay.TodayKey();
        var goods = MerchantCatalog.ForDate(today);
        bool stockOk = goods.Count == GameDefs.MerchantDailyStock
                       && goods.Select(g => g.Id).Distinct().Count() == goods.Count;

        // 4) 购买一件：扣魂 + 当日限购
        SaveGame.SetSoulsForSmoke(500);
        int before = SaveGame.Data.Souls;
        bool buyOk = dlg.Buy(0) && SaveGame.Data.Souls == before - goods[0].Price
                     && MerchantDay.IsSoldOut(SaveGame.Data, goods[0], today);
        bool soldOutOk = !dlg.Buy(0);
        // 关闭对话恢复正常时间流
        dlg.Close();
        bool closeOk = !tree.Paused && !dlg.IsOpen;

        // 5) 天黑：商人立刻跑出视野（隐藏，位置离开原位）
        root.Campfire.SetLit(true);
        root.Night.Ignite();
        FleeAway();
        await SmokeFlags.WaitPhysicsFrames(this, 30);
        bool fleeOk = !Present && !Visible && GlobalPosition.DistanceTo(GlobalPosition) >= 0f
                      && GlobalPosition.DistanceTo(GameDefs.CampfirePos + GameDefs.MerchantHomeOffset) > 1f;
        // 天亮回摊
        root.Night.Dawn();
        ArriveHome();
        await SmokeFlags.WaitPhysicsFrames(this, 2);
        bool backOk = Present && Visible
                      && GlobalPosition == GameDefs.CampfirePos + GameDefs.MerchantHomeOffset;

        SaveGame.SetSoulsForSmoke(soulsSnapshot);
        var assertions = new Dictionary<string, bool>
        {
            ["merchant_start_present"] = startOk,
            ["merchant_prompt_key"] = keyPromptOk,
            ["merchant_prompt_pad"] = padPromptOk,
            ["merchant_dialogue_open"] = openOk,
            ["merchant_daily_four"] = stockOk,
            ["merchant_buy_spends"] = buyOk,
            ["merchant_daily_sold_out"] = soldOutOk,
            ["merchant_close_resumes"] = closeOk,
            ["merchant_flees_at_night"] = fleeOk,
            ["merchant_returns_at_dawn"] = backOk,
        };
        bool ok = assertions.Values.All(v => v);
        var report = new Dictionary<string, object>
        {
            ["project"] = "山海幻灵",
            ["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
            ["scene"] = "Merchant",
            ["result"] = ok ? "PASS" : "FAIL",
            ["today"] = today,
            ["today_goods"] = string.Join(",", goods.Select(g => g.Id)),
            ["assertions"] = assertions,
        };
        GD.Print("MERCHANT_SMOKE_JSON_BEGIN");
        GD.Print(System.Text.Json.JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
        GD.Print("MERCHANT_SMOKE_JSON_END");
        GD.Print($"[SHOP] smoke result={(ok ? "PASS" : "FAIL")}");
        tree.Paused = false;
        tree.Quit(ok ? 0 : 1);
    }
}
