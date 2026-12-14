using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace SHOP-001 白天商人 NPC（v0.0019+）：白天从视野外提灯小跑赶到篝火旁摊位，站定后靠近显示按键提示
/// （E / 手柄 A）→ 按下进入 Galgame 式对话界面；天黑（夜晚开始）立刻沿远离玩家方向跑出视野并隐藏；
/// 天亮后再次从视野外小跑赶回摊位，且货单随每次天黑→天亮循环刷新。
/// </summary>
public partial class Merchant : Node2D
{
    [Export] public Vector2 PromptOffset { get; set; } = new(0f, -1.45f);
    [Export] public Control? PromptRoot { get; set; }

    private Master? _player;
    private Vector2 _home;
    private bool _visibleState;      // 当前白天是否在场（含赶路入场途中）
    private bool _arriving;          // 正在从屏幕外赶来摊位
    private bool _fleeing;           // 天黑后逃跑中
    private Vector2 _fleeDir;
    private bool _playerInRange;
    private float _phase;
    private Label _promptKey = null!;
    private Label _promptHint = null!;
    private Label? _nameLabel;
    private Node2D _visual = null!;
    private bool _lastPrompt;        // 上一帧是否占用 HUD 提示（释放时恢复）
    private bool _tutorialPulse;

    /// <summary>商人是否在场（白天可见、天黑跑走隐藏；冒烟断言）。</summary>
    public bool Present => _visibleState;

    /// <summary>商人是否正在从视野外小跑赶往摊位。</summary>
    public bool Arriving => _arriving;

    /// <summary>交互提示是否正在显示。</summary>
    public bool PromptVisible => PromptRoot != null && IsInstanceValid(PromptRoot) && PromptRoot.Visible && _visibleState && !_arriving && _playerInRange;

    public string PromptKeyText => _promptKey != null ? _promptKey.Text : "";
    public string PromptHintText => _promptHint != null ? _promptHint.Text : "";

    /// <summary>玩家按下了交互键（E / 手柄 A）且商人已到摊位、玩家靠近 → GameRoot 打开对话。</summary>
    [Signal] public delegate void InteractRequestedEventHandler();

    /// <summary>商人从屏幕外赶到摊位站定后发出（首次开局等商人赶到后再弹新手引导对话）。</summary>
    [Signal] public delegate void ArrivedHomeEventHandler();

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
        BeginOffscreenArrival();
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
        if (_arriving)
        {
            Vector2 dir = GameDefs.MerchantArriveDir.Normalized();
            GlobalPosition = GameDefs.ClampToWorld(_home + dir * GameDefs.MerchantArriveStartDist, GameDefs.PlaneEdgeMargin);
        }
        else if (_visibleState && !_fleeing)
        {
            GlobalPosition = _home;
        }
    }

    /// <summary>重置为白天：从视野外小跑赶来摊位。</summary>
    public void ResetToDay() => BeginOffscreenArrival();

    /// <summary>天亮：从屏幕外小跑赶回摊位（不再原地瞬移闪现）。</summary>
    public void ArriveHome() => BeginOffscreenArrival();

    private void BeginOffscreenArrival()
    {
        _fleeing = false;
        _arriving = true;
        _visibleState = true;
        _playerInRange = false;
        ReleasePrompt();
        Vector2 dir = GameDefs.MerchantArriveDir.Normalized();
        GlobalPosition = GameDefs.ClampToWorld(_home + dir * GameDefs.MerchantArriveStartDist, GameDefs.PlaneEdgeMargin);
        SetVisibleRecursive(true);
        if (_visual != null)
        {
            Vector2 toHome = _home - GlobalPosition;
            _visual.Scale = new Vector2(toHome.X <= 0f ? 1f : -1f, 1f);
            _visual.Position = Vector2.Zero;
            _visual.Rotation = 0f;
        }
        if (_nameLabel != null) _nameLabel.Text = Localization.T("merchant_name");
        SetPhysicsProcess(true);
    }

    /// <summary>天黑：立刻沿远离玩家方向跑出视野并隐藏。</summary>
    public void FleeAway()
    {
        if (!_visibleState && _fleeing) return;
        _arriving = false;
        _visibleState = false;
        _playerInRange = false;
        ReleasePrompt();
        if (_player == null || !IsInstanceValid(_player))
        {
            GlobalPosition = _home;
            SetVisibleRecursive(false);
            return;
        }
        Vector2 away = GlobalPosition - _player.GlobalPosition;
        if (away.LengthSquared() < 0.01f) away = Vector2.Right;
        _fleeDir = away.Normalized();
        _fleeing = true;
        SetPhysicsProcess(true);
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
            if (_visual != null) _visual.Scale = new Vector2(dx >= 0f ? -1f : 1f, 1f);
        }
        if (_nameLabel != null) _nameLabel.Text = Localization.T("merchant_name");
    }

    /// <summary>玩家是否离商人足够近（靠近提示 + 互斥篝火提示只用最近的一方）。</summary>
    public bool IsPlayerNear()
    {
        if (_player == null || !IsInstanceValid(_player) || _player.Dead) return false;
        return _player.GlobalPosition.DistanceTo(GlobalPosition) <= GameDefs.MerchantInteractRadius;
    }

    /// <summary>商人已到摊位且玩家在交互范围内（赶路途中不触发交互，等站定再聊）。</summary>
    public bool PlayerInRange => _visibleState && !_arriving && IsPlayerNear();

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (_fleeing)
        {
            if (_player == null || !IsInstanceValid(_player))
            {
                _fleeing = false;
                SetVisibleRecursive(false);
                SetPhysicsProcess(false);
                return;
            }
            _phase += dt;
            GlobalPosition += _fleeDir * GameDefs.MerchantFleeSpeed * dt;
            if (_visual != null)
            {
                float bob = Mathf.Abs(Mathf.Sin(_phase * 22f)) * 0.12f;
                _visual.Scale = new Vector2(_fleeDir.X <= 0f ? 1f : -1f, 1f);
                _visual.Position = new Vector2(0f, -bob);
                _visual.Rotation = _fleeDir.X <= 0f ? -0.09f : 0.09f;
            }
            if (GlobalPosition.DistanceTo(_player.GlobalPosition) >= GameDefs.MerchantFleeHideDist)
            {
                _fleeing = false;
                if (_visual != null)
                {
                    _visual.Position = Vector2.Zero;
                    _visual.Rotation = 0f;
                }
                SetVisibleRecursive(false);
                SetPhysicsProcess(false);
            }
            return;
        }

        if (_arriving)
        {
            _phase += dt;
            Vector2 toHome = _home - GlobalPosition;
            float dist = toHome.Length();
            float speed = dist < GameDefs.MerchantArriveSlowRadius
                ? Mathf.Lerp(2.5f, GameDefs.MerchantArriveSpeed, dist / GameDefs.MerchantArriveSlowRadius)
                : GameDefs.MerchantArriveSpeed;
            float step = speed * dt;
            if (dist <= step || dist <= 0.02f)
            {
                GlobalPosition = _home;
                _arriving = false;
                if (_visual != null)
                {
                    _visual.Position = Vector2.Zero;
                    _visual.Rotation = 0f;
                }
                FacePlayer();
                EmitSignal(SignalName.ArrivedHome);
            }
            else
            {
                Vector2 moveDir = toHome / dist;
                GlobalPosition += moveDir * step;
                if (_visual != null)
                {
                    float bob = Mathf.Abs(Mathf.Sin(_phase * 15f)) * 0.10f;
                    _visual.Scale = new Vector2(moveDir.X <= 0f ? 1f : -1f, 1f);
                    _visual.Position = new Vector2(0f, -bob);
                    _visual.Rotation = moveDir.X <= 0f ? -0.055f : 0.055f;
                }
            }
            return;
        }

        if (!_visibleState || _player == null || !IsInstanceValid(_player)) return;

        _phase += dt;
        _playerInRange = IsPlayerNear();
        FacePlayer();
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

    private void ReleasePrompt() => _lastPrompt = false;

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
        Vector2 home = GameDefs.CampfirePos + GameDefs.MerchantHomeOffset;

        // 1) 开局：商人从屏幕外小跑赶来（初始不在摊位，距摊位 > 10 格），赶到后停在篝火旁摊位
        bool startOffscreen = Present && Visible && Arriving && GlobalPosition.DistanceTo(home) > 10f && !dlg.IsOpen;
        int waitArrive = 0;
        while (Arriving && waitArrive < 160)
        {
            await SmokeFlags.WaitPhysicsFrames(this, 1);
            waitArrive++;
        }
        bool startOk = startOffscreen && !Arriving && Present && Visible && GlobalPosition == home;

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

        // 3) 按交互键打开 Galgame 对话（暂停、第 1 昼 4 件货）
        string day1Key = MerchantDay.TodayKey();
        Input.ActionPress("interact");
        await SmokeFlags.WaitPhysicsFrames(this, 2);
        Input.ActionRelease("interact");
        bool openOk = dlg.IsOpen && tree.Paused && dlg.HasStockToday;
        var goodsDay1 = MerchantCatalog.ForDate(day1Key);
        bool stockOk = goodsDay1.Count == GameDefs.MerchantDailyStock
                       && goodsDay1.Select(g => g.Id).Distinct().Count() == goodsDay1.Count;

        // 4) 购买一件：扣魂 + 本昼限购（若第一件恰为聚魂囊 SoulBag，购买后会返还 Amount 魂魄）
        SaveGame.SetSoulsForSmoke(500);
        int before = SaveGame.Data.Souls;
        int expectedSouls = before - goodsDay1[0].Price
                            + (goodsDay1[0].Kind == ShopGoodKind.SoulBag ? goodsDay1[0].Amount : 0);
        bool buyOk = dlg.Buy(0) && SaveGame.Data.Souls == expectedSouls
                     && MerchantDay.IsSoldOut(SaveGame.Data, goodsDay1[0], day1Key);
        bool soldOutOk = !dlg.Buy(0);
        dlg.Close();
        bool closeOk = !tree.Paused && !dlg.IsOpen;

        // 5) 天黑：商人立刻跑出视野；天亮：昼次进入第 2 昼（货单刷新 & 限购重置），商人再次从屏外小跑赶回
        root.Campfire.SetLit(true);
        root.Night.Ignite();
        FleeAway();
        await SmokeFlags.WaitPhysicsFrames(this, 40);
        bool fleeOk = !Present && !Visible && GlobalPosition.DistanceTo(home) > 1f;

        root.Night.Dawn();
        root.Campfire.SetLit(false);
        ArriveHome();
        bool dawnOffscreen = Present && Visible && Arriving && GlobalPosition.DistanceTo(home) > 10f;
        int waitDawnArrive = 0;
        while (Arriving && waitDawnArrive < 160)
        {
            await SmokeFlags.WaitPhysicsFrames(this, 1);
            waitDawnArrive++;
        }
        string day2Key = MerchantDay.TodayKey();
        var goodsDay2 = MerchantCatalog.ForDate(day2Key);
        bool cycleRefreshed = day2Key != day1Key
                              && !goodsDay1.Select(g => g.Id).SequenceEqual(goodsDay2.Select(g => g.Id))
                              && !MerchantDay.IsSoldOut(SaveGame.Data, goodsDay1[0], day2Key);
        bool backOk = dawnOffscreen && !Arriving && Present && Visible && GlobalPosition == home && cycleRefreshed;

        SaveGame.SetSoulsForSmoke(soulsSnapshot);
        var assertions = new Dictionary<string, bool>
        {
            ["merchant_start_present"] = startOk,
            ["merchant_arrives_from_offscreen"] = startOffscreen && dawnOffscreen,
            ["merchant_prompt_key"] = keyPromptOk,
            ["merchant_prompt_pad"] = padPromptOk,
            ["merchant_dialogue_open"] = openOk,
            ["merchant_daily_four"] = stockOk,
            ["merchant_buy_spends"] = buyOk,
            ["merchant_daily_sold_out"] = soldOutOk,
            ["merchant_cycle_refreshes_on_dawn"] = cycleRefreshed,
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
            ["day1_key"] = day1Key,
            ["day2_key"] = day2Key,
            ["day1_goods"] = string.Join(",", goodsDay1.Select(g => g.Id)),
            ["day2_goods"] = string.Join(",", goodsDay2.Select(g => g.Id)),
            ["assertions"] = assertions,
        };
        GD.Print("MERCHANT_SMOKE_JSON_BEGIN");
        GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
        GD.Print("MERCHANT_SMOKE_JSON_END");
        GD.Print($"[SHOP] smoke result={(ok ? "PASS" : "FAIL")}");
        tree.Paused = false;
        tree.Quit(ok ? 0 : 1);
    }
}
