using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// 单枚魂魄拾取物（场景 soul_pickup.tscn 的根）：Area2D 感应玩家走过去（mask=LayerActor，
/// 只有玩家能捡——随从踩过不收），收集即 SaveGame.AddSouls + 缩放反馈后由 SoulField 回池。
/// 待机时轻微上下浮动（Tween 每次激活重建）；原地不动，不追踪玩家（用户指定玩家自己去捡）。
/// </summary>
public partial class SoulPickup : Area2D
{
    private Master? _player;
    private bool _active;
    private bool _collecting;   // 拾取只触发一次（反馈播完才回池）
    private Sprite2D? _sprite;
    private Tween? _bob;
    /// <summary>这枚魂魄值几个（地上魂魄满了时，新的掉落会并入最早的一枚：价值 +1，不丢）。</summary>
    public int Value { get; private set; } = GameDefs.SoulPickupValue;

    private float _baseScale = 1f;   // 贴图等比缩放基准（coin.png 原图很大，必须按高度归一化到 SoulPickupSize）

    /// <summary>是否在地上等待拾取（池诊断 / 冒烟读取）。</summary>
    public bool Active => _active;

    public override void _Ready()
    {
        CollisionLayer = 0;
        CollisionMask = GameDefs.LayerActor;
        _sprite = GetNodeOrNull<Sprite2D>("Sprite2D");
        if (_sprite != null)
        {
            // 等比缩放到 SoulPickupSize（不拉伸）——与 Monster / SpiritPet 同口径；
            // 否则大尺寸原图（coin.png）以 scale=1 直接铺满整个屏幕
            var tex = _sprite.Texture;
            if (tex != null)
            {
                _baseScale = GameDefs.SoulPickupSize.Y / Mathf.Max(1f, tex.GetHeight());
                _sprite.Scale = Vector2.One * _baseScale;
            }
        }
        BodyEntered += OnBodyEntered;
        Deactivate();
    }

    /// <summary>池激活：全量重置（位置由 SoulField 先设好），启动浮动动画。</summary>
    public void Activate(Master player)
    {
        _player = player;
        _collecting = false;
        _active = true;
        Value = GameDefs.SoulPickupValue;
        Visible = true;
        Monitoring = true;
        if (_sprite != null)
        {
            _sprite.Modulate = Colors.White;
            _sprite.Scale = Vector2.One * _baseScale;   // 池激活还原基准缩放（收集反馈会改）
            _sprite.Position = Vector2.Zero;
            _bob?.Kill();
            _bob = CreateTween().SetLoops();
            _bob.TweenProperty(_sprite, "position:y", -0.08f, 0.5f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            _bob.TweenProperty(_sprite, "position:y", 0.0f, 0.5f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        }
    }

    /// <summary>并入另一枚掉落（地上魂魄满了时由 SoulField 调用）：价值累加，并稍微放大让人看得出它更值钱。</summary>
    public void AddValue(int amount)
    {
        Value += amount;
        if (_sprite != null) _sprite.Scale = Vector2.One * (_baseScale * (1f + 0.14f * Mathf.Min(Value - 1, 5)));
    }

    /// <summary>池回收：停感应 / 隐藏 / 停动画；位置由 SoulField 挪到屏外。</summary>
    public void Deactivate()
    {
        _active = false;
        _collecting = false;
        Visible = false;
        Monitoring = false;
        _bob?.Kill();
        _bob = null;
        if (_sprite != null) _sprite.Position = Vector2.Zero;
    }

    private void OnBodyEntered(Node body)
    {
        if (!_active || _collecting || body != _player) return;
        _collecting = true;
        GameAudio.Cue(this, "soul");
        SaveGame.AddSouls(Value);
        GD.Print($"[SOUL] 玩家拾取魂魄 +{Value} souls={SaveGame.Data.Souls}");
        _bob?.Kill();
        if (_sprite != null)
        {
            var tw = CreateTween();
            tw.TweenProperty(_sprite, "scale", _sprite.Scale * 1.6f, 0.12f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tw.Parallel().TweenProperty(_sprite, "modulate:a", 0.0f, 0.12f);
        }
        // 反馈播完回池；SceneTreeTimer 回调带存活防护（同 SpawnDust 教训）
        var field = GetParent() as SoulField;
        GetTree().CreateTimer(0.15).Timeout += () =>
        {
            if (IsInstanceValid(this) && field != null && IsInstanceValid(field)) field.Release(this);
        };
    }
}
