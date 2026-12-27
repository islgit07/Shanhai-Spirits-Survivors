using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// 地图效果区的极简水墨标识。颜色保持低饱和黑白，轮廓和纹理负责区分玩法。
/// </summary>
public partial class MapZoneVisual : Node2D
{
    [Export] public Color MudTint { get; set; } = new(0.16f, 0.16f, 0.15f, 0.42f);
    [Export] public Color SpringTint { get; set; } = new(0.70f, 0.78f, 0.80f, 0.52f);
    [Export] public Color ThornsTint { get; set; } = new(0.18f, 0.18f, 0.17f, 0.62f);
    [Export] public Color WindTint { get; set; } = new(0.28f, 0.30f, 0.31f, 0.16f);
    [Export] public Color WindArrowTint { get; set; } = new(0.08f, 0.08f, 0.075f, 0.42f);
    [Export] public Color SpringRingTint { get; set; } = new(0.08f, 0.08f, 0.075f, 0.48f);
    [Export] public int WindArrowCount { get; set; } = 3;

    private ZoneKind _kind;
    private float _radius;
    private float _length;
    private float _angle;
    private float _progress;

    public override void _Ready() => QueueRedraw();

    public void Setup(ZoneKind kind, float radius, float length, float angle)
    {
        _kind = kind;
        _radius = radius;
        _length = length;
        _angle = angle;
        _progress = 0f;
        QueueRedraw();
    }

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
            case ZoneKind.Mud: DrawMud(); break;
            case ZoneKind.Spring: DrawSpring(); break;
            case ZoneKind.Thorns: DrawThorns(); break;
            case ZoneKind.Wind: DrawWind(); break;
        }
    }

    private void DrawMud()
    {
        Color ink = new(0.08f, 0.08f, 0.075f, 0.22f);
        DrawCircle(new Vector2(0.12f, 0.14f), _radius * 1.04f, new Color(0.08f, 0.08f, 0.075f, 0.06f));
        var shape = new Vector2[28];
        for (int i = 0; i < shape.Length; i++)
        {
            float a = Mathf.Tau * i / shape.Length;
            float r = _radius * (0.92f + 0.055f * Mathf.Sin(a * 3.0f + 0.7f));
            shape[i] = Vector2.FromAngle(a) * r;
        }
        DrawColoredPolygon(shape, MudTint);
        DrawArc(Vector2.Zero, _radius * 0.78f, 0.2f, 5.7f, 40, ink, 0.045f, true);
        DrawArc(new Vector2(-_radius * 0.18f, 0.08f), _radius * 0.36f, 0.5f, 4.9f, 24, new Color(0.08f, 0.08f, 0.075f, 0.16f), 0.035f, true);
        for (int i = 0; i < 6; i++)
        {
            float a = i * 1.07f + 0.3f;
            DrawCircle(Vector2.FromAngle(a) * (_radius * (0.98f + (i % 2) * 0.08f)), 0.045f, ink);
        }
    }

    private void DrawSpring()
    {
        Color ink = new(0.08f, 0.08f, 0.075f, 0.50f);
        Color paper = new(0.98f, 0.98f, 0.97f, 0.68f);
        DrawCircle(new Vector2(0.10f, 0.12f), _radius * 1.08f, new Color(0.08f, 0.08f, 0.075f, 0.07f));
        DrawCircle(Vector2.Zero, _radius, SpringTint);
        DrawArc(Vector2.Zero, _radius * 0.96f, 0f, Mathf.Tau, 56, ink, 0.055f, true);
        DrawArc(Vector2.Zero, _radius * 0.62f, 0f, Mathf.Tau, 40, SpringRingTint, 0.04f, true);
        // 三瓣莲叶，保持水文化意象，避免使用高饱和色块。
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.Tau / 3f - Mathf.Pi * 0.5f;
            Vector2 tip = Vector2.FromAngle(a) * _radius * 0.70f;
            Vector2 left = Vector2.FromAngle(a - 0.45f) * _radius * 0.36f;
            Vector2 right = Vector2.FromAngle(a + 0.45f) * _radius * 0.36f;
            DrawColoredPolygon(new[] { Vector2.Zero, left, tip, right }, new Color(0.08f, 0.08f, 0.075f, 0.10f));
        }
        DrawCircle(Vector2.Zero, _radius * 0.28f, paper);
        DrawCircle(Vector2.Zero, _radius * 0.12f, ink);
        if (_progress > 0f)
        {
            DrawArc(Vector2.Zero, _radius * (0.72f + 0.18f * _progress), -Mathf.Pi * 0.5f,
                -Mathf.Pi * 0.5f + Mathf.Tau * _progress, 36, new Color(0.08f, 0.08f, 0.075f, 0.72f), 0.09f, true);
        }
    }

    private void DrawThorns()
    {
        Color ink = new(0.08f, 0.08f, 0.075f, 0.54f);
        var points = new Vector2[20];
        for (int i = 0; i < points.Length; i++)
        {
            float angle = Mathf.Tau * i / points.Length;
            float radius = i % 2 == 0 ? _radius : _radius * 0.55f;
            points[i] = Vector2.FromAngle(angle) * radius;
        }
        DrawCircle(Vector2.Zero, _radius * 0.62f, new Color(0.08f, 0.08f, 0.075f, 0.12f));
        DrawColoredPolygon(points, ThornsTint);
        DrawArc(Vector2.Zero, _radius * 0.42f, 0.2f, Mathf.Tau - 0.3f, 28, ink, 0.08f, true);
        DrawArc(new Vector2(0.12f, 0.02f), _radius * 0.26f, 1.4f, 5.6f, 20, ink, 0.06f, true);
        for (int i = 0; i < 5; i++)
        {
            float a = i * Mathf.Tau / 5f + 0.2f;
            Vector2 p = Vector2.FromAngle(a) * _radius * 0.82f;
            DrawLine(p, p + Vector2.FromAngle(a) * 0.18f, ink, 0.065f, true);
        }
    }

    private void DrawWind()
    {
        DrawSetTransform(Vector2.Zero, _angle, Vector2.One);
        float half = _length * 0.5f;
        DrawRect(new Rect2(-half, -_radius, _length, _radius * 2f), WindTint);
        Color ink = new(0.08f, 0.08f, 0.075f, 0.26f);
        Color paper = new(0.98f, 0.98f, 0.97f, 0.46f);
        for (int lane = -1; lane <= 1; lane++)
        {
            float y = lane * _radius * 0.52f;
            DrawLine(new Vector2(-half * 0.90f, y), new Vector2(half * 0.90f, y), ink, 0.045f, true);
            DrawLine(new Vector2(-half * 0.68f, y + 0.10f), new Vector2(half * 0.70f, y + 0.10f), paper, 0.03f, true);
        }
        DrawLine(new Vector2(-half * 0.92f, -_radius), new Vector2(half * 0.92f, -_radius), ink, 0.05f, true);
        DrawLine(new Vector2(-half * 0.92f, _radius), new Vector2(half * 0.92f, _radius), ink, 0.05f, true);
        int count = Mathf.Max(1, WindArrowCount);
        for (int i = 0; i < count; i++)
        {
            float x = count == 1 ? 0f : Mathf.Lerp(-half * 0.58f, half * 0.58f, i / (float)(count - 1));
            DrawLine(new Vector2(x - 0.36f, -0.28f), new Vector2(x + 0.30f, 0f), WindArrowTint, 0.06f, true);
            DrawLine(new Vector2(x - 0.36f, 0.28f), new Vector2(x + 0.30f, 0f), WindArrowTint, 0.06f, true);
        }
    }
}
