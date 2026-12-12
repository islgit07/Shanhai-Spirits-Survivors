using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-001 随从跟随（v0.001 俯视平面版，SPIRIT-FOLLOW 的重写）。
/// 参考 BoneraiserGodot 的 Minion 编队逻辑，平面口径：
///
///   · 个人落点：绕主角一圈按黄金角散布，半径按序号外扩，任意数量都散得开。
///   · 闲逛漂移：每 1.2~2.8 秒换一个 ±范围 的小目标，平滑过去，不是死跟。
///   · 越远越快：速度 = Base + 距离 × CatchUp，封顶 MaxSpeed；死区内停。
///   · 让路：主角前进方向的通道里有随从 → 让到侧后方；贴太近 → 径向退开。
///   · 战斗位移：近战组件写 CombatWish（朝怪偏移），让路时优先让路。
///   · 掉队召回：距离超过 SpiritFollowTeleportDist 直接回到落点。
///
/// 幻灵不参与物理碰撞（SpiritPet 的 mask = 0）：穿障碍、穿怪、穿主角，位置直接积分——
/// 平面世界因此完全不需要寻路。与主角 / 同伴不重叠靠每帧一次圆分离兜底。
/// 本组件只驱动移动与朝向，不产生伤害 / 技能 / 数值。
/// </summary>
public partial class SpiritFollow : Node
{
    private SpiritPet _pet = null!;
    private SpiritFollowGroup? _group;
    private Node2D? _target;
    private Vector2 _slotOffset;
    private Vector2 _wander;
    private Vector2 _wanderGoal;
    private Vector2 _vel;
    private float _wanderT;
    private float _phase;

    /// <summary>是否已接入跟随（UI 预览里保持 false，实体静止）。</summary>
    public bool Enabled { get; private set; }

    /// <summary>到「本帧想去的位置」的距离（冒烟核对跟随收敛用）。</summary>
    public float LastDistance { get; private set; }

    /// <summary>
    /// 战斗位移愿望：由随从的近战战斗组件每帧写入（怪在迎击范围内但超出攻击范围时输出朝怪偏移），
    /// 本文件只做被动叠加——以字段注入而非类型引用，保持「战斗逻辑不进跟随文件」的自检边界。
    /// </summary>
    public Vector2 CombatWish;

    public override void _Ready()
    {
        _pet = GetParent<SpiritPet>();
        _group = _pet.GetParentOrNull<SpiritFollowGroup>();   // 同伴分离要遍历队伍；UI 预览没有队伍
        // 先于主角处理：让路与分离在本帧先行
        ProcessPhysicsPriority = -10;
        SetPhysicsProcess(false);
    }

    /// <summary>接入跟随：target = 主角（或以后的其他跟随对象），slotIndex 决定个人落点。</summary>
    public void Enable(Node2D target, int slotIndex)
    {
        _target = target;
        _slotOffset = SlotOffset(slotIndex);
        _wander = Vector2.Zero;
        _wanderGoal = Vector2.Zero;
        _wanderT = 0f;
        _vel = Vector2.Zero;
        _phase = slotIndex * 0.7f;   // 不同相位，呼吸不同步
        Enabled = true;
        SetPhysicsProcess(true);
    }

    public void Disable()
    {
        Enabled = false;
        _target = null;
        SetPhysicsProcess(false);
    }

    /// <summary>立即贴到落点（生成 / 瞬移用，避免新实体从远处跑过来）。</summary>
    public void SnapToTarget()
    {
        if (_target == null || !IsInstanceValid(_target)) return;
        _pet.GlobalPosition = _target.GlobalPosition + _slotOffset;
        _vel = Vector2.Zero;
        _pet.Velocity = Vector2.Zero;
    }

    /// <summary>
    /// 个人落点：黄金角环绕 + 半径按序号外扩。相邻序号夹角 137.5°，
    /// 前几只的两两间距都 ≥ 碰撞宽 SpiritBodyWidth，一生成就不会互相挤。
    /// </summary>
    public static Vector2 SlotOffset(int index)
    {
        float ang = Mathf.PosMod(index * 2.39996f, Mathf.Tau);
        float rad = GameDefs.SpiritRingRadius + index * GameDefs.SpiritRingStep;
        return new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Enabled || _target == null || !IsInstanceValid(_target)) return;
        float dt = (float)delta;
        Vector2 playerPos = _target.GlobalPosition;
        Vector2 playerVel = _target is CharacterBody2D body ? body.Velocity : Vector2.Zero;

        // ---- 闲逛漂移 + 呼吸浮动：跟随有生气而不是硬贴
        ProcessIdle(dt);

        Vector2 pos = _pet.GlobalPosition;
        Vector2 wish = playerPos + _slotOffset + _wander;

        // ---- 让路：清空主角前进方向的通道
        bool yielding = ApplyYield(pos, playerPos, playerVel, ref wish);

        // ---- 战斗位移叠加：让路优先级更高，让路时不叠加
        if (!yielding && CombatWish != Vector2.Zero)
            wish = pos + CombatWish;

        // ---- 越远越快：速度 = Base + 距离 × CatchUp，封顶 MaxSpeed；死区内停
        Vector2 to = wish - pos;
        float dist = to.Length();
        LastDistance = dist;
        float speed = dist < GameDefs.SpiritFollowStopRadius
            ? 0f
            : Mathf.Clamp(GameDefs.SpiritFollowBaseSpeed + dist * GameDefs.SpiritFollowCatchUp,
                GameDefs.SpiritFollowBaseSpeed, GameDefs.SpiritFollowMaxSpeed);
        Vector2 targetVel = dist > 0.0001f ? to / dist * speed : Vector2.Zero;
        _vel = _vel.MoveToward(targetVel, GameDefs.SpiritFollowAccel * dt);

        // ---- 位置积分 + 夹回世界内（无碰撞体交互，不走 MoveAndSlide）
        Vector2 next = GameDefs.ClampToWorld(pos + _vel * dt, GameDefs.SpiritBodyWidth * 0.5f);
        _pet.GlobalPosition = next;
        _pet.Velocity = _vel;

        // ---- 硬分离：与主角 / 同伴的圆重叠就推出去（物理兜底，保证永不同位）
        _pet.GlobalPosition = SeparateFrom(_pet.GlobalPosition, playerPos,
            (GameDefs.SpiritBodyWidth + GameDefs.MasterSize.X) * 0.5f + GameDefs.SpiritPushMargin);
        if (_group != null)
        {
            foreach (SpiritPet other in _group.Pets)
            {
                if (other == _pet || !IsInstanceValid(other)) continue;
                _pet.GlobalPosition = SeparateFrom(_pet.GlobalPosition, other.GlobalPosition,
                    GameDefs.SpiritBodyWidth + GameDefs.SpiritPushMargin);
            }
        }

        // ---- 掉队召回：距离超过阈值直接回到落点（不让玩家等它跑回来）
        Vector2 rel = _pet.GlobalPosition - playerPos;
        if (rel.LengthSquared() > GameDefs.SpiritFollowTeleportDist * GameDefs.SpiritFollowTeleportDist)
            SnapToTarget();

        // ---- 朝向：按水平移动方向（pet.png 默认朝右）
        if (_pet.Sprite != null && Mathf.Abs(_vel.X) > 0.05f)
            _pet.Sprite.FlipH = _vel.X < 0f;
    }

    /// <summary>闲逛漂移：每 1.2~2.8 秒换一个 ±范围 的小目标，平滑过去；
    /// 加上正弦呼吸浮动（只动 Sprite，不动物理体，否则会和落点互相拉扯）。</summary>
    private void ProcessIdle(float dt)
    {
        _wanderT -= dt;
        if (_wanderT <= 0f)
        {
            _wanderT = (float)GD.RandRange(1.2, 2.8);
            float r = GameDefs.SpiritFollowWanderRange;
            _wanderGoal = new Vector2((float)GD.RandRange(-r, r), (float)GD.RandRange(-r, r));
        }
        _wander = _wander.Lerp(_wanderGoal, Mathf.Clamp(dt * 0.9f, 0f, 1f));

        _phase += dt * 2.1f;
        if (_pet.Sprite != null)
            _pet.Sprite.Position = new Vector2(0f, Mathf.Sin(_phase) * GameDefs.SpiritBobHeight);
    }

    /// <summary>
    /// 让路：主角在走、且随从挡在前进通道里（前方 SpiritYieldLaneLength 内、横向
    /// SpiritYieldLaneHalfWidth 内）→ 让到通道侧后方；没挡道但贴得太近 → 径向退开。
    /// </summary>
    private bool ApplyYield(Vector2 pos, Vector2 playerPos, Vector2 playerVel, ref Vector2 wish)
    {
        Vector2 rel = pos - playerPos;
        bool playerMoving = playerVel.LengthSquared()
                            > GameDefs.SpiritYieldMinSpeed * GameDefs.SpiritYieldMinSpeed;
        if (playerMoving)
        {
            Vector2 fwd = playerVel.Normalized();
            Vector2 side = fwd.Orthogonal();
            float ahead = rel.Dot(fwd);
            float lateral = rel.Dot(side);
            if (ahead > -0.15f && ahead < GameDefs.SpiritYieldLaneLength
                && Mathf.Abs(lateral) < GameDefs.SpiritYieldLaneHalfWidth)
            {
                // 往哪一侧让：保持自己原来在通道的哪一边；正好在正前方时固定让到左手边
                float sign = lateral != 0f ? Mathf.Sign(lateral) : 1f;
                wish = playerPos - fwd * GameDefs.SpiritYieldBehind
                       + side * (sign * (GameDefs.SpiritYieldLaneHalfWidth + 0.3f));
                return true;
            }
        }
        float distSq = rel.LengthSquared();
        if (distSq < GameDefs.SpiritAvoidRadius * GameDefs.SpiritAvoidRadius && distSq > 0.0001f)
        {
            wish = playerPos + rel.Normalized() * GameDefs.SpiritAvoidRadius;
            return true;
        }
        return false;
    }

    /// <summary>圆分离：a 与 b 的中心距小于 minDist 时，把 a 沿连线推到刚好 minDist；重合时往右推。</summary>
    private static Vector2 SeparateFrom(Vector2 a, Vector2 b, float minDist)
    {
        Vector2 delta = a - b;
        float distSq = delta.LengthSquared();
        if (distSq >= minDist * minDist) return a;
        Vector2 dir = distSq > 0.0001f ? delta / Mathf.Sqrt(distSq) : Vector2.Right;
        return b + dir * minDist;
    }
}
