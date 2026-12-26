using System;
using System.Linq;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// 开局本命灵兽选择界面（v0.0005 随从系统第 2 块）。
///
/// 卡片不是写死在场景里，而是遍历 SpiritCatalog.All 动态生成——
/// 以后加一只随从 = 往 resources/spirits/ 丢一张定义卡，这里自动多一张卡，零代码改动。
/// 每张卡的预览直接实例化 scenes/spirits/spirit_pet.tscn（与游戏内实体同一个场景），
/// 用 SpiritDef.Tint 换色区分，“随从由 tscn 生成”在 UI 与游戏两处一致。
///
/// 选中结果写进 SceneTree meta（SpiritCatalog.ChosenIdMeta），换场景不丢，GameRoot 据此实例化本命。
/// --smoke 时自动选第一只并进游戏，让整条「开始页 → 选择 → 游戏」无头链路可验证。
/// </summary>
public partial class SpiritSelect : Control
{
    private const string GameScenePath = "res://scenes/Main.tscn";
    private const string PetScenePath = "res://scenes/spirits/spirit_pet.tscn";

    private Button[] _cards = Array.Empty<Button>();

    public override void _Ready()
    {
        InkFilter.Ensure(this);
        GameAudio.ConnectScene(this, "hearth");
        StyleStaticText();
        BuildCards();

        if (IsSmokeRequested())
        {
            CallDeferred(new StringName(nameof(AutoPickSmoke)));
            return;
        }

        if (_cards.Length > 0) _cards[0].GrabFocus();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // ESC / 手柄 B（ui_cancel）返回开始页，不选本命直接退出选择。
        if (@event.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            InkTransition.ChangeScene(this, "res://scenes/StartPage.tscn", 0.42f, 3);
        }
    }

    private static bool IsSmokeRequested() => SmokeFlags.Has("--smoke");

    private void StyleStaticText()
    {
        foreach (string name in new[] { "Title", "Hint", "Footer" })
            GetNode<Label>(name).HorizontalAlignment = HorizontalAlignment.Center;
        GetNode<Label>("Title").Text = Localization.T("select_title");
        GetNode<Label>("Hint").Text = Localization.T("select_subtitle");
        GetNode<Label>("Footer").Text = Localization.T("select_hint");
        UiSkin.Reveal(GetNode<Label>("Title"));
    }

    /// <summary>按目录顺序生成卡片；卡上的灵兽预览来自 spirit_pet.tscn 实例，非代码拼节点。</summary>
    private void BuildCards()
    {
        var box = GetNode<HBoxContainer>("Cards");
        var defs = SpiritCatalog.All;
        var cardScene = GD.Load<PackedScene>("res://scenes/ui/SpiritCard.tscn");
        var petScene = GD.Load<PackedScene>(PetScenePath);
        if (petScene == null)
        {
            GD.PushError($"[FATE] 无法加载随从场景 {PetScenePath}");
            return;
        }

        _cards = new Button[defs.Count];
        for (int i = 0; i < defs.Count; i++)
        {
            SpiritDef def = defs[i];
            string id = def.Id;   // 闭包捕获稳定副本，避免循环变量问题

            var card = cardScene.Instantiate<Button>();
            box.AddChild(card);
            UiSkin.StyleButton(card, emphasis: 1.045f);
            UiSkin.Reveal(card, 0.06 * i);
            var panel = (StyleBoxFlat)card.GetThemeStylebox("normal").Duplicate();
            panel.BgColor = UiSkin.CardBg.Lerp(def.Tint, 0.06f);
            panel.BorderColor = new Color(def.Tint, 0.64f);
            card.AddThemeStyleboxOverride("normal", panel);
            card.GetNode<TextureRect>("Halo").Modulate = def.Tint;
            var name = card.GetNode<Label>("Name");
            name.Text = Localization.IsEnglish ? Localization.T($"spirit_{def.Id}") : def.DisplayName;
            name.AddThemeColorOverride("font_color", def.Tint);
            card.GetNode<Label>("Lore").Text = Localization.IsEnglish
                ? Localization.T($"lore_{def.Id}") : def.Lore;
            card.GetNode<Label>("Confirm").Text = Localization.T("select_card_confirm");
            card.GetNode<Label>("Confirm").AddThemeColorOverride("font_color", def.Tint);

            // 随从预览：直接实例化 tscn，按 UI 像素高度配置，颜色来自定义卡。
            var preview = petScene.Instantiate<SpiritPet>();
            preview.Name = "Preview";
            preview.Position = new Vector2(150f, 127f);
            preview.Setup(def, 158f);
            card.AddChild(preview);
            // 世界贴图以脚底为原点，卡片以光环中心定位。
            preview.Sprite.Offset = Vector2.Zero;
            preview.Sprite.TextureFilter = TextureFilterEnum.Linear;
            if (!UiSkin.ReducedMotion)
            {
                var sprite = preview.Sprite;
                float y = sprite.Position.Y;
                var drift = sprite.CreateTween().SetLoops().SetTrans(Tween.TransitionType.Sine)
                    .SetEase(Tween.EaseType.InOut);
                drift.TweenProperty(sprite, "position:y", y - 7, 1.5 + 0.2 * i);
                drift.TweenProperty(sprite, "position:y", y, 1.5 + 0.2 * i);
            }

            card.Pressed += () => OnPick(id);
            _cards[i] = card;
        }

        int n = _cards.Length;
        for (int i = 0; i < n; i++)
        {
            _cards[i].FocusNeighborLeft = _cards[(i + n - 1) % n].GetPath();
            _cards[i].FocusNeighborRight = _cards[(i + 1) % n].GetPath();
        }
        GD.Print($"[FATE] select cards={n} ids=[{string.Join(",", defs.Select(d => d.Id))}]");
    }

    private void OnPick(string id)
    {
        GameAudio.Cue(this, "pet");
        GetTree().SetMeta(SpiritCatalog.ChosenIdMeta, id);
        GD.Print($"[FATE] chosen id={id} → {GameScenePath}");
        InkTransition.ChangeScene(this, GameScenePath, 0.52f, 0);
    }

    private void AutoPickSmoke()
    {
        var defs = SpiritCatalog.All;
        if (defs.Count > 0) OnPick(defs[0].Id);
        else InkTransition.ChangeScene(this, GameScenePath, 0.52f, 0);
    }
}
