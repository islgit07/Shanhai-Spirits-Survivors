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
	private GpuParticles2D? _burst;    // 死亡粒子发射器（FEEL-001）
	private Polygon2D? _armorBadge;
	private Polygon2D _slowMark = null!;
	private MonsterShot _shot = null!;
	private Texture2D _normalTexture = null!;
	[Export] public Texture2D ArmorTexture { get; set; } = null!;
	[Export] public Texture2D RangedTexture { get; set; } = null!;
	[Export] public Texture2D SlowTexture { get; set; } = null!;
	private int _kind;
	private int _armor;
	private float _attackCooldown;
	public bool Aiming => _shot.Visible;

	// v0.0014 技能状态（狰突进 / 孟极伏击 / 足訾号角 / 诸犍吼退 / 号角加速 buff）
	internal enum SpecialPhase { None, Charge, Dash, Lurk, Pounce }
	internal SpecialPhase _phase;
	internal float _phaseTimer;      // 当前阶段剩余时间
	internal float _specialCooldown; // 技能触发冷却
	internal Vector2 _lockedDir;     // 冲刺/扑出锁定的方向
	internal float _speedBuffMul = 1f;   // 足訾号角给的加速倍数（1=无 buff）
	internal float _speedBuffTimer;  // buff 剩余时长

	/// <summary>当前血量（随从近战扣减，归零即死亡：停 AI、掉魂魄、淡出回池）。</summary>
	public int Hp { get; private set; } = GameDefs.MonsterHp;
	public int Kind => _kind;
	public int Armor => _armor;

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
	/// 脚底碰撞圆半径：以场景文件 monster_shambler.tscn 里的碰撞形状为准（可以直接在 Godot 编辑器里调，
	/// 不用改代码）。Ready 时读出来；刷怪落点避让、夹世界边界都跟着它走。
	/// </summary>
	public float BodyRadius { get; private set; } = GameDefs.MonsterBodyRadius;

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
		_shot = GetNode<MonsterShot>("Shot");
		_slowMark = GetNode<Polygon2D>("SlowMark");
		_normalTexture = _sprite!.Texture;
		Deactivate();
		// FEEL-001 死亡粒子：发射器是场景里的 DeathBurst 节点（monster_shambler.tscn，编辑器里可调），
		// 随池复用；平时不发射，死亡那一刻在原地炸开一小团
		_burst = GetNodeOrNull<GpuParticles2D>("DeathBurst");
		_armorBadge = GetNodeOrNull<Polygon2D>("ArmorBadge");
	}

	/// <summary>贴图在世界里的实际高度（格）= 贴图高度 × 场景里的缩放；冒烟核对「场景里多大游戏里就多大」用。</summary>
	public float SpriteWorldHeight => _sprite?.Texture is Texture2D tex ? tex.GetHeight() * _baseSpriteScale.Y : 0f;

	/// <summary>死亡粒子正在发射（冒烟核对死亡特效用）。</summary>
	public bool DeathBurstEmitting => _burst != null && _burst.Emitting;

	/// <summary>池激活：全量重置状态（GodotPrompter 池规范——位置由池先设好），接入追击目标。</summary>
	public void Activate(Master player, int kind = MonsterField.ShamblerKind)
	{
		_player = player;
		_kind = kind;
		_armor = kind == MonsterField.ArmorKind ? GameDefs.MonsterArmor : 0;
		_attackCooldown = GameDefs.RangedCooldown * 0.5f;
		_slowMark.Visible = kind == MonsterField.SlowKind;
		_touchingPlayer = false;
		_stuckTime = 0f;
		_steerTime = 0f;
		_slowZones = 0;     // 效果区状态全量重置（池规范）
		_wind = Vector2.Zero;
		ResetSkills();
		ResetAllyAndBlind();   // FATE-001：倒戈 / 失明全量重置（池规范）
		Velocity = Vector2.Zero;
		int wave = GameRoot.Instance?.Night.Wave ?? 1;
		Hp = GameDefs.MonsterHpForWave(wave);
		Dead = false;
		_fxTween?.Kill();
		_fxTween = null;
		if (_sprite != null)
		{
			_sprite.FlipH = false;
			_sprite.Texture = kind switch
			{
				MonsterField.ArmorKind => ArmorTexture,
				MonsterField.RangedKind => RangedTexture,
				MonsterField.SlowKind => SlowTexture,
				_ => _normalTexture,
			};
			_sprite.Scale = _baseSpriteScale;
			_sprite.Modulate = TintFor(kind);
		}
		if (_armorBadge != null) _armorBadge.Visible = _armor > 0;
		_active = true;
		Visible = true;
		if (_burst != null) _burst.Emitting = false;   // 上一次死亡的粒子不留到这一条命
		SetPhysicsProcess(true);
	}

	/// <summary>池回收：停处理、隐藏；位置由池统一挪到屏外。正常游玩绝不 QueueFree。</summary>
	public void Deactivate()
	{
		_active = false;
		_shot.Cancel();
		_armor = 0;
		ResetSkills();
		ResetAllyAndBlind();
		_touchingPlayer = false;
		Velocity = Vector2.Zero;
		Visible = false;
		SetPhysicsProcess(false);
	}

	/// <summary>
	/// 受击入口（随从近战组件调用）。无无敌帧——多只随从同时命中可叠加；
	/// 受击白闪反馈（HDR 提亮后回落）；血量归零 → Dead + Died（MonsterField 掉魂魄并回池）。
	/// </summary>
	public void TakeDamage(int amount, Node? source = null)
	{
		if (!_active || Dead || amount <= 0) return;
		if (source != null) _lastAttacker = source;   // FATE-001：击杀归因（吞噬回血）
		GameAudio.Cue(this, "hit");
		if (_armor > 0)
		{
			_armor--;
			if (_armorBadge != null) _armorBadge.Visible = _armor > 0;
		}
		else Hp -= amount;
		if (_sprite != null)
		{
			_fxTween?.Kill();
			_fxTween = CreateTween();
			_fxTween.TweenProperty(_sprite, "modulate", CurrentTint, 0.12f)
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
		Dead = true;
		_shot.Cancel();
		_slowMark.Visible = false;
		if (_armorBadge != null) _armorBadge.Visible = false;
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

	private static Color TintFor(int kind) => kind switch
	{
		MonsterField.ArmorKind => new Color(0.91f, 0.78f, 0.58f),
		MonsterField.RangedKind => new Color(1f, 0.69f, 0.82f),
		MonsterField.SlowKind => new Color(0.68f, 0.91f, 1f),
		MonsterField.ZhengKind => new Color(0.95f, 0.55f, 0.35f),   // 狰 赤豹
		MonsterField.QinyuanKind => new Color(0.72f, 0.42f, 0.92f), // 钦原 毒蜂
		MonsterField.BifangKind => new Color(1f, 0.65f, 0.25f),     // 毕方 火鸟
		MonsterField.MengjiKind => new Color(0.82f, 0.86f, 0.9f),   // 孟极 白文豹
		MonsterField.ZiyuKind => new Color(0.98f, 0.86f, 0.45f),    // 足訾 号角
		MonsterField.ZhujianKind => new Color(0.9f, 0.5f, 0.78f),   // 诸犍 吼叫
		_ => Colors.White,
	};
}
