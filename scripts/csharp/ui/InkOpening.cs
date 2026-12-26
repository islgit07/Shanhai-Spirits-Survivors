using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// 开始页的无菜单水墨序幕。参考中心墨团逐渐扩散的遮罩素材，保持白纸留白和柔和灰阶。
/// </summary>
public partial class InkOpening : Control
{
    [Signal]
    public delegate void FinishedEventHandler();

    private VideoStreamPlayer _video = null!;
    private bool _finished;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _video = GetNode<VideoStreamPlayer>("Video");
        GD.Print($"[INTRO] video_ready stream={_video.Stream != null} size={Size}");
        _video.Finished += OnVideoFinished;
        SetProcess(false);
    }

    public void Start()
    {
        _finished = false;
        Visible = true;
        _video.Visible = true;
        _video.Play();
        GD.Print($"[INTRO] video_playing={_video.IsPlaying()}");
    }

    public void Skip()
    {
        _video.Stop();
        Finish();
    }

    private void OnVideoFinished() => Finish();

    private void Finish()
    {
        if (_finished) return;
        _finished = true;
        _video.Stop();
        Visible = false;
        EmitSignal(SignalName.Finished);
    }
}
