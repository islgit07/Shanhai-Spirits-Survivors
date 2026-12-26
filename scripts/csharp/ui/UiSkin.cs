using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace UIS-001 统一 UI 调色板 + 系统中文字体。
/// Godot 内置字体不含 CJK，用 SystemFont 请求系统中文字体（不分发字体文件）。
/// 已知限制：目标机器若无中文字体会显示方块，见 docs/refactor-v0.003.md。
/// </summary>
public static class UiSkin
{
    public static readonly Color Gold = new(0.93f, 0.80f, 0.52f);
    public static readonly Color Blue = new(0.62f, 0.78f, 0.78f);
    public static readonly Color Crimson = new(0.86f, 0.30f, 0.22f);
    public static readonly Color Jade = new(0.52f, 0.76f, 0.62f);
    public static readonly Color Ink = new(0.07f, 0.058f, 0.048f);
    public static readonly Color Panel = new(0.12f, 0.098f, 0.078f, 0.94f);
    public static readonly Color Text = new(0.93f, 0.88f, 0.74f);

    private static SystemFont? _font;
    private static readonly StringName FontKey = new("font");
    private static readonly StringName FontSizeKey = new("font_size");
    private static readonly StringName FontColorKey = new("font_color");

    public static SystemFont CjkFont()
    {
        if (_font != null) return _font;
        _font = new SystemFont();
        var names = new Godot.Collections.Array<string>
        {
            "KaiTi", "楷体", "STKaiti", "Microsoft YaHei", "Microsoft YaHei UI", "Noto Sans CJK SC", "SimHei", "sans-serif",
        };
        _font.Set("font_names", names);
        return _font;
    }

    public static readonly Color EmptySlot = new(0.64f, 0.58f, 0.46f);
    public static readonly Color SubtleText = new(0.66f, 0.60f, 0.48f);    // 白箱面板次级说明文字
    public static readonly Color CardBg = new(0.075f, 0.062f, 0.050f, 0.94f);

    /// <summary>Ink 的半透明变体（白箱面板底色 / 种子徽章共用）。</summary>
    public static Color InkAlpha(float alpha) => new(Ink.R, Ink.G, Ink.B, alpha);

    /// <summary>给场景里已有的 Label 套统一字体 / 字号 / 颜色（MakeLabel 的样式部分，供多处复用）。</summary>
    public static void StyleLabel(Label label, int size, Color color)
    {
        label.AddThemeFontOverride(FontKey, CjkFont());
        label.AddThemeFontSizeOverride(FontSizeKey, size);
        label.AddThemeColorOverride(FontColorKey, color);
    }

    public static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label { Text = text };
        StyleLabel(l, size, color);
        return l;
    }

    public static Button MakeButton(string text, int size = 18)
    {
        var b = new Button { Text = text };
        StyleButton(b, size);
        return b;
    }

    /// <summary>
    /// 是否减弱动效：优先读玩家在设置页的选择（持久化到 user://），首次进入时默认跟随系统无障碍开关。
    /// 改这一处即可让全部按钮/入场动效统一响应设置，无需各场景单独判断。
    /// </summary>
    public static bool ReducedMotion => SettingsService.ReducedMotion;

    /// <summary>字体和各状态由 Moon.tres 提供。每个按钮只在创建时绑定一次反馈。</summary>
    public static void StyleButton(Button b, int size = 18, float emphasis = 1.025f)
    {
        b.AddThemeFontSizeOverride(FontSizeKey, size);
        b.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        bool reduced = ReducedMotion;

        // 只改绘制变换，容器布局、命中区域和手柄焦点邻居保持稳定。
        b.OffsetTransformEnabled = !reduced;
        b.OffsetTransformVisualOnly = true;
        b.OffsetTransformPivotRatio = Vector2.One * 0.5f;
        Tween? feedback = null;
        bool down = false;
        void Update()
        {
            if (!b.IsInsideTree() || b.Disabled) return;
            bool active = b.HasFocus() || b.IsHovered();
            feedback?.Kill();
            feedback = Motion(b).SetParallel();
            Color tint = down ? new Color(0.85f, 0.77f, 0.65f) : Colors.White;
            feedback.TweenProperty(b, "self_modulate", tint, down ? 0.06 : 0.16);
            if (!reduced)
            {
                float scale = down ? 0.97f : active ? emphasis : 1f;
                feedback.TweenProperty(b, "offset_transform_scale", Vector2.One * scale, down ? 0.07 : 0.15);
            }
        }
        b.ButtonDown += () => GameAudio.Cue(b, "tap");
        b.MouseEntered += Update;
        b.MouseExited += Update;
        b.FocusEntered += Update;
        b.FocusExited += Update;
        b.ButtonDown += () => { down = true; Update(); };
        b.ButtonUp += () => { down = false; Update(); };
    }

    private static Tween Motion(Node owner) => owner.CreateTween()
        .SetPauseMode(Tween.TweenPauseMode.Process).SetIgnoreTimeScale(true)
        .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);

    /// <summary>绑定一次。反复开关弹窗时从固定起点重播，关闭和输入无需等待动画。</summary>
    public static void Reveal(Control control, double delay = 0)
    {
        bool reduced = ReducedMotion;
        control.OffsetTransformEnabled = !reduced;
        control.OffsetTransformVisualOnly = true;
        Tween? entrance = null;
        void Play()
        {
            entrance?.Kill();
            if (!control.IsVisibleInTree()) return;
            control.Modulate = new Color(control.Modulate, reduced ? 0.45f : 0f);
            entrance = Motion(control).SetParallel();
            entrance.TweenProperty(control, "modulate:a", 1f, 0.22).SetDelay(reduced ? 0 : delay);
            if (!reduced)
            {
                control.OffsetTransformPosition = new Vector2(0f, 12f);
                entrance.TweenProperty(control, "offset_transform_position", Vector2.Zero, 0.3).SetDelay(delay);
            }
        }
        control.VisibilityChanged += Play;
        Play();
    }

    public static ProgressBar MakeBar(Vector2 pos, Vector2 size, Color tint)
    {
        var bar = new ProgressBar { Position = pos, Size = size };
        StyleBar(bar, tint);
        return bar;
    }

    /// <summary>给场景里摆好的进度条套统一口径（0~100、不显示百分比、用 tint 调色）。</summary>
    public static void StyleBar(ProgressBar bar, Color tint)
    {
        bar.MinValue = 0.0;
        bar.MaxValue = 100.0;
        bar.ShowPercentage = false;
        bar.Modulate = tint;
    }

    public static ColorRect MakePanel(Rect2 rect, Color? color = null) => new()
    {
        Color = color ?? Panel,
        Position = rect.Position,
        Size = rect.Size,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    /// <summary>
    /// 开发用地图种子徽章：常驻屏幕角落（默认右上角；传 topLeft 可指定固定位置避开白箱图例）。
    /// 只显示当前地形种子，便于复现地图；不提供输入 / 切换功能。
    /// 返回 Label，换种子时调用 RefreshSeed 更新。
    /// </summary>
    public static Label MakeSeedBadge(Node parent, int seed, Vector2? topLeft = null)
    {
        var layer = new CanvasLayer { Name = "DevSeedUi" };
        parent.AddChild(layer);

        const float W = 200f, H = 32f, M = 14f, T = 14f;
        var bg = MakePanel(new Rect2(Vector2.Zero, new Vector2(W, H)), InkAlpha(0.82f));
        bg.Name = "SeedBack";
        var label = MakeLabel(SeedText(seed), 15, Gold);
        label.Name = "SeedLabel";
        label.MouseFilter = Control.MouseFilterEnum.Ignore;

        if (topLeft.HasValue)
        {
            bg.Position = topLeft.Value;
            label.Position = topLeft.Value + new Vector2(9f, 5f);
            label.Size = new Vector2(W - 18f, H - 10f);
        }
        else
        {
            AnchorTopRight(bg, W, H, T, M);
            AnchorTopRight(label, W - 18f, H - 10f, T + 5f, M + 9f);
        }
        layer.AddChild(bg);
        layer.AddChild(label);
        return label;
    }

    public static string SeedText(int seed) => $"SEED  {seed}";

    public static void RefreshSeed(Label label, int seed) => label.Text = SeedText(seed);

    /// <summary>右上角常驻徽章（原种子位置）改显示当前魂魄数量，捡到 / 买到魂魄即时刷新。</summary>
    public static Label MakeSoulBadge(Node parent, Vector2? topLeft = null)
    {
        var layer = new CanvasLayer { Name = "SoulBadgeUi" };
        parent.AddChild(layer);

        const float W = 200f, H = 32f, M = 14f, T = 14f;
        var bg = MakePanel(new Rect2(Vector2.Zero, new Vector2(W, H)), InkAlpha(0.82f));
        bg.Name = "SoulBack";
        var label = MakeLabel(SoulText(SaveGame.Data.Souls), 15, Gold);
        label.Name = "SoulLabel";
        label.MouseFilter = Control.MouseFilterEnum.Ignore;

        if (topLeft.HasValue)
        {
            bg.Position = topLeft.Value;
            label.Position = topLeft.Value + new Vector2(9f, 5f);
            label.Size = new Vector2(W - 18f, H - 10f);
        }
        else
        {
            AnchorTopRight(bg, W, H, T, M);
            AnchorTopRight(label, W - 18f, H - 10f, T + 5f, M + 9f);
        }
        layer.AddChild(bg);
        layer.AddChild(label);
        return label;
    }

    public static string SoulText(int souls) => Localization.T("souls", souls);

    public static void RefreshSoulBadge(Label label) => label.Text = SoulText(SaveGame.Data.Souls);

    private static void AnchorTopRight(Control c, float w, float h, float top, float rightMargin)
    {
        c.AnchorLeft = 1f;
        c.AnchorRight = 1f;
        c.AnchorTop = 0f;
        c.AnchorBottom = 0f;
        c.OffsetLeft = -rightMargin - w;
        c.OffsetRight = -rightMargin;
        c.OffsetTop = top;
        c.OffsetBottom = top + h;
    }
}
