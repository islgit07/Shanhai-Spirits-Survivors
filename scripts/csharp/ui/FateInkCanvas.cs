using System;
using Godot;

namespace ShanhaiSpiritsSurvivors;

public enum FateNodeState { Locked, Poor, Ready, Learned }

/// <summary>
/// @trace FATE-001 本命树水墨画布（影之刃零式修行图）：全部用代码绘制，不依赖美术资源。
/// 弧形墨线 + 圆形水墨节点（未学淡墨 / 可学朱砂呼吸 / 已学浓墨填充）、右侧详情、底部金色「按住修行」条、
/// 学成时墨晕扩散 + 朱砂印章盖下。只负责画；数据由 FateTreePanel 填。
/// </summary>
public partial class FateInkCanvas : Control
{
    public sealed class Vis
    {
        public Vector2 Pos;
        public float R = 40f;
        public string Glyph = "";
        public int Tier;
        public FateNodeState State;
        public int Cost;
        public float Bloom = 1f;    // 学成时 0→1：墨晕扩散
        public float Settle = 1f;   // 学成时 0→1：浓墨填充
        public float Shake;
    }

    // 边：from → to；bulge 是弧线向上(-)/向下(+)的鼓出量
    private static readonly (int from, int to, float bulge)[] Edges =
    {
        (0, 1, -34f), (1, 3, -46f), (3, 5, -34f),
        (0, 2, 34f), (2, 4, 46f), (4, 5, 34f),
    };

    private static readonly Color InkDark = new(0.09f, 0.07f, 0.06f);
    private static readonly Color InkMid = new(0.28f, 0.28f, 0.27f);
    private static readonly Color InkFaint = new(0.50f, 0.50f, 0.48f);
    private static readonly Color Vermilion = new(0.16f, 0.16f, 0.15f);
    private static readonly Color PaperLight = new(0.98f, 0.98f, 0.97f);

    public readonly Vis[] Nodes = new Vis[FateTree.NodeCount];
    public int Selected;
    public int HoldNode = -1;
    public float HoldP;
    public bool HoldDenied;
    public float Intro = 1f;
    public float SealT = 1f;
    public int LearnedCount;
    public string Title = "", Points = "", Hint = "", Footer = "";
    public string NodeName = "", NodeDesc = "", NodeStatus = "", HoldText = "", SealText = "本命", FateLine = "";

    private SystemFont? _kai;
    private Tween? _introTween;

    public FateInkCanvas()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        // 6 格坐标（1280×720）：左起解锁，上下两支向右弧升，右端合流
        Vector2[] pos =
        {
            new(150, 400), new(350, 288), new(350, 512), new(585, 232), new(585, 568), new(820, 400),
        };
        string[] glyph = { "启", "威", "疾", "盛", "迅", "极" };
        int[] tier = { 0, 1, 1, 2, 2, 3 };
        for (int i = 0; i < Nodes.Length; i++)
            Nodes[i] = new Vis { Pos = pos[i], Glyph = glyph[i], Tier = tier[i], R = i == 5 ? 54f : 40f };
    }

    private SystemFont Kai()
    {
        if (_kai != null) return _kai;
        _kai = new SystemFont();
        _kai.Set("font_names", new Godot.Collections.Array<string>
        {
            "KaiTi", "楷体", "STKaiti", "FZKai-Z03", "SimSun", "Microsoft YaHei", "Noto Serif CJK SC", "sans-serif",
        });
        return _kai;
    }

    /// <summary>每次打开：墨线与节点按顺序「画」出来。</summary>
    public void PlayIntro()
    {
        _introTween?.Kill();
        Intro = 0f;
        _introTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetIgnoreTimeScale(true)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        _introTween.TweenMethod(Callable.From<float>(x => Intro = x), 0f, 1f, 1.3);
    }

    /// <summary>学成一格：墨晕扩散、浓墨填充、印章盖下。</summary>
    public void PlayLearn(int id)
    {
        Vis v = Nodes[id];
        v.Bloom = 0f; v.Settle = 0f; SealT = 0f;
        Tween t = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetIgnoreTimeScale(true).SetParallel();
        t.TweenMethod(Callable.From<float>(x => v.Bloom = x), 0f, 1f, 1.0).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        t.TweenMethod(Callable.From<float>(x => v.Settle = x), 0f, 1f, 0.55).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        t.TweenMethod(Callable.From<float>(x => SealT = x), 0f, 1f, 0.5).SetDelay(0.18).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    public void Shake(int id) => Nodes[id].Shake = 0.32f;

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        foreach (Vis v in Nodes) if (v.Shake > 0f) v.Shake = Mathf.Max(0f, v.Shake - (float)delta);
        QueueRedraw();
    }

    // ───────────────────────────── 绘制 ─────────────────────────────

    public override void _Draw()
    {
        float time = Time.GetTicksMsec() / 1000f;
        DrawMotes(time);
        DrawLabels();
        DrawSeal();
        for (int e = 0; e < Edges.Length; e++) DrawEdge(Edges[e]);
        for (int i = 0; i < Nodes.Length; i++) DrawNode(i, time);
        DrawDetail();
        DrawHoldBar();
    }

    private void DrawMotes(float time)
    {
        for (int i = 0; i < 26; i++)
        {
            float sx = Hash(i * 3.1f), sy = Hash(i * 7.7f + 1f), sp = 6f + 14f * Hash(i * 1.3f);
            float x = Mathf.PosMod(sx * 1280f + time * sp, 1280f);
            float y = 90f + sy * 540f + Mathf.Sin(time * 0.4f + i) * 12f;
            float a = 0.10f + 0.14f * Hash(i * 5.5f);
            DrawCircle(new Vector2(x, y), 1.2f + 1.8f * Hash(i * 9.1f), new Color(InkMid, a));
        }
    }

    private void DrawLabels()
    {
        SystemFont f = Kai();
        DrawString(f, new Vector2(72f, 96f) + new Vector2(2, 2), Title, HorizontalAlignment.Left, 760f, 38, new Color(InkDark, 0.18f));
        DrawString(f, new Vector2(72f, 96f), Title, HorizontalAlignment.Left, 760f, 38, InkDark);
        // 技能点：朱砂小印 + 文字
        DrawCircle(new Vector2(84f, 128f), 7f, Vermilion);
        DrawString(f, new Vector2(100f, 135f), Points, HorizontalAlignment.Left, 700f, 19, InkMid);
        DrawString(f, new Vector2(72f, 640f), Hint, HorizontalAlignment.Left, 780f, 15, new Color(InkMid, 0.9f));
        DrawString(f, new Vector2(72f, 666f), Footer, HorizontalAlignment.Left, 780f, 15, new Color(InkMid, 0.75f));
    }

    private void DrawSeal()
    {
        float alpha = Mathf.Clamp(0.28f + 0.1f * LearnedCount, 0f, 0.9f);
        float scale = Mathf.Lerp(1.7f, 1f, Mathf.Clamp(SealT, 0f, 1f));
        float a = SealT >= 1f ? alpha : alpha * Mathf.Clamp(SealT * 2.2f, 0f, 1f);
        Vector2 c = new(800f, 178f);
        DrawSetTransform(c, -0.07f, new Vector2(scale, scale));
        Rect2 r = new(-44f, -58f, 88f, 116f);
        Color red = new(Vermilion, a);
        DrawRect(r, red);
        DrawRect(new Rect2(r.Position + new Vector2(5, 5), r.Size - new Vector2(10, 10)), new Color(PaperLight, a * 0.85f), false, 2f);
        SystemFont f = Kai();
        string s = SealText;
        int n = Math.Min(s.Length, 2);
        for (int i = 0; i < n; i++)
            DrawString(f, new Vector2(-30f, -16f + i * 50f), s[i].ToString(), HorizontalAlignment.Center, 60f, 46, new Color(PaperLight, a));
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private static Vector2 Bezier(Vector2 a, Vector2 c1, Vector2 c2, Vector2 b, float t)
    {
        float u = 1f - t;
        return u * u * u * a + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * b;
    }

    private void DrawEdge((int from, int to, float bulge) e)
    {
        Vis a = Nodes[e.from], b = Nodes[e.to];
        Vector2 d = b.Pos - a.Pos;
        Vector2 c1 = a.Pos + d * 0.33f + new Vector2(0f, e.bulge);
        Vector2 c2 = b.Pos - d * 0.33f + new Vector2(0f, e.bulge);
        float frac = Mathf.Clamp((Intro - (b.Tier * 0.22f - 0.17f)) / 0.22f, 0f, 1f);
        if (frac <= 0f) return;
        bool lit = a.State == FateNodeState.Learned && b.State == FateNodeState.Learned;
        bool next = a.State == FateNodeState.Learned && !lit;
        float fill = lit ? Mathf.Clamp(b.Settle, 0f, 1f) : 0f;
        const int N = 44;
        Vector2 prev = Bezier(a.Pos, c1, c2, b.Pos, 0f);
        int last = Mathf.CeilToInt(N * frac);
        for (int i = 1; i <= last; i++)
        {
            float t = Math.Min(i / (float)N, frac);
            Vector2 p = Bezier(a.Pos, c1, c2, b.Pos, t);
            float tt = i / (float)N;
            // 剔掉两端被节点盖住的部分
            bool hidden = prev.DistanceTo(a.Pos) < a.R + 4f || p.DistanceTo(b.Pos) < b.R + 4f;
            if (!hidden)
            {
                float taper = 0.65f + 0.35f * Mathf.Sin(tt * Mathf.Pi);
                if (tt <= fill || (lit && fill >= 1f))
                {
                    DrawLine(prev, p, new Color(InkDark, 0.95f), 5.2f * taper, true);
                }
                else if (next)
                {
                    // 下一步：朱砂淡线，指向可学的节点
                    DrawLine(prev, p, new Color(Vermilion, 0.55f), 2.6f * taper, true);
                }
                else
                {
                    // 虚线感：隔段淡墨
                    if ((i / 2) % 2 == 0) DrawLine(prev, p, new Color(InkFaint, 0.5f), 2.2f * taper, true);
                }
            }
            prev = p;
        }
    }

    private void Enso(Vector2 c, float r, float seed, float w, Color col, float frac = 0.94f, float start = -2.2f)
    {
        const int N = 48;
        int n = Mathf.Max(2, (int)(N * frac));
        Vector2 prev = Vector2.Zero;
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)N;
            float ang = start + t * Mathf.Tau;
            float rr = r * (1f + 0.035f * Mathf.Sin(ang * 3f + seed) + 0.025f * Mathf.Sin(ang * 7f + seed * 2f));
            Vector2 p = c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rr;
            if (i > 0)
            {
                float head = i / (float)n;
                float taper = 0.35f + 0.65f * Mathf.Sin(Mathf.Clamp(head, 0f, 1f) * Mathf.Pi * 0.5f + 0.4f);
                DrawLine(prev, p, col, w * taper, true);
            }
            prev = p;
        }
    }

    private void DrawNode(int i, float time)
    {
        Vis v = Nodes[i];
        float start = v.Tier * 0.22f + 0.03f;
        float na = Mathf.Clamp((Intro - start) / 0.2f, 0f, 1f);
        if (na <= 0f) return;

        bool sel = i == Selected;
        float breath = 0.5f + 0.5f * Mathf.Sin(time * 3f + i);
        float scale = (sel ? 1.08f : 1f) * (0.85f + 0.15f * na);
        Vector2 c = v.Pos + new Vector2(Mathf.Sin(time * 60f) * 6f * (v.Shake / 0.32f), 0f);
        float r = v.R * scale;
        SystemFont f = Kai();
        float seed = i * 1.7f;

        bool learned = v.State == FateNodeState.Learned;
        float settle = learned ? Mathf.Clamp(v.Settle, 0f, 1f) : 0f;

        // 底：洁白宣纸圆盘盖住后面的墨线
        DrawCircle(c, r, new Color(0.985f, 0.985f, 0.975f, na));

        // 已学：浓墨填充，由中心向外晕开
        if (settle > 0f)
        {
            DrawCircle(c, r * (0.25f + 0.75f * settle), new Color(InkDark, 0.96f * na));
            for (int k = 0; k < 7; k++)
            {
                float ang = Hash(i * 11f + k) * Mathf.Tau;
                float dist = r * (0.95f + 0.25f * Hash(i * 5f + k * 3f)) * settle;
                DrawCircle(c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist, 2f + 3.4f * Hash(k * 2.3f + i), new Color(InkDark, 0.75f * na * settle));
            }
        }

        // 环：未学淡墨；可学朱砂呼吸；已学浓墨
        Color ring = v.State switch
        {
            FateNodeState.Learned => new Color(InkDark, na),
            FateNodeState.Ready => new Color(Vermilion.Lerp(InkDark, 0.15f), na * (0.75f + 0.25f * breath)),
            FateNodeState.Poor => new Color(InkMid, 0.75f * na),
            _ => new Color(InkFaint, 0.5f * na),
        };
        Enso(c, r, seed, learned ? 5.5f : 4f, ring);
        if (v.State == FateNodeState.Ready)
            Enso(c, r + 7f + breath * 5f, seed + 1f, 1.8f, new Color(Vermilion, 0.28f * na * (1f - breath * 0.5f)), 0.8f, 0.5f);

        // 字：未学淡墨 / 已学纸色
        Color gc = learned ? new Color(PaperLight, na * settle + 0.001f)
            : v.State == FateNodeState.Ready ? new Color(InkDark, na)
            : v.State == FateNodeState.Poor ? new Color(InkMid, 0.85f * na)
            : new Color(InkFaint, 0.55f * na);
        int gs = (int)(i == 5 ? 52 : 40);
        DrawString(f, new Vector2(c.X - r, c.Y + gs * 0.34f), v.Glyph, HorizontalAlignment.Center, r * 2f, gs, gc);

        // 消耗：未学时挂在节点下方的小墨点 + 数字
        if (!learned)
        {
            Vector2 cp = new(c.X, c.Y + r + 22f);
            DrawCircle(cp + new Vector2(-12f, -5f), 5f, new Color(Vermilion, 0.8f * na));
            DrawString(f, cp + new Vector2(-4f, 0f), $"×{v.Cost}", HorizontalAlignment.Left, 40f, 17,
                new Color(v.State == FateNodeState.Ready ? InkDark : InkMid, na));
        }

        // 学成：墨晕扩散环 + 飞溅
        if (v.Bloom < 1f)
        {
            float b = v.Bloom;
            float e = 1f - Mathf.Pow(1f - b, 3f);
            DrawArc(c, r + 6f + e * 80f, 0f, Mathf.Tau, 48, new Color(InkDark, 0.45f * (1f - b)), 7f * (1f - b) + 1f, true);
            DrawArc(c, r + 2f + e * 46f, 0f, Mathf.Tau, 48, new Color(Vermilion, 0.5f * (1f - b)), 3f * (1f - b) + 0.5f, true);
            for (int k = 0; k < 16; k++)
            {
                float ang = Hash(i * 3f + k * 1.9f) * Mathf.Tau;
                float dist = r + (30f + 90f * Hash(k * 4.4f + i)) * e;
                DrawCircle(c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist, (1f + 4f * Hash(k * 6.1f)) * (1f - b * 0.6f), new Color(InkDark, 0.8f * (1f - b)));
            }
        }

        // 选中：朱砂外圈 + 上方小点
        if (sel)
        {
            Enso(c, r + 13f + breath * 3f, seed + 3f, 2.4f, new Color(Vermilion, 0.85f * na), 0.88f, 1.1f);
            DrawCircle(c + new Vector2(0f, -r - 22f), 3.4f, new Color(Vermilion, na));
        }

        // 长按进度：朱砂弧
        if (HoldNode == i && HoldP > 0.001f)
        {
            Color hc = HoldDenied ? new Color(InkMid, 0.7f) : Vermilion;
            DrawArc(c, r + 22f, -Mathf.Pi / 2f, -Mathf.Pi / 2f + Mathf.Tau * HoldP, 64, hc, 5f, true);
        }
    }

    private void DrawDetail()
    {
        SystemFont f = Kai();
        const float X = 905f, W = 320f;
        // 名称 + 墨线分隔
        DrawString(f, new Vector2(X, 150f), NodeName, HorizontalAlignment.Center, W, 32, InkDark);
        DrawLine(new Vector2(X + 40f, 168f), new Vector2(X + W - 40f, 168f), new Color(InkMid, 0.55f), 1.6f, true);
        DrawLine(new Vector2(X + 90f, 172f), new Vector2(X + W - 90f, 172f), new Color(InkMid, 0.3f), 1f, true);
        // 说明
        DrawMultilineString(f, new Vector2(X + 6f, 206f), NodeDesc, HorizontalAlignment.Left, W - 12f, 17, 6, new Color(InkMid, 0.95f));
        // 画框：留白极简水墨方框 + 淡墨圆相（不再用压抑黑底块）
        Rect2 box = new(X + 6f, 300f, W - 12f, 190f);
        DrawRect(box, new Color(0.965f, 0.965f, 0.955f, 0.95f));
        DrawRect(box, new Color(InkDark, 0.45f), false, 1.8f);
        DrawRect(box.Grow(-6f), new Color(InkFaint, 0.28f), false, 1.0f);
        Vis v = Nodes[Selected];
        Vector2 bc = box.GetCenter();
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.GetTicksMsec() / 700f);
        Color halo = v.State == FateNodeState.Learned ? new Color(InkDark, 0.12f + 0.04f * pulse) : new Color(InkFaint, 0.08f + 0.03f * pulse);
        DrawCircle(bc, 60f, halo);
        Enso(bc, 60f, 2f, 4.2f, new Color(InkDark, v.State == FateNodeState.Learned ? 0.82f : 0.30f));
        DrawString(f, new Vector2(bc.X - 70f, bc.Y + 30f), v.Glyph, HorizontalAlignment.Center, 140f, 84,
            new Color(InkDark, v.State == FateNodeState.Learned ? 0.92f : 0.48f));
        DrawString(f, new Vector2(box.Position.X, box.End.Y - 12f), FateLine, HorizontalAlignment.Center, box.Size.X, 15, new Color(InkMid, 0.80f));
        // 状态
        DrawString(f, new Vector2(X, 520f), NodeStatus, HorizontalAlignment.Center, W, 19,
            v.State == FateNodeState.Ready ? Vermilion : InkMid);
    }

    private void DrawHoldBar()
    {
        SystemFont f = Kai();
        Rect2 r = new(890f, 618f, 340f, 44f);
        Vis v = Nodes[Selected];
        bool can = v.State == FateNodeState.Ready;
        float baseA = can ? 0.92f : 0.48f;
        Color wash = new(0.86f, 0.86f, 0.84f, baseA);
        Color edge = new(wash, 0f);
        float mid = r.Position.X + r.Size.X * 0.5f;
        // 左右渐隐的极简淡墨条
        DrawPolygon(new[] { r.Position, new Vector2(mid, r.Position.Y), new Vector2(mid, r.End.Y), new Vector2(r.Position.X, r.End.Y) },
            new[] { edge, wash, wash, edge });
        DrawPolygon(new[] { new Vector2(mid, r.Position.Y), new Vector2(r.End.X, r.Position.Y), r.End, new Vector2(mid, r.End.Y) },
            new[] { wash, edge, edge, wash });
        DrawLine(new Vector2(r.Position.X + 28f, r.End.Y - 2f), new Vector2(r.End.X - 28f, r.End.Y - 2f), new Color(InkDark, can ? 0.45f : 0.2f), 1.5f, true);
        // 长按填充：由左向右水墨晕满
        if (HoldNode == Selected && HoldP > 0f && !HoldDenied)
        {
            Rect2 fill = new(r.Position.X + 24f, r.Position.Y + 4f, (r.Size.X - 48f) * HoldP, r.Size.Y - 8f);
            DrawRect(fill, new Color(0.18f, 0.18f, 0.17f, 0.18f));
        }
        DrawString(f, new Vector2(r.Position.X, r.Position.Y + 29f), HoldText, HorizontalAlignment.Center, r.Size.X, 18,
            new Color(0.08f, 0.08f, 0.075f, can ? 1f : 0.75f));
    }

    private static float Hash(float x)
    {
        float s = Mathf.Sin(x * 12.9898f) * 43758.5453f;
        return s - Mathf.Floor(s);
    }
}
