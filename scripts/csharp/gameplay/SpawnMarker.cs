using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace FEEL-001 刷怪预警叉（v0.0012）：怪出现前，落点上有一个闪烁的红叉，MonsterSpawnWarnTime 秒后怪才出现。
/// 纯视觉节点（不碰撞、不挡路），由 MonsterField 对象池管理：Ready 时批量建好，
/// 游玩中只做 Activate / Deactivate，零 Instantiate / QueueFree。外观程序化（_Draw 画两条交叉线 + 一个圈），零 PNG。
/// </summary>
public partial class SpawnMarker : Node2D
{
    private static readonly Vector2 Offscreen = new(-10000f, -10000f);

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
        Modulate = GameDefs.WarnTint;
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
        Color c = GameDefs.WarnTint;
        Modulate = new Color(c.R, c.G, c.B, 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(_clock * GameDefs.WarnBlinkRate)));
    }

    public override void _Draw()
    {
        float s = GameDefs.WarnMarkerSize;
        DrawLine(new Vector2(-s, -s), new Vector2(s, s), Colors.White, 0.14f);
        DrawLine(new Vector2(-s, s), new Vector2(s, -s), Colors.White, 0.14f);
        DrawArc(Vector2.Zero, s * 1.3f, 0f, Mathf.Tau, 20, new Color(1f, 1f, 1f, 0.55f), 0.06f);
    }
}
