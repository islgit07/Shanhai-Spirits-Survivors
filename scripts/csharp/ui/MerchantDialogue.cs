using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace SHOP-001 商人 Galgame 式对话 + 每昼商城界面（v0.0019+）。
/// 布局仿二次元视觉小说（Galgame）：左侧透明底行脚灵商大立绘、底部横贯式描金对话框 + 左上角悬浮角色名牌、
/// 右上悬浮「第 N 昼 / 魂魄」徽章、中右侧悬浮分支选项条；台词带逐字打字机演出（支持减弱动效与点击瞬显）。
/// 货单按局内昼夜轮转（每经历一次天黑→天亮换新 4 件货，不再挂钩现实日历时间）。
/// </summary>
public partial class MerchantDialogue : CanvasLayer
{
    public enum Page { Menu, Backstory, Guide, Shop, Beast, BuyResult }
    private Page _page = Page.Menu;
    private int _guideStep;
    private bool _isOpen;
    private Control _root = null!;
    private Control _tachie = null!;
    private PanelContainer _dialogueBar = null!;
    private Label _title = null!;
    private Label _dayBadge = null!;
    private Label _souls = null!;
    private Label _body = null!;
    private Label _hint = null!;
    private Label _nextMark = null!;
    private VBoxContainer _options = null!;
    private readonly List<Button> _optionButtons = new();
    private readonly List<ShopGood> _today = new();
    private string _message = "";
    private string _dateKey = "";
    private Tween? _typeTween;
    private float _pulseClock;

    public bool IsOpen => IsInstanceValid(_root) && _root.Visible;
    public Page CurrentPage => _page;
    public bool HasStockToday => _today.Count == GameDefs.MerchantDailyStock;

    [Signal] public delegate void ClosedEventHandler();

    private static readonly StringName CancelAction = new("ui_cancel");

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _root = GetNode<Control>("DialogueRoot");
        _tachie = _root.GetNode<Control>("Tachie");
        _dialogueBar = _root.GetNode<PanelContainer>("DialogueBar");
        _title = _root.GetNode<Label>("NamePlate/Title");
        _dayBadge = _root.GetNode<Label>("Badges/DayBadge");
        _souls = _root.GetNode<Label>("Badges/Souls");
        _body = _root.GetNode<Label>("DialogueBar/VBox/Body");
        _hint = _root.GetNode<Label>("DialogueBar/VBox/FooterRow/Hint");
        _nextMark = _root.GetNode<Label>("DialogueBar/VBox/FooterRow/NextMark");
        _options = _root.GetNode<VBoxContainer>("ChoiceArea/Options");
        _dialogueBar.GuiInput += OnDialogueBarInput;
        UiSkin.Reveal(_tachie);
        UiSkin.Reveal(_dialogueBar, 0.04);
        _root.Visible = false;
        SetProcess(false);
        if (SmokeFlags.Has("--merchant-smoke") && GetParent() is not GameRoot)
            CallDeferred(new StringName(nameof(RunSmoke)));
    }

    public override void _Process(double delta)
    {
        if (!_isOpen || !IsInstanceValid(_nextMark)) return;
        _pulseClock += (float)delta;
        float alpha = UiSkin.ReducedMotion ? 0.9f : 0.45f + 0.5f * (0.5f + 0.5f * Mathf.Sin(_pulseClock * 5.2f));
        _nextMark.Modulate = new Color(1f, 1f, 1f, alpha);
    }

    private void RefreshHeader()
    {
        _title.Text = "❖  " + Localization.T("merchant_title");
        _dayBadge.Text = Localization.T("merchant_day_badge", MerchantDay.CurrentDayNumber());
        _souls.Text = Localization.T("merchant_souls", SaveGame.Data.Souls);
        _hint.Text = Localization.T("merchant_gal_hint");
    }

    private void Speak(string line)
    {
        _typeTween?.Kill();
        _body.Text = line;
        if (UiSkin.ReducedMotion || line.Length == 0 || !IsInsideTree())
        {
            _body.VisibleRatio = 1f;
            return;
        }
        _body.VisibleRatio = 0f;
        double duration = Mathf.Clamp(line.Length / GameDefs.GalgameTypewriterSpeed, 0.14f, 0.75f);
        _typeTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetIgnoreTimeScale(true);
        _typeTween.TweenProperty(_body, "visible_ratio", 1f, duration);
    }

    private void OnDialogueBarInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (_body.VisibleRatio < 0.99f)
            {
                _typeTween?.Kill();
                _body.VisibleRatio = 1f;
            }
            else if (_page == Page.Guide && _guideStep < 2)
            {
                _guideStep++;
                RenderPage();
                CallDeferred(new StringName(nameof(FocusFirstOption)));
            }
        }
    }

    public void Open(bool firstTimeTutorial = false)
    {
        if (_isOpen) return;
        _isOpen = true;
        _message = "";
        _guideStep = 0;
        _dateKey = MerchantDay.TodayKey();
        _today.Clear();
        _today.AddRange(MerchantCatalog.ForDate(_dateKey));
        MerchantDay.EnsureToday(SaveGame.Data, _dateKey);
        _page = firstTimeTutorial ? Page.Guide : Page.Menu;
        InkTransition.Modal(this, Callable.From(() =>
        {
            _root.Visible = true;
            SetProcess(true);
            GetTree().Paused = true;
            RefreshHeader();
            RenderPage();
            CallDeferred(new StringName(nameof(FocusFirstOption)));
            GD.Print($"[SHOP] open page={_page} cycle={_dateKey} stock={string.Join(",", _today.Select(g => g.Id))} souls={SaveGame.Data.Souls}");
        }), 0.20f, 1);
    }

    public void Close()
    {
        if (!_isOpen) return;
        _typeTween?.Kill();
        _isOpen = false;
        _root.Visible = false;
        SetProcess(false);
        GetTree().Paused = false;
        EmitSignal(SignalName.Closed);
    }

    private void SetPage(Page page)
    {
        _page = page;
        if (page == Page.Guide) _guideStep = 0;
        RenderPage();
        CallDeferred(new StringName(nameof(FocusFirstOption)));
    }

    private void FocusFirstOption()
    {
        if (_optionButtons.Count > 0 && IsInstanceValid(_optionButtons[0])) _optionButtons[0].GrabFocus();
    }

    private void ClearOptions()
    {
        foreach (Button b in _optionButtons) b.QueueFree();
        _optionButtons.Clear();
    }

    private Button AddOption(string text, System.Action onPressed, bool disabled = false, System.Action? onInspect = null)
    {
        Button b = UiSkin.MakeButton(text, 18);
        b.CustomMinimumSize = new Vector2(0f, 48f);
        b.Alignment = HorizontalAlignment.Left;
        b.FocusMode = Control.FocusModeEnum.All;
        b.Disabled = disabled;
        b.Pressed += onPressed;
        if (onInspect != null)
        {
            b.FocusEntered += onInspect;
            b.MouseEntered += onInspect;
        }
        _options.AddChild(b);
        _optionButtons.Add(b);
        return b;
    }

    private void WireOptionFocus()
    {
        int n = _optionButtons.Count;
        for (int i = 0; i < n; i++)
        {
            _optionButtons[i].FocusNeighborTop = _optionButtons[(i + n - 1) % n].GetPath();
            _optionButtons[i].FocusNeighborBottom = _optionButtons[(i + 1) % n].GetPath();
        }
    }

    private void RenderPage()
    {
        ClearOptions();
        switch (_page)
        {
            case Page.Menu: RenderMenu(); break;
            case Page.Guide: RenderGuide(); break;
            case Page.Backstory: RenderBackstory(); break;
            case Page.Shop: RenderShop(); break;
            case Page.Beast: RenderBeast(); break;
            case Page.BuyResult: RenderBuyResult(); break;
        }
        WireOptionFocus();
    }

    private void RenderMenu()
    {
        Speak(_message.Length > 0 ? _message : Localization.T("merchant_menu_body"));
        _message = "";
        AddOption(Localization.T("merchant_opt_shop"), () => SetPage(Page.Shop));
        AddOption(Localization.T("merchant_opt_beast"), () => SetPage(Page.Beast));
        AddOption(Localization.T("merchant_opt_guide"), () => SetPage(Page.Guide));
        AddOption(Localization.T("merchant_opt_leave"), Close);
    }

    private void RenderGuide()
    {
        string key = _guideStep switch
        {
            0 => "merchant_guide_1",
            1 => "merchant_guide_2",
            _ => "merchant_guide",
        };
        Speak(Localization.T(key));
        if (_guideStep < 2)
        {
            AddOption(Localization.T("merchant_opt_next"), () =>
            {
                _guideStep++;
                RenderPage();
                CallDeferred(new StringName(nameof(FocusFirstOption)));
            });
        }
        AddOption(Localization.T("merchant_opt_guide_ok"), () => SetPage(Page.Menu));
    }

    private void RenderBackstory()
    {
        Speak(Localization.T("merchant_backstory"));
        AddOption(Localization.T("merchant_opt_back"), () => SetPage(Page.Menu));
    }

    private void RenderBeast()
    {
        SpiritDef? fate = GameRoot.Instance?.ChosenSpirit;
        string fateName = fate == null ? "—"
            : (Localization.IsEnglish ? Localization.T($"spirit_{fate.Id}") : fate.DisplayName);
        Speak(Localization.T("merchant_beast_body") + "\n" + Localization.T("merchant_fate_line", fateName));
        AddOption(Localization.T("merchant_opt_back"), () => SetPage(Page.Menu));
    }

    private void RenderShop()
    {
        RefreshHeader();
        string dayLabel = Localization.T("merchant_day_badge", MerchantDay.CurrentDayNumber());
        string openingLine = _message.Length > 0 ? _message : Localization.T("merchant_shop_body", dayLabel);
        _message = "";
        Speak(openingLine);

        bool suppressFirstFocusOverwrite = openingLine != Localization.T("merchant_shop_body", dayLabel);
        for (int i = 0; i < _today.Count; i++)
        {
            ShopGood good = _today[i];
            bool sold = MerchantDay.IsSoldOut(SaveGame.Data, good, _dateKey);
            bool canAfford = SaveGame.Data.Souls >= good.Price;
            string name = Localization.IsEnglish ? good.NameEn : good.Name;
            string desc = Localization.IsEnglish ? good.DescEn : good.Desc;
            string status = sold ? Localization.T("merchant_sold_out") : Localization.T("merchant_buy_btn", good.Price);
            string label = Localization.T("merchant_good_row", name, status) + $"  ({desc})";
            int idx = i;
            AddOption(label, () => Buy(idx), sold || !canAfford, () =>
            {
                if (suppressFirstFocusOverwrite)
                {
                    suppressFirstFocusOverwrite = false;
                    return;
                }
                InspectGood(good);
            });
        }
        AddOption(Localization.T("merchant_opt_back"), () => SetPage(Page.Menu));
    }

    private void InspectGood(ShopGood good)
    {
        bool sold = MerchantDay.IsSoldOut(SaveGame.Data, good, _dateKey);
        bool canAfford = SaveGame.Data.Souls >= good.Price;
        string name = Localization.IsEnglish ? good.NameEn : good.Name;
        string desc = Localization.IsEnglish ? good.DescEn : good.Desc;
        if (sold)
            Speak(Localization.T("merchant_shop_inspect_sold", name));
        else if (!canAfford)
            Speak(Localization.T("merchant_shop_inspect_poor", name, desc, good.Price));
        else
            Speak(Localization.T("merchant_shop_inspect", name, desc, good.Price));
    }

    private void RenderBuyResult()
    {
        Speak(_message);
        AddOption(Localization.T("merchant_opt_shop"), () => SetPage(Page.Shop));
        AddOption(Localization.T("merchant_opt_back"), () => SetPage(Page.Menu));
    }

    /// <summary>购买第 idx 件当昼货：扣魂魄、本昼限购 +1、应用效果。</summary>
    public bool Buy(int index)
    {
        if (index < 0 || index >= _today.Count) return false;
        ShopGood good = _today[index];
        if (MerchantDay.IsSoldOut(SaveGame.Data, good, _dateKey))
        {
            _message = Localization.T("merchant_msg_sold_out");
            SetPage(Page.Shop);
            return false;
        }
        if (!SaveGame.TrySpendSouls(good.Price))
        {
            _message = Localization.T("merchant_msg_no_soul");
            SetPage(Page.Shop);
            return false;
        }
        MerchantDailyState day = MerchantDay.EnsureToday(SaveGame.Data, _dateKey);
        day.Bought[good.Id] = day.Bought.GetValueOrDefault(good.Id) + 1;
        ApplyGood(good);
        SaveGame.Save();
        _message = Localization.T("merchant_msg_bought", Localization.IsEnglish ? good.NameEn : good.Name, good.Price);
        GD.Print($"[SHOP] buy id={good.Id} price={good.Price} souls={SaveGame.Data.Souls}");
        RenderHeaderAndCurrent();
        return true;
    }

    private void RenderHeaderAndCurrent()
    {
        RefreshHeader();
        RenderPage();
        CallDeferred(new StringName(nameof(FocusFirstOption)));
    }

    private static void ApplyGood(ShopGood good)
    {
        SaveData data = SaveGame.Data;
        switch (good.Kind)
        {
            case ShopGoodKind.HealNow:
                GameRoot.Instance?.Player?.Heal(good.Amount);
                break;
            case ShopGoodKind.PermanentHp: data.ShopBonusHp += good.Amount; break;
            case ShopGoodKind.PermanentAttack: data.ShopBonusAttack += good.Amount; break;
            case ShopGoodKind.PermanentSpeed: data.ShopBonusSpeedPct += 5 * good.Amount; break;
            case ShopGoodKind.PermanentSpirit: data.ShopBonusSpiritHp += 2 * good.Amount; break;
            case ShopGoodKind.SoulBag:
                SaveGame.AddSouls(good.Amount);
                break;
            case ShopGoodKind.CompanionPet:
                string id = good.CompanionId;
                if (GameRoot.Instance?.Companions != null && !GameRoot.Instance.Companions.Has(id))
                {
                    GameRoot.Instance.Companions.TryApply(id, out _);
                    GameRoot.Instance.RefreshCompanions();
                }
                break;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_isOpen) return;
        if (@event.IsActionPressed(CancelAction))
        {
            GetViewport().SetInputAsHandled();
            if (_page is Page.Menu or Page.Guide or Page.Backstory) Close();
            else SetPage(Page.Menu);
        }
    }

    // ---------------------------------------------------------------- 单场景冒烟（MerchantDialogue.tscn 独立启动时）
    private void RunSmoke()
    {
        var tree = GetTree();
        int soulsSnapshot = SaveGame.Data.Souls;
        SaveGame.ResetToDefault();
        SaveGame.SetSoulsForSmoke(999);

        bool initialOk = !IsOpen && !tree.Paused;
        Open(false);
        bool openOk = IsOpen && tree.Paused && _today.Count == GameDefs.MerchantDailyStock
                      && _today.Select(g => g.Id).Distinct().Count() == GameDefs.MerchantDailyStock;

        string day1 = MerchantDay.CycleKey(20261113, 1);
        string day2 = MerchantDay.CycleKey(20261113, 2);
        bool stableOk = MerchantCatalog.ForDate(day1).Select(g => g.Id)
            .SequenceEqual(MerchantCatalog.ForDate(day1).Select(g => g.Id));
        bool changedNextDay = !MerchantCatalog.ForDate(day1).Select(g => g.Id)
            .SequenceEqual(MerchantCatalog.ForDate(day2).Select(g => g.Id));

        ShopGood first = _today[0];
        int before = SaveGame.Data.Souls;
        int expectedSouls = before - first.Price + (first.Kind == ShopGoodKind.SoulBag ? first.Amount : 0);
        bool buyOk = Buy(0) && SaveGame.Data.Souls == expectedSouls
                     && MerchantDay.IsSoldOut(SaveGame.Data, first, _dateKey);
        bool soldOutAgain = !Buy(0);
        bool nextDayReset = !MerchantDay.IsSoldOut(SaveGame.Data, first, day2);

        Close();
        bool closeOk = !IsOpen && !tree.Paused;
        Open(false);
        _UnhandledInput(new InputEventAction { Action = "ui_cancel", Pressed = true });
        bool cancelOk = !IsOpen;

        SaveGame.ResetToDefault();
        SaveGame.SetSoulsForSmoke(soulsSnapshot);

        var assertions = new Dictionary<string, bool>
        {
            ["merchant_initial_hidden"] = initialOk,
            ["merchant_open_pauses"] = openOk,
            ["merchant_daily_four"] = _today.Count == GameDefs.MerchantDailyStock && _today.Select(g => g.Id).Distinct().Count() == GameDefs.MerchantDailyStock,
            ["merchant_rotation_fixed_by_day"] = stableOk && changedNextDay,
            ["merchant_buy_spends"] = buyOk,
            ["merchant_daily_sold_out"] = soldOutAgain && nextDayReset,
            ["merchant_close_resumes"] = closeOk && cancelOk,
        };
        bool ok = assertions.Values.All(v => v);
        var report = new Dictionary<string, object>
        {
            ["project"] = "山海幻灵",
            ["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
            ["scene"] = "MerchantDialogue",
            ["result"] = ok ? "PASS" : "FAIL",
            ["cycle"] = _dateKey,
            ["today_goods"] = string.Join(",", _today.Select(g => g.Id)),
            ["assertions"] = assertions,
        };
        GD.Print("MERCHANT_SMOKE_JSON_BEGIN");
        GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
        GD.Print("MERCHANT_SMOKE_JSON_END");
        GD.Print($"[SHOP] smoke result={(ok ? "PASS" : "FAIL")}");
        tree.Paused = false;
        tree.Quit(ok ? 0 : 1);
    }
}
