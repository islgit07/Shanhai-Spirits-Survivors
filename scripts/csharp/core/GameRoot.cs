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
		_seedLabel = UiSkin.MakeSeedBadge(this, _currentSeed);   // 开发用：常驻显示当前地图种子，便于复现
		BindHud();   // 界面节点都摆在 scenes/ui/Hud.tscn 与 DeathScreen.tscn 里（编辑器可调），这里只取引用、上样式
		GD.Print($"[BOOT] seed_ui=on seed={_currentSeed}");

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

		// 仅截图自检用：--shot 时 1.5 秒后存图并退出
		if (SmokeFlags.Has("--shot"))
			CallDeferred(new StringName(nameof(CaptureShot)));
		if (SmokeFlags.Has("--level-smoke")) CallDeferred(new StringName(nameof(RunLevelSmoke)));
		if (SmokeFlags.Has("--feel-smoke")) CallDeferred(new StringName(nameof(FeelSmoke)));
	}

	/// <summary>仅截图自检用：--shot 时存图并退出（实现与 SmokeFlags.Capture 共用）。</summary>
	private void CaptureShot() => SmokeFlags.Capture(this, "user://game_shot.png", "BOOT");

	private static int TimeSeed() => (int)Time.GetUnixTimeFromSystem() & 0x7FFFFFFF;

	/// <summary>种子徽章当前文本（节点可能尚未创建，做显式空值保护）。</summary>
	private string SeedUiText() => _seedLabel != null && IsInstanceValid(_seedLabel)
		? _seedLabel.Text : string.Empty;

	/// <summary>三选一领到新随从 / 合成后调用：同步场上实体（加人、换资质、重排槽位）。</summary>
	public void RefreshCompanions() => _spiritGroup?.Refresh();

	/// <summary>开局：设相机缩放、按种子铺障碍地图、把主角复位到出生点。</summary>
	private void BeginRun(int seed)
	{
		_currentSeed = seed;
		Companions.Clear();   // 当局临时：每次开局从空队伍开始，不碰局外存档
		_spiritGroup?.Refresh();   // 重开一局：清掉上一局的队友实体，本命保留
		_monsterField?.ReleaseAll();   // MONSTER-001：每局从空场开始，池实例保留复用
		_soulField?.ReleaseAll();      // 地上魂魄同样清空（捡了的不追回）
		_night?.ResetToDay();          // NIGHT-001：每局从白天开始，篝火未点燃
		_campfire?.ResetToDay();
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
		UpdateHurtShake((float)delta);   // FEEL-001：受击震屏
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
		_night.Ignite();
		_campfire.SetLit(true);
		SetWorldNight(true);
	}

	/// <summary>祈祷完成：天亮（怪消散成魂魄）+ 三选一随从弹窗（升级，自带暂停）+ 篝火熄灭。</summary>
	private void OnDawnPrayerCompleted()
	{
		if (_night.Current == NightDirector.Phase.Day) return;
		_night.Dawn();
		_campfire.SetLit(false);
		SetWorldNight(false);
		_companionOffer.Open();   // 天亮升级：选新随从加入 / 同名合成资质+1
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
			if (IsInstanceValid(this)) tree.ChangeSceneToFile(StartScenePath);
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
