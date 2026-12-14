using System.Collections.Generic;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>效果区种类（PLANE-002）。</summary>
public enum ZoneKind { Mud, Spring, Thorns, Wind }

/// <summary>
/// 效果区作用对象：Master 与 Monster 实现。效果区在进出时向下调用，对象自己只维护
/// 「在几片泥地里」和「风向」两个状态，逐帧移动时读，零分配。
/// </summary>
public interface IZoneTarget
{
    void ApplyZone(ZoneKind kind, Vector2 windDir, bool enter);
}

/// <summary>
/// @trace PLANE-002 地图效果区（v0.0011）：不挡路的 Area2D（mask = 角色），铺在地上、画在角色下面。
///   · 泥地：在里面移动 ×MudSpeedMul（主角与怪一样慢）；
///   · 灵泉：主角站在里面每 SpringHealInterval 秒回 1 血（只对主角）；
///   · 荆棘：进入即扣 ThornsDamage，之后每 ThornsInterval 秒再扣（主角与怪一样）；
///   · 疾风带：带方向的条形区域，顺风 +WindSpeedMul、逆风 −WindSpeedMul（按自身速度算，站着不漂）。
/// 泥地 / 疾风带不需要逐帧处理；灵泉 / 荆棘只在有人进来时才开 _PhysicsProcess 计时。
/// 实例由 PlaneField 对象池管理，正常游玩零 Instantiate / QueueFree。
/// </summary>
public partial class MapZone : Area2D
{
    private CollisionShape2D _circle = null!;
    private CollisionShape2D _rect = null!;
    private MapZoneVisual _visual = null!;
    private readonly List<Node> _inside = new();   // 正在区内的角色（灵泉 / 荆棘计时用；只在进出时增删）
    private float _timer;
    private float _interval;
    private float _absorb;        // 血盘吸收进度 0..1（只对主角）
    private bool _springUsed;     // 血盘已吸满回满血 → 回池消失（一次性）
    private Master? _springPlayer; // 当前在血盘里吸收的主角
    private int _springStartHp = -1; // 进入血盘时的血量（按进度从它慢慢补到满）

    public ZoneKind Kind { get; private set; }
    /// <summary>疾风带的风向（单位向量）；其它效果区为 Zero。</summary>
    public Vector2 WindDir { get; private set; }
    /// <summary>圆形效果区半径；疾风带为半宽。</summary>
    public float Radius { get; private set; }
    /// <summary>疾风带长度；其它效果区为 0。</summary>
    public float Length { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>血盘吸收进度 0..1（冒烟核对用）。</summary>
    public float AbsorbProgress => _absorb;

    public override void _Ready()
    {
        // 节点都在场景 scenes/gameplay/map_zone.tscn 里：圆形感应 / 条形感应（疾风带）/ 外观；碰撞层也写在场景里
        _circle = GetNode<CollisionShape2D>("Circle");
        _rect = GetNode<CollisionShape2D>("Rect");
        _visual = GetNode<MapZoneVisual>("Visual");
        BodyEntered += OnEntered;
        BodyExited += OnExited;
        Deactivate();
    }

    /// <summary>摆位：圆形效果区给 radius；疾风带给 length 与 angle（半径 = 半宽）。</summary>
    public void Setup(ZoneKind kind, Vector2 center, float radius, float length, float angle)
    {
        Kind = kind;
        GlobalPosition = center;
        Radius = radius;
        Length = length;
        WindDir = kind == ZoneKind.Wind ? Vector2.FromAngle(angle) : Vector2.Zero;
        _interval = kind == ZoneKind.Spring ? GameDefs.SpringHealInterval : GameDefs.ThornsInterval;
        bool wind = kind == ZoneKind.Wind;
        ((CircleShape2D)_circle.Shape!).Radius = radius;
        _circle.Disabled = wind;
        ((RectangleShape2D)_rect.Shape!).Size = new Vector2(length, radius * 2f);
        _rect.Rotation = angle;
        _rect.Disabled = !wind;
        _visual.Setup(kind, radius, length, angle);
    }

    /// <summary>池激活：开感应。进出的角色由物理信号重新报告，这里不需要手动补报。</summary>
    public void Activate()
    {
        _inside.Clear();
        _absorb = 0f;
        _springUsed = false;
        _springPlayer = null;
        _springStartHp = -1;
        _visual.SetProgress(0f);
        IsActive = true;
        Visible = true;
        SetDeferred(Area2D.PropertyName.Monitoring, true);
    }

    /// <summary>池回收：停感应 / 隐藏 / 清计时；还在区内的对象要收回头上挂着的效果
    /// （换图时区被收走，不能让它们继续带着减速 / 风）。</summary>
    public void Deactivate()
    {
        IsActive = false;
        Visible = false;
        Monitoring = false;
        SetPhysicsProcess(false);
        foreach (Node node in _inside)
            if (GodotObject.IsInstanceValid(node) && node is IZoneTarget target)
                target.ApplyZone(Kind, WindDir, false);
        _inside.Clear();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Kind == ZoneKind.Spring)
        {
            TickSpring(dt);
            return;
        }
        _timer -= dt;
        if (_timer > 0f) return;
        _timer = _interval;
        // 倒序遍历：对象可能在本轮计时里死亡 / 回收，需要就地移除
        for (int i = _inside.Count - 1; i >= 0; i--)
        {
            Node node = _inside[i];
            if (!GodotObject.IsInstanceValid(node))
            {
                _inside.RemoveAt(i);
                continue;
            }
            if (node is Monster { Active: false } or Master { Dead: true })
            {
                _inside.RemoveAt(i);
                continue;
            }
            Hit(node);
        }
    }

    /// <summary>
    /// 血盘（灵泉）吸收：玩家在区内时进度按 SpringAbsorbTime 秒涨到 1；每帧按进度把血补到
    /// 从进入时的血量逐渐升到满血（能看见慢慢吸收）；离开则进度按 SpringRevertSpeed 快速倒退回 0。
    /// 进度到 1 → 回满血 → 血盘回池消失（一次性）。已用 / 玩家死亡时直接停。
    /// </summary>
    private void TickSpring(float dt)
    {
        if (_springUsed) return;
        Master? player = _springPlayer;
        bool inside = player != null && GodotObject.IsInstanceValid(player) && !player.Dead && player.IsInsideZone(this);
        if (inside && player != null && player.Hp >= GameDefs.MasterMaxHp)
        {
            // 满血进血盘：不消耗血盘（没有血可吸），进度不涨也不倒退。
            _absorb = 0f;
            _visual.SetProgress(0f);
            return;
        }
        if (inside)
        {
            // 进入血盘时记下初始血量：按进度从它慢慢补到满血（不是每帧叠加）。
            if (_springStartHp < 0) _springStartHp = player!.Hp;
            _absorb = Mathf.Min(1f, _absorb + dt / GameDefs.SpringAbsorbTime);
        }
        else
        {
            _absorb = Mathf.Max(0f, _absorb - dt * GameDefs.SpringRevertSpeed);
            if (_absorb <= 0f)
            {
                _visual.SetProgress(0f);
                _springPlayer = null;
                _springStartHp = -1;
                SetPhysicsProcess(false);   // 进度归零 → 停止处理（等再次进入）
            }
        }
        _visual.SetProgress(_absorb);
        if (inside && player != null)
        {
            int start = Mathf.Max(0, _springStartHp);
            // 进度未满时按 floor 慢慢补（避免提前满血导致血盘不消失）；满进度才回满。
            int target = _absorb >= 1f
                ? GameDefs.MasterMaxHp
                : Mathf.Min(GameDefs.MasterMaxHp,
                    start + (int)Mathf.Floor(_absorb * (GameDefs.MasterMaxHp - start)));
            player.HealTo(target);
            if (_absorb >= 1f)
            {
                _springUsed = true;
                player.HealTo(GameDefs.MasterMaxHp);
                Deactivate();   // 血盘用掉 → 消失回池（一次性）
            }
        }
    }

    private void Hit(Node node)
    {
        if (Kind == ZoneKind.Thorns)
        {
            if (node is Master master) master.TakeDamage(GameDefs.ThornsDamage);
            else if (node is Monster monster) monster.TakeDamage(GameDefs.ThornsDamage);
        }
    }

    private void OnEntered(Node body)
    {
        if (body is IZoneTarget target) target.ApplyZone(Kind, WindDir, true);
        if (body is Master enterMaster) enterMaster.NoteZone(this, true);
        if (Kind is not (ZoneKind.Spring or ZoneKind.Thorns)) return;
        if (body is not Master and not Monster) return;
        if (_inside.Contains(body)) return;
        _inside.Add(body);
        if (_inside.Count == 1)
        {
            _timer = _interval;
            SetPhysicsProcess(true);
        }
        if (Kind == ZoneKind.Thorns) Hit(body);   // 荆棘进入即扣一次
        if (Kind == ZoneKind.Spring && body is Master springMaster)
        {
            // 记录正在吸收的主角：离开后还要继续倒退进度，所以不在这里清零。
            _springPlayer = springMaster;
        }
    }

    private void OnExited(Node body)
    {
        if (body is IZoneTarget target) target.ApplyZone(Kind, WindDir, false);
        if (body is Master exitMaster) exitMaster.NoteZone(this, false);
        _inside.Remove(body);
        if (Kind == ZoneKind.Spring)
        {
            // 离开后不关物理处理：进度还要快速回退到 0；等回到 0 才停（TickSpring 里清）。
            return;
        }
        if (_inside.Count == 0) SetPhysicsProcess(false);
    }
}
