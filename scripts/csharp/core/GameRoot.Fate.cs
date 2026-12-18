using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace FATE-001 本命系统（v0.0021）：主角技能树 + 三个主动技能（吸血 / 隐形 / 吸收）。
/// 技能内容全部由用户给出（2026-12-19）：
///   · 本命 = 开局选的灵兽，决定这一局的本命树（三条线，开局选定不能换）；
///   · 技能点 = 局内主角等级（Lv1 有 1 点，每升 1 级 +1 点），每局从零开始、不继承、不花魂魄；
///   · 按 Tab 打开本命树加点（从下往上：解锁 → 效果 / 冷却两支 → 顶层合流）；
///   · 按 Q / 手柄 X 放本命技能；升级照旧弹三选一领灵兽（两样都给）。
/// 树的数据在 FateTree，数值在 GameDefs，面板在 ui/FateTreePanel.cs + scenes/ui/FateTree.tscn。
/// </summary>
public partial class GameRoot
{
	private static readonly StringName FateSkillAction = new("fate_skill");
	private static readonly StringName FateTreeAction = new("fate_tree");

	private readonly bool[] _fateLearned = new bool[FateTree.NodeCount];
	private float _fateCooldown;
	private float _unseenTimer;          // > 0 = 主角隐形中
	private float _lifestealTimer;        // > 0 = 吸血生效中
	private Label _fateLabel = null!;
	private int _lastFateCd = -1;
	private int _lastFatePoints = -1;
	private bool _fateBound;
	private FateTreePanel? _fatePanel;

	/// <summary>可用技能点 = (局内等级 − 1) − 已花掉的点（Lv1 → 1 点）。</summary>
	public int FateSkillPoints => Math.Max(0, _level.Level - FateSpent());
	private int FateSpent()
	{
		int spent = 0;
		for (int i = 0; i < _fateLearned.Length; i++)
			if (_fateLearned[i]) spent += FateTree.Nodes[i].Cost;
		return spent;
	}

	public IReadOnlyList<bool> FateLearned => _fateLearned;
	public bool FateUnlocked => FateTree.Unlocked(_fateLearned);
	public bool FateTreeIsOpen { get; private set; }
	/// <summary>剩余冷却（秒，0 = 就绪）。</summary>
	public float FateCooldown => _fateCooldown;
	/// <summary>当前本命技能种类（没有本命 = 吸血）。</summary>
	public FatePower FatePower => FateTree.PowerOf(Companions.FateId);
	public bool PlayerUnseenForSmoke => _unseenTimer > 0f;
	public bool LifestealActiveForSmoke => _lifestealTimer > 0f;

	/// <summary>开局：登记本命（队伍第一格）、清空本命树与技能状态。</summary>
	private void SetupFate(string spiritId)
	{
		Companions.SetFate(spiritId);
		Array.Fill(_fateLearned, false);
		_fateCooldown = 0f;
		_unseenTimer = 0f;
		_lifestealTimer = 0f;
		if (Player != null && IsInstanceValid(Player))
		{
			Player.Unseen = false;
			Player.UnseenSpeedMul = 1f;
		}
		_lastFatePoints = -1;
		if (!_fateBound)
		{
			_fateBound = true;
			_monsterField.MonsterKilled += OnFateMonsterKilled;   // 吸血：技能期间被击杀的怪给主角回血
		}
		UpdateFateHud();
	}

	/// <summary>开新一局：本命回到 N 档重占第一格，本命树与技能状态清零（没有本命就是空队伍）。</summary>
	private void ResetFateForNewRun()
	{
		if (Companions.FateId != "") SetupFate(Companions.FateId);
		else Companions.Clear();
	}

	/// <summary>学一格：没学过 + 下面一格已学 + 点数够。</summary>
	public bool TryLearnFate(FateNodeId id, out string reason)
	{
		reason = "";
		if (Companions.FateId == "") { reason = "no_fate"; return false; }
		if (_fateLearned[(int)id]) { reason = "learned"; return false; }
		if (!FateTree.PrereqMet(id, _fateLearned)) { reason = "locked"; return false; }
		int cost = FateTree.Node(id).Cost;
		if (FateSkillPoints < cost) { reason = "poor"; return false; }
		_fateLearned[(int)id] = true;
		GD.Print($"[FATE] learn {id} cost={cost} points_left={FateSkillPoints}");
		GameAudio.Cue(this, "pet");
		UpdateFateHud();
		return true;
	}

	/// <summary>放本命技能（Q / 手柄 X）。返回是否放出来了。</summary>
	public bool CastFate()
	{
		if (Player == null || !IsInstanceValid(Player) || Player.Dead) return false;
		if (!FateUnlocked) { GameAudio.Cue(this, "tap"); return false; }
		if (_fateCooldown > 0f) return false;

		int powerTier = FateTree.PowerTier(_fateLearned);
		int hasteTier = FateTree.HasteTier(_fateLearned);
		bool ult = FateTree.HasUltimate(_fateLearned);
		float haste = Mathf.Pow(GameDefs.FateHasteMul, hasteTier) * (FatePower == FatePower.Recruit && ult ? GameDefs.RecruitUltCooldownMul : 1f);
		bool cast = false;
		switch (FatePower)
		{
			case FatePower.Invisible:
			{
				// 隐形：怪丢失目标看不到你；顶层大强化 = 持续 +50%、隐形期间移速 +30%
				_unseenTimer = GameDefs.InvisibleDuration * Mathf.Pow(GameDefs.FatePowerMul, powerTier) * (ult ? GameDefs.InvisibleUltDurationMul : 1f);
				Player.Unseen = true;
				Player.UnseenSpeedMul = ult ? GameDefs.InvisibleUltSpeedMul : 1f;
				cast = true;
				break;
			}
			case FatePower.Recruit:
			{
				// 吸收：收服范围内最近的一只普通怪；同时最多 RecruitMaxAllies（顶层 +1）
				int cap = GameDefs.RecruitMaxAllies + (ult ? GameDefs.RecruitUltExtraAllies : 0);
				if (_monsterField.Allies.Count >= cap) return false;
				float range = GameDefs.RecruitRange * (ult ? GameDefs.RecruitUltRangeMul : 1f);
				Monster? target = NearestRecruitable(Player.GlobalPosition, range);
				if (target == null) return false;
				int hp = Mathf.RoundToInt(GameDefs.RecruitBonusHp * Mathf.Pow(GameDefs.FatePowerHpMul, powerTier));
				cast = _monsterField.Recruit(target, float.PositiveInfinity, hp);
				break;
			}
			default:
			{
				// 吸血：这段时间内被击杀的怪给你回血
				_lifestealTimer = GameDefs.LifestealDuration * Mathf.Pow(GameDefs.FatePowerMul, powerTier) * (ult ? GameDefs.LifestealUltDurationMul : 1f);
				cast = true;
				break;
			}
		}
		if (!cast) return false;
		_fateCooldown = CooldownOf(FatePower) * haste;
		_lastFateCd = -1;
		GameAudio.Cue(this, FatePower == FatePower.Invisible ? "mist" : "soul");
		GD.Print($"[FATE] cast power={FatePower} cd={_fateCooldown:F1}");
		UpdateFateHud();
		return true;
	}

	private static float CooldownOf(FatePower power) => power switch
	{
		FatePower.Invisible => GameDefs.InvisibleCooldown,
		FatePower.Recruit => GameDefs.RecruitCooldown,
		_ => GameDefs.LifestealCooldown,
	};

	private Monster? NearestRecruitable(Vector2 pos, float range)
	{
		Monster? best = null;
		float bestD = range * range;
		var active = _monsterField.Active;
		for (int i = 0; i < active.Count; i++)
		{
			Monster m = active[i];
			if (m.Dead || m.Kind != MonsterField.ShamblerKind) continue;
			float d = pos.DistanceSquaredTo(m.GlobalPosition);
			if (d <= bestD) { bestD = d; best = m; }
		}
		return best;
	}

	/// <summary>吸血期间有怪被击杀 → 回血（饕餮：灵兽击杀的怪给你回血；顶层大强化 = 回血翻倍）。</summary>
	private void OnFateMonsterKilled(Vector2 pos)
	{
		if (_lifestealTimer <= 0f || Player == null || !IsInstanceValid(Player) || Player.Dead) return;
		Player.Heal(FateTree.HasUltimate(_fateLearned) ? GameDefs.LifestealUltHeal : GameDefs.LifestealHeal);
	}

	/// <summary>本命计时（冷却 / 隐形 / 吸血持续）；由 GameRoot.Smoke 的 _PhysicsProcess 每帧调用。</summary>
	private void TickFate(double delta)
	{
		float dt = (float)delta;
		if (_fateCooldown > 0f) _fateCooldown = Mathf.Max(0f, _fateCooldown - dt);
		if (_lifestealTimer > 0f) _lifestealTimer = Mathf.Max(0f, _lifestealTimer - dt);
		if (_unseenTimer > 0f)
		{
			_unseenTimer = Mathf.Max(0f, _unseenTimer - dt);
			if (_unseenTimer <= 0f && Player != null && IsInstanceValid(Player))
			{
				Player.Unseen = false;
				Player.UnseenSpeedMul = 1f;
			}
		}
		// 冷却按整秒变化才重写文字（_Process 级每帧零分配：只在整数秒跳变时拼字符串）
		int cd = Mathf.CeilToInt(_fateCooldown);
		if (cd != _lastFateCd || FateSkillPoints != _lastFatePoints) UpdateFateHud(cd);
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsActionPressed(FateTreeAction))
		{
			ToggleFateTree();
			GetViewport().SetInputAsHandled();
		}
		else if (@event.IsActionPressed(FateSkillAction))
		{
			CastFate();
			GetViewport().SetInputAsHandled();
		}
	}

	/// <summary>Tab：开 / 关本命树（开着时暂停；三选一或暂停菜单开着时不抢）。</summary>
	public void ToggleFateTree()
	{
		if (FateTreeIsOpen) { CloseFateTree(); return; }
		if (_companionOffer.IsOpen || GetTree().Paused || Player == null || !IsInstanceValid(Player) || Player.Dead) return;
		if (_night.Current == NightDirector.Phase.RunWon) return;
		if (_fatePanel == null) return;
		_fatePanel.Open(Companions.FateId, FateLearned, FateSkillPoints);
		FateTreeIsOpen = true;
	}

	public void CloseFateTree()
	{
		FateTreeIsOpen = false;
		_fatePanel?.Close();
	}


	private void BindFateHud(CanvasLayer hud)
	{
		_fateLabel = hud.GetNode<Label>("Root/TopLeft/LevelPanel/LevelBox/FateLabel");
		UiSkin.StyleLabel(_fateLabel, 13, UiSkin.Gold);
		_fatePanel = GetNodeOrNull<FateTreePanel>("FateTreePanel");
		if (_fatePanel != null) _fatePanel.Learned += () => UpdateFateHud();
		UpdateFateHud();
	}

	/// <summary>本命 HUD：技能名 · 状态 | 技能点提示。文本变化才重写。</summary>
	private void UpdateFateHud(int cd = -1)
	{
		if (_fateLabel == null) return;
		int points = FateSkillPoints;
		int c = cd >= 0 ? cd : Mathf.CeilToInt(_fateCooldown);
		_lastFateCd = c;
		_lastFatePoints = points;
		string name = Localization.T($"fate_power_{FatePower}");
		string state = !FateUnlocked ? Localization.T("fate_locked")
			: _unseenTimer > 0f ? Localization.T("fate_active", Mathf.CeilToInt(_unseenTimer))
			: _lifestealTimer > 0f ? Localization.T("fate_active", Mathf.CeilToInt(_lifestealTimer))
			: c > 0 ? Localization.T("fate_cooling", c)
			: Localization.T("fate_ready", InputDevice.UsingPad ? "X" : "Q");
		string text = Localization.T("fate_hud", Companions.FateId != "" ? BeastCatalog.NameOf(Companions.FateId) : "-", name, points);
		_fateLabel.Text = $"{text}\n{name} · {state}";
	}


	// ---------------------------------------------------------------- 无头冒烟 --fate-smoke
	/// <summary>冒烟用：把局内等级抬到 level（走 RunLevel 正常加经验口径，技能点跟着涨）。</summary>
	private void RaiseLevelForSmoke(int level)
	{
		int guard = 0;
		while (_level.Level < level && !_level.IsMax && guard++ < 200)
			_level.AddXp(_level.XpToNext - _level.Xp, out _);
	}

	private async Task WaitFrames(int count) => await SmokeFlags.WaitPhysicsFrames(this, count);

	private async void RunFateSmoke()
	{
		var assertions = new Dictionary<string, bool>();
		await WaitFrames(4);
		Master player = Player!;
		_spiritGroup.SetMeleeEnabled(false);   // 前半段不要让灵兽把测试用怪打死
		string saved = Companions.FateId;
		DismissLevelOffersForSmoke = true;   // 升级不弹三选一（本冒烟只测本命）

		// 1) 技能点 = 局内等级：Lv1 有 1 点；解锁花掉后变 0；没点数 / 没前置学不了
		SetupFate("taotie");
		int p0 = FateSkillPoints;
		bool learnRoot = TryLearnFate(FateNodeId.Unlock, out _) && FateUnlocked;
		int p1 = FateSkillPoints;
		bool lockBlocked = !TryLearnFate(FateNodeId.Power2, out _) && !_fateLearned[(int)FateNodeId.Power2];
		RaiseLevelForSmoke(2);
		bool poorOk = FateSkillPoints == 1 && !TryLearnFate(FateNodeId.Power1, out _);
		RaiseLevelForSmoke(3);
		bool branchOk = FateSkillPoints == 2 && TryLearnFate(FateNodeId.Power1, out _) && FateSkillPoints == 0
						&& !FateTree.PrereqMet(FateNodeId.Ultimate, _fateLearned);
		RaiseLevelForSmoke(6);
		TryLearnFate(FateNodeId.Haste1, out _);   // 2 点 → 0
		RaiseLevelForSmoke(8);
		TryLearnFate(FateNodeId.Haste2, out _);   // 3 点 → 0
		bool ultGateOk = FateTree.PrereqMet(FateNodeId.Ultimate, _fateLearned)
						 && !TryLearnFate(FateNodeId.Ultimate, out _);
		RaiseLevelForSmoke(14);
		bool ultOk = TryLearnFate(FateNodeId.Ultimate, out _) && FateSkillPoints == 2;
		assertions["points_follow_level"] = p0 == 1 && p1 == 0 && learnRoot && lockBlocked && poorOk;
		assertions["tree_branches"] = branchOk && ultGateOk;
		assertions["tree_ultimate_gate"] = ultOk;
		CastFate();
		float ultCd = _fateCooldown;   // 顶层 + 两格冷却：20 × 0.8² = 12.8

		// 2) 吸血（饕餮）：技能期间有怪被击杀 → 回 1 血；冷却中放不出第二发
		SetupFate("taotie");
		TryLearnFate(FateNodeId.Unlock, out _);
		RaiseLevelForSmoke(3);
		TryLearnFate(FateNodeId.Power1, out _);
		player.SetHpForSmoke(4);
		player.HurtForSmoke(2);
		int hp0 = player.Hp;
		bool castOk = CastFate() && LifestealActiveForSmoke;
		Monster victim = _monsterField.SpawnAt(player.GlobalPosition + new Vector2(1.5f, 0f))!;
		_monsterField.KillForSmoke(victim, false);
		bool healOk = player.Hp == hp0 + 1 && LifestealActiveForSmoke;
		bool cdOk = !CastFate() && _fateCooldown > 0f && _fateCooldown <= GameDefs.LifestealCooldown;
		float hasteCd = _fateCooldown;
		assertions["lifesteal_heals"] = castOk && healOk && cdOk;
		assertions["tree_modifiers"] = ultCd < GameDefs.LifestealCooldown * 0.65f
									   && hasteCd > 0f && hasteCd <= GameDefs.LifestealCooldown;

		// 3) 隐形（烛龙）：怪丢失目标——贴脸不追也不打；结束后恢复
		SetupFate("zhulong");
		TryLearnFate(FateNodeId.Unlock, out _);
		bool unseenCast = CastFate() && player.Unseen && PlayerUnseenForSmoke;
		Monster watcher = _monsterField.SpawnAt(player.GlobalPosition + new Vector2(0.05f, 0f))!;
		player.SetHpForSmoke(8);
		Vector2 w0 = watcher.GlobalPosition;
		await WaitFrames(30);
		bool holdOk = watcher.GlobalPosition.DistanceTo(w0) < 0.05f && player.Hp == 8;
		_unseenTimer = 0.01f;
		await WaitFrames(3);
		bool restoreOk = !player.Unseen;
		player.SetHpForSmoke(8);
		await WaitFrames(40);
		bool backOk = player.Hp < 8 || watcher.GlobalPosition.DistanceTo(w0) >= 0.05f;   // 又能看见 / 打到你了
		_monsterField.ReleaseAll();
		assertions["invisible_blinds"] = unseenCast && holdOk && restoreOk && backOk;

		// 4) 吸收（穷奇）：收服一只普通怪 → 进 Allies（补了血）；被打死 → 消失；冷却中放不出第二发
		_spiritGroup.SetMeleeEnabled(true);
		SetupFate("qiongqi");
		TryLearnFate(FateNodeId.Unlock, out _);
		Monster recruitTarget = _monsterField.SpawnAt(player.GlobalPosition + new Vector2(1.5f, 0f))!;
		int waveHp = recruitTarget.Hp;
		bool recruitCast = CastFate();
		bool allyOk = recruitCast && recruitTarget.IsAlly && !_monsterField.Active.Contains(recruitTarget)
					  && _monsterField.Allies.Count == 1 && recruitTarget.Hp > waveHp;
		bool recruitCdOk = !CastFate();
		_monsterField.KillForSmoke(recruitTarget, false);   // 被打死 → 消失
		bool allyGoneOk = recruitTarget.Dead && _monsterField.Allies.Count == 0;
		Monster armored = _monsterField.SpawnAt(player.GlobalPosition + new Vector2(1.5f, 0f), MonsterField.ArmorKind)!;
		_fateCooldown = 0f;
		bool onlyBasicOk = !CastFate() && !armored.IsAlly;
		_monsterField.ReleaseAll();
		assertions["recruit_ally"] = allyOk && recruitCdOk && allyGoneOk && onlyBasicOk;

		// 5) 颠倒（穷奇 R）：灵兽命中有概率让怪倒戈，到期变回敌人
		SetupFate("qiongqi");
		Companions.TryApply("qiongqi", out _);   // 本命 N + 抽到的 N → 本命 R
		RefreshCompanions();
		await WaitFrames(6);
		SpiritPet charmPet = _spiritGroup.Primary!;
		Monster? thrall = null;
		for (int i = 0; i < 40 && thrall == null; i++)
		{
			Monster m = _monsterField.SpawnAt(charmPet.GlobalPosition + new Vector2(0.6f, 0f))!;
			m.MarkBlind(99f);   // 站着挨打：不会反过来把主角围死
			for (int f = 0; f < 70 && !m.IsAlly && !m.Dead; f++) await WaitFrames(1);
			if (m.IsAlly) thrall = m;
			else if (!m.Dead) _monsterField.Release(m);
		}
		bool charmOk = charmPet.Special == BeastSpecial.Charm && charmPet.Rarity == 1
					   && thrall != null && thrall.IsAlly && !_monsterField.Active.Contains(thrall);
		for (int f = 0; f < 400 && thrall != null && thrall.IsAlly; f++) await WaitFrames(1);
		bool revertOk = thrall == null || (!thrall.IsAlly && (thrall.Dead || _monsterField.Active.Contains(thrall)));
		_monsterField.ReleaseAll();
		assertions["charm_flips_monster"] = charmOk;
		assertions["charm_expires"] = revertOk;

		// 6) 迷雾（烛龙 R）：周期展开雾圈，圈内敌怪丢失目标
		SetupFate("zhulong");
		Companions.TryApply("zhulong", out _);
		RefreshCompanions();
		SpiritPet mistPet = _spiritGroup.Primary!;
		Monster fog = _monsterField.SpawnAt(mistPet.GlobalPosition + new Vector2(1.6f, 0f), MonsterField.ArmorKind)!;
		for (int f = 0; f < 200 && !fog.Blind; f++) { player.SetHpForSmoke(8); await WaitFrames(1); }
		bool mistOk = mistPet.Special == BeastSpecial.Mist && mistPet.Rarity == 1
					  && mistPet.MistActiveForSmoke && fog.Blind;
		for (int f = 0; f < 300 && fog.Blind; f++) { player.SetHpForSmoke(8); await WaitFrames(1); }
		bool mistFadeOk = !fog.Blind;
		_monsterField.ReleaseAll();
		assertions["mist_blinds"] = mistOk && mistFadeOk;

		// 7) 吞噬（饕餮 R）：这只灵兽打死的怪给主角回血
		SetupFate("taotie");
		Companions.TryApply("taotie", out _);
		RefreshCompanions();
		await WaitFrames(6);
		SpiritPet devourPet = _spiritGroup.Primary!;
		player.SetHpForSmoke(3);
		int hpD0 = player.Hp;
		Monster prey = _monsterField.SpawnAt(devourPet.GlobalPosition + new Vector2(0.8f, 0f))!;
		prey.MarkBlind(99f);   // 站着不动挨打：排除它先碰到主角的干扰
		for (int f = 0; f < 120 && player.Hp == hpD0 && !prey.Dead; f++) await WaitFrames(1);
		bool devourOk = devourPet.Special == BeastSpecial.Devour && player.Hp == hpD0 + 1;
		_monsterField.ReleaseAll();
		assertions["devour_heals"] = devourOk;

		// 8) 灵兽线：8 只 N 连锁成一只 SSR 本命；6 格满员；三选一保底
		var roster = new RunRoster();
		roster.SetFate("taotie");
		for (int i = 0; i < 7; i++) roster.TryApply("taotie", out _);
		bool ssrOk = roster.Count == 1 && roster.RarityOf("taotie") == 3 && roster.Members[0].IsFate;
		var full = new RunRoster();
		full.SetFate("taotie");
		foreach (string id in new[] { "A", "B", "C", "D", "E" }) full.TryApply(id, out _);
		bool fullOk = full.Count == RunRoster.MaxSlots && !full.TryApply("zhulong", out _)
					  && full.TryApply("B", out _) && full.Count == RunRoster.MaxSlots && full.RarityOf("B") == 1;
		var rng = new Random(11);
		bool guaranteeOk = true;
		for (int i = 0; i < 40; i++)
		{
			string[] offer = full.PickOffer(rng);
			guaranteeOk &= offer.Length == 3 && offer.Distinct().Count() == 3 && offer.Any(full.CanMerge);
		}
		assertions["merge_to_ssr"] = ssrOk;
		assertions["six_slots"] = fullOk;
		assertions["offer_guarantee"] = guaranteeOk;

		// 9) 场上实体跟着稀有度走
		SetupFate("zhulong");
		Companions.TryApply("zhulong", out _);
		Companions.TryApply("A", out _);
		RefreshCompanions();
		await WaitFrames(4);
		SpiritPet fatePet = _spiritGroup.Primary!;
		bool petsOk = _spiritGroup.Pets.Count == 2 && fatePet.IsFate && fatePet.Rarity == 1
					  && _spiritGroup.Pets.Count(p => p.Special == BeastSpecial.Mist) == 1;

		// 10) 本命树界面：Tab 打开暂停、根节点可学、上面一格前置不足学不了、再按 Tab 关闭
		ToggleFateTree();
		bool panelOk = FateTreeIsOpen && GetTree().Paused && _fatePanel != null && _fatePanel.IsOpen
					   && _fatePanel.TextOf(FateNodeId.Unlock).Contains(Localization.T("fate_power_invisible"));
		int pts0 = FateSkillPoints;
		_fatePanel!.PressForSmoke(FateNodeId.Haste1);
		bool panelLockOk = !_fateLearned[(int)FateNodeId.Haste1];
		_fatePanel.PressForSmoke(FateNodeId.Unlock);
		bool panelLearnOk = _fateLearned[(int)FateNodeId.Unlock] && FateSkillPoints == pts0 - 1;
		ToggleFateTree();
		bool panelCloseOk = !FateTreeIsOpen && !GetTree().Paused;
		assertions["fate_panel"] = panelOk && panelLockOk && panelLearnOk && panelCloseOk;
		assertions["pets_sync_rarity"] = petsOk;
		assertions["input_actions"] = InputMap.HasAction("fate_skill") && InputMap.HasAction("fate_tree");

		bool ok = assertions.Values.All(v => v);
		var report = new Dictionary<string, object>
		{
			["project"] = "山海幻灵",
			["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
			["scene"] = "Fate",
			["result"] = ok ? "PASS" : "FAIL",
			["assertions"] = assertions,
		};
		GD.Print("FATE_SMOKE_JSON_BEGIN");
		GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
		GD.Print("FATE_SMOKE_JSON_END");
		GD.Print($"[FATE] smoke result={(ok ? "PASS" : "FAIL")}");
		SetupFate(saved != "" ? saved : "taotie");
		player.SetHpForSmoke(GameDefs.MasterMaxHp);
		RefreshCompanions();
		GetTree().Quit(ok ? 0 : 1);
	}
}
