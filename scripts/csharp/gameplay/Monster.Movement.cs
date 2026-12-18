using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-001 / MONSTER-001 怪的移动分片（从 Monster.cs 按职责拆出，行为不变）：
/// 二维直追 → 被障碍挡住沿切线绕行 → 卡住检测转向；远程怪进射程停下开火；
/// 接触伤害与朝向也在这里。字段与生命周期仍在主文件 Monster.cs（partial 共享）。
/// </summary>
public partial class Monster
{
	public override void _PhysicsProcess(double delta)
	{
		if (!_active || Dead || _player == null || !IsInstanceValid(_player)) return;
		float dt = (float)delta;
		if (_isAlly) { TickAlly(dt); return; }   // FATE-001：倒戈单位走 Monster.Ally.cs
		bool blind = IsBlindToPlayer(dt);        // FATE-001：迷雾 / 主角隐形 → 丢失目标

		// ---- 追击方向：朝玩家直追；正在绕行时沿切线走
		Vector2 toPlayer = _player.GlobalPosition - GlobalPosition;
		float dist = toPlayer.Length();
		Vector2 chase = toPlayer.LengthSquared() > 0.01f ? toPlayer.Normalized() : Vector2.Zero;
		_steerTime = Mathf.Max(0f, _steerTime - dt);
		Vector2 dir = _steerTime > 0f ? chase.Orthogonal() * _steerSide : chase;

		// v0.0014：技能钩子——狰的蓄力/冲刺、孟极的潜伏/扑出会接管移动；
		// 足訾/诸犍只做周期副作用返回 false。钦原/毕方走默认追击。
		Vector2 specialDir = Vector2.Zero;
		float specialSpeed = 0f;
		bool specialMoves = !blind && TrySpecial(dt, toPlayer, dist, out specialDir, out specialSpeed);

		if (_kind == MonsterField.RangedKind)
		{
			_attackCooldown = Mathf.Max(0f, _attackCooldown - dt);
			_shot.Advance(dt, _player);
			if (toPlayer.LengthSquared() <= GameDefs.RangedReach * GameDefs.RangedReach)
			{
				dir = Vector2.Zero;
				if (_attackCooldown <= 0f && !Aiming && !blind)
				{
					_shot.Launch(GlobalPosition, _player.GlobalPosition);
					_attackCooldown = GameDefs.RangedCooldown;
				}
			}
		}
		// 泥地减速；疾风带按自身速度的百分比叠加（怪 +0.9 / −0.9，逆风仍能慢慢挪进来，不会卡在波次外）
		// 号角 buff 加速-all kinds；狰/孟极冲刺期用技能自带速度。
		float speed = specialMoves ? specialSpeed
			: GameDefs.MonsterMoveSpeed * (InMud ? GameDefs.MudSpeedMul : 1f) * SpeedMultiplier;
		if (specialMoves) dir = specialDir;
		if (blind) dir = Vector2.Zero;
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
		// v0.0014：足訾（辅助怪）不造成伤害；钦原接触施毒走 OnContactPlayer；冰夷仍减速。
		if (_touchingPlayer && _kind != MonsterField.RangedKind && DealsContactDamage && !blind)
		{
			if (_kind == MonsterField.SlowKind) _player.ApplyChill(GameDefs.ChillDuration);
			if (_kind == MonsterField.QinyuanKind) OnContactPlayer();
			_player.TakeDamage(GameDefs.MonsterContactDamage);
		}
		float facing = _kind == MonsterField.RangedKind ? toPlayer.X : Velocity.X;
		if (_sprite != null && Mathf.Abs(facing) > 0.05f) _sprite.FlipH = facing < 0f;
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
