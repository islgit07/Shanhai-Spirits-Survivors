using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace FATE-001 本命树面板（v0.0021）：Tab 打开 / 关闭，打开时暂停。
/// 版面在 scenes/ui/FateTree.tscn：四行自下而上 = 解锁 → 效果¹ / 冷却¹ → 效果² / 冷却² → 顶层合流，
/// 每格一个按钮（名字 + 说明 + 状态）。这里只负责取引用、按 GameRoot 的数据填文字、焦点链与开合；
/// 加点判定在 GameRoot.TryLearnFate（信号向上）。
/// 技能内容全部由用户给出；文案键在 Localization（fate_*）。
/// </summary>
public partial class FateTreePanel : CanvasLayer
{
    private Control _root = null!;
    private Label _title = null!;
    private Label _points = null!;
    private readonly Dictionary<FateNodeId, Button> _buttons = new();
    private bool _isOpen;

    public bool IsOpen => IsInstanceValid(_root) && _root.Visible;
    public int ButtonCount => _buttons.Count;

    /// <summary>面板里学了一格（GameRoot / HUD 跟着刷新）。</summary>
    [Signal] public delegate void LearnedEventHandler();

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;   // 暂停期间仍能操作
        _root = GetNode<Control>("TreeRoot");
        var box = _root.GetNode<CenterContainer>("Center").GetNode<PanelContainer>("Panel").GetNode<VBoxContainer>("VBox");
        _title = box.GetNode<Label>("Title");
        _points = box.GetNode<Label>("Points");
        box.GetNode<Label>("Hint").Text = Localization.T("fate_tree_hint");
        box.GetNode<Label>("Footer").Text = Localization.T("fate_tree_footer");

        // 行号自上而下 0..3；树形自下而上学，所以 Row3 是根
        AddButton(box, "Row0/Ultimate", FateNodeId.Ultimate);
        AddButton(box, "Row1/Power2", FateNodeId.Power2);
        AddButton(box, "Row1/Haste2", FateNodeId.Haste2);
        AddButton(box, "Row2/Power1", FateNodeId.Power1);
        AddButton(box, "Row2/Haste1", FateNodeId.Haste1);
        AddButton(box, "Row3/Unlock", FateNodeId.Unlock);
        _root.Visible = false;
    }

    private void AddButton(VBoxContainer box, string path, FateNodeId id)
    {
        Button b = box.GetNode<Button>(path);
        UiSkin.StyleButton(b, 15, 1.02f);
        FateNodeId captured = id;
        b.Pressed += () => Press(captured);
        _buttons[id] = b;
    }

    /// <summary>打开并刷新：fateId 决定哪棵树，learned = 已学格，points = 可用技能点。</summary>
    public void Open(string fateId, IReadOnlyList<bool> learned, int points)
    {
        _isOpen = true;
        GetTree().Paused = true;
        Refresh(fateId, learned, points);
        _root.Visible = true;
        UiSkin.Reveal(_root);
        // 焦点落在最下面一格可学的（没有就从根开始）
        FateNodeId focus = FateNodeId.Unlock;
        for (int i = 0; i < FateTree.NodeCount; i++)
            if (CanLearn((FateNodeId)i, learned, points)) { focus = (FateNodeId)i; break; }
        CallDeferred(new StringName(nameof(GrabFocusOn)), (int)focus);
    }

    private void GrabFocusOn(int id)
    {
        if (_isOpen && _buttons.TryGetValue((FateNodeId)id, out Button? b)) b.GrabFocus();
    }

    public void Close()
    {
        if (!_isOpen) return;
        _isOpen = false;
        _root.Visible = false;
        GetTree().Paused = false;
    }

    /// <summary>面板里点了一格：交给 GameRoot 判定；学成了刷新并通知。</summary>
    private void Press(FateNodeId id)
    {
        GameRoot? root = GameRoot.Instance;
        if (!_isOpen || root == null) return;
        if (!root.TryLearnFate(id, out _)) return;
        Refresh(root.Companions.FateId, root.FateLearned, root.FateSkillPoints);
        EmitSignal(SignalName.Learned);
    }

    public void PressForSmoke(FateNodeId id) => Press(id);

    public string TextOf(FateNodeId id) => _buttons.TryGetValue(id, out Button? b) ? b.Text : "";

    private static bool CanLearn(FateNodeId id, IReadOnlyList<bool> learned, int points) =>
        !learned[(int)id] && FateTree.PrereqMet(id, learned) && FateTree.Affordable(id, points);

    private void Refresh(string fateId, IReadOnlyList<bool> learned, int points)
    {
        FatePower power = FateTree.PowerOf(fateId);
        string skill = Localization.T($"fate_power_{PowerKey(power)}");
        _title.Text = Localization.T("fate_tree_title", BeastCatalog.NameOf(fateId));
        _points.Text = Localization.T("fate_tree_points", points);
        for (int i = 0; i < FateTree.NodeCount; i++)
        {
            FateNodeId id = (FateNodeId)i;
            string state = learned[i] ? Localization.T("fate_node_learned")
                : !FateTree.PrereqMet(id, learned) ? Localization.T("fate_node_locked")
                : !FateTree.Affordable(id, points) ? Localization.T("fate_node_poor", FateTree.Node(id).Cost)
                : Localization.T("fate_node_can", FateTree.Node(id).Cost);
            _buttons[id].Text = $"{NodeName(id, power, skill)}\n{NodeDesc(id, power)}\n{state}";
            // 学不了的一律压暗；可学的保持高亮
            float alpha = learned[i] ? 0.62f : CanLearn(id, learned, points) ? 1f : 0.42f;
            _buttons[id].Modulate = new Color(1f, 1f, 1f, alpha);
        }
    }

    private static string NodeName(FateNodeId id, FatePower power, string skill) => id switch
    {
        FateNodeId.Unlock => Localization.T("fate_n_unlock", skill),
        FateNodeId.Power1 or FateNodeId.Power2 => Localization.T("fate_n_power"),
        FateNodeId.Haste1 or FateNodeId.Haste2 => Localization.T("fate_n_haste"),
        _ => Localization.T("fate_n_ult"),
    };

    private static string NodeDesc(FateNodeId id, FatePower power) => id switch
    {
        FateNodeId.Unlock => Localization.T($"fate_d_unlock_{PowerKey(power)}"),
        FateNodeId.Power1 or FateNodeId.Power2 =>
            Localization.T(power == FatePower.Recruit ? "fate_d_power_allyhp" : "fate_d_power_duration"),
        FateNodeId.Haste1 or FateNodeId.Haste2 => Localization.T("fate_d_haste"),
        _ => Localization.T($"fate_d_ult_{PowerKey(power)}"),
    };

    private static string PowerKey(FatePower power) => power switch
    {
        FatePower.Invisible => "invisible",
        FatePower.Recruit => "recruit",
        _ => "lifesteal",
    };

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_isOpen) return;
        // Tab / ESC / 手柄 B 关闭；其余（含手柄 Start）一律吞掉，不让暂停菜单叠上来
        if (@event.IsActionPressed("fate_tree") || @event.IsActionPressed("ui_cancel"))
            GameRoot.Instance?.CloseFateTree();
        GetViewport().SetInputAsHandled();
    }
}
