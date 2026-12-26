using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// 开始页专用墨滴动画。四滴墨水按错开的节奏落下，先形成湿润墨团，再向外晕开、拉出笔锋和飞溅点。
/// 这是视频素材的视觉参考实现，画面可缩放、无需解码 MP4，也不会遮挡菜单输入。
/// </summary>
public partial class InkDropBackdrop : Control
{
    private readonly Vector2[] _centers =
    {
        new(0.53f, 0.30f), new(0.66f, 0.43f), new(0.43f, 0.50f), new(0.57f, 0.64f)
    };
    private readonly float[] _delays = { 0.10f, 0.48f, 0.84f, 1.22f };
    private readonly float[] _sizes = { 1.00f, 0.72f, 0.60f, 0.84f };
    private float _time;
    private bool _still;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetProcess(!UiSkin.ReducedMotion);
        QueueRedraw();
    }

    public void SetStill()
    {
        _still = true;
        SetProcess(false);
        _time = 2.18f;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_still) return;
        _time = Mathf.Min(_time + (float)delta, 8.0f);
        QueueRedraw();
    }

    public override void _Draw()
    {
        // 纸面底色由 StartPage 的 TextureRect 提供，这里只画墨迹，方便和素材纹理叠加。
        for (int i = 0; i < _centers.Length; i++)
        {
            float age = (_time - _delays[i]) / 1.42f;
            if (age <= 0f) continue;
            float spread = Mathf.Clamp(age, 0f, 1.0f);
            float settle = Mathf.Clamp((age - 0.66f) / 0.72f, 0f, 1f);
            Vector2 center = _centers[i] * Size;
            float scale = _sizes[i] * Mathf.Min(Size.X, Size.Y) / 720f;
            float core = Mathf.Lerp(3.0f, 26.0f, Mathf.SmoothStep(0f, 1f, Mathf.Min(age * 2.0f, 1f))) * scale;
            Color ink = new(0.015f, 0.014f, 0.013f, 0.92f - 0.10f * settle);

            // 落下时的细长拖痕，随后被湿墨吞进中心，模拟素材里从上方落下的墨滴。
            float fall = Mathf.Clamp(1f - age * 1.65f, 0f, 1f);
            if (fall > 0f)
            {
                Vector2 tail = center - new Vector2(0f, Mathf.Lerp(62f, 12f, 1f - fall) * scale);
                DrawLine(tail, center - new Vector2(0f, core * 0.35f), new Color(0.02f, 0.019f, 0.018f, 0.34f * fall), 3.0f * scale, true);
                DrawCircle(tail, Mathf.Max(1.4f, core * 0.26f), new Color(0.02f, 0.019f, 0.018f, 0.46f * fall));
            }

            DrawCircle(center, core, ink);

            // 多个半透明墨团互相叠压，让轮廓产生视频中的毛边与湿染层次。
            for (int blot = 0; blot < 9; blot++)
            {
                float angle = Hash(i * 23 + blot * 9) * Mathf.Tau;
                float distance = core * (0.55f + Hash(i * 29 + blot * 3) * 1.45f);
                Vector2 blotCenter = center + Vector2.FromAngle(angle) * distance;
                float blotRadius = core * (0.32f + Hash(i * 41 + blot * 5) * 0.68f);
                DrawCircle(blotCenter, blotRadius, new Color(0.02f, 0.019f, 0.018f, 0.12f * (1f - settle * 0.45f)));
            }

            // 湿墨外圈，扩散速度比中心慢，保留素材里的软边。
            float ring = Mathf.Lerp(core * 1.5f, core * 5.0f, spread);
            DrawArc(center, ring, 0f, Mathf.Tau, 40, new Color(0.04f, 0.038f, 0.034f, 0.30f * (1f - settle)), 3.0f * scale, true);

            // 细长笔锋与不规则边缘。角度固定，避免每帧随机抖动产生额外分配。
            for (int ray = 0; ray < 14; ray++)
            {
                float angle = (ray / 14f) * Mathf.Tau + i * 0.37f;
                float jitter = 0.72f + Hash(i * 19 + ray * 7) * 0.56f;
                float endDistance = ring * jitter;
                Vector2 dir = Vector2.FromAngle(angle);
                Vector2 end = center + dir * endDistance;
                float width = Mathf.Lerp(7f, 1.2f, spread) * scale;
                DrawLine(center + dir * core * 0.7f, end, new Color(0.03f, 0.028f, 0.025f, 0.30f * (1f - settle)), width, true);
                DrawCircle(end, Mathf.Max(1.2f, width * 0.85f), new Color(0.025f, 0.024f, 0.022f, 0.34f * (1f - settle)));
            }

            // 少量飞溅墨点，避免做成持续粒子雨。
            for (int dot = 0; dot < 8; dot++)
            {
                float angle = Hash(i * 31 + dot * 11) * Mathf.Tau;
                float distance = ring * (1.05f + Hash(i * 17 + dot * 5) * 0.56f);
                Vector2 point = center + Vector2.FromAngle(angle) * distance;
                float radius = Mathf.Max(1.0f, scale * (2.0f + Hash(i * 13 + dot) * 3.4f));
                DrawCircle(point, radius, new Color(0.02f, 0.019f, 0.018f, 0.24f * (1f - settle)));
            }
        }
    }

    private static float Hash(int value)
    {
        float n = Mathf.Sin(value * 12.9898f) * 43758.5453f;
        return n - Mathf.Floor(n);
    }
}
