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
