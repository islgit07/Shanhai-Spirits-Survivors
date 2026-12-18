using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-001 山海谷幻灵师（v0.001 俯视平面版）：WASD / 方向键八方向自由移动，
/// 无重力 / 无跳跃——移动只有「朝输入方向加减速 + MoveAndSlide + 夹回世界内」三步。
/// 被障碍和怪物挡住，不被随从挡住（层规则见 GameDefs.LayerActor / LayerSpirit）。
/// @trace PLANE-002 v0.0011 地图效果区：泥地减速、疾风带顺风逆风（IZoneTarget，由 MapZone 在进出时调用）；
/// 灵泉回血走 Heal（全图唯一的回血手段），荆棘走 TakeDamage。
/// @trace MONSTER-001 v0.0007 接入生命与接触伤害：怪物碰到扣血（无敌窗口内忽略），
/// 血量归零即死亡定格，由 GameRoot 延迟切回开始页；伤害数值统一在 GameDefs。
/// </summary>
public partial class Master : CharacterBody2D, IZoneTarget
{
	private static readonly StringName ActLeft = new("move_left");
	private static readonly StringName ActRight = new("move_right");
	private static readonly StringName ActUp = new("move_up");
	private static readonly StringName ActDown = new("move_down");

	private Sprite2D _sprite = null!;
	private float _chillTimer;
	private float _chillRecovery;
	private Color _baseSpriteTint = Colors.White;
	// v0.0014：中毒 DoT（钦原）与击退位移（诸犍）——独立于接触无敌帧
	private float _poisonTimer;     // 剩余中毒时长（>0 即中毒）
	private float _poisonTick;      // 距下一次毒伤跳的倒计时
	private Vector2 _knockback;     // 本帧叠加的击退位移（诸犍吼叫注入）

	public override void _Ready()
	{
		AddToGroup(GameDefs.MasterGroup);
		// 碰撞层写在场景 Player.tscn 里（layer = Actor；mask = 障碍 + 怪物，不含 LayerSpirit——随从永远不挡路），
		// 这样编辑器里显示的与运行时一致，可直接在检查器里改。
		MotionMode = MotionModeEnum.Floating;
		// Visual 在 Player.tscn 里摆（Sprite2D ← 贴图在编辑器里拖 PNG 替换）
		_sprite = GetNodeOrNull<Sprite2D>("Visual");
		if (_sprite == null)
		{
			_sprite = ArtBank.MakeSprite("player", GameDefs.MasterSize);
			_sprite.Name = "Visual";
			AddChild(_sprite);
		}
		_baseSpriteTint = _sprite.Modulate;
	}

	/// <summary>重生 / 冒烟传送辅助：清空当前速度与状态效果（传送后不带旧速度滑出，也不留毒/击退）。</summary>
	public void ResetMotion()
	{
		Velocity = Vector2.Zero;
		_poisonTimer = 0f;
		_poisonTick = 0f;
		_knockback = Vector2.Zero;
	}

	// ---------------------------------------------------------------- 生命与接触伤害（MONSTER-001）
	/// <summary>当前血量（怪物接触扣减，归零即死亡；HUD 经 HealthChanged 重绘）。</summary>
	public int Hp { get; private set; } = GameDefs.MasterMaxHp;

	/// <summary>是否已死亡（死亡定格，停止输入与移动；GameRoot 延迟切回开始页）。</summary>
	public bool Dead { get; private set; }
	public bool Chilled => _chillTimer > 0f;
	/// <summary>FATE-001 本命「隐形」：怪丢失目标看不到主角（接触不再造成伤害），本体半透明。
	/// 由 GameRoot.Fate 置位 / 复位；UnseenSpeedMul 给顶层大强化（隐身时移速 +30%）用。</summary>
	public bool Unseen { get; set; }
	public float UnseenSpeedMul { get; set; } = 1f;
	public bool IsUnseenForSmoke => Unseen;
	public bool Poisoned => _poisonTimer > 0f;

	public void ApplyChill(float duration)
	{
		if (Dead || duration <= 0f || _chillRecovery > 0f) return;
		_chillTimer = Mathf.Max(_chillTimer, duration);
		_chillRecovery = GameDefs.ChillRecovery;
	}

	/// <summary>中毒（钦原接触）：刷新时长；DoT 每 PoisonTickInterval 跳一次、绕过无敌帧。已死亡忽略。</summary>
	public void ApplyPoison(float duration)
	{
		if (Dead || duration <= 0f) return;
		_poisonTimer = Mathf.Max(_poisonTimer, duration);
		if (_poisonTick <= 0f) _poisonTick = GameDefs.PoisonTickInterval;
	}

	/// <summary>击退（诸犍吼叫）：直接叠加一段位移，下一物理帧 MoveAndSlide 时生效；已死亡忽略。</summary>
	public void ApplyKnockback(Vector2 direction, float distance)
	{
		if (Dead || distance <= 0f) return;
		Vector2 d = direction.LengthSquared() > 0.01f ? direction.Normalized() : Vector2.Zero;
		_knockback += d * distance;
	}

	/// <summary>冒烟查询：是否处于中毒状态。</summary>
	public bool IsPoisonedForSmoke => _poisonTimer > 0f;

	/// <summary>
	/// 灼烧扣血口（毕方火区调用）：绕过受击无敌窗口的独立 DoT，与毒伤同口径但无持续状态
	/// （离开火区即停）。血量归零同样触发死亡。
	/// </summary>
	public void BurnTick(int damage)
	{
		if (Dead || damage <= 0 || Hp <= 0) return;
		Hp -= damage;
		if (Hp <= 0)
		{
			Hp = 0;
			Dead = true;
			EmitSignal(SignalName.HealthChanged, Hp);
			EmitSignal(SignalName.Died);
		}
		else EmitSignal(SignalName.HealthChanged, Hp);
	}

	private float _invulnTimer;   // 受击无敌窗口倒计时：期间接触不再扣血

	/// <summary>血量归零（HUD / GameRoot 监听：死亡定格 + 切场景）。</summary>
	[Signal] public delegate void DiedEventHandler();

	/// <summary>血量变化（HUD 监听重绘；参数 = 新血量）。</summary>
	[Signal] public delegate void HealthChangedEventHandler(int newHp);

	/// <summary>
	/// 接触伤害唯一入口（MonsterField 场上的怪物每物理帧调用一次）。
	/// 无敌窗口 / 已死亡 / 非正数伤害直接忽略——扣血节奏完全由 Master 自己掌握，怪物侧无计时器。
	/// </summary>
	public void TakeDamage(int amount)
	{
		if (Dead || _invulnTimer > 0f || amount <= 0) return;
		Hp -= amount;
		if (Hp <= 0)
		{
			Hp = 0;
			Dead = true;
			EmitSignal(SignalName.HealthChanged, Hp);
			EmitSignal(SignalName.Died);
			return;
		}
		_invulnTimer = GameDefs.MasterInvulnTime;
		EmitSignal(SignalName.HealthChanged, Hp);
	}

	/// <summary>是否处于受击无敌窗口内（冒烟在窗口外才能 reliably 再扣一次血）。</summary>
	public bool Invulnerable => _invulnTimer > 0f;

	/// <summary>冒烟专用：让主角受一次伤（走正常受伤流程：扣血、无敌帧、受击特效）。无头环境没有怪能稳定撞到。</summary>
	public void HurtForSmoke(int amount) => TakeDamage(amount);

	/// <summary>冒烟专用：直接设定血量（不触发死亡判定），核对 HUD 与伤害节奏用。</summary>
	public void SetHpForSmoke(int hp)
	{
		Hp = Mathf.Max(1, hp);
		EmitSignal(SignalName.HealthChanged, Hp);
	}

	// ---------------------------------------------------------------- 地图效果区（PLANE-002）
	private int _slowZones;      // 正身处几片泥地里（> 0 即减速）
	private Vector2 _wind;       // 所在疾风带的风向和（没有风 = Zero）

	/// <summary>是否正处在泥地里（移动 ×MudSpeedMul）。</summary>
	public bool InMud => _slowZones > 0;

	/// <summary>效果区进出通知（MapZone 调用）：只维护计数与风向和，移动时读，逐帧零分配。</summary>
	public void ApplyZone(ZoneKind kind, Vector2 windDir, bool enter)
	{
		if (kind == ZoneKind.Mud) _slowZones = Mathf.Max(0, _slowZones + (enter ? 1 : -1));
		else if (kind == ZoneKind.Wind) _wind += enter ? windDir : -windDir;
	}

	/// <summary>
	/// 回血唯一入口（回血宝箱 / 血盘进度吸收调用）。已死亡 / 非正数忽略；不超过上限；HUD 经 HealthChanged 重绘。
	/// </summary>
	public void Heal(int amount)
	{
		if (Dead || amount <= 0 || Hp >= GameDefs.MasterMaxHp) return;
		Hp = Mathf.Min(GameDefs.MasterMaxHp, Hp + amount);
		EmitSignal(SignalName.HealthChanged, Hp);
	}

	/// <summary>把血量升到不大于上限的目标值（血盘进度吸收用，能看见慢慢回满）。</summary>
	public void HealTo(int target)
	{
		if (Dead || target <= Hp) return;
		Hp = Mathf.Min(GameDefs.MasterMaxHp, target);
		EmitSignal(SignalName.HealthChanged, Hp);
	}

	/// <summary>是否正站在某个效果区内（血盘吸收判断玩家是否还在区内）。</summary>
	public bool IsInsideZone(MapZone zone) => _inZone == zone;

	private MapZone? _inZone;

	/// <summary>效果区进出通知（MapZone 调用）：记录当前所在区。</summary>
	public void NoteZone(MapZone zone, bool enter)
	{
		if (enter) _inZone = zone;
		else if (_inZone == zone) _inZone = null;
	}

	/// <summary>
	/// 中毒 DoT（钦原）：时长内每隔 PoisonTickInterval 跳一次伤害，绕过受击无敌帧——
	/// 毒是持续状态，不该被接触无敌窗口吞掉。走 TakeDamage 之外的独立扣血口以免重置无敌计时。
	/// </summary>
	private void TickPoison(float dt)
	{
		if (_poisonTimer <= 0f) return;
		_poisonTimer = Mathf.Max(0f, _poisonTimer - dt);
		_poisonTick -= dt;
		if (_poisonTick > 0f) return;
		_poisonTick = GameDefs.PoisonTickInterval;
		if (Hp <= 0) return;
		Hp -= GameDefs.PoisonDamage;
		if (Hp <= 0)
		{
			Hp = 0;
			Dead = true;
			EmitSignal(SignalName.HealthChanged, Hp);
			EmitSignal(SignalName.Died);
		}
		else EmitSignal(SignalName.HealthChanged, Hp);
	}

	/// <summary>当前朝向：+1 右 / -1 左 / 0 未定（冒烟与表现层读取）。</summary>
	public int Facing { get; private set; }

	public override void _PhysicsProcess(double delta)
	{
		if (Dead) return;   // 死亡定格：停止输入与移动，GameRoot 延迟切回开始页
		float dt = (float)delta;
		_chillTimer = Mathf.Max(0f, _chillTimer - dt);
		_chillRecovery = Mathf.Max(0f, _chillRecovery - dt);
		TickPoison(dt);

		// 八方向输入（GetVector 自带归一化：斜走不会更快）
		Vector2 input = Input.GetVector(ActLeft, ActRight, ActUp, ActDown);
		// 泥地减速；疾风带按自身速度的百分比叠加到输入方向上——站着不动（无输入）不会被吹走
		float speed = GameDefs.MasterMoveSpeed
			* (InMud ? GameDefs.MudSpeedMul : 1f)
			* (Chilled ? GameDefs.ChillSpeedMul : 1f)
			* (Unseen ? UnseenSpeedMul : 1f);   // FATE-001：隐形期间移速
		Vector2 drive = input;
		if (input != Vector2.Zero && _wind != Vector2.Zero) drive += _wind * GameDefs.WindSpeedMul;
		bool braking = drive == Vector2.Zero;
		float rate = braking ? GameDefs.MasterGroundDecel : GameDefs.MasterGroundAccel;
		Velocity = Velocity.MoveToward(drive * speed, rate * dt);
		// 击退位移（诸犍吼叫）：本帧叠加后清零，不写进 Velocity（不污染下一帧的正常移动）
		if (_knockback != Vector2.Zero)
		{
			GlobalPosition += _knockback;
			_knockback = Vector2.Zero;
		}
		MoveAndSlide();
		GlobalPosition = GameDefs.ClampToWorld(GlobalPosition, GameDefs.MasterBodyRadius);

		// 受击无敌帧倒计时 + 染红闪烁反馈（纯视觉，结束恢复原样）
		_invulnTimer = Mathf.Max(0f, _invulnTimer - dt);
		if (_sprite != null)
		{
			// FEEL-001：受击后先整段染红，最后 0.3 秒恢复白色并半透明闪烁
			// v0.0014：中毒染紫（低于受击红、高于减速蓝的优先级）
			bool red = _invulnTimer > 0.3f;
			Color c = red ? GameDefs.MasterHurtTint
				: Poisoned ? GameDefs.PoisonTint
				: Chilled ? GameDefs.ChillTint : _baseSpriteTint;
			_sprite.Modulate = new Color(c.R, c.G, c.B, Unseen ? GameDefs.UnseenAlpha : (_invulnTimer > 0f ? 0.45f : 1f));
		}

		// 朝向：按水平移动方向翻转（player.png 默认朝右）
		if (Velocity.X > 0.05f) Facing = 1;
		else if (Velocity.X < -0.05f) Facing = -1;
		if (_sprite != null) _sprite.FlipH = Facing < 0;
	}
}
