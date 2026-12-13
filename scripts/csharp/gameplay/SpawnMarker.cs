using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace FEEL-001 刷怪预警叉（v0.0012）：怪出现前，落点上有一个闪烁的红叉，预警时间到怪才出现
/// （时间由 MonsterField.SpawnWarnTime 管）。纯视觉节点（不碰撞、不挡路），外观程序化（_Draw 画两条交叉线 + 一个圈）。
/// 场景 scenes/gameplay/spawn_marker.tscn；实例由 MonsterField 对象池管理：启动期批量建好，
/// 游玩中只做 Activate / Deactivate，零 Instantiate / QueueFree。闪烁速度、大小、颜色是导出属性，可在检查器里调。
/// </summary>
public partial class SpawnMarker : Node2D
{
    private static readonly Vector2 Offscreen = new(-10000f, -10000f);

    /// <summary>闪烁速度（越大闪得越快）。</summary>
    [Export] public float BlinkRate { get; set; } = GameDefs.WarnBlinkRate;
    /// <summary>叉的半边长（格）。</summary>
    [Export] public float MarkerSize { get; set; } = GameDefs.WarnMarkerSize;
    /// <summary>叉的颜色。</summary>
    [Export] public Color Tint { get; set; } = GameDefs.WarnTint;
    /// <summary>线宽（格）。</summary>
    [Export] public float LineWidth { get; set; } = 0.14f;

    private bool _active;
    private float _clock;   // 激活后经过的时间（驱动闪烁）

    /// <summary>是否正在场上闪（池诊断 / 冒烟读取）。</summary>
    public bool IsActive => _active;

    public override void _Ready() => Deactivate();

    /// <summary>池激活：摆到落点，从最亮开始闪。</summary>
    public void Activate(Vector2 pos)
    {
        GlobalPosition = pos;
        _active = true;
        _clock = 0f;
        Modulate = Tint;
        Visible = true;
        SetProcess(true);
    }

    /// <summary>池回收：停闪烁、隐藏、挪到屏外。</summary>
    public void Deactivate()
    {
        _active = false;
        Visible = false;
        SetProcess(false);
        GlobalPosition = Offscreen;
    }

    public override void _Process(double delta)
    {
        if (!_active) return;
        _clock += (float)delta;
        // 在 0.35 ~ 1.0 之间往返：看得见一直在闪，又不会暗到消失
        Color c = Tint;
        Modulate = new Color(c.R, c.G, c.B, 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(_clock * BlinkRate)));
    }

    public override void _Draw()
    {
        float s = MarkerSize;
        DrawLine(new Vector2(-s, -s), new Vector2(s, s), Colors.White, LineWidth);
        DrawLine(new Vector2(-s, s), new Vector2(s, -s), Colors.White, LineWidth);
        DrawArc(Vector2.Zero, s * 1.3f, 0f, Mathf.Tau, 20, new Color(1f, 1f, 1f, 0.55f), 0.06f);
    }
}
