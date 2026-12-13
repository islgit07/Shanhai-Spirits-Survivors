using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-001 平面追击怪（v0.001，MONSTER-001 的俯视平面版）：朝玩家二维直追，
/// 被障碍挡住时靠 MoveAndSlide 沿边滑行；正面顶在障碍上滑不动超过 MonsterStuckTime，
/// 就沿切线方向绕行一段时间（MonsterStuckJumpCooldown 内不重复触发）。
/// 怪与怪、怪与随从互不碰撞（mask 只有障碍）——为以后大量刷怪留出的余量；
/// 接触伤害走 Touch 感应区（BodyEntered / BodyExited 信号维护，逐帧零查询）。
/// 实例由 MonsterField 对象池管理：激活时全量重置状态，回收时隐藏并移出屏外，
/// 正常游玩绝不 Instantiate / QueueFree（GodotPrompter 池化规范）。
/// </summary>
public partial class Monster : CharacterBody2D, IZoneTarget
{
    private Master? _player;
    private bool _active;
    private bool _touchingPlayer;   // Touch 感应区与玩家重叠
    private float _stuckTime;       // 想走却走不动的累计时长
    private float _steerTime;       // 剩余绕行时长（> 0 时沿切线走）
    private float _steerSide = 1f;  // 绕行方向：+1 逆时针 / -1 顺时针
    private int _slowZones;       // 正身处几片泥地里（效果区，与主角同口径）
    private Vector2 _wind;        // 所在疾风带的风向和
    private Sprite2D? _sprite;
    private Tween? _fxTween;        // 受击闪烁 / 死亡淡出共用（互斥，后启动的先 Kill 前一个）
    private Vector2 _baseSpriteScale = Vector2.One;   // 贴图在场景里的缩放（monster_shambler.tscn 已存好；死亡淡出改缩放后由 Activate 还原）
    private CpuParticles2D? _burst;    // 死亡粒子发射器（FEEL-001）

    /// <summary>当前血量（随从近战扣减，归零即死亡：停 AI、掉魂魄、淡出回池）。</summary>
    public int Hp { get; private set; } = GameDefs.MonsterHp;

    /// <summary>是否已死亡（停 AI / 停接触伤害；淡出由 BeginDeath 驱动，回池归 MonsterField）。</summary>
    public bool Dead { get; private set; }

    /// <summary>血量归零（MonsterField 监听：移出 Active、掉魂魄、淡出后回池）。</summary>
    [Signal] public delegate void DiedEventHandler();

    /// <summary>是否正处在泥地里（移动 ×MudSpeedMul）。</summary>
    public bool InMud => _slowZones > 0;

    /// <summary>效果区进出通知（MapZone 调用）：与 Master 同口径，只维护计数与风向和。</summary>
    public void ApplyZone(ZoneKind kind, Vector2 windDir, bool enter)
    {
        if (kind == ZoneKind.Mud) _slowZones = Mathf.Max(0, _slowZones + (enter ? 1 : -1));
        else if (kind == ZoneKind.Wind) _wind += enter ? windDir : -windDir;
    }

    /// <summary>
    /// 脚底碰撞圆半径：以场景文件 monster_shambler.tscn 里的 CircleShape2D 为准（可以直接在 Godot 编辑器里调，
    /// 不用改代码）。第一只怪 Ready 时读出来；刷怪落点避让、夹世界边界都跟着它走。
    /// </summary>
    public static float BodyRadius { get; private set; } = GameDefs.MonsterBodyRadius;

    /// <summary>是否处于激活（场上追击）状态（池诊断 / 冒烟读取）。</summary>
    public bool Active => _active;

    public override void _Ready()
    {
        AddToGroup(GameDefs.EnemyGroup);
        // layer = Actor：主角 mask 含它，所以主角会被怪顶住；mask 只有障碍——怪与怪、怪与随从互不碰撞
        CollisionLayer = GameDefs.LayerActor;
        CollisionMask = GameDefs.LayerSolid;
        MotionMode = MotionModeEnum.Floating;
        // 圆或胶囊都认（胶囊取它的半径）；以编辑器里调好的场景为准
        switch (GetNodeOrNull<CollisionShape2D>("CollisionShape2D")?.Shape)
        {
            case CircleShape2D circle:
                BodyRadius = circle.Radius;
                break;
            case CapsuleShape2D capsule:
                BodyRadius = capsule.Radius;
                break;
        }
        // 贴图大小以场景为准：缩小写在 monster_shambler.tscn 的 Sprite2D.scale 里（高 0.9 格），代码不再缩放——
        // 这样编辑器里看到的怪就是游戏里的大小，碰撞体可以直接围着它画。
        _sprite = GetNodeOrNull<Sprite2D>("Sprite2D");
        if (_sprite != null) _baseSpriteScale = _sprite.Scale;
        var touch = GetNodeOrNull<Area2D>("Touch");
        if (touch != null)
        {
            touch.BodyEntered += OnTouchEntered;
            touch.BodyExited += OnTouchExited;
        }
        Deactivate();
        // FEEL-001 死亡粒子：每只怪自带一个一次性发射器（随池复用，游玩中零 Instantiate），
        // 平时不发射，死亡那一刻在原地炸开一小团
        _burst = new CpuParticles2D
        {
            Name = "DeathBurst",
            Emitting = false,
            OneShot = true,
            Explosiveness = 1f,
            Amount = GameDefs.MonsterDeathBurstCount,
            Lifetime = GameDefs.MonsterDeathBurstLife,
            Direction = Vector2.Zero,
            Spread = 180f,
            Gravity = Vector2.Zero,
            InitialVelocityMin = 1.6f,
            InitialVelocityMax = 3.6f,
            ScaleAmountMin = 0.07f,
            ScaleAmountMax = 0.15f,
            Color = GameDefs.MonsterDeathBurstTint,
            Texture = ArtBank.PlainTexture(),
        };
        AddChild(_burst);
    }

    /// <summary>贴图在世界里的实际高度（格）= 贴图高度 × 场景里的缩放；冒烟核对「场景里多大游戏里就多大」用。</summary>
    public float SpriteWorldHeight => _sprite?.Texture is Texture2D tex ? tex.GetHeight() * _baseSpriteScale.Y : 0f;

    /// <summary>死亡粒子正在发射（冒烟核对死亡特效用）。</summary>
    public bool DeathBurstEmitting => _burst != null && _burst.Emitting;

    /// <summary>池激活：全量重置状态（GodotPrompter 池规范——位置由池先设好），接入追击目标。</summary>
    public void Activate(Master player)
    {
        _player = player;
        _touchingPlayer = false;
        _stuckTime = 0f;
        _steerTime = 0f;
        _slowZones = 0;     // 效果区状态全量重置（池规范）
        _wind = Vector2.Zero;
        Velocity = Vector2.Zero;
        Hp = GameDefs.MonsterHp;
        Dead = false;
        _fxTween?.Kill();
        _fxTween = null;
        if (_sprite != null)
        {
            _sprite.FlipH = false;
            _sprite.Modulate = Colors.White;
            _sprite.Scale = _baseSpriteScale;
        }
        _active = true;
        Visible = true;
        if (_burst != null) _burst.Emitting = false;   // 上一次死亡的粒子不留到这一条命
        SetPhysicsProcess(true);
    }

    /// <summary>池回收：停处理、隐藏；位置由池统一挪到屏外。正常游玩绝不 QueueFree。</summary>
    public void Deactivate()
    {
        _active = false;
        _touchingPlayer = false;
        Velocity = Vector2.Zero;
        Visible = false;
        SetPhysicsProcess(false);
    }

    /// <summary>
    /// 受击入口（随从近战组件调用）。无无敌帧——多只随从同时命中可叠加；
    /// 受击白闪反馈（HDR 提亮后回落）；血量归零 → Dead + Died（MonsterField 掉魂魄并回池）。
    /// </summary>
    public void TakeDamage(int amount)
    {
        if (Dead || amount <= 0) return;
        Hp -= amount;
        if (_sprite != null)
        {
            _fxTween?.Kill();
            _fxTween = CreateTween();
            _fxTween.TweenProperty(_sprite, "modulate", Colors.White, 0.12f)
                .From(new Color(2.2f, 2.2f, 2.2f, 1f));
        }
        if (Hp > 0) return;
        Hp = 0;
        Dead = true;
        EmitSignal(SignalName.Died);
    }

    /// <summary>死亡淡出（MonsterField 在 Died 后调用）：停处理，缩小淡出；回池由 MonsterField 定时器执行。</summary>
    public void BeginDeath()
    {
        SetPhysicsProcess(false);
        _fxTween?.Kill();
        if (_burst != null) _burst.Restart();   // FEEL-001：原地炸开一团粒子
        if (_sprite == null) return;
        _fxTween = CreateTween();
        _fxTween.SetParallel(true);
        _fxTween.TweenProperty(_sprite, "modulate:a", 0.0f, GameDefs.MonsterDeathFadeTime);
        _fxTween.TweenProperty(_sprite, "scale", _baseSpriteScale * 0.4f, GameDefs.MonsterDeathFadeTime)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_active || Dead || _player == null || !IsInstanceValid(_player)) return;
        float dt = (float)delta;

        // ---- 追击方向：朝玩家直追；正在绕行时沿切线走
        Vector2 toPlayer = _player.GlobalPosition - GlobalPosition;
        Vector2 chase = toPlayer.LengthSquared() > 0.01f ? toPlayer.Normalized() : Vector2.Zero;
        _steerTime = Mathf.Max(0f, _steerTime - dt);
        Vector2 dir = _steerTime > 0f ? chase.Orthogonal() * _steerSide : chase;
        // 泥地减速；疾风带按自身速度的百分比叠加（怪 +0.9 / −0.9，逆风仍能慢慢挪进来，不会卡在波次外）
        float speed = GameDefs.MonsterMoveSpeed * (InMud ? GameDefs.MudSpeedMul : 1f);
        Velocity = dir * speed;
        if (dir != Vector2.Zero && _wind != Vector2.Zero) Velocity += _wind * (GameDefs.WindSpeedMul * speed);
        MoveAndSlide();
        GlobalPosition = GameDefs.ClampToWorld(GlobalPosition, BodyRadius);

        // ---- 卡住检测：想走却几乎没动（正面顶在障碍上，滑行也滑不动）→ 选一侧开始绕行
        if (dir != Vector2.Zero && GetRealVelocity().LengthSquared() < 0.04f)
        {
            _stuckTime += dt;
            if (_stuckTime > GameDefs.MonsterStuckTime && _steerTime <= 0f)
            {
                // 固定按「玩家在左边还是右边」选绕行侧：同一只怪每次都绕同一方向，不会左右互搏
                _steerSide = toPlayer.X >= 0f ? 1f : -1f;
                _steerTime = GameDefs.MonsterSteerTime;
                _stuckTime = 0f;
            }
        }
        else _stuckTime = 0f;

        // ---- 接触伤害：每帧尝试一次，无敌窗口由 Master 消化（怪侧无计时器、零分配）
        if (_touchingPlayer)
            _player.TakeDamage(GameDefs.MonsterContactDamage);

        // ---- 朝向：按水平移动方向（enemy_shambler.png 素材默认朝右）
        if (_sprite != null && Mathf.Abs(Velocity.X) > 0.05f)
            _sprite.FlipH = Velocity.X < 0f;
    }

    private void OnTouchEntered(Node body)
    {
        if (body == _player) _touchingPlayer = true;
    }

    private void OnTouchExited(Node body)
    {
        if (body == _player) _touchingPlayer = false;
    }
}
