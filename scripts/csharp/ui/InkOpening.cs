using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// 开始页的无菜单水墨序幕。参考中心墨团逐渐扩散的遮罩素材，保持白纸留白和柔和灰阶。
/// </summary>
public partial class InkOpening : Control
{
    [Signal]
    public delegate void FinishedEventHandler();

    private const float Duration = 3.80f;
    private float _time;
    private bool _running;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetProcess(false);
    }

    public void Start()
    {
        _time = 0f;
        _running = true;
        Visible = true;
        SetProcess(true);
        QueueRedraw();
    }

    public void Skip()
    {
        _running = false;
        SetProcess(false);
        Visible = false;
        EmitSignal(SignalName.Finished);
    }

    public override void _Process(double delta)
    {
        if (!_running) return;
        _time += (float)delta;
        QueueRedraw();
        if (_time >= Duration)
        {
            _running = false;
            SetProcess(false);
            Visible = false;
            EmitSignal(SignalName.Finished);
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.985f, 0.985f, 0.97f, 0.96f));

        float spread = Mathf.Clamp((_time - 0.28f) / 2.30f, 0f, 1f);
        float soften = Mathf.Clamp((_time - 2.15f) / 1.45f, 0f, 1f);
        Vector2 center = Size * new Vector2(0.52f, 0.43f);
        float scale = Mathf.Min(Size.X, Size.Y) / 720f;
        float core = Mathf.Lerp(5f, 178f, Mathf.SmoothStep(0f, 1f, spread)) * scale;
        Color dark = new(0.025f, 0.025f, 0.024f, Mathf.Lerp(0.92f, 0.58f, soften));

        DrawCircle(center, core, dark);

        // 不规则墨团边缘，叠出湿染扩散的毛边。
        for (int i = 0; i < 26; i++)
        {
            float angle = Mathf.Tau * i / 26f + 0.17f;
            float irregular = 0.72f + Hash(i * 13) * 0.62f;
            Vector2 point = center + Vector2.FromAngle(angle) * core * irregular;
            float radius = core * (0.12f + Hash(i * 29) * 0.24f);
            DrawCircle(point, radius, new Color(0.03f, 0.03f, 0.028f, 0.40f * (1f - soften * 0.45f)));
        }

        // 干笔向外拉出的长丝，随扩散逐渐变淡。
        for (int i = 0; i < 22; i++)
        {
            float angle = Mathf.Tau * i / 22f + 0.38f;
            Vector2 dir = Vector2.FromAngle(angle);
            float reach = core * (1.18f + Hash(i * 41) * 0.90f);
            float width = Mathf.Max(1.0f, (5.0f - spread * 3.2f) * scale);
            DrawLine(center + dir * core * 0.62f, center + dir * reach,
                new Color(0.03f, 0.03f, 0.028f, 0.28f * (1f - soften)), width, true);
        }

        // 少量远处飞溅，保持素材的轻盈感。
        for (int i = 0; i < 18; i++)
        {
            float angle = Hash(i * 53) * Mathf.Tau;
            float distance = core * (1.35f + Hash(i * 67) * 1.80f);
            Vector2 point = center + Vector2.FromAngle(angle) * distance;
            float radius = Mathf.Max(1.0f, scale * (2f + Hash(i * 71) * 5f));
            DrawCircle(point, radius, new Color(0.03f, 0.03f, 0.028f, 0.18f * (1f - soften)));
        }
    }

    private static float Hash(int value)
    {
        float n = Mathf.Sin(value * 12.9898f) * 43758.5453f;
        return n - Mathf.Floor(n);
    }
}
