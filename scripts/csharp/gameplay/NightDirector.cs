using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace NIGHT-001 昼夜波次状态机（v0.0008）。
/// 节奏循环（用户设计）：白天安静 → 玩家在篝火旁按 E 点燃（Ignite）→ 黑夜：首波 20 只，此后按波次平方递增
/// （波内每 WaveSpawnInterval 秒一批，先闪预警叉再出现；不断加怪；受 MonsterMaxActive 节流）→ 场上清空后
/// 进入波间长休整（WaveBreatherTime，玩家可趁机去篝火祈祷天亮）→ 下一波 → 20 波全部清完
/// = 胜利（RunWon，不再刷怪）。
/// 祈祷完成（Dawn）→ 天亮：怪物全部消散成魂魄。
/// 波次进度跨夜不清零（v0.0009，用户设计）：天亮时当前波已清完 → 下一夜从下一波继续；
/// 没清完（刷怪中 / 等清场）→ 下一夜重打这一波（整波重刷，不会白送通关）。
/// 所有计时在 _PhysicsProcess 累计（零分配）；刷怪走 MonsterField 对象池。
/// 玩家死亡回开始页 = 自然重置（BeginRun 调 ResetToDay）。
/// </summary>
public partial class NightDirector : Node
{
    /// <summary>昼夜阶段。黑夜细分为刷怪中 / 等清场 / 波间休整；RunWon = 20 波坚持下来。</summary>
    public enum Phase { Day, Spawning, Clearing, Breather, RunWon }

    private MonsterField? _monsters;
    private Master? _player;

    /// <summary>当前阶段。</summary>
    public Phase Current { get; private set; } = Phase.Day;

    /// <summary>当前夜数（点燃一次 +1；0 = 尚未点燃过）。</summary>
    public int Night { get; private set; }

    /// <summary>当前波数（1..NightWaveTotal）；跨夜保留，天亮不清零。</summary>
    public int Wave { get; private set; }

    /// <summary>当前波是否已清完（清完 = 下一夜从 Wave + 1 继续；否则重打 Wave）。</summary>
    private bool _waveCleared;

    /// <summary>本波已刷出的怪数。</summary>
    public int SpawnedInWave { get; private set; }

    /// <summary>夜开始（点燃成功后）。</summary>
    [Signal] public delegate void NightStartedEventHandler(int night);

    /// <summary>一波开始刷怪。</summary>
    [Signal] public delegate void WaveStartedEventHandler(int wave, int total);

    /// <summary>一波全部清空。</summary>
    [Signal] public delegate void WaveClearedEventHandler(int wave);

    /// <summary>祈祷完成天亮（怪物已全部消散成魂魄）。</summary>
    [Signal] public delegate void DawnCameEventHandler();

    /// <summary>第 NightWaveTotal 波清完 = 这一局坚持下来了（GameRoot 负责结算表现与回开始页）。</summary>
    [Signal] public delegate void RunWonEventHandler();

    private float _timer;
    private SoulField? _souls;

    public override void _Ready()
    {
        SetPhysicsProcess(false);
        if (IsNightSmokeRequested()) CallDeferred(new StringName(nameof(RunSmoke)));
    }

    /// <summary>绑定主角、怪物池与魂魄场（GameRoot 在地形建好后调用）。</summary>
    public void Bind(Master player, MonsterField monsters, SoulField souls)
    {
        _player = player;
        _monsters = monsters;
        _souls = souls;
    }

    /// <summary>重置为白天（每局开始 / 死亡重开时调用）。</summary>
    public void ResetToDay()
    {
        Current = Phase.Day;
        Night = 0;
        Wave = 0;
        SpawnedInWave = 0;
        _waveCleared = true;   // 开局等价于「第 0 波已清」→ 首次点燃从第 1 波起
        _timer = 0f;
        SetPhysicsProcess(false);
    }

    /// <summary>
    /// 点燃篝火：白天 → 黑夜，从上次停下的波次继续（非白天调用忽略）。由 Campfire 的点燃请求触发。
    /// 波次进度跨夜不清零：上次天亮前已清完第 k 波 → 第 k+1 波；没清完 → 重打第 k 波。
    /// </summary>
    public void Ignite()
    {
        if (Current != Phase.Day || _monsters == null) return;
        Night++;
        StartNextWave();
        SetPhysicsProcess(true);
        EmitSignal(SignalName.NightStarted, Night);
    }

    /// <summary>祈祷完成 → 天亮：停波次、全场怪物消散成魂魄。非黑夜调用忽略。</summary>
    public void Dawn()
    {
        if (Current == Phase.Day) return;
        Current = Phase.Day;
        _monsters?.DissolveAll();
        // Wave 刻意不清零：消散掉的怪不算清波，_waveCleared 维持天亮前的值
        SetPhysicsProcess(false);
        EmitSignal(SignalName.DawnCame);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_monsters == null || _player == null || !IsInstanceValid(_player)) return;
        float dt = (float)delta;

        switch (Current)
        {
            case Phase.Spawning:
                _timer -= dt;
                if (_timer <= 0f)
                {
                    int slots = GameDefs.MonsterMaxActive - _monsters.Active.Count - _monsters.PendingCount;
                    int waveBatch = GameDefs.WaveBatch(Wave);
                    int batch = Mathf.Min(waveBatch, Mathf.Min(slots, WaveCount - SpawnedInWave));
                    for (int i = 0; i < batch; i++)
                        if (!SpawnOneNearPlayer()) break;
                    _timer = _spawnIntervalForSmoke ?? GameDefs.WaveSpawnInterval(Wave);
                }
                if (SpawnedInWave >= WaveCount && _monsters.Active.Count == 0 && _monsters.PendingCount == 0)
                    Current = Phase.Clearing;
                break;

            case Phase.Clearing:
                // 还在闪的预警叉马上会变成怪，不能算清场
                if (_monsters.Active.Count == 0 && _monsters.PendingCount == 0)
                {
                    EmitSignal(SignalName.WaveCleared, Wave);
                    _waveCleared = true;   // 只有真打空才算清波（天亮消散不算）
                    if (Wave >= GameDefs.NightWaveTotal)
                    {
                        Current = Phase.RunWon;   // 20 波清完 = 胜利，不再刷怪
                        SetPhysicsProcess(false);
                        EmitSignal(SignalName.RunWon);
                    }
                    else
                    {
                        Current = Phase.Breather;   // 波间长休整：玩家可去篝火祈祷天亮
                        _timer = GameDefs.WaveBreatherTime;
                    }
                }
                break;

            case Phase.Breather:
                _timer -= dt;
                if (_timer <= 0f) StartNextWave();
                break;
        }
    }

    /// <summary>开打下一波：上一波已清 → Wave + 1；否则（天亮打断）整波重刷 Wave。</summary>
    private void StartNextWave()
    {
        if (_waveCleared) Wave++;
        _waveCleared = false;
        SpawnedInWave = 0;
        Current = Phase.Spawning;
        _timer = 0f;
        int initial = Mathf.Min(GameDefs.WaveInitialBurst(Wave), WaveCount);
        for (int i = 0; i < initial; i++)
            if (!SpawnOneNearPlayer()) break;
        EmitSignal(SignalName.WaveStarted, Wave, GameDefs.NightWaveTotal);
    }

    /// <summary>本波总量与同屏上限分开，满场后等空位再补。</summary>
    /// <summary>本波计划总量；分批经 WaveSpawnInterval 拉开整波节奏。</summary>
    public int WaveCount => GameDefs.MonstersForWave(Wave);

    private float? _spawnIntervalForSmoke;   // 冒烟用：临时调快刷怪间隔（null = 用 GameDefs）

    public float WaveSpawnIntervalForCurrent => GameDefs.WaveSpawnInterval(Wave);

    private bool SpawnOneNearPlayer()
    {
        if (_player == null || !IsInstanceValid(_player) || _monsters == null) return false;
        // 平面版：玩家周围圆环上随机落点（MonsterField 负责避开障碍与世界边）；
        // FEEL-001：先出预警叉，MonsterSpawnWarnTime 秒后怪才出现
        int index = SpawnedInWave;
        int kind = MonsterField.KindForWave(Wave, index);
        bool ok = _monsters.SpawnWarned(
            _monsters.RingSpot(_player.GlobalPosition, GD.Randf() * Mathf.Tau), kind);
        if (ok) SpawnedInWave++;
        return ok;
    }

    // ---------------------------------------------------------------- 无头冒烟
    private static bool IsNightSmokeRequested() => SmokeFlags.Has("--night-smoke");

    private async void RunSmoke()
    {
        // 玩家死亡 / 场景切换的极端时序：任何一步炸掉都带 FAIL 退出，绝不挂死无头进程
        var tree = GetTree();
        try
        {
            await RunSmokeSteps(tree);
        }
        catch (Exception e)
        {
            GD.PushError($"[NIGHT] smoke aborted: {e.Message}");
            tree.Quit(1);
        }
    }

    private async Task RunSmokeSteps(SceneTree tree)
    {
        GameRoot? root = GameRoot.Instance;
        if (_monsters == null || _player == null || root == null)
        {
            GD.PushError("[NIGHT] night-smoke 缺少主角 / 怪物池 / GameRoot");
            tree.Quit(1);
            return;
        }

        root.DismissLevelOffersForSmoke = true;   // 本冒烟会杀怪：升级三选一不弹（升级弹窗走 --level-smoke）

        // 1) 开局白天：无怪、篝火未点燃
        bool dayStartOk = Current == Phase.Day && Night == 0 && Wave == 0 && _monsters.Active.Count == 0;

        // 2) 点燃：玩家传送篝火旁 + 按 E（输入注入，与 GameRoot 冒烟同模式）
        _player.GlobalPosition = GameDefs.CampfirePos + new Vector2(0.4f, 0.4f);
        _player.ResetMotion();
        await SmokeFlags.WaitPhysicsFrames(this, 5);   // 感应区入场
        Input.ActionPress("interact");
        await SmokeFlags.WaitPhysicsFrames(this, 3);
        Input.ActionRelease("interact");
        // 首波分批生成，每只都有预警。
        bool igniteOk = Night == 1 && Wave == 1 && root.Campfire.Lit;

        // 3) 波 1 刷出（先有首批预警叉，预警时间过后怪才出现），同时确认不是一次吐完
        int wait1 = 0;
        while (_monsters.Active.Count == 0 && wait1 < 120) { await SmokeFlags.WaitPhysicsFrames(this, 1); wait1++; }
        bool wave1SpawnOk = _monsters.Active.Count >= 1 && Wave == 1
                            && SpawnedInWave > 0 && SpawnedInWave < WaveCount;
        bool wave1NotDumped = SpawnedInWave < WaveCount;

        // 4) 清场（直接打空血；随从也可能补刀，ToArray 防遍历中修改）→ 波间休整 → 波 2 自动开始
        //    本波会陆续刷怪（含还在闪预警的）：一直杀到进入休整为止
        int killWait = 0;
        while (Current != Phase.Breather && killWait < 600)
        {
            foreach (Monster m in _monsters.Active.ToArray()) m.TakeDamage(m.Hp);
            await SmokeFlags.WaitPhysicsFrames(this, 1);
            killWait++;
        }
        bool wave1ClearOk = _monsters.Active.Count == 0 && _monsters.PendingCount == 0
                            && Current == Phase.Breather && Wave == 1;
        bool waveCountOk = SpawnedInWave == WaveCount && WaveCount == GameDefs.MonstersForWave(1);
        for (int k = 2; k <= GameDefs.NightWaveTotal; k++)
            waveCountOk &= GameDefs.MonstersForWave(k) == 12 + k * 3 + (3 * k * k) / 4
                           && GameDefs.MonstersForWave(k) > GameDefs.MonstersForWave(k - 1)
                           && GameDefs.WaveSpawnInterval(k) < GameDefs.WaveSpawnInterval(k - 1)
                           && GameDefs.WaveBatch(k) < GameDefs.MonstersForWave(k);
        int wait2 = 0;
        while (Wave < 2 && wait2 < 750) { await SmokeFlags.WaitPhysicsFrames(this, 1); wait2++; }
        bool wave2Ok = Wave == 2 && Current == Phase.Spawning;

        // 5) 清空波 2 → 进入休整窗口（5 秒无刷怪）→ 在窗口内做祈祷测试，全程无怪干扰
        int clearWait = 0;
        while (Current != Phase.Breather && clearWait < 900)
        {
            foreach (Monster m in _monsters.Active.ToArray()) m.TakeDamage(m.Hp);
            await SmokeFlags.WaitPhysicsFrames(this, 1);
            clearWait++;
        }
        bool breatherOk = Current == Phase.Breather && Wave == 2 && _monsters.Active.Count == 0;

        // 祈祷 1 秒时受伤；再过 2.33 秒仍未天亮，验证重置，完整祈祷在休整结束前完成。
        _player.SetHpForSmoke(GameDefs.MasterMaxHp);
        Input.ActionPress("interact");
        await SmokeFlags.WaitPhysicsFrames(this, 60);
        _player.SetHpForSmoke(GameDefs.MasterMaxHp - 1);
        await SmokeFlags.WaitPhysicsFrames(this, 140);
        bool prayerResetOk = Current != Phase.Day;
        int waitDawn = 0;
        while (Current != Phase.Day && waitDawn < 240) { await SmokeFlags.WaitPhysicsFrames(this, 1); waitDawn++; }
        Input.ActionRelease("interact");
        bool dawnOk = Current == Phase.Day;

        // 7) 天亮断言：怪物全消散（魂魄已掉）+ 三选一弹窗自动弹出 + 篝火熄灭
        bool dawnDissolveOk = _monsters.Active.Count == 0 && (_souls?.SpawnedCount ?? -1) >= 3;
        // 天亮：不再自动弹三选一；商人回到摊位（本命/购买走商人对话）。
        bool offerOk = root.CompanionOfferNode != null && !root.CompanionOfferNode.IsOpen
                       && root.MerchantNode != null && root.MerchantNode.Present;

        // 8) 再点燃 = 夜 2，波次不清零：天亮前第 2 波已清完 → 从第 3 波继续
        Input.ActionPress("interact");
        await SmokeFlags.WaitPhysicsFrames(this, 3);
        Input.ActionRelease("interact");
        bool relightOk = Night == 2 && Wave == 3 && root.Campfire.Lit;

        // 9) 胜利：把波数快进到第 20 波并清场（整夜 20 波真打太久）→ RunWon，不再刷怪，
        //    篝火熄灭、不弹三选一；GameRoot 置 PlayerWon 后定格回开始页。
        //    最终波用加速间隔模拟清场。
        SetWaveForSmoke(GameDefs.NightWaveTotal);
        _spawnIntervalForSmoke = 0.1f;
        int winWait = 0;
        while (Current != Phase.RunWon && winWait < 1200)
        {
            foreach (Monster m in _monsters.Active.ToArray()) m.TakeDamage(m.Hp);
            await SmokeFlags.WaitPhysicsFrames(this, 1);
            winWait++;
        }
        _spawnIntervalForSmoke = null;
        bool victoryOk = Current == Phase.RunWon && Wave == GameDefs.NightWaveTotal
            && _monsters.Active.Count == 0 && _monsters.PendingCount == 0 && root.PlayerWon
            && !root.Campfire.Lit && !(root.CompanionOfferNode?.IsOpen ?? false);

        var assertions = new Dictionary<string, bool>
        {
            ["night_day_start"] = dayStartOk,
            ["night_ignite_ok"] = igniteOk,
            ["night_wave1_spawn_ok"] = wave1SpawnOk,
            ["night_wave1_clear_ok"] = wave1ClearOk,
            ["night_wave_count_ok"] = waveCountOk,
            ["night_wave_spread_ok"] = WaveCount > GameDefs.WaveBatch(Wave) && GameDefs.WaveSpawnSpread(Wave) > 0f,
            ["night_wave1_not_dumped"] = wave1NotDumped,
            ["night_wave2_ok"] = wave2Ok,
            ["night_breather_ok"] = breatherOk,
            ["night_prayer_reset_ok"] = prayerResetOk,
            ["night_dawn_ok"] = dawnOk,
            ["night_dawn_dissolve_ok"] = dawnDissolveOk,
            ["night_offer_ok"] = offerOk,
            ["night_relight_ok"] = relightOk,
            ["night_victory_ok"] = victoryOk,
        };
        bool ok = assertions.Values.All(v => v);
        var report = new Dictionary<string, object>
        {
            ["project"] = "山海幻灵",
            ["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
            ["scene"] = "NightDirector",
            ["result"] = ok ? "PASS" : "FAIL",
            ["night"] = Night,
            ["wave"] = Wave,
            ["souls_spawned"] = _souls?.SpawnedCount ?? -1,
            ["merchant_returned"] = offerOk,
            ["assertions"] = assertions,
        };
        GD.Print("NIGHT_SMOKE_JSON_BEGIN");
        GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
        GD.Print("NIGHT_SMOKE_JSON_END");
        GD.Print($"[NIGHT] smoke result={(ok ? "PASS" : "FAIL")}");
        tree.Quit(ok ? 0 : 1);
    }

    /// <summary>
    /// 快进到指定波起点，不跳过任何出怪名额。
    /// </summary>
    public void SetWaveForSmoke(int wave)
    {
        _monsters?.ReleaseAll();
        Wave = wave;
        Current = Phase.Spawning;
        _timer = 0;
        SpawnedInWave = 0;
    }

    /// <summary>SoulField 引用（冒烟核对魂魄掉落用；GameRoot.Bind 时注入）。</summary>
    public SoulField? Souls => _souls;
}
