using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-002 地图宝箱（v0.0011）：不挡路的 Area2D，玩家走过去自动开启，得 ChestSouls 魂魄
/// （SaveGame.AddSouls，和捡魂魄是同一份货币）；怪踩不到。一局每个宝箱只能开一次。
/// 实例由 PlaneField 对象池管理，正常游玩零 Instantiate / QueueFree。
/// </summary>
public partial class MapChest : Area2D
{
    private Sprite2D _sprite = null!;
    private Vector2 _baseScale = Vector2.One;   // ArtBank 归一化后的基准缩放（开箱反馈会改，激活时还原）

    /// <summary>这个宝箱是否已被打开（开了就不再感应，等反馈播完回池）。</summary>
    public bool Opened { get; private set; }

    /// <summary>是否摆在地图上（池诊断 / 冒烟读取）。</summary>
    public bool IsActive { get; private set; }

    /// <summary>被玩家打开（信号向上；目前无人监听，留作 HUD / 统计接入点）。</summary>
    [Signal] public delegate void OpenedByPlayerEventHandler();

    /// <summary>宝箱开出了什么。</summary>
    public enum ChestReward { Souls, Heal }

    private ChestReward? _forcedReward;   // 冒烟用：指定这次开出什么（null = 随机）

    /// <summary>这个宝箱最近一次开出的内容（冒烟断言锚点）。</summary>
    public ChestReward LastReward { get; private set; } = ChestReward.Souls;

    /// <summary>冒烟用：固定开箱内容（随机没法断言）。</summary>
    public void SetRewardForSmoke(ChestReward? reward) => _forcedReward = reward;

    public override void _Ready()
    {
        CollisionLayer = 0;
        CollisionMask = GameDefs.LayerActor;
        AddChild(new CollisionShape2D { Shape = new CircleShape2D { Radius = 0.5f } });
        // 等比缩放到 ChestSize（chest.png 原图很大，必须归一化）
        _sprite = ArtBank.MakeSprite("chest", GameDefs.ChestSize);
        _baseScale = _sprite.Scale;
        AddChild(_sprite);
        BodyEntered += OnBodyEntered;
        Deactivate();
    }

    /// <summary>池激活：摆到 pos，恢复未开启状态。</summary>
    public void Activate(Vector2 pos)
    {
        GlobalPosition = pos;
        Opened = false;
        IsActive = true;
        Visible = true;
        _sprite.Modulate = Colors.White;
        _sprite.Scale = _baseScale;   // 上次开箱的放大反馈要还原
        SetDeferred(Area2D.PropertyName.Monitoring, true);
    }

    /// <summary>池回收：停感应 / 隐藏 / 挪到屏外。</summary>
    public void Deactivate()
    {
        IsActive = false;
        Opened = false;
        Visible = false;
        Monitoring = false;
        GlobalPosition = new Vector2(-10000f, -10000f);
    }

    /// <summary>
    /// FEEL-001：开箱随机给魂魄（= 金币）或回血。抽到回血但主角满血时改给魂魄，不浪费这一箱。
    /// 回血箱朝绿色放大淡出，魂魄箱朝金色。
    /// </summary>
    private void OnBodyEntered(Node body)
    {
        if (!IsActive || Opened || body is not Master player) return;
        Opened = true;
        ChestReward reward = _forcedReward
                             ?? (GD.Randf() < GameDefs.ChestHealChance ? ChestReward.Heal : ChestReward.Souls);
        if (reward == ChestReward.Heal && player.Hp >= GameDefs.MasterMaxHp) reward = ChestReward.Souls;
        LastReward = reward;
        Color tint = reward == ChestReward.Heal ? UiSkin.Jade : UiSkin.Gold;
        if (reward == ChestReward.Heal)
        {
            player.Heal(GameDefs.ChestHealAmount);
            GD.Print($"[CHEST] 玩家开启宝箱 +{GameDefs.ChestHealAmount} 生命 hp={player.Hp}");
        }
        else
        {
            SaveGame.AddSouls(GameDefs.ChestSouls);
            GD.Print($"[CHEST] 玩家开启宝箱 +{GameDefs.ChestSouls} souls={SaveGame.Data.Souls}");
        }
        EmitSignal(SignalName.OpenedByPlayer);
        var tw = CreateTween();
        tw.TweenProperty(_sprite, "scale", _sprite.Scale * 1.5f, 0.18f)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tw.Parallel().TweenProperty(_sprite, "modulate", new Color(tint, 0f), 0.18f);
        // 反馈播完回池；SceneTreeTimer 回调带存活防护
        GetTree().CreateTimer(0.25).Timeout += () =>
        {
            if (IsInstanceValid(this)) Deactivate();
        };
    }
}
