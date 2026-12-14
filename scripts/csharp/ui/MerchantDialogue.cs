using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace SHOP-001 商人对话 + 每日商城界面（v0.0019）。
/// 白天靠近商人按 E / 手柄 A 打开；暂停游戏，左右两栏：左 = 商人问候 + 快捷选项（新手引导 / 领取本命灵兽 / 离开），
/// 右 = 今日货物 4 件（价格、库存、可买与否）；普通模式买卖不切场景，键盘 / 鼠标 / 手柄通用。
/// 本命只有一只（开局由引导选），商城里卖的只是普通灵兽；玩家的升级依旧走本命升级树。
/// 每日货单由 MerchantCatalog.ForDate(当天) 固定 4 件（见 MerchantStock.cs）。
/// </summary>
public partial class MerchantDialogue : CanvasLayer
{
    public enum Page { Menu, Backstory, Guide, Shop, Beast, BuyResult }
    private Page _page = Page.Menu;
    private bool _isOpen;
    private Control _root = null!;
    private Label _title = null!;
    private Label _souls = null!;
    private Label _body = null!;
    private VBoxContainer _options = null!;
    private readonly List<Button> _optionButtons = new();
    private readonly List<ShopGood> _today = new();
    private string _message = "";
    private string _dateKey = "";

    public bool IsOpen => IsInstanceValid(_root) && _root.Visible;
    public Page CurrentPage => _page;
    public bool HasStockToday => _today.Count == GameDefs.MerchantDailyStock;

    [Signal] public delegate void ClosedEventHandler();

    private static readonly StringName CancelAction = new("ui_cancel");

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _root = GetNode<Control>("DialogueRoot");
        _title = _root.GetNode<Label>("Center/Panel/Columns/VBox/Header/Title");
        _souls = _root.GetNode<Label>("Center/Panel/Columns/VBox/Header/Souls");
        _body = _root.GetNode<Label>("Center/Panel/Columns/VBox/Body");
        _options = _root.GetNode<VBoxContainer>("Center/Panel/Columns/VBox/Options");
        _root.Visible = false;
        if (SmokeFlags.Has("--merchant-smoke")) CallDeferred(new StringName(nameof(RunSmoke)));
    }

    private void RefreshHeader()
    {
        _title.Text = Localization.T("merchant_title");
        _souls.Text = Localization.T("merchant_souls", SaveGame.Data.Souls);
    }

    public void Open(bool firstTimeTutorial = false)
    {
        if (_isOpen) return;
        _isOpen = true;
        _message = "";
        _dateKey = MerchantDay.TodayKey();
        _today.Clear();
        _today.AddRange(MerchantCatalog.ForDate(_dateKey));
        MerchantDay.EnsureToday(SaveGame.Data, _dateKey);
        _page = firstTimeTutorial ? Page.Guide : Page.Menu;
        _root.Visible = true;
        GetTree().Paused = true;
        RefreshHeader();
        RenderPage();
        CallDeferred(new StringName(nameof(FocusFirstOption)));
        GD.Print($"[SHOP] open page={_page} stock={string.Join(",", _today.Select(g => g.Id))} souls={SaveGame.Data.Souls}");
    }

    public void Close()
    {
        if (!_isOpen) return;
        _isOpen = false;
        _root.Visible = false;
        GetTree().Paused = false;
        EmitSignal(SignalName.Closed);
    }

    private void SetPage(Page page)
    {
        _page = page;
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

    private Button AddOption(string text, System.Action onPressed, bool disabled = false)
    {
        Button b = UiSkin.MakeButton(text, 18);
        b.CustomMinimumSize = new Vector2(0f, 46f);
        b.FocusMode = Control.FocusModeEnum.All;
        b.Disabled = disabled;
        b.Pressed += onPressed;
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
        _body.Text = Localization.T("merchant_menu_body") + (_message.Length > 0 ? "\n\n" + _message : "");
        AddOption(Localization.T("merchant_opt_shop"), () => SetPage(Page.Shop));
        AddOption(Localization.T("merchant_opt_beast"), () => SetPage(Page.Beast));
        AddOption(Localization.T("merchant_opt_guide"), () => SetPage(Page.Guide));
        AddOption(Localization.T("merchant_opt_leave"), Close);
    }

    private void RenderGuide()
    {
        _body.Text = Localization.T("merchant_guide") + (_message.Length > 0 ? "\n\n" + _message : "");
        AddOption(Localization.T("merchant_opt_guide_ok"), () => SetPage(Page.Menu));
    }

    private void RenderBackstory()
    {
        _body.Text = Localization.T("merchant_backstory");
        AddOption(Localization.T("merchant_opt_back"), () => SetPage(Page.Menu));
    }

    private void RenderBeast()
    {
        SpiritDef? fate = GameRoot.Instance?.ChosenSpirit;
        string fateName = fate == null ? "—"
            : (Localization.IsEnglish ? Localization.T($"spirit_{fate.Id}") : fate.DisplayName);
        _body.Text = Localization.T("merchant_beast_body") + "\n\n"
                     + Localization.T("merchant_fate_line", fateName);
        AddOption(Localization.T("merchant_opt_back"), () => SetPage(Page.Menu));
    }

    private void RenderShop()
    {
        _souls.Text = Localization.T("merchant_souls", SaveGame.Data.Souls);
        _body.Text = Localization.T("merchant_shop_body", _dateKey) + (_message.Length > 0 ? "\n\n" + _message : "");
        for (int i = 0; i < _today.Count; i++)
        {
            ShopGood good = _today[i];
            bool sold = MerchantDay.IsSoldOut(SaveGame.Data, good, _dateKey);
            bool canAfford = SaveGame.Data.Souls >= good.Price;
            string name = Localization.IsEnglish ? good.NameEn : good.Name;
            string desc = Localization.IsEnglish ? good.DescEn : good.Desc;
            string status = sold ? Localization.T("merchant_sold_out") : Localization.T("merchant_buy_btn", good.Price);
            string label = Localization.T("merchant_good_row", name, status, desc);
            int idx = i;
            AddOption(label, () => Buy(idx), sold || !canAfford);
        }
        AddOption(Localization.T("merchant_opt_back"), () => SetPage(Page.Menu));
    }

    private void RenderBuyResult()
    {
        _body.Text = _message;
        AddOption(Localization.T("merchant_opt_shop"), () => SetPage(Page.Shop));
        AddOption(Localization.T("merchant_opt_back"), () => SetPage(Page.Menu));
    }

    /// <summary>购买第 idx 件今日货：扣魂魄、当天限购 +1、应用效果。</summary>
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

    // ---------------------------------------------------------------- 冒烟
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

        // 同一天货单固定；换一天换单（至少不同或以日期为种子固定）
        string today = MerchantDay.TodayKey();
        bool stableOk = MerchantCatalog.ForDate(today).Select(g => g.Id)
            .SequenceEqual(MerchantCatalog.ForDate(today).Select(g => g.Id));
        bool changedNextDay = !MerchantCatalog.ForDate(today).Select(g => g.Id)
            .SequenceEqual(MerchantCatalog.ForDate("2000-01-01").Select(g => g.Id));

        // 买到第一件货（以第一件为准：调整足额魂魄即可），库存扣减、当日售罄
        ShopGood first = _today[0];
        int before = SaveGame.Data.Souls;
        bool buyOk = Buy(0) && SaveGame.Data.Souls == before - first.Price
                     && MerchantDay.IsSoldOut(SaveGame.Data, first, _dateKey);
        bool soldOutAgain = !Buy(0);   // 当日限购：再买失败
        // 换天恢复库存
        bool nextDayReset = !MerchantDay.IsSoldOut(SaveGame.Data, first, "2000-01-01");

        // 关掉恢复时间流；B/ESC 返回关闭
        Close();
        bool closeOk = !IsOpen && !tree.Paused;
        Open(false);
        _UnhandledInput(new InputEventAction { Action = "ui_cancel", Pressed = true });
        bool cancelOk = !IsOpen;

        SaveGame.SetSoulsForSmoke(soulsSnapshot);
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
            ["today"] = today,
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
