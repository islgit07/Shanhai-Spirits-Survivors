using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace FATE-001 怪物的「倒戈」与「失明」分片（v0.0021）。
/// · 倒戈（IsAlly）：本命技能「吸收」永久收服，或灵兽「颠倒」短暂蛊惑。倒戈的怪离开 Active
///   （波次结算、随从选靶都不再把它当敌人），改由本分片驱动：追最近的敌怪、贴身互殴；
///   被打死就走正常死亡链路（掉魂魄 + MonsterKilled）。
/// · 失明（Blind）：烛龙「迷雾」或主角「隐形」期间，怪丢失目标——不追、不放技能、不造成接触伤害。
/// 两个状态都在 Activate / Deactivate 全量重置（池规范）。
/// </summary>
public partial class Monster
{
	private bool _isAlly;
	private float _allyEndsAt;      // 倒戈截止的游戏时间（吸收 = 正无穷）
	private float _allyStrikeCd;
	private float _allyHurtCd;
	private float _blindTimer;
	private MonsterField? _allyField;    // 倒戈期间所属的怪物池
	private Node? _lastAttacker;    // 最后一下是谁打的（击杀归因：吞噬回血）

	/// <summary>已倒戈为己方单位（不在 MonsterField.Active 里，在 Allies 里）。</summary>
	public bool IsAlly => _isAlly;
	/// <summary>丢失目标中（迷雾 / 主角隐形）。</summary>
	public bool Blind => _blindTimer > 0f;
	/// <summary>把它打死的来源（死亡信号里读：随从近战 = SpiritPet 下的组件，否则为空）。</summary>
	public Node? LastAttacker => _lastAttacker;

	/// <summary>当前应染的颜色：倒戈 = 原色偏青绿，其余 = 种类色。</summary>
	private Color CurrentTint => _isAlly ? TintFor(_kind) * new Color(0.6f, 1.15f, 0.9f) : TintFor(_kind);

	/// <summary>倒戈为己方；duration 秒后变回敌人（正无穷 = 永久）。由 MonsterField 调用并登记到 Allies。</summary>
	internal void TurnAlly(MonsterField field, float duration, int bonusHp)
	{
		_allyField = field;
		_isAlly = true;
		_allyEndsAt = float.IsInfinity(duration) ? float.PositiveInfinity : (float)Time.GetTicksMsec() / 1000f + duration;
		_allyStrikeCd = 0f;
		_allyHurtCd = 0f;
		_touchingPlayer = false;
		_shot.Cancel();
		if (bonusHp > 0) Hp += bonusHp;
		if (_sprite != null) _sprite.Modulate = CurrentTint;
	}

	/// <summary>倒戈到期：变回敌人（MonsterField 把它挪回 Active）。</summary>
	internal void TurnBack()
	{
		_isAlly = false;
		_allyEndsAt = 0f;
		_blindTimer = 0f;
		if (_sprite != null) _sprite.Modulate = TintFor(_kind);
	}

	/// <summary>让这只怪丢失目标 seconds 秒（取较长者，不叠加）。</summary>
	public void MarkBlind(float seconds)
	{
		_blindTimer = Mathf.Max(_blindTimer, seconds);
	}

	private void ResetAllyAndBlind()
	{
		_isAlly = false;
		_allyEndsAt = 0f;
		_allyStrikeCd = 0f;
		_allyField = null;
		_allyHurtCd = 0f;
		_blindTimer = 0f;
		_lastAttacker = null;
	}

	/// <summary>
	/// 倒戈单位每帧：找最近的敌怪 → 追到贴身 → 每 AllyStrikeInterval 打 1 下；
	/// 贴身的敌怪同样 每 AllyHurtInterval 反打它 1 下（围的怪越多掉血越快）——这就是「有血量，被打死就消失」。
	/// 没有敌怪时慢步跟着主角。
	/// </summary>
	private void TickAlly(float dt)
	{
		MonsterField? field = MonsterFieldInstance;
		if (field == null) return;

		if (_allyEndsAt != float.PositiveInfinity && Time.GetTicksMsec() / 1000.0 >= _allyEndsAt)
		{
			field.RevertAlly(this);
			return;
		}

		Vector2 pos = GlobalPosition;
		Monster? nearest = null;
		float best = GameDefs.AllyEngageRange * GameDefs.AllyEngageRange;
		var enemies = field.Active;
		for (int i = 0; i < enemies.Count; i++)
		{
			if (enemies[i].Dead) continue;
			float d = pos.DistanceSquaredTo(enemies[i].GlobalPosition);
			if (d < best)
			{
				best = d;
				nearest = enemies[i];
			}
		}

		Vector2 dir;
		if (nearest != null)
		{
			float dist = Mathf.Sqrt(best);
			dir = dist > 0.01f ? (nearest.GlobalPosition - pos) / dist : Vector2.Zero;
			if (dist <= GameDefs.AllyStrikeRange)
			{
				dir = Vector2.Zero;
				_allyStrikeCd -= dt;
				if (_allyStrikeCd <= 0f)
				{
					_allyStrikeCd = GameDefs.AllyStrikeInterval;
					nearest.TakeDamage(GameDefs.AllyStrikeAmount, this);
				}
			}
		}
		else
		{
			Vector2 toPlayer = _player!.GlobalPosition - pos;
			float dist = toPlayer.Length();
			dir = dist > GameDefs.AllyFollowDist && dist > 0.01f ? toPlayer / dist : Vector2.Zero;
		}

		// 被围殴：贴身的敌怪数决定掉血速度
		_allyHurtCd -= dt;
		if (_allyHurtCd <= 0f)
		{
			int touching = 0;
			float reach = GameDefs.AllyStrikeRange * 1.35f;
			for (int i = 0; i < enemies.Count; i++)
				if (!enemies[i].Dead && pos.DistanceSquaredTo(enemies[i].GlobalPosition) <= reach * reach) touching++;
			if (touching > 0)
			{
				_allyHurtCd = GameDefs.AllyHurtInterval / Mathf.Min(touching, GameDefs.AllyHurtStackMax);
				TakeDamage(GameDefs.AllyHurtAmount, null);
				if (Dead) return;   // 被围殴致死：已走死亡链路，不再移动
			}
		}

		Velocity = dir * GameDefs.AllyMoveSpeed;
		MoveAndSlide();
		GlobalPosition = GameDefs.ClampToWorld(GlobalPosition, BodyRadius);
		if (_sprite != null && Mathf.Abs(Velocity.X) > 0.05f) _sprite.FlipH = Velocity.X < 0f;
	}

	private MonsterField? MonsterFieldInstance => IsInstanceValid(_allyField) ? _allyField : null;

	/// <summary>本帧是否丢失目标：迷雾计时递减；或主角正在隐形（本命「隐形」）。</summary>
	private bool IsBlindToPlayer(float dt)
	{
		_blindTimer = Mathf.Max(0f, _blindTimer - dt);
		return _blindTimer > 0f || (_player != null && _player.Unseen);
	}
}
