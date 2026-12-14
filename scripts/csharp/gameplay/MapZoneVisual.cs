using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-002 效果区外观：一次性 _Draw（青莲灵泉 / 幽沼泥潭 / 赤棘妖藤 / 流云疾风带），零贴图。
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
    [Export] public Color WindArrowTint { get; set; } = new(0.92f, 1f, 0.98f, 0.68f);
    /// <summary>灵泉内圈颜色。</summary>
    [Export] public Color SpringRingTint { get; set; } = new(0.95f, 0.98f, 0.88f, 0.58f);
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
                DrawMud();
                break;
            case ZoneKind.Spring:
                DrawSpring();
                break;
            case ZoneKind.Thorns:
                DrawThorns();
                break;
            case ZoneKind.Wind:
                DrawWind();
                break;
        }
    }

    private void DrawMud()
    {
        // 外圈湿土过渡晕 + 有机波浪泥沼主体 + 深色泥坑与沼泡纹
        DrawCircle(Vector2.Zero, _radius * 1.03f, new Color(MudTint.R * 1.15f, MudTint.G * 1.12f, MudTint.B * 1.05f, MudTint.A * 0.36f));
        var blob = new Vector2[24];
        for (int i = 0; i < blob.Length; i++)
        {
            float a = Mathf.Tau * i / blob.Length;
            float r = _radius * (0.91f + 0.07f * Mathf.Sin(a * 3f + 0.6f) + 0.04f * Mathf.Cos(a * 5f));
            blob[i] = Vector2.FromAngle(a) * r;
        }
        DrawColoredPolygon(blob, MudTint);
        var deep = new Color(MudTint.R * 0.72f, MudTint.G * 0.70f, MudTint.B * 0.68f, MudTint.A * 0.65f);
        DrawCircle(new Vector2(-_radius * 0.24f, _radius * 0.12f), _radius * 0.42f, deep);
        DrawCircle(new Vector2(_radius * 0.28f, -_radius * 0.16f), _radius * 0.30f, deep);
        var rim = new Color(0.52f, 0.42f, 0.30f, 0.32f);
        DrawArc(new Vector2(-_radius * 0.22f, _radius * 0.10f), _radius * 0.22f, 0f, Mathf.Tau, 20, rim, 0.045f, true);
        DrawArc(new Vector2(_radius * 0.30f, _radius * 0.24f), _radius * 0.13f, 0f, Mathf.Tau, 16, rim, 0.04f, true);
    }

    private void DrawSpring()
    {
        // 八瓣青玉莲座外晕 + 灵泉碧池 + 双层金玉阵纹 + 吸收涨满莲心
        var petalColor = new Color(SpringTint.R, SpringTint.G, SpringTint.B, SpringTint.A * 0.42f);
        for (int p = 0; p < 8; p++)
        {
            float baseA = p * Mathf.Pi * 0.25f;
            Vector2 tip = Vector2.FromAngle(baseA) * (_radius * 1.12f);
            Vector2 left = Vector2.FromAngle(baseA - 0.24f) * (_radius * 0.76f);
            Vector2 right = Vector2.FromAngle(baseA + 0.24f) * (_radius * 0.76f);
            DrawColoredPolygon(new[] { Vector2.Zero, left, tip, right }, petalColor);
        }
        DrawCircle(Vector2.Zero, _radius, SpringTint);
        DrawCircle(Vector2.Zero, _radius * 0.72f, new Color(0.55f, 0.98f, 0.96f, 0.34f));
        DrawArc(Vector2.Zero, _radius * 0.94f, 0f, Mathf.Tau, 40, new Color(0.96f, 0.86f, 0.54f, 0.55f), 0.06f, true);
        DrawArc(Vector2.Zero, _radius * 0.62f, 0f, Mathf.Tau, 32, SpringRingTint, 0.065f, true);
        for (int i = 0; i < 4; i++)
        {
            Vector2 dot = Vector2.FromAngle(i * Mathf.Pi * 0.5f + 0.4f) * (_radius * 0.44f);
            DrawCircle(dot, 0.07f, new Color(1f, 0.96f, 0.78f, 0.78f));
        }
        if (_progress > 0f)
        {
            DrawCircle(Vector2.Zero, _radius * 0.88f * _progress, new Color(1f, 0.94f, 0.68f, 0.58f));
            DrawArc(Vector2.Zero, _radius * 0.88f * _progress, 0f, Mathf.Tau, 36, new Color(1f, 0.98f, 0.86f, 0.85f), 0.06f, true);
        }
    }

    private void DrawThorns()
    {
        // 暗紫棘影底床 + 弯钩荆棘花冠 + 盘错藤蔓与赤红尖刺点
        DrawCircle(Vector2.Zero, _radius * 0.86f, new Color(0.18f, 0.05f, 0.10f, 0.52f));
        const int spikes = 12;
        var points = new Vector2[spikes * 2];
        for (int i = 0; i < points.Length; i++)
        {
            bool outer = i % 2 == 0;
            float angle = Mathf.Tau * i / points.Length + (outer ? 0.06f : -0.04f);
            float r = outer ? _radius : _radius * 0.58f;
            points[i] = Vector2.FromAngle(angle) * r;
        }
        DrawColoredPolygon(points, ThornsTint);
        var vineColor = new Color(0.28f, 0.06f, 0.12f, 0.78f);
        DrawArc(new Vector2(-_radius * 0.12f, 0f), _radius * 0.54f, 0.3f, 4.2f, 20, vineColor, 0.07f, true);
        DrawArc(new Vector2(_radius * 0.14f, 0.05f), _radius * 0.48f, 2.1f, 5.9f, 20, vineColor, 0.07f, true);
        var barbColor = new Color(0.98f, 0.36f, 0.44f, 0.82f);
        for (int s = 0; s < spikes; s += 2)
        {
            Vector2 p = Vector2.FromAngle(Mathf.Tau * (s * 2) / points.Length + 0.06f) * (_radius * 0.82f);
            DrawCircle(p, 0.065f, barbColor);
        }
    }

    private void DrawWind()
    {
        DrawSetTransform(Vector2.Zero, _angle, Vector2.One);
        float halfLen = _length * 0.5f;
        // 柔和流风底带 + 三道流云气旋细线 + 羽翼风标箭头
        DrawRect(new Rect2(-halfLen, -_radius, _length, _radius * 2f), WindTint);
        var streamColor = new Color(0.88f, 0.99f, 1f, 0.24f);
        for (int lane = -1; lane <= 1; lane++)
        {
            float y = lane * _radius * 0.56f;
            DrawLine(new Vector2(-halfLen * 0.88f, y), new Vector2(halfLen * 0.88f, y), streamColor, 0.05f, true);
        }
        var borderColor = new Color(0.82f, 0.98f, 1f, 0.32f);
        DrawLine(new Vector2(-halfLen * 0.92f, -_radius), new Vector2(halfLen * 0.92f, -_radius), borderColor, 0.045f, true);
        DrawLine(new Vector2(-halfLen * 0.92f, _radius), new Vector2(halfLen * 0.92f, _radius), borderColor, 0.045f, true);

        int half = Mathf.Max(0, WindArrowCount / 2);
        for (int k = -half; k <= half; k++)
        {
            float x = half > 0 ? k * _length * 0.3f : 0f;
            DrawLine(new Vector2(x - 0.45f, -0.52f), new Vector2(x + 0.32f, 0f), WindArrowTint, 0.095f, true);
            DrawLine(new Vector2(x - 0.45f, 0.52f), new Vector2(x + 0.32f, 0f), WindArrowTint, 0.095f, true);
            DrawLine(new Vector2(x - 0.82f, -0.34f), new Vector2(x - 0.22f, 0f), streamColor, 0.06f, true);
            DrawLine(new Vector2(x - 0.82f, 0.34f), new Vector2(x - 0.22f, 0f), streamColor, 0.06f, true);
        }
    }
}
