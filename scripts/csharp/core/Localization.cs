using System.Collections.Generic;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace I18N-001 中英双语（用户拍板：加入支持英语选项）。语言存 SettingsService.LanguageIndex（0 中文 / 1 English），
/// 持久化在设置文件里；各处界面在 _Ready / 刷新时通过 Localization.T(key) 取当前语言文本。
/// 沿用静态工具范式，零 autoload、零场景文件改动（不碰用户自己会美化的 .tscn 内容）。
/// </summary>
public static class Localization
{
    private static readonly Dictionary<string, (string Zh, string En)> Text = new()
    {
        // 开始页
        ["start"] = ("开始", "Start"),
        ["upgrade"] = ("养成", "Growth"),
        ["setting"] = ("设置", "Settings"),
        ["library"] = ("图鉴", "Codex"),
        ["exit"] = ("退出", "Exit"),
        ["title"] = ("山海幻灵", "Shanhai Spirits"),
        ["start_help"] = ("鼠标点击　·　摇杆选择　·　Enter / A 确认", "Click · Stick to select · Enter / A to confirm"),
        ["version_prefix"] = ("版本号：", "Version: "),

        // 设置页
        ["settings_title"] = ("设置", "Settings"),
        ["settings_hint"] = ("鼠标点击　·　摇杆选择　·　Enter / A 确认　·　ESC / B 返回", "Click · Stick to select · Enter / A to confirm · ESC / B to go back"),
        ["settings_header"] = ("画面与操作", "Display & Controls"),
        ["reduced_motion"] = ("减弱动效", "Reduce Motion"),
        ["reduced_on"] = ("已开启：界面动效减弱", "On: interface motion reduced"),
        ["reduced_off"] = ("已关闭：界面动效完整", "Off: full interface motion"),
        ["master_volume"] = ("主音量", "Master Volume"),
        ["window_mode"] = ("窗口模式", "Window Mode"),
        ["content_scale"] = ("画面大小", "Content Scale"),
        ["resolution"] = ("分辨率", "Resolution"),
        ["effects_volume"] = ("音效音量", "Sound Effects"),
        ["music_volume"] = ("背景音乐音量", "Music Volume"),
        ["language"] = ("语言", "Language"),
        ["window_mode_0"] = ("窗口", "Windowed"),
        ["window_mode_1"] = ("最大化", "Maximized"),
        ["window_mode_2"] = ("全屏", "Fullscreen"),
        ["scale_0"] = ("小 (75%)", "Small (75%)"),
        ["scale_1"] = ("标准 (100%)", "Normal (100%)"),
        ["scale_2"] = ("大 (125%)", "Large (125%)"),
        ["scale_3"] = ("特大 (150%)", "Huge (150%)"),
        ["controls_title"] = ("控制说明", "Controls"),
        ["controls_text"] = (
            "移动　WASD / 方向键 / 手柄十字键·左摇杆\n交互　E / 手柄 A（点火·祈祷·开宝箱）\n暂停　ESC / 手柄 Start　　确认　Enter / 手柄 A　　返回　ESC / 手柄 B",
            "Move  WASD / Arrows / D-pad · Left stick\nInteract  E / Pad A (ignite · pray · chest)\nPause  ESC / Pad Start   Confirm  Enter / Pad A   Back  ESC / Pad B"),
        ["about_title"] = ("关于", "About"),
        ["about_text"] = ("山海幻灵　版本 {0}\n以篝火为始，御山海之灵，渡二十夜。", "Shanhai Spirits  v{0}\nBegin by the campfire; command the spirits through twenty nights."),
        ["back"] = ("返回", "Back"),

        // 暂停菜单
        ["pause_title"] = ("已暂停", "Paused"),
        ["resume"] = ("继续", "Resume"),
        ["quit"] = ("退出", "Quit"),
        ["pause_hint"] = ("按 ESC 也可继续游戏", "Press ESC to resume"),
        ["roster_title"] = ("当前队伍（当局临时）", "Current Team (this run)"),
        ["roster_hint"] = ("点「调试：模拟升级」领取随从；选到同名随从可合成更高资质。", "Click 'Debug: Simulate Level Up' to get companions; same name merges quality."),
        ["roster_empty"] = ("空", "Empty"),
        ["roster_row"] = ("{0}  {1}　等级 {2}　资质 {3}", "{0}  {1}  Lv {2}  Quality {3}"),

        // HUD 与结算
        ["hp"] = ("生命 {0}/{1}", "HP {0}/{1}"),
        ["day_quiet_lit"] = ("白天 · 安静（篝火旁按 E 点燃下一夜）", "Day · Quiet (press E at campfire to ignite next night)"),
        ["day_quiet"] = ("白天 · 安静（篝火旁按 E 点燃黑夜）", "Day · Quiet (press E at campfire to ignite night)"),
        ["night_wave"] = ("黑夜 {0} · 第 {1}/{2} 波", "Night {0} · Wave {1}/{2}"),
        ["win_banner"] = ("{0} 波已坚持下来 · 胜利", "Survived {0} waves · Victory"),
        ["death_confirm"] = ("确认 · 返回主页", "Confirm · Back to title"),
        ["level_label"] = ("等级 {0}", "Level {0}"),
        ["level_label_max"] = ("等级 {0} · 满级", "Level {0} · Max"),
        ["level_xp"] = ("等级 {0}   经验 {1}/{2}", "Level {0}   XP {1}/{2}"),

        // 图鉴
        ["codex_title"] = ("图鉴 · 山海异兽", "Codex · Shanhai Beasts"),
        ["library_hint"] = ("↑↓ / 摇杆选择　·　Enter / A 查看　·　ESC / B 返回", "↑↓ / Stick select · Enter / A view · ESC / B back"),
        ["library_item"] = ("第 {0} 波　{1}", "Wave {0}  {1}"),
        ["library_source"] = ("出处", "Origin"),
        ["library_mechanic"] = ("机制", "Mechanic"),
        ["library_unlock"] = ("解锁", "Unlock"),
        ["library_wave"] = ("第 {0} 波", "Wave {0}"),
        ["library_hint_n"] = ("{0}/{1}　{2}　·　第 {3} 波解锁", "{0}/{1}  {2}  ·  Unlocks at wave {3}"),

        // 本命选择
        ["select_title"] = ("选择本命灵兽", "Choose Your Fate Spirit"),
        ["select_subtitle"] = ("本命伴随主角左右，决定日后的成长方向", "Your fate spirit follows you and shapes your growth"),
        ["select_hint"] = ("左右切换　·　Enter / A 确认选择", "Left/Right to switch · Enter / A to confirm"),
        ["select_card_confirm"] = ("◇  选为本命  ◇", "◇  Choose  ◇"),

        // 养成
        ["upgrade_title"] = ("养成", "Growth"),
        ["souls"] = ("魂魄：{0}", "Souls: {0}"),
        ["upgrade_hint"] = ("当前本命：{0}　·　升级消耗魂魄，自动存档　·　Enter / A 确认", "Fate: {0} · Upgrades cost souls, autosaved · Enter / A to confirm"),
        ["upgrade_empty"] = ("没有随从定义卡，请检查 resources/spirits/", "No spirit cards found; check resources/spirits/"),
        ["upgrade_hero_tree"] = ("主角升级树 · {0}", "Hero Upgrade Tree · {0}"),
        ["upgrade_tree_bad"] = ("升级树配置异常：{0}（已用默认树展示）", "Tree config error: {0} (fallback tree shown)"),
        ["upgrade_growth"] = ("随从局外养成 · {0}", "Out-of-run Growth · {0}"),
        ["upgrade_node_max"] = ("（已满）", "(Max)"),
        ["upgrade_node_lock"] = ("（需前置）", "(Locked)"),
        ["upgrade_node_poor"] = ("（魂魄不足）", "(Need souls)"),
        ["upgrade_node_text"] = ("{0}{1}　Lv {2}/{3}　+{4}血　{5}魂 {6}", "{0}{1}  Lv {2}/{3}  +{4} HP  {5} souls {6}"),
        ["upgrade_growth_row"] = ("{0}：{1}（已加 {2}/{3}）", "{0}: {1} (added {2}/{3})"),
        ["upgrade_growth_btn"] = ("+1（{0}魂）", "+1 ({0} souls)"),
        ["upgrade_growth_max"] = ("已满", "Max"),
        ["upgrade_growth_note"] = ("随从成长会保存至存档，当前仅在局外生效。", "Companion growth is saved; currently applies out of run."),

        // 三选一
        ["offer_title"] = ("领取随从", "Choose a Companion"),
        ["offer_hint"] = ("选一张：新随从加入队伍，同名随从合成更高资质", "Pick one: new joins the team; same name merges for higher quality"),
        ["offer_footer"] = ("左右切换　·　Enter / A 确认", "Left/Right to switch · Enter / A to confirm"),
        ["offer_owned"] = ("已拥有 · 资质 {0}（合成）", "Owned · Quality {0} (merge)"),
        ["offer_new"] = ("新随从", "New companion"),
        ["offer_card"] = ("{0}\n等级 {1}\n{2}", "{0}\nLv {1}\n{2}"),
        ["companion_name"] = ("随从 {0}", "Companion {0}"),
        ["companion_lv"] = ("等级 1", "Lv 1"),

        ["campfire_ignite_hint"] = ("点燃 · 开战", "Ignite · Start Night"),
        ["campfire_pray_hint"] = ("长按 · 祈祷天亮", "Hold · Pray for Dawn"),

        // 商人（v0.0019+ Galgame 对话 + 局内昼夜货单）
        ["merchant_name"] = ("商人", "Merchant"),
        ["merchant_prompt"] = ("对话 · 商人", "Talk · Merchant"),
        ["merchant_title"] = ("行脚灵商 · 云游子", "Wandering Spirit Merchant"),
        ["merchant_day_badge"] = ("第 {0} 昼", "Day {0}"),
        ["merchant_souls"] = ("魂魄：{0}", "Souls: {0}"),
        ["merchant_menu_body"] = ("「山间晨雾刚散，紧赶慢赶总算到营地啦。趁白昼安宁，要看看我这一昼带来的灵物，还是随便聊聊？」", "\"The morning mist just cleared — I hurried all the way here! While daylight lasts, care to browse this day's curios, or chat awhile?\""),
        ["merchant_guide_1"] = ("「初入山海谷吧？记住——你开局选定的那只，便是此生唯一的『本命灵兽』，它会寸步不离，决定你的修行方向。」", "\"New to Shanhai Valley? Remember — the spirit you chose at the start is your one and only Fate Spirit. It stays by your side and shapes your growth.\""),
        ["merchant_guide_2"] = ("「准备妥当了，就去篝火旁按 E（手柄 A）燃起夜火迎战异兽；夜里若想歇息，趁波间在篝火旁长按不受伤，便能祈来黎明。」", "\"When you're ready, press E (Pad A) by the campfire to ignite the night. Between waves, hold E / Pad A unharmed at the campfire to pray for dawn.\""),
        ["merchant_guide"] = ("「天一黑我就得避风头跑路，等天亮再从谷外赶回来——每经历一次天黑与天亮，我行囊里的 4 件货便会换新！我卖的普通灵兽能随你助战，但本命灵兽只有一只哦。」", "\"Once night falls I bolt for cover, and hurry back at dawn — every night-to-dawn cycle refreshes my 4 goods! Ordinary spirit beasts I sell fight beside you, though you have only one Fate Spirit.\""),
        ["merchant_backstory"] = ("「我提着这盏青玉灯走遍山海，见过不少奇异幻灵。本命灵兽只有一只，它会伴你左右、指引你的成长方向。」", "\"With this jade lantern I've roamed all Shanhai. You may have only one fate spirit — it walks beside you and guides your growth.\""),
        ["merchant_beast_body"] = ("「本命灵兽只有一只（正是你开局结契的那只），你的升级树全由它决定；至于我行囊里卖的普通灵兽，买下后当局便会随你出战，但不会取代本命。」", "\"You have only one Fate Spirit (the one bound at the start), which governs your upgrade tree. Ordinary spirit beasts from my pack fight beside you this run, never replacing your Fate Spirit.\""),
        ["merchant_fate_line"] = ("「我瞧着你身畔的气息……当前与你结契的本命是『{0}』呢。」", "\"Going by the aura around you... your current Fate Spirit is '{0}'.\""),
        ["merchant_shop_body"] = ("「这是{0}捎来的四样灵物，每件这一昼只带了一份；等度过黑夜迎来下一昼，我再换新货来。」", "\"Here are the four curios I brought for {0} — one of each this day. Survive the night to the next dawn and I'll bring fresh stock.\""),
        ["merchant_shop_inspect"] = ("「『{0}』——{1}。只需 {2} 枚魂魄，这一昼仅此一件，可要收下？」", "\"'{0}' — {1}. Yours for {2} souls, the only one I brought this day. Interested?\""),
        ["merchant_shop_inspect_sold"] = ("「『{0}』这一昼已经归你啦。等经历黑夜、迎来下一昼天亮，我再捎新货过来。」", "\"'{0}' is already yours for this day. Survive the next night to dawn and I'll bring fresh wares.\""),
        ["merchant_shop_inspect_poor"] = ("「看中『{0}』了吗？{1}——需要 {2} 枚魂魄，眼下囊中还差一些，不妨入夜猎些魂魄再来。」", "\"Eyeing '{0}'? {1} — it costs {2} souls. You're a little short right now; gather more souls at night!\""),
        ["merchant_good_row"] = ("◇  {0}　·　{1}", "◇  {0}  ·  {1}"),
        ["merchant_buy_btn"] = ("{0} 魂魄", "{0} souls"),
        ["merchant_sold_out"] = ("已售罄", "Sold out"),
        ["merchant_opt_shop"] = ("◇  看看这昼带来的灵物（货单）", "◇  Browse this day's curios (Shop)"),
        ["merchant_opt_beast"] = ("◇  聊聊灵兽与本命之契", "◇  Ask about spirit beasts & Fate"),
        ["merchant_opt_guide"] = ("◇  请教山海谷生存之道（引导）", "◇  Ask how to survive the valley (Guide)"),
        ["merchant_opt_next"] = ("▸  继续倾听", "▸  Continue listening"),
        ["merchant_opt_guide_ok"] = ("◇  记下了，多谢指点", "◇  Got it, thank you"),
        ["merchant_opt_fate"] = ("◇  领取本命灵兽", "◇  Claim Fate Spirit"),
        ["merchant_opt_back"] = ("◇  聊点别的（返回）", "◇  Talk about something else (Back)"),
        ["merchant_opt_leave"] = ("◇  暂且别过（离开）", "◇  Farewell for now (Leave)"),
        ["merchant_gal_hint"] = ("↑↓ / 摇杆选择　·　点击 / Enter / A 确认　·　ESC / B 返回", "↑↓ / Stick select · Click / Enter / A confirm · ESC / B back"),
        ["merchant_msg_sold_out"] = ("「这件灵物这一昼已经卖完啦，等度过黑夜、下一昼天亮再来瞧瞧吧。」", "\"That curio is sold out for this day — survive the night and check back next dawn!\""),
        ["merchant_msg_no_soul"] = ("「魂魄还差一些呢，待入夜多拾些魂魄，天亮我再为你留着好货。」", "\"You're a bit short on souls — gather more at night and find me at dawn.\""),
        ["merchant_msg_bought"] = ("「好眼光！『{0}』归你了，收好这 {1} 枚魂魄，愿它助你平安渡过长夜。」", "\"Fine eye! '{0}' is yours for {1} souls — may it see you safely through the night.\""),

        // 本命三兽（名称/简介，英文）
        ["spirit_qiongqi"] = ("穷奇", "Qiongqi"),
        ["spirit_taotie"] = ("饕餮", "Taotie"),
        ["spirit_zhulong"] = ("烛龙", "Zhulong"),
        ["lore_qiongqi"] = ("山海经中的凶兽，形如虎而有翼。", "A fierce beast of Shanhai: tiger-like, with wings."),
        ["lore_taotie"] = ("山海经中的贪食之兽，形如羊身人面。", "A gluttonous beast of Shanhai: sheep body, human face."),
        ["lore_zhulong"] = ("山海经中的钟山之神，睁眼为昼、闭眼为夜。", "Lord of Mount Zhong: opens eyes for day, closes for night."),
    };

    public static bool IsEnglish => SettingsService.IsEnglish;

    /// <summary>按当前语言取文本；未知 key 原样返回。</summary>
    public static string T(string key)
    {
        if (Text.TryGetValue(key, out var pair)) return IsEnglish ? pair.En : pair.Zh;
        return key;
    }

    public static string T(string key, params object[] args)
        => string.Format(T(key), args);

    /// <summary>同步当前语言到引擎 TranslationServer（供其它 Godot 原生提示/内部回退用）。</summary>
    public static void Apply() => TranslationServer.SetLocale(IsEnglish ? "en" : "zh_CN");
}
