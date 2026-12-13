using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Linq;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace RUN-LEVEL 局内等级接线（v0.0011 内）：GameRoot 的分片。
///   · 经验来源：MonsterField.MonsterKilled（被随从打死 / 被荆棘扎死；天亮消散不走这个信号，不给经验）；
///   · 升级奖励：复用现成的随从三选一弹窗（CompanionOffer），升级瞬间暂停游戏弹出；
///   · 排队：弹窗开着时又升了级，先记账，等当前这张关掉再弹下一张（连升就连弹）；
///   · 玩家死亡 / 一局胜利时清掉没弹的（对局已经结束）；
///   · HUD：血条下方一行「等级 N　经验 x/y」加一条经验条，只在经验变化时重绘。
/// 魂魄完全是另一条线（掉在地上、走过去捡），本文件不碰。
/// </summary>
public partial class GameRoot
{
	private readonly RunLevel _level = new();

	/// <summary>当局等级与经验（只读给界面 / 冒烟；加经验只走 OnMonsterKilled）。</summary>
	public RunLevel Level => _level;

	/// <summary>已升级但还没弹出的三选一张数。</summary>
	public int PendingLevelOffers => _pendingLevelOffers;
	private int _pendingLevelOffers;

	/// <summary>本局累计升级次数（冒烟读取）。</summary>
	public int LevelUpsTotal { get; private set; }

	/// <summary>冒烟用：不测升级弹窗的冒烟把它设为 true——升级照常记，但不弹窗、不暂停（否则会打断它们的时序）。</summary>
	public bool DismissLevelOffersForSmoke { get; set; }

	/// <summary>冒烟断言锚点：本局是否发生过升级。</summary>
	public bool PlayerLeveledUp => LevelUpsTotal > 0;

	private Label _levelLabel = null!;
	private ProgressBar _xpBar = null!;
	private string _lastLevelText = "";

	private void ResetLevelState()
	{
		_level.Reset();
		_pendingLevelOffers = 0;
		LevelUpsTotal = 0;
		UpdateLevelHud();
	}

	/// <summary>击杀结算：加经验；升级了就排队弹三选一（信号向上，怪物池只报「有人被杀了」）。</summary>
	private void OnMonsterKilled(Vector2 pos)
	{
		if (Player == null || !IsInstanceValid(Player) || Player.Dead) return;
		if (!_level.AddXp(GameDefs.LevelXpPerKill, out int gained)) return;
		if (gained > 0)
		{
			LevelUpsTotal += gained;
			if (DismissLevelOffersForSmoke) return;   // 冒烟模式：既不弹也不排队（否则会在下一张弹窗关掉时补弹出来）
			_pendingLevelOffers += gained;
			GD.Print($"[LEVEL] 升级 → {_level.Level} 级（待弹 {_pendingLevelOffers} 张）");
			TryOpenLevelOffer();
		}
		UpdateLevelHud();
	}

	/// <summary>有待弹的升级、当前没开着弹窗、对局没结束 → 弹一张。</summary>
	private void TryOpenLevelOffer()
	{
		if (_pendingLevelOffers <= 0 || _companionOffer.IsOpen) return;
		if (Player == null || !IsInstanceValid(Player) || Player.Dead) return;
		if (_night.Current == NightDirector.Phase.RunWon) return;
		_pendingLevelOffers--;
		_companionOffer.Open();
	}

	/// <summary>三选一关掉后：还有排队的升级就接着弹（天亮那张关掉后同样走这里）。</summary>
	private void OnOfferClosed(bool picked) => TryOpenLevelOffer();

	private void DropPendingLevelOffers() => _pendingLevelOffers = 0;

	// ---------------------------------------------------------------- HUD（临时界面：血条下方）
	private void BuildLevelHud()
	{
		var layer = GetNode<CanvasLayer>("PlayerHud");
		var back = UiSkin.MakePanel(new Rect2(new Vector2(14f, 52f), new Vector2(150f, 38f)));
		back.Name = "LevelBack";
		layer.AddChild(back);
		_levelLabel = UiSkin.MakeLabel("", 14, UiSkin.Blue);
		_levelLabel.Name = "LevelText";
		_levelLabel.Position = new Vector2(24f, 57f);
		layer.AddChild(_levelLabel);
		_xpBar = UiSkin.MakeBar(new Vector2(24f, 79f), new Vector2(130f, 6f), UiSkin.Blue);
		layer.AddChild(_xpBar);
		UpdateLevelHud();
	}

	/// <summary>刷新等级文字与经验条；文本缓存去重，且只在经验变化时被调用（不进每帧）。</summary>
	private void UpdateLevelHud()
	{
		if (_levelLabel == null) return;   // 开局重置早于 HUD 建立时什么都不做，BuildLevelHud 会补一次
		string text = _level.IsMax
			? $"等级 {_level.Level} · 满级"
			: $"等级 {_level.Level}   经验 {_level.Xp}/{_level.XpToNext}";
		if (text != _lastLevelText)
		{
			_levelLabel.Text = text;
			_lastLevelText = text;
		}
		_xpBar.Value = _level.IsMax ? 100.0 : _level.Xp * 100.0 / _level.XpToNext;
	}

	// ---------------------------------------------------------------- 无头冒烟（--level-smoke）
	// 全程同步推进（击杀是直接调 MonsterField.KillForSmoke，Died 信号同步走到经验结算），不在暂停期间 await 物理帧。
	private void RunLevelSmoke()
	{
		var tree = GetTree();
		MonsterField monsters = _monsterField;
		CompanionOffer offer = _companionOffer;
		SpiritGroup.SetMeleeEnabled(false);
		int soulsSnapshot = SaveGame.Data.Souls;
		int soulsBefore = SaveGame.Data.Souls;

		// 击杀点放在离玩家 20 格处：魂魄掉在那边，玩家不会顺手捡到（用来证明经验和魂魄是两套）
		Vector2 killSpot = GameDefs.ClampToWorld(GameDefs.PlayerSpawnPos + new Vector2(20f, 0f), 2f);
		int kills = 0;
		void Kill(int n)
		{
			for (int i = 0; i < n; i++)
			{
				Monster? m = monsters.SpawnAt(killSpot);
				if (m == null) { GD.PushError("[LEVEL] smoke: 刷不出怪（池满 / 达上限）"); return; }
				monsters.KillForSmoke(m);
				kills++;
            }
		}

		// 1) 开局：1 级 0 经验，升下一级要 LevelXpBase
		bool resetOk = _level.Level == 1 && _level.Xp == 0 && _level.XpToNext == GameDefs.LevelXpBase
					   && !_companionOffer.IsOpen && !tree.Paused && PendingLevelOffers == 0;

		// 2) 杀 4 只：经验 4，没到 5，不升级、不弹窗；魂魄不变（没去捡）
		Kill(GameDefs.LevelXpBase - 1);
		bool xpOk = _level.Level == 1 && _level.Xp == GameDefs.LevelXpBase - 1
					&& !_companionOffer.IsOpen && !tree.Paused;
		bool soulsSeparateOk = SaveGame.Data.Souls == soulsBefore;

		// 3) 第 5 只：升到 2 级，经验归零，下一级要 8；立刻弹三选一并暂停
		Kill(1);
		bool upOk = _level.Level == 2 && _level.Xp == 0 && _level.XpToNext == GameDefs.LevelXpBase + GameDefs.LevelXpStep
					&& _companionOffer.IsOpen && tree.Paused && LevelUpsTotal == 1 && PendingLevelOffers == 0;
		bool hudOk = _levelLabel.Text == "等级 2   经验 0/8";
		offer.Cancel();
		bool closedOk = !_companionOffer.IsOpen && !tree.Paused;

		// 4) 再杀 8 只：升到 3 级并弹窗；弹窗开着时又杀 11 只 → 升到 4 级，这一张先记账不弹
		Kill(GameDefs.LevelXpBase + GameDefs.LevelXpStep);
		bool thirdOk = _level.Level == 3 && _companionOffer.IsOpen && tree.Paused && PendingLevelOffers == 0;
		Kill(_level.XpToNext);
		bool queuedOk = _level.Level == 4 && _level.Xp == 0 && PendingLevelOffers == 1
						&& _companionOffer.IsOpen && LevelUpsTotal == 3;
		bool hudOk2 = _levelLabel.Text == $"等级 4   经验 0/{_level.XpToNext}" && _xpBar.Value == 0.0;

		// 5) 关掉当前这张 → 排队的那张立刻接着弹；再关 → 没有了，恢复
		offer.Cancel();
		bool reopenOk = _companionOffer.IsOpen && tree.Paused && PendingLevelOffers == 0;
		offer.Cancel();
		bool drainOk = !_companionOffer.IsOpen && !tree.Paused && PendingLevelOffers == 0;

		// 6) 天亮消散不算杀怪：消散一只，经验不变
		int xpBefore = _level.Xp;
		Monster? dissolvee = monsters.SpawnAt(killSpot);
		monsters.DissolveAll();
		bool dissolveOk = (dissolvee != null) && _level.Xp == xpBefore && _level.Level == 4;

		// 7) 曲线：从 1 级起逐级所需经验 = Base, Base+Step, Base+2×Step …
		var curve = new RunLevel();
		bool curveOk = true;
		for (int lv = 1; lv < 10; lv++)
		{
			if (curve.XpToNext != GameDefs.LevelXpBase + (lv - 1) * GameDefs.LevelXpStep) curveOk = false;
			curve.AddXp(curve.XpToNext, out _);
		}
		bool curveTopOk = curve.Level == 10 && curve.Xp == 0;
		bool soulsStillOk = SaveGame.Data.Souls == soulsBefore;   // 全程杀了 24 只，没捡过：魂魄一点没涨

		var assertions = new Dictionary<string, bool>
		{
			["level_reset_ok"] = resetOk,
			["level_kill_xp_ok"] = xpOk,
			["level_souls_separate_ok"] = soulsSeparateOk && soulsStillOk,
			["level_up_opens_offer_ok"] = upOk,
			["level_hud_ok"] = hudOk && hudOk2,
			["level_offer_close_ok"] = closedOk,
			["level_third_ok"] = thirdOk,
			["level_queue_ok"] = queuedOk,
			["level_queue_reopen_ok"] = reopenOk && drainOk,
			["level_dissolve_no_xp_ok"] = dissolveOk,
			["level_curve_ok"] = curveOk && curveTopOk,
		};
		bool ok = assertions.Values.All(v => v);
		int levelReached = _level.Level;
		int soulsDelta = SaveGame.Data.Souls - soulsBefore;

		// 复位：关掉可能还开着的弹窗、清队伍（上面全是取消，本就没写队伍）、经验归零、还原存档魂魄
		offer.Cancel();
		ResetLevelState();
		SaveGame.SetSoulsForSmoke(soulsSnapshot);

		var report = new Dictionary<string, object>
		{
			["project"] = "山海幻灵",
			["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
			["scene"] = "GameRoot",
			["result"] = ok ? "PASS" : "FAIL",
			["kills"] = kills,
			["level_reached"] = levelReached,
			["xp_per_kill"] = GameDefs.LevelXpPerKill,
			["xp_curve"] = $"{GameDefs.LevelXpBase} + (level-1) x {GameDefs.LevelXpStep}",
			["souls_delta_after_kills_without_pickup"] = soulsDelta,
			["souls_snapshot_restored"] = SaveGame.Data.Souls == soulsSnapshot,
			["assertions"] = assertions,
		};
		GD.Print("LEVEL_SMOKE_JSON_BEGIN");
		GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
		GD.Print("LEVEL_SMOKE_JSON_END");
		GD.Print($"[LEVEL] smoke result={(ok ? "PASS" : "FAIL")}");
		tree.Quit(ok ? 0 : 1);
	}
}
