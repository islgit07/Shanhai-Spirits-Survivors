using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace NIGHT-001 篝火（v0.0008）：昼夜循环的开关，固定在出生点（GND-001 地面连续）。
/// 交互 = interact action（E 键 / 手柄 A）：
///   · 白天 + 篝火旁（Zone 的碰撞圆内）+ 按下 → IgniteRequested（GameRoot 转发给 NightDirector 点燃黑夜）
///   · 黑夜 + 篝火旁 + 按住持续 CampfireHoldTime 秒且期间不受伤 → DawnPrayerCompleted（祈祷天亮）
///     受伤（Master.HealthChanged）立即重置进度——「不受伤长按」是设计核心，不是手感装饰。
/// 外观与感应区都在场景 scenes/gameplay/campfire.tscn 里（木堆 / 火焰粒子 / Zone），可直接在 Godot 编辑器里调；
/// 本脚本只管交互逻辑。
/// </summary>
public partial class Campfire : Node2D
{
    /// <summary>按键提示离篝火中心的偏移（世界格）。手感类数值：检查器可调。</summary>
    [Export] public Vector2 PromptOffset { get; set; } = GameDefs.CampfirePromptOffset;

    /// <summary>按键提示的根节点（在 HUD 场景里，屏幕坐标）；Main.tscn 里用 NodePath 指过去。没指就不显示提示。</summary>
    [Export] public Control? PromptRoot { get; set; }

    private Master? _player;
    private bool _playerInZone;
    private bool _lit;
    private float _holdTime;
    private GpuParticles2D? _flame;
    private Label _promptKey = null!;
    private Label _promptHint = null!;
    private string _lastPromptText = "";

    /// <summary>篝火是否点燃（黑夜进行中的视觉口径）。</summary>
    public bool Lit => _lit;

    /// <summary>祈祷是否进行中（HUD 进度条显隐）。</summary>
    public bool HoldActive { get; private set; }

    /// <summary>祈祷进度（0..1，HUD 进度条）。</summary>
    public float HoldProgress => Mathf.Clamp(_holdTime / GameDefs.CampfireHoldTime, 0f, 1f);

    /// <summary>点燃请求（白天 + 篝火旁 + 按下；GameRoot 转发给 NightDirector.Ignite）。</summary>
    [Signal] public delegate void IgniteRequestedEventHandler();

    /// <summary>祈祷完成（黑夜 + 长按不受伤满 CampfireHoldTime；GameRoot 转发给 NightDirector.Dawn）。</summary>
    [Signal] public delegate void DawnPrayerCompletedEventHandler();

    private static readonly StringName InteractAction = new("interact");

    public override void _Ready()
    {
        // 外观与感应区都来自场景（campfire.tscn），这里只接线
        _flame = GetNodeOrNull<GpuParticles2D>("Flame");
        Area2D? zone = GetNodeOrNull<Area2D>("Zone");
        if (zone != null)
        {
            zone.BodyEntered += OnZoneEntered;
            zone.BodyExited += OnZoneExited;
        }

        // 检查器里指的提示根节点如果在场景加载时没解析出来（指向的是别的子场景里的节点时会这样），按约定路径兜底
        PromptRoot ??= GetNodeOrNull<Control>("../Hud/Root/PromptRoot");
        // FEEL-001 交互提示：节点在 HUD 场景里（屏幕坐标——世界坐标里的文字会被镜头缩放放大几十倍）。
        // 本脚本只负责显隐、文字和「跟着篝火头顶走」。
        if (PromptRoot != null)
        {
            _promptKey = PromptRoot.GetNode<Label>("KeyBox/KeyLabel");
            _promptHint = PromptRoot.GetNode<Label>("HintLabel");
            UiSkin.StyleLabel(_promptKey, 20, UiSkin.Gold);
            UiSkin.StyleLabel(_promptHint, 15, UiSkin.Text);
            _promptKey.Text = InputDevice.InteractPrompt;
            PromptRoot.Visible = false;
        }
    }

    /// <summary>交互提示是否正在显示（玩家在篝火旁且活着；冒烟断言锚点）。</summary>
    public bool PromptVisible => PromptRoot != null && IsInstanceValid(PromptRoot) && PromptRoot.Visible;

    /// <summary>提示里的按键文字（E / A；冒烟断言锚点）。</summary>
    public string PromptKeyText => _promptKey != null ? _promptKey.Text : "";

    /// <summary>提示的说明文字（点燃 / 长按祈祷；冒烟断言锚点）。</summary>
    public string PromptHintText => _promptHint != null ? _promptHint.Text : "";

    /// <summary>
    /// 刷新提示：显示与否由「玩家在不在篝火旁」决定，文字由「白天 / 黑夜 + 最近使用的设备」决定。
    /// 提示框的左上角对到「篝火头顶那一点」换算到屏幕上的位置（随镜头移动）。
    /// </summary>
    private void UpdatePrompt(bool playerNear)
    {
        if (PromptRoot == null) return;
        bool show = playerNear && _player != null && IsInstanceValid(_player) && !_player.Dead
                    && !MerchantTakesPrompt();
        PromptRoot.Visible = show;
        if (!show)
        {
            _lastPromptText = "";
            return;
        }
        Vector2 size = PromptRoot.Size;
        Vector2 anchor = GetViewport().GetCanvasTransform() * (GlobalPosition + PromptOffset);
        PromptRoot.Position = new Vector2(anchor.X - size.X * 0.5f, anchor.Y - size.Y);
        string key = InputDevice.InteractPrompt;
        string hint = _lit ? Localization.T("campfire_pray_hint") : Localization.T("campfire_ignite_hint");
        if (key != _promptKey.Text) _promptKey.Text = key;
        if (hint != _lastPromptText)
        {
            _promptHint.Text = hint;
            _lastPromptText = hint;
        }
    }

    /// <summary>绑定交互主体（GameRoot 调用；受伤重置监听接在 Master.HealthChanged 上）。</summary>
    public void Bind(Master player)
    {
        _player = player;
        player.HealthChanged += OnPlayerHealthChanged;
    }

    /// <summary>点燃 / 熄灭火焰与状态（GameRoot 在昼夜状态切换后调用）。</summary>
    public void SetLit(bool lit)
    {
        _lit = lit;
        if (_flame != null) _flame.Emitting = lit;
        if (!lit) _holdTime = 0f;
    }

    /// <summary>重置为白天（每局开始时调用）。</summary>
    public void ResetToDay() => SetLit(false);

    public override void _PhysicsProcess(double delta)
    {
        HoldActive = false;
        if (_player == null || !IsInstanceValid(_player) || _player.Dead)
        {
            _holdTime = 0f;
            UpdatePrompt(false);
            return;
        }
        UpdatePrompt(_playerInZone);   // FEEL-001：在篝火旁就显示按键提示
        if (!_playerInZone)
        {
            _holdTime = 0f;
            return;
        }

        if (!_lit)
        {
            // 白天：按下即点燃（不需要长按——开战是玩家主动选择）
            if (Input.IsActionJustPressed(InteractAction))
                EmitSignal(SignalName.IgniteRequested);
            return;
        }

        // 黑夜：按住累计祈祷；松手缓慢回落；受伤（HealthChanged）立即清零
        if (Input.IsActionPressed(InteractAction))
        {
            HoldActive = true;
            _holdTime += (float)delta;
            if (_holdTime >= GameDefs.CampfireHoldTime)
            {
                _holdTime = 0f;
                HoldActive = false;
                EmitSignal(SignalName.DawnPrayerCompleted);
            }
        }
        else
        {
            _holdTime = Mathf.Max(0f, _holdTime - (float)delta * 2f);   // 松手快速回落
        }
    }

    private void OnZoneEntered(Node body)
    {
        if (body == _player) _playerInZone = true;
    }

    private void OnZoneExited(Node body)
    {
        if (body == _player)
        {
            _playerInZone = false;
            _holdTime = 0f;   // 离开篝火 = 祈祷中断
        }
    }

    private void OnPlayerHealthChanged(int hp) => _holdTime = 0f;   // 受伤重置祈祷进度（设计核心）

    /// <summary>商人离玩家更近时（且在场、没被对话占用），提示让给商人；否则篝火自己显示。</summary>
    private bool MerchantTakesPrompt()
    {
        GameRoot? root = GameRoot.Instance;
        if (root == null || root.DialogueOpen || root.MerchantNode == null || _player == null) return false;
        if (!root.MerchantNode.PlayerInRange) return false;
        return _player.GlobalPosition.DistanceTo(root.MerchantNode.GlobalPosition)
               < _player.GlobalPosition.DistanceTo(GlobalPosition);
    }
}
