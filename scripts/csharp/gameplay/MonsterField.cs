using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Text.Json;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace MONSTER-001 怪物对象池与刷怪口（v0.0007）：_Ready 预实例化 MonsterPoolSize 只怪物，
/// 激活 / 回收全部走池（激活全量重置状态，回收隐藏 + 移出屏外），正常游玩绝不
/// Instantiate / QueueFree——v0.0008 波次系统直接在这份池上加 WaveDirector，容量按幸存者量级预留。
/// 刷怪入口：SpawnAt（确定性落点，冒烟 / 波次用）/ SpawnNearPlayer（调试按钮，玩家附近随机落点）。
/// 职责边界：只管「生成与回收」；追击 AI 在 Monster，数值在 GameDefs，波次节奏留给 v0.0008。
/// </summary>
public partial class MonsterField : Node2D
{
    private const string MonsterScenePath = "res://scenes/monsters/monster_shambler.tscn";
    private const string MarkerScenePath = "res://scenes/gameplay/spawn_marker.tscn";
    public const int ShamblerKind = 0;
    public const int ArmorKind = 1;
    public const int RangedKind = 2;
    public const int SlowKind = 3;
    public const int ZhengKind = 4;      // 狰 · 蓄力突进
    public const int QinyuanKind = 5;    // 钦原 · 接触中毒
    public const int BifangKind = 6;     // 毕方 · 死亡留火区
    public const int MengjiKind = 7;     // 孟极 · 潜伏伏击
    public const int ZiyuKind = 8;       // 足訾 · 号角增益友军
    public const int ZhujianKind = 9;    // 诸犍 · 周期吼退
    private static readonly int[] KindPattern =
        { ShamblerKind, ArmorKind, ShamblerKind, RangedKind, SlowKind, ArmorKind, RangedKind,
          ZhengKind, QinyuanKind, BifangKind, MengjiKind, ZiyuKind, ZhujianKind };

    /// <summary>怪出现前预警叉闪多久（秒）。手感类数值：检查器可调。</summary>
    [Export] public float SpawnWarnTime { get; set; } = GameDefs.MonsterSpawnWarnTime;

    /// <summary>刷怪圆环离玩家最近的距离（格）。手感类数值：检查器可调。</summary>
    [Export] public float SpawnMinDist { get; set; } = GameDefs.MonsterSpawnMinDist;

    /// <summary>刷怪圆环离玩家最远的距离（格）。手感类数值：检查器可调。</summary>
    [Export] public float SpawnMaxDist { get; set; } = GameDefs.MonsterSpawnMaxDist;

    /// <summary>怪的脚底碰撞圆半径（来自怪物场景的碰撞形状）。刷怪落点避让用它。</summary>
    private float BodyRadius => _pool.Count > 0 ? _pool[0].BodyRadius : GameDefs.MonsterBodyRadius;

    private readonly List<Monster> _pool = new();
    private readonly List<Monster> _active = new();
    private readonly List<Monster> _allies = new();   // FATE-001：倒戈单位
    private PackedScene? _monsterScene;
    private readonly RandomNumberGenerator _spotRng = new();   // 落点随机流（与地图种子隔离）
    private Master? _player;
    private PlaneField? _plane;    // 平面世界：刷怪落点避开障碍用
    private SoulField? _souls;   // 怪物死亡掉魂魄（死亡链路注入，见 Bind）

    /// <summary>当前场上激活的怪物（顺序 = 激活顺序，冒烟 / 波次读取）。</summary>
    public IReadOnlyList<Monster> Active => _active;
    public IReadOnlyList<Monster> Allies => _allies;   // FATE-001：倒戈单位（吸收 / 颠倒），不计入 Active

    /// <summary>
    /// FATE-001：让一只在场怪物倒戈为己方（本命「吸收」= 永久，灵兽「颠倒」= duration 秒后变回敌人）。
    /// 成功后它离开 Active 进入 Allies；bonusHp = 收服时补的生命（让它「有血量」能扛一会儿）。
    /// </summary>
    public bool Recruit(Monster monster, float duration, int bonusHp)
    {
        if (monster == null || !IsInstanceValid(monster) || !monster.Active || monster.Dead || monster.IsAlly) return false;
        if (monster.Kind != ShamblerKind && float.IsInfinity(duration)) return false;   // 吸收只收普通怪
        _active.Remove(monster);
        _allies.Add(monster);
        monster.TurnAlly(this, duration, bonusHp);
        GD.Print($"[FATE] ally recruit kind={monster.Kind} hp={monster.Hp} allies={_allies.Count}");
        return true;
    }

    /// <summary>倒戈到期：变回敌人，重新计入 Active（死了就不还魂）。</summary>
    public void RevertAlly(Monster monster)
    {
        if (!_allies.Remove(monster)) return;
        monster.TurnBack();
        if (monster.Dead || !monster.Active) return;
        _active.Add(monster);
    }

    /// <summary>FATE-001 迷雾：以 pos 为中心 radius 格内的敌怪丢失目标 seconds 秒。</summary>
    public void BlindAround(Vector2 pos, float radius, float seconds)
    {
        if (radius <= 0f || seconds <= 0f) return;
        float r2 = radius * radius;
        for (int i = 0; i < _active.Count; i++)
            if (!_active[i].Dead && _active[i].GlobalPosition.DistanceSquaredTo(pos) <= r2)
                _active[i].MarkBlind(seconds);
    }

    /// <summary>天亮消散：倒戈单位一并散去（不掉魂魄——它们本来就不是这波要清的敌人）。</summary>
    private void DissolveAllies()
    {
        for (int i = _allies.Count - 1; i >= 0; i--)
        {
            Monster m = _allies[i];
            _allies.RemoveAt(i);
            m.BeginDeath();
            var tree = GetTree();
            tree.CreateTimer(GameDefs.MonsterDeathFadeTime + 0.05).Timeout += () =>
            {
                if (IsInstanceValid(m) && IsInstanceValid(this)) Release(m);
            };
        }
    }

    /// <summary>有怪被杀死了（随从打死 / 荆棘扎死；天亮消散不走这里）。GameRoot 监听后给经验。</summary>
    [Signal] public delegate void MonsterKilledEventHandler(Vector2 pos);

    /// <summary>魂魄场引用（冒烟核对掉落数量用）。</summary>
    public SoulField? Souls => _souls;

    /// <summary>池预实例化总数（冒烟核对）。</summary>
    public int PoolSize => _pool.Count;

    /// <summary>已解锁的 kind 数量（按 FirstWave 累计，越后波种类越全）。冒烟/刷怪共用。</summary>
    public static int AvailableKinds(int wave)
    {
        int n = 1;
        if (wave >= GameDefs.ArmorFirstWave) n = 2;
        if (wave >= GameDefs.RangedFirstWave) n = 3;
        if (wave >= GameDefs.SlowFirstWave) n = 4;
        if (wave >= GameDefs.ZhengFirstWave) n = 5;
        if (wave >= GameDefs.QinyuanFirstWave) n = 6;
        if (wave >= GameDefs.BifangFirstWave) n = 7;
        if (wave >= GameDefs.MengjiFirstWave) n = 8;
        if (wave >= GameDefs.ZiyuFirstWave) n = 9;
        if (wave >= GameDefs.ZhujianFirstWave) n = 10;
        return n;
    }

    public static int KindForWave(int wave, int index)
    {
        if (wave < GameDefs.ArmorFirstWave) return ShamblerKind;
        int available = AvailableKinds(wave);
        int kind = KindPattern[(index + wave - GameDefs.ArmorFirstWave) % KindPattern.Length];
        return kind < available ? kind : ShamblerKind;
    }

    // ---- FEEL-001 刷怪预警：已放出去、还没变成怪的预警叉（倒计时归零才真正生成）
    private readonly List<SpawnMarker> _markers = new();
    private readonly List<(SpawnMarker Marker, float Time, int Kind)> _pending = new();

    /// <summary>正在闪、还没变成怪的预警叉数量（波次系统算「本波刷完 / 场上清空」时要算上它们）。</summary>
    public int PendingCount => _pending.Count;

    /// <summary>第 index 个预警叉的位置（冒烟核对用）。</summary>
    public Vector2 PendingPos(int index) => _pending[index].Marker.GlobalPosition;

    /// <summary>第 index 个预警叉是否在场上可见（冒烟核对用）。</summary>
    public bool PendingVisible(int index) => _pending[index].Marker.Visible;

    /// <summary>Smoke only: current alpha of marker index (proves it blinks).</summary>
    public float PendingAlpha(int index) => _pending[index].Marker.Modulate.A;

    public override void _Ready()
    {
        _monsterScene = GD.Load<PackedScene>(MonsterScenePath);
        if (_monsterScene == null)
        {
            GD.PushError($"[MONSTER] 无法加载怪物场景 {MonsterScenePath}");
            return;
        }
        // 池预实例化（GodotPrompter：批量生成放加载期，不在游玩中 Instantiate）
        for (int i = 0; i < GameDefs.MonsterPoolSize; i++)
        {
            var monster = _monsterScene.Instantiate<Monster>();
            monster.Name = $"Monster_{i}";
            AddChild(monster);
            _pool.Add(monster);
            monster.Died += () => OnMonsterDied(monster);
        }
        // FEEL-001：预警叉来自场景 spawn_marker.tscn，与怪一一对应（每个池位最多挂一个预警），同样启动期建好
        var markerScene = GD.Load<PackedScene>(MarkerScenePath);
        for (int i = 0; i < GameDefs.MonsterPoolSize; i++)
        {
            var marker = markerScene.Instantiate<SpawnMarker>();
            marker.Name = $"Warn_{i}";
            AddChild(marker);
            _markers.Add(marker);
        }
        // v0.0014：毕方火区池（MonsterField 的内部细节，不挂 Main.tscn）
        FireZones = new FireZoneField { Name = "FireZoneField" };
        AddChild(FireZones);
        SetPhysicsProcess(true);
        if (SmokeFlags.Has("--monster-smoke")) CallDeferred(new StringName(nameof(RunSmoke)));
        if (SmokeFlags.Has("--new-monsters-smoke")) CallDeferred(new StringName(nameof(RunNewMonstersSmoke)));
    }

    /// <summary>毕方火区池（冒烟/死亡链路读取）。</summary>
    public FireZoneField FireZones { get; private set; } = null!;

    public override void _PhysicsProcess(double delta)
    {
        // 预警倒计时：归零就在叉的位置生成怪；生成被拒（场上满 / 池耗尽）就留着叉下一帧再试
        float dt = (float)delta;
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            (SpawnMarker marker, float time, int kind) = _pending[i];
            time -= dt;
            if (time > 0f)
            {
                _pending[i] = (marker, time, kind);
                continue;
            }
            if (SpawnAt(marker.GlobalPosition, kind) != null)
            {
                marker.Deactivate();
                _pending.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// 带预警的刷怪（波次系统用）：先在 pos 放一个闪烁的红叉，SpawnWarnTime 秒后怪才出现。
    /// 返回 false = 没有空闲的预警叉（理论上不会：与怪池等量）。
    /// </summary>
    public bool SpawnWarned(Vector2 pos, int kind = ShamblerKind)
    {
        SpawnMarker? marker = _markers.Find(m => !m.IsActive);
        if (marker == null) return false;
        marker.Activate(pos);
        _pending.Add((marker, SpawnWarnTime, kind));
        return true;
    }

    /// <summary>收掉所有还没变成怪的预警叉（天亮消散 / 每局重开：不刷了）。</summary>
    private void CancelPending()
    {
        foreach ((SpawnMarker marker, _, _) in _pending) marker.Deactivate();
        _pending.Clear();
    }

    /// <summary>绑定追击目标、平面世界与魂魄场（GameRoot 在地图建好后调用一次）。</summary>
    public void Bind(Master player, PlaneField plane, SoulField souls)
    {
        _player = player;
        _plane = plane;
        _souls = souls;
    }

    /// <summary>
    /// 确定性生成：取一个非激活实例放到 pos 并全量重置状态。达到场上上限 / 池耗尽时
    /// PushWarning 并拒绝（绝不静默扩容——容量问题要在开发期暴露，波次系统再按需调参）。
    /// </summary>
    public Monster? SpawnAt(Vector2 pos)
        => SpawnAt(pos, ShamblerKind);

    public Monster? SpawnAt(Vector2 pos, int kind)
    {
        if (_active.Count >= GameDefs.MonsterMaxActive)
        {
            GD.PushWarning($"[MONSTER] 达到场上上限 {GameDefs.MonsterMaxActive}，拒绝生成");
            return null;
        }
        Monster? monster = _pool.Find(m => !m.Active);
        if (monster == null)
        {
            GD.PushWarning($"[MONSTER] 池耗尽（{GameDefs.MonsterPoolSize}），拒绝生成");
            return null;
        }
        monster.GlobalPosition = pos;
        monster.Activate(_player!, kind);
        _active.Add(monster);
        GD.Print($"[MONSTER] spawn kind={kind} at ({pos.X:F1},{pos.Y:F1}) active={_active.Count}");
        return monster;
    }

    /// <summary>调试入口：玩家附近随机落点（4~8 格圆环上随机角度，避开障碍）。
    /// 场上已有活怪时跳过——调试就是单纯一只，反复点击不堆积（用户指定）。</summary>
    public void SpawnNearPlayer()
    {
        if (_player == null || !IsInstanceValid(_player)) return;
        if (_active.Count > 0)
        {
            GD.Print($"[MONSTER] 调试刷怪跳过：场上已有 {_active.Count} 只怪（打死后再刷）");
            return;
        }
        SpawnAt(RingSpot(_player.GlobalPosition, GD.Randf() * Mathf.Tau));
    }

    /// <summary>
    /// 玩家周围圆环上的一个落点：距离在 MonsterSpawnMinDist~MaxDist 随机，角度由调用方给（波次 / 冒烟可复现）；
    /// 压到障碍上就退而求其次找一个空位（FindFreeSpot 保证返回合法坐标）。
    /// </summary>
    public Vector2 RingSpot(Vector2 center, float angle)
    {
        float dist = (float)GD.RandRange(SpawnMinDist, SpawnMaxDist);
        Vector2 pos = GameDefs.ClampToWorld(center + Vector2.FromAngle(angle) * dist, GameDefs.PlaneEdgeMargin);
        float body = BodyRadius;   // 跟着场景文件里的碰撞圆走（编辑器里可调）
        return _plane != null && !_plane.IsFree(pos, body + 0.2f)
            ? _plane.FindFreeSpot(center, SpawnMinDist, body + 0.2f, _spotRng)
            : pos;
    }

    /// <summary>回收一只怪物：隐藏 / 停处理 / 挪到屏外；激活时由 Activate 全量重置状态。</summary>
    public void Release(Monster monster)
    {
        if (!monster.Active) return;   // 已经回池：淡出结束的定时器可能晚到一步，不能把刚被复用的实例收走
        // 死亡淡出路径在 Died 时已先行移出 Active，此处 Remove 兼容两种来源
        _active.Remove(monster);
        _allies.Remove(monster);
        monster.Deactivate();
        monster.GlobalPosition = new Vector2(-10000f, -10000f);
    }

    /// <summary>
    /// 天亮消散（NIGHT-001 祈祷完成）：全部在场怪物原地掉魂魄并淡出回池，
    /// 不走 Died 口径（被随从打死才算击杀，消散是昼夜转换的表现）。
    /// </summary>
    public void DissolveAll()
    {
        CancelPending();   // 还没刷出来的也不刷了
        DissolveAllies();
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            Monster m = _active[i];
            _souls?.SpawnAt(m.GlobalPosition);
            _active.RemoveAt(i);
            m.BeginDeath();
            var tree = GetTree();
            tree.CreateTimer(GameDefs.MonsterDeathFadeTime + 0.05).Timeout += () =>
            {
                if (IsInstanceValid(m) && IsInstanceValid(this)) Release(m);
            };
        }
    }

    /// <summary>清空场上怪物（每局开始时调用；池实例保留复用）。</summary>
    /// <summary>
    /// 冒烟用：立刻杀死一只在场怪物并回池（走正常死亡链路——掉魂魄 + 发 MonsterKilled）。
    /// 不等淡出，所以同步连杀几十只也不会把池占满。
    /// </summary>
    public void KillForSmoke(Monster monster, bool releaseNow = true)
    {
        for (int i = monster.Armor; i > 0; i--) monster.TakeDamage(1);
        monster.TakeDamage(99);
        if (releaseNow) Release(monster);   // false = 留着看死亡特效，淡出结束后由正常死亡链路回池
    }

    /// <summary>清空场上怪物与没刷出来的预警（每局开始时调用；池实例保留复用）。</summary>
    public void ReleaseAll()
    {
        CancelPending();
        for (int i = _active.Count - 1; i >= 0; i--) Release(_active[i]);
        for (int i = _allies.Count - 1; i >= 0; i--) Release(_allies[i]);
        FireZones?.ClearAll();
    }

    /// <summary>
    /// 怪物死亡链路（Died 信号同步触发）：立即移出 Active（随从停止选它）→ 死亡位置掉魂魄
    /// → 淡出动画（BeginDeath）→ 淡出结束后回池（定时器带存活防护，同 SpawnDust 教训）。
    /// </summary>
    private void OnMonsterDied(Monster monster)
    {
        // v0.0014：毕方死亡时在原地留火区（先记位置，BeginDeath 不改位置）
        if (monster.Kind == BifangKind) FireZones?.IgniteAt(monster.GlobalPosition);
        _active.Remove(monster);
        _allies.Remove(monster);   // FATE-001：倒戈单位阵亡走同一条链路（掉魂魄 + 发 MonsterKilled）
        _souls?.SpawnAt(monster.GlobalPosition);
        monster.BeginDeath();
        var tree = GetTree();
        tree.CreateTimer(GameDefs.MonsterDeathFadeTime + 0.05).Timeout += () =>
        {
            if (IsInstanceValid(monster) && IsInstanceValid(this)) Release(monster);
        };
        EmitSignal(SignalName.MonsterKilled, monster.GlobalPosition);   // RUN-LEVEL：杀怪才算（消散不发）
    }

    // ---------------------------------------------------------------- v0.0014 六种新怪冒烟
    private async void RunNewMonstersSmoke()
    {
        var tree = GetTree();
        try
        {
            await RunNewMonstersSmokeSteps(tree);
        }
        catch (Exception e)
        {
            GD.PushError($"[NEWMON] smoke aborted: {e.Message}");
            tree.Quit(1);
        }
    }

    private async Task RunNewMonstersSmokeSteps(SceneTree tree)
    {
        GameRoot? root = GameRoot.Instance;
        if (_player == null || root == null)
        {
            GD.PushError("[NEWMON] new-monsters-smoke 缺少主角 / GameRoot");
            tree.Quit(1);
            return;
        }
        root.SpiritGroup.SetMeleeEnabled(false);      // 关随从攻击：怪不会中途被补刀
        root.DismissLevelOffersForSmoke = true;       // 不弹升级三选一
        _player.SetHpForSmoke(GameDefs.MasterMaxHp);
        Vector2 home = GameDefs.PlayerSpawnPos;
        var assertions = new Dictionary<string, bool>();

        // 1) 狰：在 3 格外 spawn → 应出现 Charge 蓄力，再进入 Dash 冲刺
        ReleaseAll();
        _player.GlobalPosition = home; _player.ResetMotion();
        Monster? zheng = SpawnAt(home + new Vector2(3f, 0f), ZhengKind);
        bool zhengCharge = false, zhengDash = false;
        if (zheng != null)
        {
            for (int i = 0; i < 120; i++)
            {
                await SmokeFlags.WaitPhysicsFrames(this, 1);
                string phase = zheng.PhaseForSmoke;
                if (phase == "Charge") zhengCharge = true;
                if (phase == "Dash") { zhengDash = true; break; }
            }
        }
        assertions["zheng_charge_then_dash"] = zhengCharge && zhengDash;

        // 2) 钦原：贴身生成 → 接触施毒
        ReleaseAll();
        _player.GlobalPosition = home; _player.ResetMotion();
        Monster? qin = SpawnAt(home + new Vector2(0.3f, 0f), QinyuanKind);
        bool poisoned = false;
        if (qin != null)
        {
            for (int i = 0; i < 120 && !poisoned; i++)
            {
                await SmokeFlags.WaitPhysicsFrames(this, 1);
                poisoned = _player.IsPoisonedForSmoke;
            }
        }
        assertions["qinyuan_poison"] = poisoned;

        // 3) 孟极：4 格外生成应静止潜伏（Phase=Lurk）；玩家走到旁边 → 扑出（Pounce）
        ReleaseAll();
        _player.GlobalPosition = home; _player.ResetMotion();
        Monster? meng = SpawnAt(home + new Vector2(4f, 0f), MengjiKind);
        await SmokeFlags.WaitPhysicsFrames(this, 1);   // 等第一帧 TrySpecial 把 None → Lurk
        bool lurkOk = meng != null && meng.PhaseForSmoke == "Lurk";
        Vector2 before = meng != null ? meng.GlobalPosition : Vector2.Zero;
        await SmokeFlags.WaitPhysicsFrames(this, 20);
        bool stillOk = meng != null && meng.GlobalPosition.DistanceSquaredTo(before) < 0.05f;
        if (meng != null) { _player.GlobalPosition = meng.GlobalPosition + new Vector2(0.6f, 0f); _player.ResetMotion(); }
        bool pounceOk = false;
        for (int i = 0; i < 60 && !pounceOk; i++)
        {
            await SmokeFlags.WaitPhysicsFrames(this, 1);
            pounceOk = meng != null && meng.PhaseForSmoke == "Pounce";
        }
        assertions["mengji_lurk_then_pounce"] = lurkOk && stillOk && pounceOk;

        // 4) 足訾：与一只土蝼同处半径内 → 土蝼获得号角 buff
        ReleaseAll();
        _player.GlobalPosition = home; _player.ResetMotion();
        Monster? ziyu = SpawnAt(home + new Vector2(3f, 1f), ZiyuKind);
        Monster? buffed = SpawnAt(home + new Vector2(3.4f, 1f), ShamblerKind);
        bool hornBuff = false;
        for (int i = 0; i < 240 && !hornBuff; i++)
        {
            await SmokeFlags.WaitPhysicsFrames(this, 1);
            hornBuff = buffed != null && buffed.HasHornBuffForSmoke;
        }
        assertions["ziyu_horn_buff"] = ziyu != null && hornBuff;

        // 5) 诸犍：贴身生成 → 周期吼退玩家（水平位移明显）
        ReleaseAll();
        _player.GlobalPosition = home; _player.ResetMotion();
        Monster? zhujian = SpawnAt(home + new Vector2(0.8f, 0f), ZhujianKind);
        float x0 = _player.GlobalPosition.X;
        bool knocked = false;
        for (int i = 0; i < 300 && !knocked; i++)
        {
            await SmokeFlags.WaitPhysicsFrames(this, 1);
            knocked = Mathf.Abs(_player.GlobalPosition.X - x0) > 0.4f;
        }
        assertions["zhujian_knockback"] = zhujian != null && knocked;

        // 6) 毕方：击杀 → 火区点燃；Master.BurnTick 直接验证灼烧扣血
        ReleaseAll();
        _player.GlobalPosition = home; _player.ResetMotion();
        Monster? bifang = SpawnAt(home + new Vector2(2f, 0f), BifangKind);
        int zonesBefore = FireZones.ActiveCount;
        if (bifang != null) KillForSmoke(bifang);
        int zonesAfter = FireZones.ActiveCount;
        int hpBefore = _player.Hp;
        _player.SetHpForSmoke(GameDefs.MasterMaxHp);
        int hpBurn0 = _player.Hp;
        _player.BurnTick(GameDefs.FireZoneDamage);
        assertions["bifang_fire_zone"] = zonesAfter == zonesBefore + 1;
        assertions["fire_zone_burn"] = _player.Hp == hpBurn0 - GameDefs.FireZoneDamage;

        bool ok = assertions.Values.All(v => v);
        ReleaseAll();
        root.SpiritGroup.SetMeleeEnabled(true);
        var report = new Dictionary<string, object>
        {
            ["project"] = "山海幻灵",
            ["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
            ["scene"] = "MonsterField.NewMonsters",
            ["result"] = ok ? "PASS" : "FAIL",
            ["assertions"] = assertions,
        };
        GD.Print("NEWMON_SMOKE_JSON_BEGIN");
        GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
        GD.Print("NEWMON_SMOKE_JSON_END");
        GD.Print($"[NEWMON] smoke result={(ok ? "PASS" : "FAIL")}");
        tree.Quit(ok ? 0 : 1);
    }

    // ---------------------------------------------------------------- 无头冒烟
    private async void RunSmoke()
    {
        // 玩家死亡定格 0.8 秒后会切回开始页，场景可能在中途被整体释放：
        // 任何一步炸掉都必须带 FAIL 退出，绝不挂死无头进程（实测踩坑）。
        var tree = GetTree();
        try
        {
            await RunSmokeSteps(tree);
        }
        catch (Exception e)
        {
            GD.PushError($"[MONSTER] smoke aborted: {e.Message}");
            tree.Quit(1);
        }
    }

    private async Task<Dictionary<string, bool>> CheckVariants(Master player)
    {
        var checks = new Dictionary<string, bool>();
        Vector2 start = player.GlobalPosition;
        Vector2 spot = start + Vector2.Right * 2.5f;
        bool mix = true;
        for (int wave = 1; wave <= 4; wave++)
        {
            var kinds = Enumerable.Range(0, GameDefs.MonstersForWave(wave))
                .Select(index => KindForWave(wave, index)).ToHashSet();
            mix &= kinds.SetEquals(Enumerable.Range(0, wave));
        }
        checks["variant_waves"] = mix;
        SpawnWarned(spot, ArmorKind);
        await SmokeFlags.WaitPhysicsFrames(this, 55);
        Monster armor = _active.Single();
        armor.TakeDamage(1);
        bool blocked = armor.Kind == ArmorKind && armor.Armor == 1 && armor.Hp == GameDefs.MonsterHp;
        armor.TakeDamage(1);
        armor.TakeDamage(1);
        checks["armor_break"] = blocked && armor.Armor == 0 && armor.Hp == GameDefs.MonsterHp - 1;
        Release(armor);

        Monster caster = SpawnAt(spot, RangedKind)!;
        int hp = player.Hp;
        await SmokeFlags.WaitPhysicsFrames(this, 80);
        bool locked = caster.Aiming && player.Hp == hp && caster == armor && caster.Hp == GameDefs.MonsterHp;
        player.GlobalPosition = start + Vector2.Up * 1.2f;
        await SmokeFlags.WaitPhysicsFrames(this, 55);
        checks["ranged_dodge"] = locked && !caster.Aiming && player.Hp == hp;
        await SmokeFlags.WaitPhysicsFrames(this, 150);
        checks["ranged_hit"] = player.Hp == hp - GameDefs.RangedDamage && !player.Chilled;
        await SmokeFlags.WaitPhysicsFrames(this, 90);
        bool casting = caster.Aiming;
        DissolveAll();
        await SmokeFlags.WaitPhysicsFrames(this, 60);
        checks["ranged_dawn_cancel"] = casting && !caster.Aiming && player.Hp == hp - GameDefs.RangedDamage;
        _souls!.ReleaseAll();
        player.GlobalPosition = start;
        Monster slow = SpawnAt(start + Vector2.Left * 0.5f, SlowKind)!;
        await SmokeFlags.WaitPhysicsFrames(this, 6);
        Release(slow);
        Input.ActionPress("move_right");
        await SmokeFlags.WaitPhysicsFrames(this, 10);
        checks["slow_speed"] = player.Chilled && Mathf.IsEqualApprox(player.Velocity.X,
            GameDefs.MasterMoveSpeed * GameDefs.ChillSpeedMul);
        Input.ActionRelease("move_right");
        await SmokeFlags.WaitPhysicsFrames(this, 120);
        checks["slow_expires"] = !player.Chilled;
        player.GlobalPosition = start;
        player.ResetMotion();
        player.SetHpForSmoke(hp);
        return checks;
    }

    private async Task RunSmokeSteps(SceneTree tree)
    {
        GameRoot? root = GameRoot.Instance;
        if (_player == null || _plane == null || root == null)
        {
            GD.PushError("[MONSTER] monster-smoke 缺少主角 / 平面世界 / GameRoot");
            tree.Quit(1);
            return;
        }
        root.SpiritGroup.SetMeleeEnabled(false);   // 冒烟期间关闭随从攻击：接触 / 死亡测试时序不受随从补刀干扰
        root.DismissLevelOffersForSmoke = true;   // 本冒烟会杀怪：升级三选一不弹（升级弹窗走 --level-smoke）

        // 1) 池就绪：预实例化数量与空场起步
        bool poolOk = PoolSize == GameDefs.MonsterPoolSize && _active.Count == 0;
        int soulsSnapshot = SaveGame.Data.Souls;   // 拾取测试会加魂，结束前还原不污染存档

        var variants = await CheckVariants(_player);

        // 2) 生成：玩家出生点在篝火净空圈内（半径 PlaneClearRadius 内无障碍），
        //    下面所有 4 格内的落点都在净空圈内 —— 怪到玩家是直线，不会被障碍绕行干扰时序。
        Vector2 spawnPos = _player.GlobalPosition + new Vector2(4f, 0f);
        Monster? first = SpawnAt(spawnPos);
        bool spawnOk = first != null && first.Active && _active.Count == 1;

        // 3) 追踪（横向）：玩家原地不动，怪物应在 1 秒内明显逼近（且尚未贴身，与伤害测试解耦）
        float dx0 = Mathf.Abs(_player.GlobalPosition.X - first!.GlobalPosition.X);
        await SmokeFlags.WaitPhysicsFrames(this, 60);
        float dx1 = Mathf.Abs(_player.GlobalPosition.X - first.GlobalPosition.X);
        bool chaseOk = dx1 < dx0 - 1.0f;

        // 4) 池复用：回收 first 再生成，应拿到同一实例（不新建节点）
        Release(first);
        bool releasedOk = _active.Count == 0 && !first.Active;
        Monster? reused = SpawnAt(spawnPos);
        bool reuseOk = reused == first && _active.Count == 1;

        // 4b) 纵向追踪（平面版新增）：怪在玩家正上方 4 格，应沿 Y 轴逼近——证明追击是二维的
        reused!.GlobalPosition = _player.GlobalPosition + new Vector2(0f, -4f);
        float dy0 = Mathf.Abs(_player.GlobalPosition.Y - reused.GlobalPosition.Y);
        await SmokeFlags.WaitPhysicsFrames(this, 60);
        float dy1 = Mathf.Abs(_player.GlobalPosition.Y - reused.GlobalPosition.Y);
        bool chase2dOk = dy1 < dy0 - 1.0f;

        // 5) 接触伤害 + 无敌帧（确定性布局）：玩家传送回出生点（GND-001 保证 row 0 地面连续），
        //    怪物放到 3 格外 → 自己走向玩家 → 接触扣血。
        //    用「轮询血量变化」测量，天然对齐无敌窗口相位，不依赖固定帧数采样。
        _player.GlobalPosition = GameDefs.PlayerSpawnPos;
        _player.ResetMotion();
        reused.GlobalPosition = _player.GlobalPosition + new Vector2(-3.0f, 0f);
        int hp0 = _player.Hp;
        await SmokeFlags.WaitPhysicsFrames(this, 30);   // 怪物开始走近
        int wait1 = 0;   // 等第一次扣血（走近 + 贴身），超时 2 秒
        while (_player.Hp == hp0 && wait1 < 120) { await SmokeFlags.WaitPhysicsFrames(this, 1); wait1++; }
        bool contactOk = _player.Hp == hp0 - GameDefs.MonsterContactDamage && wait1 < 120;
        int hpAfterFirst = _player.Hp;   // 第二次扣血必须等无敌窗口（1.0s ≈ 60 帧）过去才发生
        int wait2 = 0;
        while (_player.Hp == hpAfterFirst && wait2 < 150) { await SmokeFlags.WaitPhysicsFrames(this, 1); wait2++; }
        bool invulnOk = _player.Hp == hpAfterFirst - GameDefs.MonsterContactDamage
                        && wait2 >= (int)(GameDefs.MasterInvulnTime * 60) - 15;

        // 5b) 怪物血量 / 死亡 / 魂魄掉落（直接调 TakeDamage，随从攻击已关闭不受干扰）
        int mHp0 = reused!.Hp;
        reused.TakeDamage(1);
        bool hpDamageOk = reused.Hp == mHp0 - 1 && !reused.Dead;
        reused.TakeDamage(reused.Hp);   // 一击打空血 → 死亡链路（掉魂魄 + 淡出回池）
        bool dieOk = reused.Dead && !_active.Contains(reused);
        await SmokeFlags.WaitPhysicsFrames(this, 25);   // 淡出 0.25s + 回池定时器
        bool dieReleaseOk = !reused.Active && reused.GlobalPosition.X <= -100f && !reused.Visible;
        bool soulDropOk = _souls?.SpawnedCount >= 1;   // 累计口径：顺路被玩家捡走不影响

        // 5c) 随从近战：塞满临时队伍（5 只环绕，最内环距玩家 0.75 格）→ 靶子怪放在本命脚下
        //     ——靶子怪贴到玩家身边后必进多只随从的射程被围殴秒杀（单本命站 1.55 环够不着，
        //     曾导致靶子怪反把玩家磨死）。轮询血量直至死亡，证明攻击组件真的在出手。
        root.SpiritGroup.SetMeleeEnabled(true);
        _player.SetHpForSmoke(GameDefs.MasterMaxHp);
        root.Companions.TryApply("A", out _);
        root.Companions.TryApply("B", out _);
        root.Companions.TryApply("C", out _);
        root.Companions.TryApply("D", out _);
        root.RefreshCompanions();
        SpiritPet? pet = root.SpiritGroup.Primary;
        Monster? target = pet != null && IsInstanceValid(pet)
            ? SpawnAt(pet.GlobalPosition + new Vector2(0.6f, -0.3f)) : null;
        bool companionAttackOk = false;
        if (target != null)
        {
            int waitAtk = 0;
            while (!target.Dead && waitAtk < 300) { await SmokeFlags.WaitPhysicsFrames(this, 1); waitAtk++; }
            companionAttackOk = target.Dead && target.Hp == 0;
        }
        root.Companions.SetFate(root.Companions.FateId);
        root.RefreshCompanions();   // 恢复单本命队伍（临时队友本来就是当局数据）
        root.SpiritGroup.SetMeleeEnabled(false);

        // 5d) 追击：靶子怪放在超出攻击范围（1.0）但迎击范围（4.0）内的 2.5 格处——
        //     追击优化前单本命永远够不着（干看），优化后主动贴近输出（血量下降 = 追到位了）。
        root.SpiritGroup.SetMeleeEnabled(true);
        _player.SetHpForSmoke(GameDefs.MasterMaxHp);
        pet = root.SpiritGroup.Primary;
        Monster? distant = pet != null && IsInstanceValid(pet)
            ? SpawnAt(pet.GlobalPosition + new Vector2(2.5f, -0.5f)) : null;
        bool companionEngageOk = false;
        if (distant != null)
        {
            int waitEngage = 0;
            while (!distant.Dead && distant.Hp == GameDefs.MonsterHp && waitEngage < 240)
            { await SmokeFlags.WaitPhysicsFrames(this, 1); waitEngage++; }
            companionEngageOk = distant.Hp < GameDefs.MonsterHp;   // 至少挨一刀 = 追到位并出手
        }
        root.SpiritGroup.SetMeleeEnabled(false);
        Vector2 lastSoulPos = target?.GlobalPosition ?? Vector2.Zero;   // 死亡点 = 魂魄落点
        await SmokeFlags.WaitPhysicsFrames(this, 25);   // 淡出 + 回池 + 第二枚魂魄落地

        // 6) 场上上限：刷满 MonsterMaxActive 后再刷应被拒绝（激活数不再增长）
        Release(reused);
        for (int i = 0; i < GameDefs.MonsterMaxActive + 2; i++)
            SpawnAt(RingSpot(_player.GlobalPosition, Mathf.Tau * i / (GameDefs.MonsterMaxActive + 2)));
        bool capOk = _active.Count == GameDefs.MonsterMaxActive;

        // 8) 魂魄拾取：先在远离玩家 12 格处直接打死一只怪（随从攻击已关闭，魂魄没人顺路捡走，
        //    5c 的魂魄可能在玩家脚边出生即被捡，故拾取测试用专用怪保证确定性）→ 玩家传送到魂魄上
        //    → Area2D 感应 → SaveGame 加魂（轮询，超时 2 秒）
        Release(_active[0]);   // 上一步刷满了场上上限，先回收一只腾名额（farMonster 非空才有意义）
        Monster? farMonster = SpawnAt(RingSpot(_player.GlobalPosition, Mathf.Pi));   // 左侧圆环上，避开障碍
        bool soulPickupOk = false;
        if (farMonster != null)
        {
            Vector2 soulPos = farMonster.GlobalPosition;
            farMonster.TakeDamage(farMonster.Hp);   // 直接打死（死亡链路：掉魂魄 + 淡出回池）
            await SmokeFlags.WaitPhysicsFrames(this, 25);
            int soulsNow = SaveGame.Data.Souls;
            _player.GlobalPosition = soulPos + new Vector2(0f, 0f);
            _player.ResetMotion();
            int waitPick = 0;
            while (SaveGame.Data.Souls == soulsNow && waitPick < 120) { await SmokeFlags.WaitPhysicsFrames(this, 1); waitPick++; }
            soulPickupOk = SaveGame.Data.Souls == soulsNow + GameDefs.SoulPickupValue && waitPick < 120;
        }

        // 9) 死亡回开始页：血量打到 1 → 场上任何一只怪贴身接触 → Died 信号 → GameRoot 置
        //    PlayerDiedSeen（同步信号；定格 0.8 秒后才切场景，冒烟在检测到死亡后立即退出）
        _player.SetHpForSmoke(1);
        SpawnAt(_player.GlobalPosition + new Vector2(0.5f, 0f));
        int wait3 = 0;
        while (!_player.Dead && wait3 < 150) { await SmokeFlags.WaitPhysicsFrames(this, 1); wait3++; }
        bool deathOk = root.PlayerDiedSeen && _player.Dead;

        var assertions = new Dictionary<string, bool>(variants)
        {
            ["monster_pool_ok"] = poolOk,
            ["monster_spawn_ok"] = spawnOk,
            ["monster_chase_ok"] = chaseOk,
            ["monster_chase_2d_ok"] = chase2dOk,
            ["monster_pool_reuse_ok"] = releasedOk && reuseOk,
            ["monster_contact_damage_ok"] = contactOk,
            ["monster_invuln_ok"] = invulnOk,
            ["monster_cap_ok"] = capOk,
            ["monster_death_ok"] = deathOk,
            ["monster_hp_damage_ok"] = hpDamageOk,
            ["monster_die_release_ok"] = dieOk && dieReleaseOk,
            ["soul_drop_ok"] = soulDropOk,
            ["companion_attack_ok"] = companionAttackOk,
            ["soul_pickup_ok"] = soulPickupOk,
            ["companion_engage_ok"] = companionEngageOk,
        };
        bool ok = assertions.Values.All(v => v);
        SaveGame.SetSoulsForSmoke(soulsSnapshot);   // 还原玩家存档魂魄（拾取测试的净零证明见报告）

        var report = new Dictionary<string, object>
        {
            ["project"] = "山海幻灵",
            ["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
            ["scene"] = "MonsterField",
            ["result"] = ok ? "PASS" : "FAIL",
            ["pool_size"] = PoolSize,
            ["active_after_cap"] = _active.Count,
            ["hp_after_contact"] = _player.Hp,
            ["chase_dx_before"] = (float)Math.Round(dx0, 2),
            ["chase_dx_after"] = (float)Math.Round(dx1, 2),
            ["chase_dy_before"] = (float)Math.Round(dy0, 2),
            ["chase_dy_after"] = (float)Math.Round(dy1, 2),
            ["player_died_seen"] = root.PlayerDiedSeen,
            ["souls_on_ground"] = _souls?.ActiveCount ?? -1,
            ["souls_spawned"] = _souls?.SpawnedCount ?? -1,
            ["souls_snapshot_restored"] = SaveGame.Data.Souls == soulsSnapshot,
            ["assertions"] = assertions,
        };

        GD.Print("MONSTER_SMOKE_JSON_BEGIN");
        GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
        GD.Print("MONSTER_SMOKE_JSON_END");
        GD.Print($"[MONSTER] smoke result={(ok ? "PASS" : "FAIL")}");
        tree.Quit(ok ? 0 : 1);
    }
}
