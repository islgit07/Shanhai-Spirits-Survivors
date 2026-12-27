using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace CODEX-001 怪物图鉴（用户拍板：图鉴只做怪物；数据源 MonsterCodex，十种与 kind 一一对应）。
/// 左栏 List 生成十个按钮（按解锁波次），右栏详情显示：中文名 / 出处 / 机制 / 解锁波次 / 主体色。
/// 图鉴是纯展示页——只读数据表、不改存档、不加发现/解锁状态（基础功能，按纪律不擅自扩）。
/// --library-smoke 跑「条目数=kind 数 / 逐条选中详情更新 / 焦点链 / 返回目标 / 波次单调」断言并输出 LIBRARY_SMOKE_JSON。
/// </summary>
public partial class Library : Control
{
    [Signal] public delegate void ClosedEventHandler();

    private const string StartScenePath = "res://scenes/StartPage.tscn";

    public bool OverlayMode { get; set; }

    private VBoxContainer _list = null!;
    private VBoxContainer _detail = null!;
    private Button _back = null!;
    private Label _hint = null!;
    private readonly List<Button> _items = new();
    private int _selected = -1;

    public override void _Ready()
    {
        InkFilter.Ensure(this);
        if (OverlayMode) ProcessMode = ProcessModeEnum.Always;
        _list = GetNode<VBoxContainer>("ListPanel/ListScroll/List");
        _detail = GetNode<VBoxContainer>("DetailPanel/Margin/Detail");
        _back = GetNode<Button>("Back");
        _hint = GetNode<Label>("Hint");
        if (GetNodeOrNull<Label>("Title") is Label title) title.Text = Localization.T("codex_title");
        _back.Text = Localization.T("back");

        BuildList();
        UiSkin.StyleButton(_back);
        UiSkin.StyleLabel(_hint, 15, UiSkin.SubtleText);
        _hint.Text = Localization.T("library_hint");

        _back.Pressed += OnBack;
        // 焦点链：列表上下首尾循环，列表末尾接返回，返回上接列表末尾。
        int n = _items.Count;
        for (int i = 0; i < n; i++)
        {
            _items[i].FocusNeighborTop = _items[(i + n - 1) % n].GetPath();
            _items[i].FocusNeighborBottom = _items[(i + 1) % n].GetPath();
        }
        if (n > 0)
        {
            _items[n - 1].FocusNeighborBottom = _back.GetPath();
            _back.FocusNeighborTop = _items[n - 1].GetPath();
            _back.FocusNeighborBottom = _items[0].GetPath();
        }

        Select(0);
        if (SmokeFlags.Has("--library-smoke"))
        {
            CallDeferred(new StringName(nameof(RunSmoke)));
            return;
        }
        _items[0].GrabFocus();
    }

    private void BuildList()
    {
        for (int i = 0; i < MonsterCodex.Count; i++)
        {
            MonsterCodex.Entry e = MonsterCodex.All[i];
            int index = i;
            var btn = UiSkin.MakeButton(Localization.T("library_item", e.FirstWave.ToString("00"), e.LocalizedName), 19);
            btn.CustomMinimumSize = new Vector2(0f, 52f);
            btn.FocusMode = Control.FocusModeEnum.All;
            btn.Pressed += () => Select(index);
            // 焦点进入即更新详情（手柄上下移动也能翻页，不必非要点按）。
            btn.FocusEntered += () => Select(index);
            _items.Add(btn);
            _list.AddChild(btn);
        }
    }

    private void Select(int index)
    {
        if (index < 0 || index >= MonsterCodex.Count) return;
        _selected = index;
        MonsterCodex.Entry e = MonsterCodex.All[index];

        foreach (Node child in _detail.GetChildren())
        {
            _detail.RemoveChild(child);
            child.QueueFree();
        }

        Label name = UiSkin.MakeLabel(e.LocalizedName, 30, e.Tint);
        name.MouseFilter = Control.MouseFilterEnum.Ignore;
        _detail.AddChild(name);

        _detail.AddChild(UiSkin.MakeLabel("────────────────", 16, UiSkin.SubtleText));
        AddDetailLine(Localization.T("library_source"), e.LocalizedSource);
        AddDetailLine(Localization.T("library_mechanic"), e.LocalizedMechanism);
        AddDetailLine(Localization.T("library_unlock"), Localization.T("library_wave", e.FirstWave));

        Label mark = UiSkin.MakeLabel("■", 26, e.Tint);
        mark.MouseFilter = Control.MouseFilterEnum.Ignore;
        _detail.AddChild(mark);
        _hint.Text = Localization.T("library_hint_n", index + 1, MonsterCodex.Count, e.LocalizedName, e.FirstWave);
    }

    private void AddDetailLine(string key, string value)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        Label k = UiSkin.MakeLabel(key, 19, UiSkin.Gold);
        k.CustomMinimumSize = new Vector2(64f, 0f);
        k.MouseFilter = Control.MouseFilterEnum.Ignore;
        Label v = UiSkin.MakeLabel(value, 18, UiSkin.Text);
        v.AutowrapMode = TextServer.AutowrapMode.Word;
        v.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        v.MouseFilter = Control.MouseFilterEnum.Ignore;
        row.AddChild(k);
        row.AddChild(v);
        _detail.AddChild(row);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // ESC / 手柄 B（ui_cancel）返回开始页（与「返回」按钮一致）。
        if (@event.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            OnBack();
        }
    }

    private void OnBack()
    {
        if (OverlayMode)
        {
            EmitSignal(SignalName.Closed);
            return;
        }
        InkTransition.ChangeScene(this, StartScenePath, 0.42f, 3);
    }

    // ---------------------------------------------------------------- 无头冒烟
    private void RunSmoke()
    {
        var kinds = new HashSet<int>();
        bool wavesAscending = true;
        for (int i = 0; i < MonsterCodex.Count; i++)
        {
            kinds.Add(MonsterCodex.All[i].Kind);
            if (i > 0 && MonsterCodex.All[i].FirstWave < MonsterCodex.All[i - 1].FirstWave)
                wavesAscending = false;
        }
        // 图鉴条目必须覆盖全部 10 种 kind，且无重复。
        bool coversAllKinds = kinds.Count == MonsterCodex.Count
            && Enumerable.Range(MonsterField.ShamblerKind, MonsterCodex.Count).All(k => kinds.Contains(k));

        bool listOk = _items.Count == MonsterCodex.Count
                      && _list.GetChildCount() == MonsterCodex.Count;
        bool focusOk = _items.Count > 0
                       && _items.All(b => b.FocusMode == Control.FocusModeEnum.All)
                       && _items.All(b => b.FocusNeighborBottom != b.GetPath())
                       && _back.FocusNeighborTop == _items[^1].GetPath()
                       && _items[^1].FocusNeighborBottom == _back.GetPath();

        // 逐条选中，详情首行应显示对应中文名。
        bool detailOk = true;
        for (int i = 0; i < MonsterCodex.Count; i++)
        {
            Select(i);
            if (_detail.GetChildCount() < 5
                || _detail.GetChild(0) is not Label name
                || name.Text != MonsterCodex.All[i].Name)
                detailOk = false;
        }

        bool backOk = FileAccess.FileExists(StartScenePath);
        var assertions = new Dictionary<string, bool>
        {
            ["ten_entries_cover_all_kinds"] = coversAllKinds && MonsterCodex.Count == 10,
            ["waves_ascending"] = wavesAscending,
            ["list_buttons"] = listOk,
            ["focus_chain"] = focusOk,
            ["detail_updates_per_entry"] = detailOk,
            ["back_target_exists"] = backOk,
        };
        bool ok = assertions.Values.All(v => v);
        var report = new Dictionary<string, object>
        {
            ["project"] = "山海幻灵",
            ["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
            ["scene"] = "Library",
            ["result"] = ok ? "PASS" : "FAIL",
            ["source"] = "MonsterCodex（两份刷怪决策文档）",
            ["selected_index"] = _selected,
            ["assertions"] = assertions,
        };
        GD.Print("LIBRARY_SMOKE_JSON_BEGIN");
        GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
        GD.Print("LIBRARY_SMOKE_JSON_END");
        GD.Print($"[LIBRARY] smoke result={(ok ? "PASS" : "FAIL")}");
        GetTree().Quit(ok ? 0 : 1);
    }
}
