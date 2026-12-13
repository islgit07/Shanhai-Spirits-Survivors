using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace FEEL-001 手感与反馈接线（v0.0012）：GameRoot 的分片。
///   · 主角受击：血量下降时屏幕轻震 + 红色闪屏（主角自身染红闪烁在 Master 里）；
///   · YOU DIED：血量归零不再定时自动跳走——压暗、显示 YOU DIED、暂停游戏，
///     DeathRestartDelay 秒后出现「确认 · 返回主页」按钮，玩家按了才回开始页；
///   · --feel-smoke：无头验证本版的手感项（刷怪预警 / 宝箱 / 篝火提示 / 受击特效 / 死亡特效 / YOU DIED）。
/// 震屏只改 Camera2D.Offset，逐帧零分配；红闪与结算层都是启动期建好的节点，游玩中零 Instantiate。
/// </summary>
public partial class GameRoot
{
	// ---- 受击特效
	private ColorRect _hurtFlash = null!;
	private float _shakeTime;                    // 剩余震动时间（> 0 时相机每帧随机偏移，随时间线性衰减）
	private readonly Random _shakeRandom = new();   // 震屏抖动用的随机源（不占全局随机流；逐帧零分配）
	private int _lastHp = GameDefs.MasterMaxHp;  // 上一次的血量：下降才算受击（回血不触发）

	/// <summary>剩余震动时间（秒；冒烟断言锚点）。</summary>
	public float ShakeTimeLeft => _shakeTime;

	/// <summary>红闪当前不透明度（0 = 没在闪；冒烟断言锚点）。</summary>
	public float HurtFlashAlpha => _hurtFlash != null && IsInstanceValid(_hurtFlash) ? _hurtFlash.Modulate.A : 0f;

	// ---- YOU DIED
	private CanvasLayer _deathLayer = null!;
	private ColorRect _deathDim = null!;
	private Label _deathLabel = null!;
	private Button _deathButton = null!;
	private Tween? _deathTween;

	/// <summary>YOU DIED 结算层是否已弹出（暂停菜单据此不再响应 ESC）。</summary>
	public bool DeathScreenShown { get; private set; }

	/// <summary>「确认 · 返回主页」按钮是否已出现（出现前连按也不会跳过）。</summary>
	public bool DeathButtonShown => _deathButton != null && IsInstanceValid(_deathButton) && _deathButton.Visible;

	/// <summary>结算文案（冒烟断言锚点）。</summary>
	public string DeathTitleText => _deathLabel != null ? _deathLabel.Text : "";

	/// <summary>玩家是否已按确认（冒烟断言锚点）。</summary>
	public bool DeathConfirmRequested { get; private set; }

	/// <summary>冒烟用：确认后不真的切场景（冒烟还要接着出报告）。</summary>
	public bool SkipSceneChangeForSmoke { get; set; }

	private void BuildFeelHud()
	{
		// 受击红闪：铺满屏幕、不挡鼠标，平时全透明
		var hud = GetNode<CanvasLayer>("PlayerHud");
		_hurtFlash = new ColorRect
		{
			Name = "HurtFlash",
			Color = GameDefs.HurtFlashTint,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Modulate = new Color(1f, 1f, 1f, 0f),
		};
		_hurtFlash.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		hud.AddChild(_hurtFlash);

		// YOU DIED 结算层：盖在所有界面之上；暂停期间仍要响应按钮，所以整层 Always
		_deathLayer = new CanvasLayer { Name = "DeathScreen", Layer = 10, ProcessMode = ProcessModeEnum.Always };
		AddChild(_deathLayer);
		_deathDim = new ColorRect
		{
			Name = "Dim",
			Color = Colors.Black,
			MouseFilter = Control.MouseFilterEnum.Stop,
			Modulate = new Color(1f, 1f, 1f, 0f),
		};
		_deathDim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_deathLayer.AddChild(_deathDim);
		var column = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		column.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		column.AddThemeConstantOverride("separation", 36);
		_deathLayer.AddChild(column);
		_deathLabel = UiSkin.MakeLabel("YOU DIED", 72, UiSkin.Crimson);
		_deathLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_deathLabel.Modulate = new Color(1f, 1f, 1f, 0f);
		column.AddChild(_deathLabel);
		var buttonCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		column.AddChild(buttonCenter);
		_deathButton = UiSkin.MakeButton("确认 · 返回主页", 22);
		_deathButton.CustomMinimumSize = new Vector2(280f, 56f);
		_deathButton.Visible = false;
		_deathButton.Pressed += ConfirmDeath;
		buttonCenter.AddChild(_deathButton);
		_deathLayer.Visible = false;
	}

	private void PlayHurtFx()
	{
		_shakeTime = GameDefs.PlayerHitShakeTime;
		_hurtFlash.Modulate = Colors.White;
		var tw = CreateTween();
		tw.TweenProperty(_hurtFlash, "modulate:a", 0f, GameDefs.PlayerHitFlashTime);
	}

	private float Jitter() => (float)(_shakeRandom.NextDouble() * 2.0 - 1.0);   // −1 ~ 1

	/// <summary>受击震屏：相机在幅度内随机偏移，幅度随剩余时间线性衰减；结束归零。</summary>
	private void UpdateHurtShake(float delta)
	{
		if (_shakeTime <= 0f) return;
		_shakeTime -= delta;
		if (_shakeTime <= 0f)
		{
			_shakeTime = 0f;
			_camera.Offset = Vector2.Zero;
			return;
		}
		float k = _shakeTime / GameDefs.PlayerHitShakeTime;
		_camera.Offset = new Vector2(Jitter(), Jitter()) * (GameDefs.PlayerHitShakeStrength * k);
	}

	private void ShowDeathScreen()
	{
		if (DeathScreenShown) return;
		DeathScreenShown = true;
		_deathLayer.Visible = true;
		_deathButton.Visible = false;
		var tree = GetTree();
		tree.Paused = true;
		// 结算层的淡入由 GameRoot 建的 Tween 驱动；GameRoot 会随暂停停下，所以让 Tween 不受暂停影响
		_deathTween?.Kill();
		_deathTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
		_deathTween.TweenProperty(_deathDim, "modulate:a", 0.62f, 0.5f);
		_deathTween.Parallel().TweenProperty(_deathLabel, "modulate:a", 1f, 0.9f);
		// 按钮晚一点才出现：先看清 YOU DIED，也防止死前还在连按的键直接把结算跳过（场景计时器默认暂停期间照走）
		tree.CreateTimer(GameDefs.DeathRestartDelay).Timeout += ShowDeathButton;
	}

	private void ShowDeathButton()
	{
		if (!IsInstanceValid(this) || !DeathScreenShown) return;
		_deathButton.Visible = true;
		_deathButton.GrabFocus();
	}

	/// <summary>玩家在 YOU DIED 上按了确认（按钮 / 手柄 A / 回车）→ 解除暂停，回开始页。</summary>
	private void ConfirmDeath()
	{
		if (!DeathScreenShown || DeathConfirmRequested) return;
		DeathConfirmRequested = true;
		GD.Print("[GAME] YOU DIED 已确认 → 回开始页");
		GetTree().Paused = false;
		if (SkipSceneChangeForSmoke) return;
		GetTree().ChangeSceneToFile(StartScenePath);
	}

	// ---------------------------------------------------------------- 无头冒烟（--feel-smoke）
	private async void FeelSmoke()
	{
		var tree = GetTree();
		try
		{
			await FeelSmokeSteps(tree);
		}
		catch (Exception e)
		{
			GD.PushError($"[FEEL] smoke aborted: {e.Message}");
			tree.Quit(1);
		}
	}

	/// <summary>等主角的无敌帧和受击特效都结束（上限 4 秒，防死等）。</summary>
	private async Task WaitCalm(Master player)
	{
		int wait = 0;
		while ((player.Invulnerable || ShakeTimeLeft > 0f || HurtFlashAlpha > 0.02f) && wait < 240)
		{
			await SmokeFlags.WaitPhysicsFrames(this, 1);
			wait++;
		}
	}

	private async Task FeelSmokeSteps(SceneTree tree)
	{
		MonsterField monsters = _monsterField;
		PlaneField plane = _plane;
		Campfire campfire = _campfire;
		Master player = Player!;
		SpiritGroup.SetMeleeEnabled(false);
		DismissLevelOffersForSmoke = true;
		SkipSceneChangeForSmoke = true;
		int soulsSnapshot = SaveGame.Data.Souls;

		// 1) 刷怪预警：先出叉、怪不出现；叉在闪；时间到怪才在叉的位置出现
		Vector2 spot = GameDefs.ClampToWorld(GameDefs.PlayerSpawnPos + new Vector2(20f, 0f), 2f);
		int activeBefore = monsters.Active.Count;
		bool queued = monsters.SpawnWarned(spot);
		bool warnOk = queued && monsters.PendingCount == 1 && monsters.Active.Count == activeBefore
					  && monsters.PendingVisible(0) && monsters.PendingPos(0) == spot;
		float lo = monsters.PendingAlpha(0), hi = lo;
		for (int i = 0; i < 20; i++)
		{
			await SmokeFlags.WaitPhysicsFrames(this, 1);
			lo = Mathf.Min(lo, monsters.PendingAlpha(0));
			hi = Mathf.Max(hi, monsters.PendingAlpha(0));
		}
		bool blinkOk = hi - lo > 0.3f;
		await SmokeFlags.WaitPhysicsFrames(this, Mathf.CeilToInt(GameDefs.MonsterSpawnWarnTime * 60f) + 8);
		bool spawnOk = monsters.Active.Count == activeBefore + 1 && monsters.PendingCount == 0
					   && monsters.Active[activeBefore].GlobalPosition.DistanceTo(spot) < 1.5f;
		monsters.SpawnWarned(spot);
		monsters.ReleaseAll();
		bool cancelOk = monsters.PendingCount == 0 && monsters.Active.Count == 0;

		// 2) 宝箱：抽到回血 → 回 2 血；满血时抽到回血 → 改给魂魄
		Vector2 home = player.GlobalPosition;
		plane.ForceChestRewardForSmoke(MapChest.ChestReward.Heal);
		player.SetHpForSmoke(GameDefs.MasterMaxHp);
		await WaitCalm(player);   // 等无敌帧 / 受击特效都过去，下面这一次受伤才作数
		player.HurtForSmoke(1);
		int hpAfterHit = player.Hp;
		bool chestHealOk = false;
		MapChest? chest = plane.ChestAt(0);
		if (chest != null)
		{
			player.GlobalPosition = chest.GlobalPosition;
			int wait = 0;
			while (!chest.Opened && wait < 120) { await SmokeFlags.WaitPhysicsFrames(this, 1); wait++; }
			chestHealOk = hpAfterHit == GameDefs.MasterMaxHp - 1 && chest.Opened && player.Hp == GameDefs.MasterMaxHp
						&& chest.LastReward == MapChest.ChestReward.Heal;
			await SmokeFlags.WaitPhysicsFrames(this, 25);
		}
		int soulsBefore = SaveGame.Data.Souls;
		bool chestFullOk = false;
		MapChest? chest2 = plane.ChestAt(1);
		if (chest2 != null && player.Hp == GameDefs.MasterMaxHp)
		{
			player.GlobalPosition = chest2.GlobalPosition;
			int wait = 0;
			while (!chest2.Opened && wait < 120) { await SmokeFlags.WaitPhysicsFrames(this, 1); wait++; }
			chestFullOk = SaveGame.Data.Souls == soulsBefore + GameDefs.ChestSouls
						  && chest2.LastReward == MapChest.ChestReward.Souls;
			await SmokeFlags.WaitPhysicsFrames(this, 25);
		}
		player.GlobalPosition = home;
		player.ResetMotion();

		// 3) 篝火提示：在篝火旁显示「E」；最近用手柄则显示「A」；走远就消失；点燃后说明变成祈祷
		InputDevice.SetForSmoke(false);
		await SmokeFlags.WaitPhysicsFrames(this, 4);
		bool promptOk = campfire.PromptVisible && campfire.PromptKeyText == GameDefs.PromptKeyInteract
						&& campfire.PromptHintText.Contains("点燃");
		InputDevice.SetForSmoke(true);
		await SmokeFlags.WaitPhysicsFrames(this, 2);
		bool padPromptOk = campfire.PromptVisible && campfire.PromptKeyText == GameDefs.PromptPadInteract;
		campfire.SetLit(true);
		await SmokeFlags.WaitPhysicsFrames(this, 2);
		bool prayPromptOk = campfire.PromptHintText.Contains("祈祷");
		campfire.SetLit(false);
		player.GlobalPosition = GameDefs.ClampToWorld(GameDefs.CampfirePos + new Vector2(0f, 6f), GameDefs.MasterBodyRadius);
		await SmokeFlags.WaitPhysicsFrames(this, 4);
		bool farOk = !campfire.PromptVisible;
		InputDevice.SetForSmoke(false);
		player.GlobalPosition = home;

		// 4) 受击特效：掉血的同一帧震屏开始、红闪亮起；之后自己衰减回 0（回血不触发）
		player.SetHpForSmoke(GameDefs.MasterMaxHp);
		await WaitCalm(player);
		player.HurtForSmoke(1);
		bool hitOk = player.Hp == GameDefs.MasterMaxHp - 1 && ShakeTimeLeft > 0f && HurtFlashAlpha > 0.5f;
		int settle = 0;
		while ((ShakeTimeLeft > 0f || HurtFlashAlpha > 0.02f) && settle < 120) { await SmokeFlags.WaitPhysicsFrames(this, 1); settle++; }
		bool settleOk = ShakeTimeLeft == 0f && HurtFlashAlpha <= 0.02f;
		bool shakeGoneOk = _camera.Offset == Vector2.Zero;
		await SmokeFlags.WaitPhysicsFrames(this, (int)(GameDefs.MasterInvulnTime * 60f) + 4);
		player.SetHpForSmoke(GameDefs.MasterMaxHp - 1);
		player.Heal(1);   // 回血（灵泉 / 回血宝箱走同一个入口）不该有受击特效
		bool healNoFxOk = player.Hp == GameDefs.MasterMaxHp && ShakeTimeLeft == 0f && HurtFlashAlpha <= 0.02f;

		// 5) 怪物死亡特效：死亡瞬间粒子发射器在喷，淡出结束后正常回池
	//    （粒子播完的「停」由渲染服务器复位 Emitting，无头环境验证不了——只能验证「起了」和「回池了」）
		Monster? victim = monsters.SpawnAt(spot);
		bool burstOk = false;
		bool spriteScaleOk = false;
		if (victim != null)
		{
			monsters.KillForSmoke(victim, false);
			burstOk = victim.Dead && victim.DeathBurstEmitting;
			// 贴图大小以场景为准（缩小写在 .tscn 里）：怪的贴图在世界里就是 MonsterSize.Y 高，编辑器里看到多大游戏里就多大
			spriteScaleOk = victim.SpriteWorldHeight > 0f
				&& Mathf.Abs(victim.SpriteWorldHeight - GameDefs.MonsterSize.Y) < 0.01f;
		}
		int burstWait = 0;
		while (victim != null && victim.Active && burstWait < 240)
		{
			await SmokeFlags.WaitPhysicsFrames(this, 1);
			burstWait++;
		}
		// 只能断言「淡出后正常回池」：粒子是否播完由渲染服务器结算，无头环境没有渲染，Emitting 不会被复位（验证不了，见文档）
		bool burstEndOk = victim != null && burstWait < 240 && !victim.Active;

		// 5b) 天亮消散也掉魂魄：3 只怪在 5 格外消散 → 地上多 3 枚、都留在原地没人捡；魂魄数不变
		SoulField souls = monsters.Souls ?? throw new InvalidOperationException("SoulField 未绑定");
		int ground0 = souls.ActiveCount;
		int souls0 = SaveGame.Data.Souls;
		for (int i = 0; i < 3; i++)
			monsters.SpawnAt(GameDefs.ClampToWorld(home + Vector2.FromAngle(Mathf.Tau * i / 3f) * 5f, 1f));
		monsters.DissolveAll();
		await SmokeFlags.WaitPhysicsFrames(this, 20);
		bool dawnDropOk = souls.ActiveCount == ground0 + 3 && SaveGame.Data.Souls == souls0
					  && monsters.Active.Count == 0 && monsters.PendingCount == 0;

		// 5c) 地上魂魄满了也不丢：把池填满（每轮 16 只怪消散 = 16 枚），再消散一轮 → 枚数不变、最早那枚价值 +16
		int rounds = (GameDefs.SoulPickupPoolSize - souls.ActiveCount + GameDefs.MonsterMaxActive - 1) / GameDefs.MonsterMaxActive;
		int startGround = souls.ActiveCount;
		int totalSpawned = 0;
		for (int r = 0; r < rounds + 1; r++)
		{
			int spawned = 0;
			while (spawned < GameDefs.MonsterMaxActive
				   && monsters.SpawnAt(GameDefs.ClampToWorld(home + Vector2.FromAngle(spawned) * 6f, 1f)) != null)
				spawned++;
			totalSpawned += spawned;
			int before = souls.SpawnedCount;
			monsters.DissolveAll();
			await SmokeFlags.WaitPhysicsFrames(this, 25);   // 等淡出的怪回池，下一轮才刷得出来
			if (souls.SpawnedCount - before != spawned) GD.PushError($"[FEEL] 消散 {spawned} 只却只掉 {souls.SpawnedCount - before} 枚");
		}
		// 放得下的都放了，放不下的全部并入最早的那枚：一枚不少
		bool overflowOk = souls.ActiveCount == GameDefs.SoulPickupPoolSize
						 && souls.OldestValue == 1 + totalSpawned - (GameDefs.SoulPickupPoolSize - startGround)
						 && souls.SpawnedCount == totalSpawned + 4 && SaveGame.Data.Souls == souls0;
		int poolSouls0 = SaveGame.Data.Souls;
		souls.ReleaseAll();

		// 6) YOU DIED：血量归零 → 结算层弹出、游戏暂停、按钮先不出现；片刻后按钮出现并拿到焦点；确认 → 解除暂停
		player.SetHpForSmoke(1);
		await WaitCalm(player);
		player.HurtForSmoke(1);
		bool deathOk = PlayerDiedSeen && DeathScreenShown && tree.Paused && DeathTitleText == "YOU DIED" && !DeathButtonShown;
		await ToSignal(tree.CreateTimer(GameDefs.DeathRestartDelay + 0.4), SceneTreeTimer.SignalName.Timeout);
		bool buttonOk = DeathButtonShown && _deathButton.HasFocus() && tree.Paused;
		ConfirmDeath();
		bool confirmOk = DeathConfirmRequested && !tree.Paused;

		var assertions = new Dictionary<string, bool>
		{
			["feel_spawn_warn_ok"] = warnOk,
			["feel_spawn_warn_blinks_ok"] = blinkOk,
			["feel_spawn_after_warn_ok"] = spawnOk,
			["feel_spawn_warn_cancel_ok"] = cancelOk,
			["feel_chest_heals_ok"] = chestHealOk,
			["feel_chest_full_hp_gives_souls_ok"] = chestFullOk,
			["feel_campfire_prompt_ok"] = promptOk,
			["feel_campfire_prompt_pad_ok"] = padPromptOk,
			["feel_campfire_prompt_far_ok"] = farOk && prayPromptOk,
			["feel_player_hit_fx_ok"] = hitOk && settleOk && shakeGoneOk,
			["feel_heal_no_hit_fx_ok"] = healNoFxOk,
			["feel_monster_death_burst_ok"] = burstOk && burstEndOk,
			["feel_dawn_drops_ok"] = dawnDropOk,
			["feel_sprite_scale_ok"] = spriteScaleOk,
			["feel_soul_overflow_ok"] = overflowOk && SaveGame.Data.Souls == poolSouls0,
			["feel_you_died_ok"] = deathOk,
			["feel_you_died_confirm_ok"] = buttonOk && confirmOk,
		};
		bool ok = assertions.Values.All(v => v);
		SaveGame.SetSoulsForSmoke(soulsSnapshot);

		var report = new Dictionary<string, object>
		{
			["project"] = "山海幻灵",
			["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
			["scene"] = "GameRoot",
			["result"] = ok ? "PASS" : "FAIL",
			["spawn_warn_time"] = GameDefs.MonsterSpawnWarnTime,
			["blink_alpha_range"] = $"{lo:F2}~{hi:F2}",
			["monsters_per_wave"] = $"k + {GameDefs.WaveExtraMonsters}",
			["monster_pool"] = GameDefs.MonsterPoolSize,
			["monster_max_active"] = GameDefs.MonsterMaxActive,
			["assertions"] = assertions,
		};
		GD.Print("FEEL_SMOKE_JSON_BEGIN");
		GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
		GD.Print("FEEL_SMOKE_JSON_END");
		GD.Print($"[FEEL] smoke result={(ok ? "PASS" : "FAIL")}");
		tree.Quit(ok ? 0 : 1);
	}
}
