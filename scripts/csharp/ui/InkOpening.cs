using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// 开始页的水墨背景视频。视频是开始页本身的底层，不在播放结束时切换成另一张菜单背景。
/// </summary>
public partial class InkOpening : Control
{
    [Signal]
    public delegate void FinishedEventHandler();

    private VideoStreamPlayer _video = null!;
    private bool _announced;
    private Tween? _idleTween;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _video = GetNode<VideoStreamPlayer>("Video");
        _video.Finished += OnVideoFinished;
        SetProcess(false);
    }

    public void Start()
    {
        _announced = false;
        _idleTween?.Kill();
        Visible = true;
        _video.Visible = true;
        _video.SelfModulate = Colors.White;
        _video.Play();
    }

    public void Skip()
    {
        if (_announced) return;
        _video.Paused = true;
        AnnounceFinished();
    }

    private void OnVideoFinished() => AnnounceFinished();

    private void AnnounceFinished()
    {
        if (_announced) return;
        _announced = true;
        // 保留视频结束时的最后一帧，开始页继续使用它作为背景。
        // 很轻的亮度呼吸让画面保持活着，避免重新播放整段墨迹造成突兀跳变。
        _idleTween?.Kill();
        _idleTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut)
            .SetLoops();
        _idleTween.TweenProperty(_video, "self_modulate", new Color(0.94f, 0.94f, 0.94f, 1f), 3.8);
        _idleTween.TweenProperty(_video, "self_modulate", Colors.White, 4.6);
        EmitSignal(SignalName.Finished);
    }
}
