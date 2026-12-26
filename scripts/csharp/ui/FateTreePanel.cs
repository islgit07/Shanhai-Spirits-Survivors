using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace FATE-001 本命树面板（v0.0021，v0.0022 改影之刃零式水墨修行图）：Tab 打开 / 关闭，打开时暂停。
/// 版面在 scenes/ui/FateTree.tscn：宣纸 shader（Paper）+ 水墨画布（Ink = FateInkCanvas，全部代码绘制）+ 六个透明点击区（Buttons，
/// 保留手柄焦点链）。左起解锁，上下两支「效果 / 冷却」向右弧升，右端顶层合流。
/// 学习方式：选中节点后【按住】Enter / A / 鼠标左键约 0.7 秒完成修行（朱砂弧形进度，松手回退）。
/// 这里只负责取引用、按 GameRoot 的数据给画布填状态与文字、长按判定与开合；
/// 加点判定在 GameRoot.TryLearnFate（信号向上）。技能内容全部由用户给出；文案键在 Localization（fate_*）。
/// </summary>
public partial class FateTreePanel : CanvasLayer
{
    private const float HoldSeconds = 0.7f;

    private Control _root = null!;
    private FateInkCanvas _ink = null!;
    private readonly Dictionary<FateNodeId, Button> _buttons = new();
    private readonly Dictionary<FateNodeId, string> _texts = new();
    private readonly FateNodeState[] _states = new FateNodeState[FateTree.NodeCount];
    private bool _isOpen;

    private int _holdId = -1;
    private bool _holding;
    private float _holdT;
    private bool _holdDenied;

    public bool IsOpen => IsInstanceValid(_root) && _root.Visible;
    public int ButtonCount => _buttons.Count;

    /// <summary>面板里学了一格（GameRoot / HUD 跟着刷新）。</summary>
    [Signal] public delegate void LearnedEventHandler();

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;   // 暂停期间仍能操作
        _root = GetNode<Control>("TreeRoot");
        Control stage = _root.GetNode<Control>("Stage");
        _ink = stage.GetNode<FateInkCanvas>("Ink");

        // 节点 id 与画布序号一致；Buttons 下六个透明点击区
        Control buttons = stage.GetNode<Control>("Buttons");
        AddButton(buttons, "Ultimate", FateNodeId.Ultimate);
        AddButton(buttons, "Power2", FateNodeId.Power2);
        AddButton(buttons, "Haste2", FateNodeId.Haste2);
        AddButton(buttons, "Power1", FateNodeId.Power1);
        AddButton(buttons, "Haste1", FateNodeId.Haste1);
        AddButton(buttons, "Unlock", FateNodeId.Unlock);
        _root.Visible = false;
    }

    private void AddButton(Control box, string path, FateNodeId id)
    {
        Button b = box.GetNode<Button>(path);
        // 外观全部由水墨画布画；按钮只做命中区与焦点
        foreach (string state in new[] { "normal", "hover", "pressed", "focus", "disabled" })
            b.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        b.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        int idx = (int)id;
        b.FocusEntered += () => SelectNode(idx);
        b.MouseEntered += () => { if (_isOpen) b.GrabFocus(); };
        // 键盘 / 手柄的确认键同样触发 ButtonDown / ButtonUp，所以长按统一走这两个信号
        b.ButtonDown += () => BeginHold(idx);
        b.ButtonUp += () => EndHold(idx);
        _buttons[id] = b;
    }

    /// <summary>打开并刷新：fateId 决定哪棵树，learned = 已学格，points = 可用技能点。</summary>
    public void Open(string fateId, IReadOnlyList<bool> learned, int points)
    {
        _isOpen = true;
        ResetHold();
        Refresh(fateId, learned, points);
        InkTransition.Modal(this, Callable.From(() =>
        {
            GetTree().Paused = true;
            _root.Visible = true;
            UiSkin.Reveal(_root);
            _ink.PlayIntro();
            // 焦点落在最下面一格可学的（没有就从根开始）
            FateNodeId focus = FateNodeId.Unlock;
            for (int i = 0; i < FateTree.NodeCount; i++)
                if (CanLearn((FateNodeId)i, learned, points)) { focus = (FateNodeId)i; break; }
            CallDeferred(new StringName(nameof(GrabFocusOn)), (int)focus);
        }), 0.20f, 0);
    }

    private void GrabFocusOn(int id)
    {
        if (_isOpen && _buttons.TryGetValue((FateNodeId)id, out Button? b)) b.GrabFocus();
    }

    public void Close()
    {
        if (!_isOpen) return;
        _isOpen = false;
        ResetHold();
        _root.Visible = false;
        GetTree().Paused = false;
    }

    // ───────────────────────────── 长按修行 ─────────────────────────────

    private void ResetHold()
    {
        _holding = false;
        _holdId = -1;
        _holdT = 0f;
        _holdDenied = false;
        _ink.HoldNode = -1;
        _ink.HoldP = 0f;
        _ink.HoldDenied = false;
    }

    private void BeginHold(int idx)
    {
        if (!_isOpen) return;
        _holding = true;
        _holdId = idx;
        _holdT = 0f;
        _holdDenied = _states[idx] != FateNodeState.Ready;
        _ink.HoldNode = idx;
        _ink.HoldDenied = _holdDenied;
        if (_holdDenied) _ink.Shake(idx);
        GameAudio.Cue(this, "tap");
    }

    private void EndHold(int idx)
    {
        if (_holdId == idx) _holding = false;   // 进度由 _Process 回退
    }

    public override void _Process(double delta)
    {
        if (!_isOpen || _holdId < 0) return;
        float dt = (float)delta;
        if (_holding && !_holdDenied)
        {
            _holdT += dt;
            if (_holdT >= HoldSeconds)
            {
                int id = _holdId;
                ResetHold();
                Press((FateNodeId)id);
                return;
            }
        }
        else if (!_holding)
        {
            _holdT = Mathf.Max(0f, _holdT - dt * 3.5f);
            if (_holdT <= 0f) { ResetHold(); return; }
        }
        _ink.HoldP = _holdDenied ? 0f : Mathf.Clamp(_holdT / HoldSeconds, 0f, 1f);
    }

    /// <summary>修行一格：交给 GameRoot 判定；学成了刷新、放墨晕 / 盖章并通知。</summary>
    private void Press(FateNodeId id)
    {
        GameRoot? root = GameRoot.Instance;
        if (!_isOpen || root == null) return;
        if (!root.TryLearnFate(id, out _)) return;
        Refresh(root.Companions.FateId, root.FateLearned, root.FateSkillPoints);
        _ink.PlayLearn((int)id);
        GameAudio.Cue(this, "soul");
        EmitSignal(SignalName.Learned);
    }

    public void PressForSmoke(FateNodeId id) => Press(id);

    public string TextOf(FateNodeId id) => _texts.TryGetValue(id, out string? s) ? s : "";

    private static bool CanLearn(FateNodeId id, IReadOnlyList<bool> learned, int points) =>
        !learned[(int)id] && FateTree.PrereqMet(id, learned) && FateTree.Affordable(id, points);

    private void SelectNode(int idx)
    {
        _ink.Selected = idx;
        FillDetail(idx);
    }

    private string _fateId = "";
    private FatePower _power;

    private void Refresh(string fateId, IReadOnlyList<bool> learned, int points)
    {
        _fateId = fateId;
        _power = FateTree.PowerOf(fateId);
        string skill = Localization.T($"fate_power_{PowerKey(_power)}");
        string fateName = BeastCatalog.NameOf(fateId);
        _ink.Title = Localization.T("fate_tree_title", fateName);
        _ink.Points = Localization.T("fate_tree_points", points);
        _ink.Hint = Localization.T("fate_tree_hint");
        _ink.Footer = Localization.T("fate_tree_footer");
        _ink.FateLine = $"{fateName} · {skill}";
        _ink.SealText = fateName.Length <= 2 ? fateName : "本命";

        int count = 0;
        for (int i = 0; i < FateTree.NodeCount; i++)
        {
            FateNodeId id = (FateNodeId)i;
            FateNodeState st = learned[i] ? FateNodeState.Learned
                : !FateTree.PrereqMet(id, learned) ? FateNodeState.Locked
                : !FateTree.Affordable(id, points) ? FateNodeState.Poor
                : FateNodeState.Ready;
            FateInkCanvas.Vis v = _ink.Nodes[i];
            if (st == FateNodeState.Learned) { count++; if (v.State != FateNodeState.Learned) { v.Settle = 1f; v.Bloom = 1f; } }
            else { v.Settle = 0f; v.Bloom = 1f; }
            v.State = st;
            v.Cost = FateTree.Node(id).Cost;
            _states[i] = st;

            string state = st switch
            {
                FateNodeState.Learned => Localization.T("fate_node_learned"),
                FateNodeState.Locked => Localization.T("fate_node_locked"),
                FateNodeState.Poor => Localization.T("fate_node_poor", v.Cost),
                _ => Localization.T("fate_node_can", v.Cost),
            };
            string text = $"{NodeName(id, _power, skill)}\n{NodeDesc(id, _power)}\n{state}";
            _texts[id] = text;
            _buttons[id].TooltipText = text;
        }
        _ink.LearnedCount = count;
        FillDetail(_ink.Selected);
    }

    private void FillDetail(int idx)
    {
        if (string.IsNullOrEmpty(_fateId)) return;
        FateNodeId id = (FateNodeId)idx;
        string skill = Localization.T($"fate_power_{PowerKey(_power)}");
        FateNodeState st = _states[idx];
        int cost = FateTree.Node(id).Cost;
        _ink.NodeName = NodeName(id, _power, skill);
        _ink.NodeDesc = NodeDesc(id, _power);
        _ink.NodeStatus = st switch
        {
            FateNodeState.Learned => Localization.T("fate_node_learned"),
            FateNodeState.Locked => Localization.T("fate_node_locked"),
            FateNodeState.Poor => Localization.T("fate_node_poor", cost),
            _ => Localization.T("fate_node_can", cost),
        };
        _ink.HoldText = st switch
        {
            FateNodeState.Ready => Localization.T("fate_hold_can", cost),
            FateNodeState.Learned => Localization.T("fate_hold_learned"),
            FateNodeState.Poor => Localization.T("fate_node_poor", cost),
            _ => Localization.T("fate_node_locked"),
        };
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
