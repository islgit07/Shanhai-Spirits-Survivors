using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace v0.0014 毕方死亡火区（MONSTER-BATCH1）：Area2D 临时区，激活后存活 FireZoneDuration 秒，
/// 玩家站在区内每 FireZoneTickInterval 跳 FireZoneDamage（灼烧 DoT，绕过接触无敌窗口）。
/// 只在激活期开物理处理；进出用信号维护区内玩家引用，逐帧零重叠查询。
/// 实例由 FireZoneField 对象池管理，正常游玩零 Instantiate / QueueFree。
/// </summary>
public partial class FireZone : Area2D
{
    private Master? _playerInside;   // 当前站在火区里的玩家（进出一个，玩家唯一）
    private float _life;
    private float _tick;
    private Polygon2D? _visual;
    private bool _active;

    public bool IsActive => _active;

    public override void _Ready()
    {
        _visual = GetNodeOrNull<Polygon2D>("Visual");
        var circle = GetNodeOrNull<CollisionShape2D>("Circle");
        if (circle?.Shape is CircleShape2D c) c.Radius = GameDefs.FireZoneRadius;
        if (_visual != null)
        {
            // 代码生成一个圆盘多边形（半径按 GameDefs；纯程序化，无需美术资源）
            const int segments = 20;
            var pts = new Vector2[segments];
            for (int i = 0; i < segments; i++)
            {
                float a = Mathf.Tau * i / segments;
                pts[i] = Vector2.FromAngle(a) * GameDefs.FireZoneRadius;
            }
            _visual.Polygon = pts;
        }
        BodyEntered += OnEntered;
        BodyExited += OnExited;
        Deactivate();
    }

    /// <summary>池激活：在 center 点燃，重置计时与区内引用。</summary>
    public void Ignite(Vector2 center)
    {
        GlobalPosition = center;
        _life = GameDefs.FireZoneDuration;
        _tick = GameDefs.FireZoneTickInterval;
        _playerInside = null;
        _active = true;
        Visible = true;
        SetDeferred(Area2D.PropertyName.Monitoring, true);
        SetPhysicsProcess(true);
    }

    /// <summary>池回收：停处理、隐藏；区内玩家的灼烧状态不跨回收保留（DoT 靠 Master 的计时器自然结束）。</summary>
    public void Deactivate()
    {
        _active = false;
        _playerInside = null;
        Visible = false;
        Monitoring = false;
        SetPhysicsProcess(false);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_active) return;
        float dt = (float)delta;
        _life -= dt;
        if (_visual != null)
        {
            // 越接近熄灭越淡，给出可读的剩余时间提示
            float a = Mathf.Clamp(_life / GameDefs.FireZoneDuration, 0f, 1f) * 0.42f;
            _visual.Color = new Color(GameDefs.FireZoneTint.R, GameDefs.FireZoneTint.G, GameDefs.FireZoneTint.B, a);
        }
        if (_life <= 0f)
        {
            Deactivate();
            return;
        }
        if (_playerInside == null) return;
        _tick -= dt;
        if (_tick > 0f) return;
        _tick = GameDefs.FireZoneTickInterval;
        // 灼烧走独立扣血口（绕过接触无敌窗口，与钦原毒伤同口径）
        _playerInside.BurnTick(GameDefs.FireZoneDamage);
    }

    private void OnEntered(Node body)
    {
        if (body is Master player) _playerInside = player;
    }

    private void OnExited(Node body)
    {
        if (body == _playerInside) _playerInside = null;
    }
}
