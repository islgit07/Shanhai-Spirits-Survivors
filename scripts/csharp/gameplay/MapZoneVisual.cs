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
    [Export] public Color WindArrowTint { get; set; } = new(0.11f, 0.09f, 0.07f, 0.72f);
    /// <summary>灵泉内圈颜色。</summary>
    [Export] public Color SpringRingTint { get; set; } = new(0.90f, 0.85f, 0.72f, 0.72f);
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
        // 水墨泼墨泥沼：外层湿宣渗墨晕圈 + 不规则浓墨泥斑 + 飞溅墨点与泥涡暗纹
        DrawCircle(Vector2.Zero, _radius * 1.08f, new Color(0.18f, 0.15f, 0.12f, 0.24f));
        var blob = new Vector2[28];
        for (int i = 0; i < blob.Length; i++)
        {
            float a = Mathf.Tau * i / blob.Length;
            float r = _radius * (0.90f + 0.08f * Mathf.Sin(a * 3f + 0.6f) + 0.05f * Mathf.Cos(a * 7f));
            blob[i] = Vector2.FromAngle(a) * r;
        }
        DrawColoredPolygon(blob, MudTint);
        var deep = new Color(0.05f, 0.04f, 0.035f, 0.72f);
        DrawCircle(new Vector2(-_radius * 0.24f, _radius * 0.12f), _radius * 0.42f, deep);
        DrawCircle(new Vector2(_radius * 0.28f, -_radius * 0.16f), _radius * 0.28f, deep);
        // 四周飞溅宿墨滴
        for (int k = 0; k < 9; k++)
        {
            float ang = k * 0.70f + 0.2f;
            Vector2 sp = Vector2.FromAngle(ang) * (_radius * (1.02f + (k % 3) * 0.07f));
            DrawCircle(sp, 0.07f + (k % 2) * 0.04f, new Color(0.08f, 0.07f, 0.06f, 0.58f));
        }
        var rim = new Color(0.76f, 0.70f, 0.58f, 0.22f);
        DrawArc(new Vector2(-_radius * 0.22f, _radius * 0.10f), _radius * 0.24f, 0.3f, 5.2f, 20, rim, 0.04f, true);
        DrawArc(new Vector2(_radius * 0.30f, _radius * 0.24f), _radius * 0.14f, 0.8f, 5.8f, 16, rim, 0.035f, true);
    }

    private void DrawSpring()
    {
        // 水墨石青莲泉：八瓣淡墨石青花晕 + 温润青玉泉心 + 书法圆相墨圈 + 朱砂金蕊 + 吸收涨满金宣光环
        var petalColor = new Color(SpringTint.R, SpringTint.G, SpringTint.B, SpringTint.A * 0.40f);
        for (int p = 0; p < 8; p++)
        {
            float baseA = p * Mathf.Pi * 0.25f;
            Vector2 tip = Vector2.FromAngle(baseA) * (_radius * 1.14f);
            Vector2 left = Vector2.FromAngle(baseA - 0.24f) * (_radius * 0.76f);
            Vector2 right = Vector2.FromAngle(baseA + 0.24f) * (_radius * 0.76f);
            DrawColoredPolygon(new[] { Vector2.Zero, left, tip, right }, petalColor);
        }
        DrawCircle(Vector2.Zero, _radius, SpringTint);
        DrawCircle(Vector2.Zero, _radius * 0.70f, new Color(0.86f, 0.82f, 0.70f, 0.32f));
        DrawArc(Vector2.Zero, _radius * 0.96f, 0.2f, Mathf.Tau - 0.22f, 40, new Color(0.09f, 0.08f, 0.07f, 0.68f), 0.065f, true);
        DrawArc(Vector2.Zero, _radius * 0.62f, 0f, Mathf.Tau, 32, SpringRingTint, 0.055f, true);
        for (int i = 0; i < 4; i++)
        {
            Vector2 dot = Vector2.FromAngle(i * Mathf.Pi * 0.5f + 0.4f) * (_radius * 0.44f);
            DrawCircle(dot, 0.075f, new Color(0.76f, 0.20f, 0.13f, 0.82f));
        }
        if (_progress > 0f)
        {
            DrawCircle(Vector2.Zero, _radius * 0.88f * _progress, new Color(0.88f, 0.74f, 0.42f, 0.52f));
            DrawArc(Vector2.Zero, _radius * 0.88f * _progress, 0f, Mathf.Tau, 36, new Color(0.76f, 0.20f, 0.13f, 0.80f), 0.06f, true);
        }
    }

    private void DrawThorns()
    {
        // 焦墨赤棘阵：枯墨暗影底 + 狂草锋芒尖刺冠 + 盘错焦墨荆藤与朱砂血刺
        DrawCircle(Vector2.Zero, _radius * 0.88f, new Color(0.08f, 0.06f, 0.05f, 0.48f));
        const int spikes = 12;
        var points = new Vector2[spikes * 2];
        for (int i = 0; i < points.Length; i++)
        {
            bool outer = i % 2 == 0;
            float angle = Mathf.Tau * i / points.Length + (outer ? 0.07f : -0.04f);
            float r = outer ? _radius : _radius * 0.54f;
            points[i] = Vector2.FromAngle(angle) * r;
        }
        DrawColoredPolygon(points, ThornsTint);
        var vineColor = new Color(0.07f, 0.05f, 0.04f, 0.88f);
        DrawArc(new Vector2(-_radius * 0.12f, 0f), _radius * 0.56f, 0.3f, 4.4f, 20, vineColor, 0.08f, true);
        DrawArc(new Vector2(_radius * 0.14f, 0.05f), _radius * 0.48f, 2.0f, 5.9f, 20, vineColor, 0.075f, true);
        var barbColor = new Color(0.82f, 0.20f, 0.13f, 0.90f);
        for (int s = 0; s < spikes; s += 2)
        {
            Vector2 p = Vector2.FromAngle(Mathf.Tau * (s * 2) / points.Length + 0.07f) * (_radius * 0.84f);
            DrawCircle(p, 0.07f, barbColor);
        }
    }

    private void DrawWind()
    {
        DrawSetTransform(Vector2.Zero, _angle, Vector2.One);
        float halfLen = _length * 0.5f;
        // 书法飞白流风带：淡墨宣白气韵底 + 飘逸干笔风痕曲线 + 水墨燕尾风标箭头
        DrawRect(new Rect2(-halfLen, -_radius, _length, _radius * 2f), WindTint);
        var inkStream = new Color(0.12f, 0.10f, 0.08f, 0.30f);
        var paperStreak = new Color(0.95f, 0.90f, 0.78f, 0.42f);
        for (int lane = -1; lane <= 1; lane++)
        {
            float y = lane * _radius * 0.56f;
            DrawLine(new Vector2(-halfLen * 0.90f, y), new Vector2(halfLen * 0.90f, y), inkStream, 0.055f, true);
            DrawLine(new Vector2(-halfLen * 0.76f, y + 0.11f), new Vector2(halfLen * 0.76f, y + 0.11f), paperStreak, 0.04f, true);
        }
        var borderColor = new Color(0.14f, 0.11f, 0.09f, 0.34f);
        DrawLine(new Vector2(-halfLen * 0.92f, -_radius), new Vector2(halfLen * 0.92f, -_radius), borderColor, 0.05f, true);
        DrawLine(new Vector2(-halfLen * 0.92f, _radius), new Vector2(halfLen * 0.92f, _radius), borderColor, 0.05f, true);

        int half = Mathf.Max(0, WindArrowCount / 2);
        for (int k = -half; k <= half; k++)
        {
            float x = half > 0 ? k * _length * 0.3f : 0f;
            DrawLine(new Vector2(x - 0.46f, -0.52f), new Vector2(x + 0.34f, 0f), WindArrowTint, 0.105f, true);
            DrawLine(new Vector2(x - 0.46f, 0.52f), new Vector2(x + 0.34f, 0f), WindArrowTint, 0.105f, true);
            DrawCircle(new Vector2(x + 0.34f, 0f), 0.065f, new Color(0.76f, 0.19f, 0.12f, 0.72f));
        }
    }
}
