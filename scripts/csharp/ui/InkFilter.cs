using System.Linq;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace INK-001 全局水墨滤镜：一个挂在 Root 下的最上层 CanvasLayer + 全屏 shader（读屏幕纹理），
/// 世界与全部 UI 一起套上「墨分五彩」的宣纸水墨质感。不是 autoload（项目约定零 autoload），
/// 由各场景入口调 InkFilter.Ensure(this)，幂等，跨场景切换常驻。
/// 命令行 --no-ink 可关闭（截图 / 对比用）。
/// </summary>
public partial class InkFilter : CanvasLayer
{
    private const string NodeName = "InkFilter";

    public static void Ensure(Node owner)
    {
        InkTransition.Ensure(owner);
        Window root = owner.GetTree().Root;
        if (root.GetNodeOrNull(NodeName) != null) return;
        if (OS.GetCmdlineUserArgs().Contains("--no-ink")) return;
        var layer = new InkFilter { Name = NodeName };
        Callable.From(() => { if (root.GetNodeOrNull(NodeName) == null) root.AddChild(layer); else layer.QueueFree(); }).CallDeferred();
    }

    public override void _Ready()
    {
        Layer = 100;
        ProcessMode = ProcessModeEnum.Always;
        var rect = new ColorRect
        {
            Name = "InkScreen",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = Colors.White,
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ink_screen.gdshader") },
        };
        Texture2D? paper = GD.Load<Texture2D>("res://assets/art/paper/paper_soft.jpg");
        if (paper != null) ((ShaderMaterial)rect.Material).SetShaderParameter("paper_tex", paper);
        rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(rect);
    }
}
