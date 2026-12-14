using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace v0.0014 怪物技能分片（MONSTER-BATCH1/2）：六种新怪的专属行为。
///   狰   = 追近 → 蓄力停步 → 锁定方向高速冲刺（enum FSM）
///   孟极 = 静止潜伏（低辨识度）→ 玩家进圈扑出 → 常态追击
///   足訾 = 不攻击，周期给附近怪加速度 buff（辅助型第一只）
///   诸犍 = 周期把玩家吼退一段（瞬时位移控制）
///   钦原 / 毕方 的接触毒与死亡火区分别走 Master.TickPoison / FireZoneField。
/// 移动主流程在 Monster.Movement.cs，通过 TrySpecial 钩子接管方向/速度；
/// 所有状态在 ResetSkills 里全量重置，遵守对象池规范。
/// </summary>
public partial class Monster
{
	/// <summary>池激活/回收时调用：技能状态全量归零。</summary>
	internal void ResetSkills()
	{
		_phase = SpecialPhase.None;
		_phaseTimer = 0f;
		_specialCooldown = 0f;
		_lockedDir = Vector2.Zero;
		_speedBuffMul = 1f;
		_speedBuffTimer = 0f;
	}

	/// <summary>足訾号角的加速 buff（由同伴遍历调用）；不叠加、只刷新时长。</summary>
	internal void ApplyHornBuff()
	{
		if (!_active || Dead) return;
		_speedBuffMul = GameDefs.HornSpeedMul;
		_speedBuffTimer = GameDefs.HornBuffDuration;
	}

	/// <summary>
	/// 技能钩子：处理本帧技能计时与视觉，返回是否接管移动。
	/// 接管时 out dir/speed 给出方向与速度；不接管时走默认追击。
	/// </summary>
	internal bool TrySpecial(float dt, Vector2 toPlayer, float dist, out Vector2 dir, out float speed)
	{
		dir = Vector2.Zero;
		speed = 0f;
		if (!_active || Dead) return false;

		// 号角加速 buff 衰减（所有怪都可能有，足訾给同伴上加）
		if (_speedBuffTimer > 0f)
		{
			_speedBuffTimer = Mathf.Max(0f, _speedBuffTimer - dt);
			if (_speedBuffTimer <= 0f) _speedBuffMul = 1f;
		}
		_specialCooldown = Mathf.Max(0f, _specialCooldown - dt);

		switch (_kind)
		{
			case MonsterField.ZhengKind:
				return TryZheng(dt, toPlayer, dist, out dir, out speed);
			case MonsterField.MengjiKind:
				return TryMengji(dt, toPlayer, dist, out dir, out speed);
			case MonsterField.ZiyuKind:
				TryZiyu(dt);   // 纯副作用，不接管移动
				return false;
			case MonsterField.ZhujianKind:
				TryZhujian(dt); // 纯副作用，不接管移动
				return false;
			default:
				return false;
		}
	}

	// ---- 狰：追近 → 蓄力 → 冲刺
	private bool TryZheng(float dt, Vector2 toPlayer, float dist, out Vector2 dir, out float speed)
	{
		dir = Vector2.Zero;
		speed = 0f;
		switch (_phase)
		{
			case SpecialPhase.None:
				if (_specialCooldown <= 0f && dist <= GameDefs.DashTriggerRange)
				{
					_phase = SpecialPhase.Charge;
					_phaseTimer = GameDefs.DashChargeTime;
					SetTint(GameDefs.ChargeTint);   // 蓄力预警色
				}
				return false;   // 蓄力前照常追
			case SpecialPhase.Charge:
				_phaseTimer -= dt;
				if (_phaseTimer <= 0f)
				{
					_lockedDir = toPlayer.LengthSquared() > 0.01f ? toPlayer.Normalized() : Vector2.Zero;
					_phase = SpecialPhase.Dash;
					_phaseTimer = GameDefs.DashDuration;
					RestoreTint();
				}
				return true;    // 蓄力期停步（dir=0）
			case SpecialPhase.Dash:
				_phaseTimer -= dt;
				dir = _lockedDir;
				speed = GameDefs.DashSpeed * _speedBuffMul;
				if (_phaseTimer <= 0f)
				{
					_phase = SpecialPhase.None;
					_specialCooldown = GameDefs.DashCooldown;
				}
				return true;    // 冲刺期接管方向+速度
			default:
				return false;
		}
	}

	// ---- 孟极：潜伏 → 扑出 → 常态追击（扑出后不再回潜伏）
	private bool TryMengji(float dt, Vector2 toPlayer, float dist, out Vector2 dir, out float speed)
	{
		dir = Vector2.Zero;
		speed = 0f;
		switch (_phase)
		{
			case SpecialPhase.None:
				_phase = SpecialPhase.Lurk;
				SetTint(GameDefs.LurkTint);   // 潜伏低辨识度
				return false;
			case SpecialPhase.Lurk:
				if (dist <= GameDefs.LurkTriggerRange)
				{
					_lockedDir = toPlayer.LengthSquared() > 0.01f ? toPlayer.Normalized() : Vector2.Zero;
					_phase = SpecialPhase.Pounce;
					_phaseTimer = GameDefs.DashDuration;
					RestoreTint();
				}
				return true;    // 潜伏静止
			case SpecialPhase.Pounce:
				_phaseTimer -= dt;
				dir = _lockedDir;
				speed = GameDefs.DashSpeed * _speedBuffMul;
				if (_phaseTimer <= 0f) _phase = SpecialPhase.None;  // 转常态追击，不再潜伏
				return true;
			default:
				return false;
		}
	}

	// ---- 足訾：周期给附近怪加速（不攻击，靠 group 查询；只在触发帧查一次）
	private void TryZiyu(float dt)
	{
		if (_specialCooldown > 0f) return;
		_specialCooldown = GameDefs.HornInterval;
		SetTint(GameDefs.HornTint);
		foreach (Node node in GetTree().GetNodesInGroup(GameDefs.EnemyGroup))
		{
			if (node is not Monster other || other == this || !other.Active || other.Dead) continue;
			if (GlobalPosition.DistanceSquaredTo(other.GlobalPosition) <= GameDefs.HornRadius * GameDefs.HornRadius)
				other.ApplyHornBuff();
		}
	}

	// ---- 诸犍：周期把玩家吼退（瞬时位移，短暂无敌由 Master 的受击窗口兼顾）
	private void TryZhujian(float dt)
	{
		if (_specialCooldown > 0f || _player == null || !IsInstanceValid(_player)) return;
		if (GlobalPosition.DistanceSquaredTo(_player.GlobalPosition) > GameDefs.RoarRadius * GameDefs.RoarRadius) return;
		_specialCooldown = GameDefs.RoarInterval;
		SetTint(GameDefs.RoarTint);
		_player.ApplyKnockback(_player.GlobalPosition - GlobalPosition, GameDefs.RoarKnockback);
	}

	// ---- 视觉：临时染色 / 还原（按 kind 的基础色）
	private void SetTint(Color tint)
	{
		if (_sprite != null) _sprite.Modulate = tint;
	}

	private void RestoreTint()
	{
		if (_sprite != null) _sprite.Modulate = TintFor(_kind);
	}

	/// <summary>接触玩家时的额外效果（钦原施毒）；足訾是辅助怪，由 Movement 跳过接触伤害。</summary>
	internal void OnContactPlayer()
	{
		if (_kind == MonsterField.QinyuanKind) _player?.ApplyPoison(GameDefs.PoisonDuration);
	}

	/// <summary>足訾不造成接触伤害（辅助怪）。</summary>
	internal bool DealsContactDamage => _kind != MonsterField.ZiyuKind;

	/// <summary>当前速度倍率（含号角 buff）。</summary>
	internal float SpeedMultiplier => _speedBuffMul;

	/// <summary>冒烟查询：当前技能阶段（None/Charge/Dash/Lurk/Pounce）。</summary>
	public string PhaseForSmoke => _phase.ToString();
	/// <summary>冒烟查询：是否带着号角加速 buff。</summary>
	public bool HasHornBuffForSmoke => _speedBuffMul > 1f;
	/// <summary>冒烟查询：直接施加号角 buff（冒烟验证用，正常流程由足訾遍历施加）。</summary>
	public void ApplyHornBuffForSmoke() => ApplyHornBuff();
}
