using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// 可复用的水墨 UI 转场层。素材里的中心爆墨、横向扫墨和两侧合墨由同一张
/// CanvasItem shader 合成，场景切换时覆盖屏幕，弹层开关时短促闪过并保持输入可控。
/// 层挂在 Window 下而不是 autoload，符合项目的场景直连约定，并可跨场景保留。
/// </summary>
public partial class InkTransition : CanvasLayer
{
    private const string NodeName = "InkTransition";
    private const string ShaderPath = "res://shaders/ink_transition.gdshader";
    private ColorRect _veil = null!;
    private ShaderMaterial _material = null!;
    private Tween? _tween;
    private bool _running;

    public static void Ensure(Node owner)
    {
        Window root = owner.GetTree().Root;
        if (root.GetNodeOrNull(NodeName) != null) return;
        var layer = new InkTransition { Name = NodeName };
        Callable.From(() =>
        {
            if (root.GetNodeOrNull(NodeName) == null) root.AddChild(layer);
            else layer.QueueFree();
        }).CallDeferred();
    }

    public override void _Ready()
    {
        Layer = 220;
        ProcessMode = ProcessModeEnum.Always;
        _material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
        _veil = new ColorRect
        {
            Name = "InkVeil",
            Color = Colors.White,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = _material,
            Visible = false,
        };
        _veil.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_veil);
    }

    public static void ChangeScene(Node owner, string scenePath, float duration = 0.46f, int style = 0)
    {
        Ensure(owner);
        if (SmokeFlags.AnyRequested())
        {
            owner.GetTree().ChangeSceneToFile(scenePath);
            return;
        }

        InkTransition? layer = owner.GetTree().Root.GetNodeOrNull<InkTransition>(NodeName);
        if (layer == null)
        {
            owner.GetTree().ChangeSceneToFile(scenePath);
            return;
        }
        if (layer._running) return;

        SceneTree tree = owner.GetTree();
        layer.PlayCover(Callable.From(() =>
        {
            tree.ChangeSceneToFile(scenePath);
            layer.CallDeferred(nameof(RevealDeferred), duration + 0.04f);
        }), duration, style);
    }

    public static void Quit(Node owner, float duration = 0.30f)
    {
        Ensure(owner);
        if (SmokeFlags.AnyRequested())
        {
            owner.GetTree().Quit();
            return;
        }

        InkTransition? layer = owner.GetTree().Root.GetNodeOrNull<InkTransition>(NodeName);
        if (layer == null)
        {
            owner.GetTree().Quit();
            return;
        }
        if (layer._running) return;
        SceneTree tree = owner.GetTree();
        layer.PlayCover(Callable.From(() => tree.Quit()), duration, 1);
    }

    /// <summary>弹层开关使用的短转场，回调在完全覆墨时执行，避免看到面板瞬间跳出。</summary>
    public static void Modal(Node owner, Callable applyState, float duration = 0.20f, int style = 0)
    {
        Ensure(owner);
        InkTransition? layer = owner.GetTree().Root.GetNodeOrNull<InkTransition>(NodeName);
        if (layer == null || SmokeFlags.AnyRequested())
        {
            applyState.Call();
            return;
        }
        if (layer._running) return;
        layer.PlayCover(Callable.From(() =>
        {
            applyState.Call();
            layer.Reveal(duration + 0.06f);
        }), duration, style);
    }

    private void PlayCover(Callable coveredAction, float duration, int style)
    {
        if (!IsInstanceValid(_veil) || !IsInstanceValid(_material))
        {
            coveredAction.Call();
            return;
        }

        _tween?.Kill();
        _running = true;
        _veil.MouseFilter = Control.MouseFilterEnum.Stop;
        _veil.Visible = true;
        _material.SetShaderParameter("progress", 0.0f);
        _material.SetShaderParameter("seed", (float)(Time.GetTicksMsec() % 10000) / 1000.0f);
        _material.SetShaderParameter("style", style);
        _tween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        _tween.TweenMethod(Callable.From<float>(value => _material.SetShaderParameter("progress", value)),
            0.0f, 1.0f, Mathf.Max(0.08f, duration));
        _tween.TweenCallback(coveredAction);
    }

    private void Reveal(float duration)
    {
        if (!IsInstanceValid(_veil) || !IsInstanceValid(_material)) return;
        _tween?.Kill();
        _running = true;
        _veil.Visible = true;
        _veil.MouseFilter = Control.MouseFilterEnum.Stop;
        _material.SetShaderParameter("progress", 1.0f);
        _tween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        _tween.TweenMethod(Callable.From<float>(value => _material.SetShaderParameter("progress", value)),
            1.0f, 0.0f, Mathf.Max(0.10f, duration));
        _tween.TweenCallback(Callable.From(() =>
        {
            _veil.Visible = false;
            _veil.MouseFilter = Control.MouseFilterEnum.Ignore;
            _running = false;
        }));
    }

    private void RevealDeferred(double duration)
    {
        // 场景切换在当前帧末生效，延迟一帧再揭开，保证新场景已经完成 _Ready。
        CallDeferred(nameof(RevealAfterFrame), duration);
    }

    private void RevealAfterFrame(double duration) => Reveal((float)duration);
}
