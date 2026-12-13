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
    private ZoneVisual _visual = null!;
    private readonly List<Node> _inside = new();   // 正在区内的角色（灵泉 / 荆棘计时用；只在进出时增删）
    private float _timer;
    private float _interval;

    public ZoneKind Kind { get; private set; }
    /// <summary>疾风带的风向（单位向量）；其它效果区为 Zero。</summary>
    public Vector2 WindDir { get; private set; }
    /// <summary>圆形效果区半径；疾风带为半宽。</summary>
    public float Radius { get; private set; }
    /// <summary>疾风带长度；其它效果区为 0。</summary>
    public float Length { get; private set; }
    public bool IsActive { get; private set; }

    public override void _Ready()
    {
        CollisionLayer = 0;
        CollisionMask = GameDefs.LayerActor;
        var circleShape = new CircleShape2D { Radius = 1f };
        _circle = new CollisionShape2D { Shape = circleShape };
        AddChild(_circle);
        _rect = new CollisionShape2D { Shape = new RectangleShape2D { Size = Vector2.One } };
        AddChild(_rect);
        _visual = new ZoneVisual { ZIndex = -8 };
        AddChild(_visual);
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
        _timer -= (float)delta;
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

    private void Hit(Node node)
    {
        if (Kind == ZoneKind.Spring)
        {
            if (node is Master master && master.Hp < GameDefs.MasterMaxHp) master.Heal(1);
        }
        else if (Kind == ZoneKind.Thorns)
        {
            if (node is Master master) master.TakeDamage(GameDefs.ThornsDamage);
            else if (node is Monster monster) monster.TakeDamage(GameDefs.ThornsDamage);
        }
    }

    private void OnEntered(Node body)
    {
        if (body is IZoneTarget target) target.ApplyZone(Kind, WindDir, true);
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
    }

    private void OnExited(Node body)
    {
        if (body is IZoneTarget target) target.ApplyZone(Kind, WindDir, false);
        _inside.Remove(body);
        if (_inside.Count == 0) SetPhysicsProcess(false);
    }

    /// <summary>效果区外观：一次性 _Draw（圆 / 圆环 / 荆棘星形 / 疾风带矩形加箭头），零贴图。</summary>
    private sealed partial class ZoneVisual : Node2D
    {
        private ZoneKind _kind;
        private float _radius;
        private float _length;
        private float _angle;

        public void Setup(ZoneKind kind, float radius, float length, float angle)
        {
            _kind = kind;
            _radius = radius;
            _length = length;
            _angle = angle;
            QueueRedraw();
        }

        public override void _Draw()
        {
            switch (_kind)
            {
                case ZoneKind.Mud:
                    DrawCircle(Vector2.Zero, _radius, GameDefs.ZoneMudTint);
                    break;
                case ZoneKind.Spring:
                    DrawCircle(Vector2.Zero, _radius, GameDefs.ZoneSpringTint);
                    DrawArc(Vector2.Zero, _radius * 0.65f, 0f, Mathf.Tau, 32, new Color(1f, 1f, 1f, 0.45f), 0.08f);
                    break;
                case ZoneKind.Thorns:
                {
                    // 14 根尖刺的星形
                    var points = new Vector2[28];
                    for (int i = 0; i < points.Length; i++)
                        points[i] = Vector2.FromAngle(Mathf.Tau * i / points.Length) * (i % 2 == 0 ? _radius : _radius * 0.55f);
                    DrawColoredPolygon(points, GameDefs.ZoneThornsTint);
                    break;
                }
                case ZoneKind.Wind:
                {
                    DrawSetTransform(Vector2.Zero, _angle, Vector2.One);
                    DrawRect(new Rect2(-_length * 0.5f, -_radius, _length, _radius * 2f), GameDefs.ZoneWindTint);
                    var arrow = new Color(1f, 1f, 1f, 0.55f);
                    for (int k = -1; k <= 1; k++)
                    {
                        float x = k * _length * 0.3f;
                        DrawLine(new Vector2(x - 0.4f, -0.5f), new Vector2(x + 0.3f, 0f), arrow, 0.1f);
                        DrawLine(new Vector2(x - 0.4f, 0.5f), new Vector2(x + 0.3f, 0f), arrow, 0.1f);
                    }
                    break;
                }
            }
        }
    }
}
