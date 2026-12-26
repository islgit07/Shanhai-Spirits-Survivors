using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-001 世界根（v0.001 俯视平面版）：拉起平面世界（相机 + 种子障碍地图 + 主角 + 相机跟随）。
/// 场景结构在 Main.tscn 里摆（节点名即契约：根 WorldRoot/{Camera2D, PlaneField, Player, ...}），
/// 主角是独立场景 Player.tscn（Node2D → CharacterBody2D[Master] → CollisionShape2D）。
///
/// @trace MONSTER-001 v0.0007：接入怪物对象池（MonsterField）、玩家血量 HUD 与死亡处理
/// （血量归零 → 定格 DeathRestartDelay 秒 → 回开始页）；刷怪节奏在 NightDirector（NIGHT-001）。
/// --smoke 无头验证：地图生成 / 会走 / 会被障碍挡 / 世界边界；怪物链路走 --monster-smoke。
/// 旧的横板平台内核（重力跳跃移动 / 方块地图 / 白箱调参）已随平面化整体移除，见 tag v0.001。
/// </summary>
public partial class GameRoot : Node2D
{
	public static GameRoot? Instance;
	public static bool SmokeMode;

	private const int SmokeFixedSeed = 20261113;

	private Camera2D _camera = null!;
	private PlaneField _plane = null!;
	/// <summary>平面世界（种子障碍地图）。冒烟 / 调试读障碍数量与空位查询。</summary>
	public PlaneField Plane => _plane;
	// 随从系统第 1 块：启动时加载本命随从目录（主角养的灵兽），只做「游戏知道有哪些随从」。
	// 第 2 块：读选择页写入 SceneTree 的本命 Id，从 spirit_pet.tscn 实例化本命灵兽实体。
	// 技能 / 本命升级 / 跟随效果仍未实现，留待后续逐块加。
	private IReadOnlyList<SpiritDef> _spirits = SpiritCatalog.All;
	public IReadOnlyList<SpiritDef> Spirits => _spirits;
	private const string SpiritPetScenePath = "res://scenes/spirits/spirit_pet.tscn";
	private SpiritDef? _chosenSpirit;
	private SpiritPet? _companion;
	public SpiritDef? ChosenSpirit => _chosenSpirit;
	public SpiritPet? Companion => _companion;
	// SPIRIT-FOLLOW：场上随从实体队伍（本命 + 局内领取的队友），由 SpiritFollowGroup 统一生成与跟随。
	private SpiritFollowGroup _spiritGroup = null!;
	public SpiritFollowGroup SpiritGroup => _spiritGroup;
	private int _currentSeed;
	/// <summary>当前局内第几昼（开局第 1 昼，每经历一次点燃黑夜→祈祷天亮 +1；商人货单按此轮换）。</summary>
	public int CurrentDay => (_night?.Night ?? 0) + 1;
	/// <summary>当前局内商人货单键（随本局种子与昼次固定，天黑再天亮自动换新货）。</summary>
	public string CurrentMerchantDayKey => MerchantDay.CycleKey(_currentSeed, CurrentDay);
	private Label _seedLabel = null!;
	// 随从系统第 3 块：单槽存档 + 升级树目录（数据底座，冒烟里也要验证）。
	private SaveData _save = null!;
	public SaveData Save => _save;
	// 局内随从界面（第四块 UI）：当局临时队伍，退出即清、绝不写存档；
	// 调试 HUD / 三选一弹窗 / ESC 双栏面板都读这同一份状态。
	public RunRoster Companions { get; } = new();

	// MONSTER-001：怪物对象池与刷怪口（预实例化，游玩中零 Instantiate）；波次系统接此池。
	private MonsterField _monsterField = null!;
	public MonsterField MonsterField => _monsterField;
	// 昼夜波次（NIGHT-001 v0.0008）：状态机 + 篝火交互 + 天亮三选一升级。
	private NightDirector _night = null!;
	public NightDirector Night => _night;
	private Campfire _campfire = null!;
	public Campfire Campfire => _campfire;
	private CompanionOffer _companionOffer = null!;
	public CompanionOffer CompanionOfferNode => _companionOffer;
	private Merchant _merchant = null!;
	public Merchant MerchantNode => _merchant;
	private MerchantDialogue _merchantDialogue = null!;
	public MerchantDialogue MerchantDialogueNode => _merchantDialogue;
	/// <summary>商人对话打开中（其它系统据此不抢输入 / 不弹提示）。</summary>
	public bool DialogueOpen => _merchantDialogue != null && _merchantDialogue.IsOpen;
	/// <summary>开局引导是否未看过（新手引导只在第一次开局弹出；成功走完一次后收起）。</summary>
	public bool TutorialPending => _tutorialPending;
	private bool _tutorialPending = true;
	private Label _phaseLabel = null!;
	private ProgressBar _prayerBar = null!;
	private string _lastPhaseText = "";
	// 昼夜文案的缓存键：阶段 / 夜数 / 波数 / 篝火是否点燃，任一变了才重新拼字符串（_Process 里不分配）
	private NightDirector.Phase _lastPhase = (NightDirector.Phase)(-1);
	private int _lastNight = -1;
	private int _lastWave = -1;
	private bool _lastLit;
	// 魂魄拾取物对象池：怪物死亡原地掉落，玩家走过去捡（SaveGame.AddSouls 同一份货币）。
	private SoulField _soulField = null!;
	// 死亡处理：血量归零 → Master 发 Died → 这里弹 YOU DIED，确认后回开始页（冒烟断言锚点；表现见 GameRoot.Feel）。
	public bool PlayerDiedSeen { get; private set; }
	// 胜利处理（v0.0009）：NightDirector 清完第 NightWaveTotal 波发 RunWon → 这里定格回开始页（冒烟断言锚点）。
	public bool PlayerWon { get; private set; }
	private Label _winLabel = null!;
	private const string StartScenePath = "res://scenes/StartPage.tscn";
	private Label _hpLabel = null!;
	private ProgressBar _hpBar = null!;

	public Master? Player;

	public override void _Ready()
	{
		InkFilter.Ensure(this);
		Instance = this;

		SmokeMode = SmokeFlags.Has("--smoke");

		// 场景结构在 Main.tscn 摆好（节点名即契约）
		_camera = GetNode<Camera2D>("Camera2D");
		_plane = GetNode<PlaneField>("PlaneField");
		Player = GetNode<Master>("Player/CharacterBody2D");
		_spiritGroup = GetNode<SpiritFollowGroup>("SpiritFollowGroup");
		_monsterField = GetNode<MonsterField>("MonsterField");
		_soulField = GetNode<SoulField>("SoulField");
		_night = GetNode<NightDirector>("NightDirector");
		_campfire = GetNode<Campfire>("Campfire");
		_companionOffer = GetNode<CompanionOffer>("CompanionOffer");
		_merchant = GetNode<Merchant>("Merchant");
		_merchantDialogue = GetNode<MerchantDialogue>("MerchantDialogue");
		_merchant.Bind(Player!);
		_merchant.ArrivedHome += OnMerchantArrivedHome;
		_merchantDialogue.Closed += OnMerchantDialogueClosed;
		_soulField.Bind(Player!);   // 魂魄拾取判定需要主角引用（Area2D 只认这个 body）
		_soulField.BindPlane(_plane);   // 魂魄落点避开荆棘（不好捡）
		_night.Bind(Player!, _monsterField, _soulField);
		_campfire.Bind(Player!);

		// MONSTER-001：生命 HUD + 死亡处理（信号向上：Master 只发事件，处理权在根）
		Player.Died += OnPlayerDied;
		Player.HealthChanged += OnHealthChanged;
		var score = GameAudio.ConnectScene(this, "hearth");
		_night.NightStarted += _ => { score.Music("siege"); score.PlayCue("night"); };
		_night.DawnCame += () => { score.Music("hearth"); score.PlayCue("dawn"); };
		_night.RunWon += () => { score.Music("hearth"); score.PlayCue("dawn"); };
		Player.Died += () => { score.Music("mist"); score.PlayCue("fall"); };
		int previousHp = Player.Hp;
		Player.HealthChanged += hp => { if (hp < previousHp && hp > 0) score.PlayCue("hurt"); previousHp = hp; };
		_companionOffer.Closed += picked => { if (picked) score.PlayCue("pet"); };
		_campfire.IgniteRequested += OnIgniteRequested;
		_campfire.DawnPrayerCompleted += OnDawnPrayerCompleted;
		_night.RunWon += OnRunWon;
		_monsterField.MonsterKilled += OnMonsterKilled;   // RUN-LEVEL：杀怪得经验
		_companionOffer.Closed += OnOfferClosed;           // RUN-LEVEL：三选一关掉后接着弹排队的升级

		BeginRun(SmokeMode ? SmokeFixedSeed : TimeSeed());
		_seedLabel = UiSkin.MakeSoulBadge(this);   // 右上角常驻徽章显示魂魄数量（原种子位置）
		BindHud();   // 界面节点都摆在 scenes/ui/Hud.tscn 与 DeathScreen.tscn 里（编辑器可调），这里只取引用、上样式
		GD.Print($"[BOOT] soul_ui=on souls={SaveGame.Data.Souls}");

		GD.Print($"[BOOT] 山海幻灵 v{ProjectSettings.GetSetting("application/config/version", "dev").AsString()} · 开始页 + 最小骨架（平面移动 + 种子障碍地图）");
		// 随从系统第 1 块：打印已发现的本命随从目录（定义卡自动扫描，加卡零代码）。
		_spirits = SpiritCatalog.All;
		GD.Print($"[BOOT] spirits={_spirits.Count} ids=[{string.Join(",", _spirits.Select(s => s.Id))}]");

		// 随从系统第 3 块：读单槽存档 + 校验升级树目录（只读，不在游戏内改魂魄/加点）。
		_save = SaveGame.LoadOrCreate();
		bool treesValid = _spirits.Count >= 3
			&& _spirits.All(s => UpgradeCatalog.Tree(s.Id).IsValid(out _));
		GD.Print($"[BOOT] save souls={_save.Souls} growth=[{string.Join(",", _spirits.Select(s => $"{s.Id}:{SaveGame.Growth(s.Id).Value(GrowthStat.Level)}"))}] trees_valid={treesValid}");

		// 随从系统第 2 块：读取选择页写入的本命 Id，从 tscn 实例化本命灵兽。
		// 直接以 Main.tscn 起（如 --smoke 单场景测试）时无 meta：兜底取目录第一只，保证实体仍存在。
		string chosenId = GetTree().HasMeta(SpiritCatalog.ChosenIdMeta)
			? GetTree().GetMeta(SpiritCatalog.ChosenIdMeta).AsString() : "";
		_chosenSpirit = SpiritCatalog.Find(chosenId) ?? _spirits.FirstOrDefault();
		// FATE-001：开局选的灵兽 = 本命，登记为队伍第一格并重置本命树（Lv1 有 1 点技能点）
		if (_chosenSpirit != null) SetupFate(_chosenSpirit.Id);
		// SPIRIT-FOLLOW：实体生成与跟随交给 SpiritFollowGroup（本命 = 槽位 0，队友按领取顺序排在后面）。
		_spiritGroup.Bind(Player!);
		_spiritGroup.Refresh();
		// MONSTER-001：怪物池绑定追击目标、平面世界（刷怪避开障碍）与魂魄场。
		_monsterField.Bind(Player!, _plane, _soulField);
		_companion = _spiritGroup.Primary;
		if (_chosenSpirit != null && _companion != null)
			GD.Print($"[FATE] companion spawned id={_chosenSpirit.Id} tint={_chosenSpirit.Tint} scene={SpiritPetScenePath} followers={_spiritGroup.Followers}");
		else
			GD.PushError("[FATE] 本命目录为空，无法生成随从实体");

		if (SmokeMode) BeginSmoke();

		// 开局：商人从屏幕外小跑赶往篝火旁摊位；赶到站定后（OnMerchantArrivedHome）再弹首次新手引导对话。
		if (!SmokeMode && !IsAnySmokeMode())
		{
			_merchant.SetTutorialPulse(true);
		}

		// 仅截图自检用：--shot 时 1.5 秒后存图并退出
		if (SmokeFlags.Has("--shot"))
			CallDeferred(new StringName(nameof(CaptureShot)));
		if (SmokeFlags.Has("--level-smoke")) CallDeferred(new StringName(nameof(RunLevelSmoke)));
		if (SmokeFlags.Has("--feel-smoke")) CallDeferred(new StringName(nameof(FeelSmoke)));
		if (SmokeFlags.Has("--fate-smoke")) CallDeferred(new StringName(nameof(RunFateSmoke)));
	}

	private static bool IsAnySmokeMode()
	{
		foreach (string flag in new[]
				 {
					 "--smoke", "--map-smoke", "--monster-smoke", "--night-smoke", "--level-smoke",
					 "--feel-smoke", "--pause-smoke", "--offer-smoke", "--new-monsters-smoke",
					 "--follow-smoke", "--merchant-smoke", "--audio-smoke", "--settings-smoke", "--library-smoke", "--fate-smoke",
				 })
			if (SmokeFlags.Has(flag)) return true;
		return false;
	}

	/// <summary>商人从屏外小跑赶到摊位站定后：若首次开局引导尚未看过，自动打开 Galgame 引导对话。</summary>
	private void OnMerchantArrivedHome()
	{
		if (SmokeMode || IsAnySmokeMode()) return;
		if (!IsInstanceValid(this) || !_tutorialPending) return;
		if (_night.Current != NightDirector.Phase.Day || DialogueOpen || Player is { Dead: true }) return;
		_merchantDialogue.Open(true);
	}

	/// <summary>仅截图自检用：--shot 时存图并退出（实现与 SmokeFlags.Capture 共用）。</summary>
	private void CaptureShot() => SmokeFlags.Capture(this, "user://game_shot.png", "BOOT");

	private static int TimeSeed() => (int)Time.GetUnixTimeFromSystem() & 0x7FFFFFFF;

	/// <summary>右上角魂魄徽章当前文本（节点可能尚未创建，做显式空值保护）。</summary>
	private string SeedUiText() => _seedLabel != null && IsInstanceValid(_seedLabel)
		? _seedLabel.Text : string.Empty;

	private int _shownSouls = -1;
	private void RefreshSoulBadge()
	{
		int souls = SaveGame.Data.Souls;
		if (souls == _shownSouls || _seedLabel == null || !IsInstanceValid(_seedLabel)) return;
		_shownSouls = souls;
		_seedLabel.Text = UiSkin.SoulText(souls);
	}

	/// <summary>三选一领到新随从 / 合成后调用：同步场上实体（加人、换资质、重排槽位）。</summary>
	public void RefreshCompanions() => _spiritGroup?.Refresh();

	/// <summary>开局：设相机缩放、按种子铺障碍地图、把主角复位到出生点。</summary>
	private void BeginRun(int seed)
	{
		_currentSeed = seed;
		ResetFateForNewRun();   // FATE-001：本命回 N 档、技能点清零（当局临时，不继承）   // 当局临时：每次开局从空队伍开始，不碰局外存档
		_spiritGroup?.Refresh();   // 重开一局：清掉上一局的队友实体，本命保留
		_monsterField?.ReleaseAll();   // MONSTER-001：每局从空场开始，池实例保留复用
		_soulField?.ReleaseAll();      // 地上魂魄同样清空（捡了的不追回）
		_night?.ResetToDay();          // NIGHT-001：每局从白天开始，篝火未点燃
		_campfire?.ResetToDay();
		_merchant?.ResetToDay();       // SHOP-001：新开一局商人从屏外重新赶来摊位
		ResetLevelState();   // RUN-LEVEL：每局从 1 级 0 经验开始
		SetWorldNight(false);
		float z = ZoomValue();
		_camera.Zoom = new Vector2(z, z);
		_camera.Enabled = true;

		_plane.Build(seed);
		SetWorldNight(false);

		// 出生点：篝火正下方（篝火周围是障碍净空圈，保证站得下）
		Player!.GlobalPosition = GameDefs.PlayerSpawnPos;
		Player.ResetMotion();
	}

	public float ZoomValue()
	{
		float h = GetViewportRect().Size.Y <= 0.0f ? 720.0f : GetViewportRect().Size.Y;
		return h / (2.0f * GameDefs.CameraViewHalfHeight);
	}

	public Vector2 ViewSizeWorld() => GetViewportRect().Size / ZoomValue();

	/// <summary>离开场景树时清掉全局引用（避免别的节点拿着已释放的 GameRoot）。</summary>
	public override void _ExitTree()
	{
		if (Instance == this) Instance = null;
	}

	public override void _Process(double delta)
	{
		if (Player == null || !IsInstanceValid(Player) || _camera == null) return;
		// 两轴跟随，并夹在世界内（视野不跑到世界外的暗底上）
		Vector2 half = ViewSizeWorld() * 0.5f;
		Vector2 limit = new Vector2(GameDefs.WorldHalfSize, GameDefs.WorldHalfSize) - half;
		Vector2 target = new Vector2(
			Mathf.Clamp(Player.GlobalPosition.X, -limit.X, limit.X),
			Mathf.Clamp(Player.GlobalPosition.Y, -limit.Y, limit.Y));
		_camera.GlobalPosition = _camera.GlobalPosition.Lerp(target,
			Mathf.Clamp((float)delta * GameDefs.CameraSmooth, 0.0f, 1.0f));
		UpdateNightHud();   // NIGHT-001：昼夜状态 / 祈祷进度
		RefreshSoulBadge(); // 右上角魂魄数量随拾取 / 购买实时刷新
		UpdateMerchant();   // SHOP-001：靠近商人的提示与交互
		UpdateHurtShake((float)delta);   // FEEL-001：受击震屏
	}

	/// <summary>商人：白天且玩家在交互范围、篝火没抢提示时显示「E/A 对话」；按下 interact 打开对话。</summary>
	private void UpdateMerchant()
	{
		if (_merchant == null || _merchantDialogue == null || Player == null) return;
		bool show = _merchant.PlayerInRange && !DialogueOpen && !Player.Dead
					&& _night.Current == NightDirector.Phase.Day
					&& Player.GlobalPosition.DistanceTo(_merchant.GlobalPosition)
					   < Player.GlobalPosition.DistanceTo(GameDefs.CampfirePos);
		if (show) _merchant.ShowPrompt();
		else _merchant.HidePromptIfOwned();
		if (!show || DialogueOpen) return;
		if (Input.IsActionJustPressed(new StringName("interact")))
		{
			GD.Print("[SHOP] 玩家与商人对话");
			_merchantDialogue.Open(false);
		}
	}

	/// <summary>FEEL-001：把原始输入交给设备识别（手柄 / 键鼠），提示文字据此切换 E / A。</summary>
	public override void _Input(InputEvent @event) => InputDevice.Note(@event);

	// ---------------------------------------------------------------- 昼夜 HUD 与状态切换（NIGHT-001）
	/// <summary>
	/// 取 HUD 场景（scenes/ui/Hud.tscn，Main.tscn 里实例化为 Hud）里的节点并上样式。
	/// 版面、锚点、颜色都在场景里调；这里只负责「拿到引用 + 设字体」，不 new 任何界面节点。
	/// </summary>
	private void BindHud()
	{
		var hud = GetNode<CanvasLayer>("Hud");
		_hpLabel = hud.GetNode<Label>("Root/TopLeft/HpPanel/HpBox/HpLabel");
		UiSkin.StyleLabel(_hpLabel, 18, new Color("ff9892"));
		_hpBar = hud.GetNode<ProgressBar>("Root/TopLeft/HpPanel/HpBox/HpBar");
		UiSkin.StyleBar(_hpBar, new Color("ff9892"));
		UpdateHpHud(Player!.Hp);
		_phaseLabel = hud.GetNode<Label>("Root/PhaseLabel");
		UiSkin.StyleLabel(_phaseLabel, 17, UiSkin.Gold);
		_phaseLabel.Text = "";
		_prayerBar = hud.GetNode<ProgressBar>("Root/PrayerBar");
		UiSkin.StyleBar(_prayerBar, UiSkin.Gold);
		_winLabel = hud.GetNode<Label>("Root/WinLabel");
		UiSkin.StyleLabel(_winLabel, 32, UiSkin.Gold);
		UiSkin.Reveal(_winLabel);
		_winLabel.Text = Localization.T("win_banner", GameDefs.NightWaveTotal);
		BindFateHud(hud);    // FATE-001：等级条下方的本命技能 / 技能点
		BindLevelHud(hud);   // RUN-LEVEL：血条下方的等级 / 经验
		BindFeelHud(hud);    // FEEL-001：受击红闪 + YOU DIED 结算层
	}

	private void UpdateNightHud()
	{
		// 先比缓存键（不分配），变了才拼文案
		var phase = _night.Current;
		bool lit = _campfire.Lit;
		if (phase != _lastPhase || _night.Night != _lastNight || _night.Wave != _lastWave || lit != _lastLit)
		{
			string text = phase switch
			{
				NightDirector.Phase.Day => lit
					? Localization.T("day_quiet_lit")
					: Localization.T("day_quiet"),
				_ => Localization.T("night_wave", _night.Night, _night.Wave, GameDefs.NightWaveTotal),
			};
			if (text != _lastPhaseText)
			{
				_phaseLabel.Text = text;
				_lastPhaseText = text;
			}
			_lastPhase = phase;
			_lastNight = _night.Night;
			_lastWave = _night.Wave;
			_lastLit = lit;
		}
		_prayerBar.Visible = _campfire.HoldActive;
		if (_campfire.HoldActive) _prayerBar.Value = _campfire.HoldProgress * 100.0;
	}

	/// <summary>昼夜切换：平面世界整体叠色调（夜 = 压暗偏冷，昼 = 暖色）。</summary>
	private void SetWorldNight(bool night) => _plane?.SetNight(night);

	/// <summary>点燃请求（白天 + 篝火旁 + 按 E）：Director 切黑夜 + 篝火点火 + 世界压暗。</summary>
	private void OnIgniteRequested()
	{
		if (_night.Current != NightDirector.Phase.Day) return;
		if (DialogueOpen) return;   // 对话中不点燃（对话已暂停游戏）
		// 玩家离商人更近时：这次交互是「对话」，不点燃（篝火与商人的感应区重叠时的裁决）。
		if (_merchant.PlayerInRange && Player != null
			&& Player.GlobalPosition.DistanceTo(_merchant.GlobalPosition)
			   < Player.GlobalPosition.DistanceTo(GameDefs.CampfirePos))
		{
			_merchantDialogue.Open(false);
			return;
		}
		_night.Ignite();
		_campfire.SetLit(true);
		SetWorldNight(true);
		_merchant.FleeAway();   // 天黑商人立刻跑出视野
	}

	/// <summary>祈祷完成：天亮（怪消散成魂魄）；商人回到摊位；不再自动弹三选一，改到商人对话里领取本命灵兽。</summary>
	private void OnDawnPrayerCompleted()
	{
		if (_night.Current == NightDirector.Phase.Day) return;
		_night.Dawn();
		_campfire.SetLit(false);
		SetWorldNight(false);
		_merchant.ArriveHome();
	}

	/// <summary>商人对话关闭后：若玩家还没领过本命灵兽（开局本命未选过），保持现状即可；解锁引导状态。</summary>
	private void OnMerchantDialogueClosed()
	{
		_tutorialPending = false;
		_merchant.SetTutorialPulse(false);
	}

	/// <summary>从商人对话里领取本命灵兽：复用三选一选本命（选定后即本命随从，决定玩家升级方向）。</summary>
	public void OpenFateOffer()
	{
		if (_companionOffer.IsOpen) return;
		_companionOffer.Open();
	}

	/// <summary>开局 / 天亮后核对：是否在商人旁自动弹对话（烟雾外只在首次开局的新手引导与天亮时触发）。</summary>
	public void OnDayStarted(bool dawnReturn)
	{
		if (_night.Current != NightDirector.Phase.Day) return;
		if (dawnReturn) _merchant.ArriveHome();
		else _merchant.ResetToDay();
		if (_tutorialPending && !DialogueOpen)
		{
			GD.Print("[SHOP] 开局新手引导 → 打开商人对话");
			_merchantDialogue.Open(true);
		}
	}

	/// <summary>
	/// 这一局坚持下来（v0.0009）：先置 PlayerWon（冒烟断言锚点），熄篝火、回白天、亮胜利文案，
	/// 定格 VictoryRestartDelay 秒后切回开始页。此时场上已无怪，不弹三选一。
	/// </summary>
	private void OnRunWon()
	{
		PlayerWon = true;
		DropPendingLevelOffers();   // 对局已结束：没弹的升级三选一作废
		GD.Print("[GAME] 20 波坚持下来 → 胜利，即将回开始页");
		_campfire.SetLit(false);
		SetWorldNight(false);
		_winLabel.Visible = true;
		var tree = GetTree();
		tree.CreateTimer(GameDefs.VictoryRestartDelay).Timeout += () =>
		{
			if (IsInstanceValid(this)) InkTransition.ChangeScene(this, StartScenePath, 0.52f, 0);
		};
	}

	// ---------------------------------------------------------------- 生命 HUD 与死亡处理（MONSTER-001）
	/// <summary>左上角生命显示：长条进度 + 数值（节点在 Hud.tscn；HealthChanged 时重绘）。</summary>
	private void UpdateHpHud(int hp)
	{
		hp = Mathf.Clamp(hp, 0, GameDefs.MasterMaxHp);
		_hpLabel.Text = Localization.T("hp", hp, GameDefs.MasterMaxHp);
		_hpBar.Value = hp * 100.0 / GameDefs.MasterMaxHp;
	}

	private void OnHealthChanged(int newHp)
	{
		UpdateHpHud(newHp);
		if (newHp < _lastHp) PlayHurtFx();   // FEEL-001：掉血才有受击特效（回血不算）
		_lastHp = newHp;
	}

	/// <summary>
	/// 玩家死亡：先置 PlayerDiedSeen（冒烟断言锚点），再弹 YOU DIED 结算层，玩家确认后回开始页（见 GameRoot.Feel）。
	/// </summary>
	private void OnPlayerDied()
	{
		PlayerDiedSeen = true;
		DropPendingLevelOffers();   // 对局已结束：没弹的升级三选一作废
		GD.Print("[GAME] 玩家倒下 → YOU DIED");
		ShowDeathScreen();   // FEEL-001：不再定时自动跳走，玩家确认后才回开始页
	}

}
