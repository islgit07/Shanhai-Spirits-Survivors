using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-002 效果区外观：一次性 _Draw（圆 / 圆环 / 荆棘星形 / 疾风带矩形加箭头），零贴图。
/// 挂在 scenes/gameplay/map_zone.tscn 的 Visual 节点上；四种效果区的颜色是导出属性，可在检查器里调。
/// </summary>
public partial class MapZoneVisual : Node2D
{
    /// <summary>泥地颜色。</summary>
    [Export] public Color MudTint { get; set; } = GameDefs.ZoneMudTint;
    /// <summary>灵泉颜色。</summary>
    [Export] public Color SpringTint { get; set; } = GameDefs.ZoneSpringTint;
    /// <summary>荆棘颜色。</summary>
    [Export] public Color ThornsTint { get; set; } = GameDefs.ZoneThornsTint;
    /// <summary>疾风带底色。</summary>
    [Export] public Color WindTint { get; set; } = GameDefs.ZoneWindTint;
    /// <summary>疾风带箭头颜色。</summary>
    [Export] public Color WindArrowTint { get; set; } = new(1f, 1f, 1f, 0.55f);
    /// <summary>灵泉内圈颜色。</summary>
    [Export] public Color SpringRingTint { get; set; } = new(1f, 1f, 1f, 0.45f);
    /// <summary>疾风带里画几个箭头（奇数：正中一个，两侧对称）。</summary>
    [Export] public int WindArrowCount { get; set; } = 3;

    private ZoneKind _kind;
    private float _radius;
    private float _length;
    private float _angle;
    private float _progress;   // 血盘吸收进度 0..1（画内圈填充用）

    public override void _Ready() => QueueRedraw();

    /// <summary>摆位后刷新外观（MapZone.Setup 调用）。</summary>
    public void Setup(ZoneKind kind, float radius, float length, float angle)
    {
        _kind = kind;
        _radius = radius;
        _length = length;
        _angle = angle;
        _progress = 0f;
        QueueRedraw();
    }

    /// <summary>血盘吸收进度（0..1）：内圈填充随进度变大，表示「慢慢吸收」。其它区忽略。</summary>
    public void SetProgress(float progress)
    {
        if (_kind != ZoneKind.Spring) return;
        progress = Mathf.Clamp(progress, 0f, 1f);
        if (Mathf.IsEqualApprox(progress, _progress)) return;
        _progress = progress;
        QueueRedraw();
    }

    public override void _Draw()
    {
        switch (_kind)
        {
            case ZoneKind.Mud:
                DrawCircle(Vector2.Zero, _radius, MudTint);
                break;
            case ZoneKind.Spring:
                DrawCircle(Vector2.Zero, _radius, SpringTint);
                DrawArc(Vector2.Zero, _radius * 0.65f, 0f, Mathf.Tau, 32, SpringRingTint, 0.08f);
                // 血盘吸收进度：内圈随进度从 0 涨到满（能看见慢慢吸收）
                if (_progress > 0f)
                    DrawCircle(Vector2.Zero, _radius * 0.85f * _progress, new Color(1f, 0.95f, 0.72f, 0.55f));
                break;
            case ZoneKind.Thorns:
            {
                // 14 根尖刺的星形
                var points = new Vector2[28];
                for (int i = 0; i < points.Length; i++)
                    points[i] = Vector2.FromAngle(Mathf.Tau * i / points.Length) * (i % 2 == 0 ? _radius : _radius * 0.55f);
                DrawColoredPolygon(points, ThornsTint);
                break;
            }
            case ZoneKind.Wind:
            {
                DrawSetTransform(Vector2.Zero, _angle, Vector2.One);
                DrawRect(new Rect2(-_length * 0.5f, -_radius, _length, _radius * 2f), WindTint);
                int half = Mathf.Max(0, WindArrowCount / 2);
                for (int k = -half; k <= half; k++)
                {
                    float x = half > 0 ? k * _length * 0.3f : 0f;
                    DrawLine(new Vector2(x - 0.4f, -0.5f), new Vector2(x + 0.3f, 0f), WindArrowTint, 0.1f);
                    DrawLine(new Vector2(x - 0.4f, 0.5f), new Vector2(x + 0.3f, 0f), WindArrowTint, 0.1f);
                }
                break;
            }
        }
    }
}
