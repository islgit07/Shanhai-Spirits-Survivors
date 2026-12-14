using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-002 地图内容冒烟（v0.0011）：`--map-smoke` 无头验证 PlaneField 铺出来的全部内容——
/// 预算、通行性（空隙 / 净空）、种子稳定，以及四种效果区、宝箱、枯木的实际作用。
/// 测移速一律用「每帧把对象按回效果区中心 + 读 Velocity」：不依赖它走了多远、会不会走出区域。
/// 主体 try/catch：任何一步炸掉都带 FAIL 退出，绝不挂死无头进程。
/// </summary>
public partial class PlaneField
{
    private async void RunMapSmoke()
    {
        var tree = GetTree();
        try
        {
            await RunMapSmokeSteps(tree);
        }
        catch (Exception e)
        {
            GD.PushError($"[MAP] smoke aborted: {e.Message}");
            tree.Quit(1);
        }
    }

    private async Task RunMapSmokeSteps(SceneTree tree)
    {
        GameRoot? root = GameRoot.Instance;
        Master? player = root?.Player;
        MonsterField? monsters = root?.MonsterField;
        if (root == null || player == null || !IsInstanceValid(player) || monsters == null)
        {
            GD.PushError("[MAP] map-smoke 缺少主角 / 怪物池 / GameRoot");
            tree.Quit(1);
            return;
        }
        root.SpiritGroup.SetMeleeEnabled(false);   // 关随从攻击：荆棘 / 枯木测试不受随从补刀干扰
        root.DismissLevelOffersForSmoke = true;   // 荆棘会扎死怪：升级三选一不弹（升级弹窗走 --level-smoke）
        int soulsSnapshot = SaveGame.Data.Souls;
        ForceChestRewardForSmoke(MapChest.ChestReward.Souls);   // FEEL-001: chests are random now; this smoke asserts the souls one

        // 1) 预算：每种内容的数量都在 GameDefs 的上下限内
        int rocks = CountOf(ObstacleKind.Rock), ponds = CountOf(ObstacleKind.Pond), woods = CountOf(ObstacleKind.Deadwood);
        int mud = ZoneCount(ZoneKind.Mud), springs = ZoneCount(ZoneKind.Spring);
        int thorns = ZoneCount(ZoneKind.Thorns), winds = ZoneCount(ZoneKind.Wind);
        bool budgetOk = FormationCount >= GameDefs.FormationCountMin && FormationCount <= GameDefs.FormationCountMax
                        && mud >= GameDefs.ZoneMudCountMin && mud <= GameDefs.ZoneMudCountMax
                        && springs == GameDefs.ZoneSpringCount
                        && thorns >= GameDefs.ZoneThornsCountMin && thorns <= GameDefs.ZoneThornsCountMax
                        && winds >= GameDefs.ZoneWindCountMin && winds <= GameDefs.ZoneWindCountMax
                        && ChestTotal >= GameDefs.ChestCountMin && ChestTotal <= GameDefs.ChestCountMax
                        && woods >= GameDefs.DeadwoodCountMin && woods <= GameDefs.DeadwoodCountMax
                        && HasAllFormationKinds;   // 四种形态各至少一个（含水塘：大块过不去的区域）

        // 2) 通行性：挡路物两两留空隙（同形态 ≥ FormationStoneGap，其余 ≥ PlaneObstacleSpacing）、都不在篝火净空圈；
        //    效果区不压挡路物；宝箱不在效果区里
        float minGap = MinGapMargin();
        bool zonesClear = true;
        for (int i = 0; i < ZoneTotal; i++)
        {
            if (!IsZoneClear(_zones[i])) zonesClear = false;
            MapZone zone = _zones[i];
            (Vector2 a, Vector2 b) = ZoneAxis(zone.GlobalPosition, zone.Length,
                zone.WindDir == Vector2.Zero ? 0f : zone.WindDir.Angle());
            if (Mathf.Min(a.Length(), b.Length()) - zone.Radius < GameDefs.PlaneClearRadius - 0.01f) zonesClear = false;
        }
        bool chestsOk = true;
        for (int i = 0; i < ChestTotal; i++)
            if (ChestAt(i) == null || IsInAnyZone(ChestAt(i)!.GlobalPosition)) chestsOk = false;
        bool passableOk = minGap >= 0f && zonesClear && chestsOk;

        // 3) 种子稳定：同一种子再铺一次，挡路物 / 效果区 / 宝箱逐个一致
        var layout = new List<string>();
        for (int i = 0; i < ObstacleCount; i++)
            layout.Add($"{ObstacleKindOf(i)}|{ObstaclePos(i)}|{ObstacleRadius(i):F3}|{ObstacleFormation(i)}");
        for (int i = 0; i < ZoneTotal; i++)
            layout.Add($"{_zoneKinds[i]}|{_zones[i].GlobalPosition}|{_zones[i].Radius:F3}|{_zones[i].Length:F3}|{_zones[i].WindDir}");
        for (int i = 0; i < ChestTotal; i++) layout.Add($"chest|{ChestAt(i)!.GlobalPosition}");
        Build(Seed);
        var again = new List<string>();
        for (int i = 0; i < ObstacleCount; i++)
            again.Add($"{ObstacleKindOf(i)}|{ObstaclePos(i)}|{ObstacleRadius(i):F3}|{ObstacleFormation(i)}");
        for (int i = 0; i < ZoneTotal; i++)
            again.Add($"{_zoneKinds[i]}|{_zones[i].GlobalPosition}|{_zones[i].Radius:F3}|{_zones[i].Length:F3}|{_zones[i].WindDir}");
        for (int i = 0; i < ChestTotal; i++) again.Add($"chest|{ChestAt(i)!.GlobalPosition}");
        bool seedStableOk = layout.SequenceEqual(again);

        // 4) 泥地：主角在泥地里移速 = 8 × 0.7；怪 = 2.2 × 0.7（每帧按回泥地中心，读 Velocity）
        MapZone? mudZone = FirstZone(ZoneKind.Mud);
        float playerSpeedNormal = 0f, playerSpeedMud = 0f, monsterSpeedMud = 0f;
        bool playerMudOk = false, monsterMudOk = false;
        player.GlobalPosition = GameDefs.PlayerSpawnPos;   // 净空圈内：没有任何效果区
        player.ResetMotion();
        Input.ActionPress("move_right");
        for (int i = 0; i < 30; i++) await SmokeFlags.WaitPhysicsFrames(this, 1);
        playerSpeedNormal = player.Velocity.Length();
        Input.ActionRelease("move_right");
        if (mudZone != null)
        {
            Input.ActionPress("move_right");
            for (int i = 0; i < 30; i++)
            {
                player.GlobalPosition = mudZone.GlobalPosition;   // 按回泥地中心，不许走出去
                await SmokeFlags.WaitPhysicsFrames(this, 1);
            }
            playerSpeedMud = player.Velocity.Length();
            Input.ActionRelease("move_right");
            playerMudOk = player.InMud && playerSpeedMud < playerSpeedNormal * 0.8f;

            Monster? inMud = monsters.SpawnAt(mudZone.GlobalPosition);
            player.GlobalPosition = mudZone.GlobalPosition + new Vector2(6f, 0f);
            player.ResetMotion();
            for (int i = 0; i < 30 && inMud != null; i++)
            {
                inMud.GlobalPosition = mudZone.GlobalPosition;
                await SmokeFlags.WaitPhysicsFrames(this, 1);
            }
            monsterSpeedMud = inMud?.Velocity.Length() ?? -1f;
            monsterMudOk = inMud != null && inMud.InMud
                           && Mathf.Abs(monsterSpeedMud - GameDefs.MonsterMoveSpeed * GameDefs.MudSpeedMul) < 0.15f;
        }

        // 5) 血盘（灵泉）：扣到 3 血后站进去持续吸收 → 满血后血盘消失（一次性）。
        //    还要验证「离开会快速倒退、再回来从头吸」。
        monsters.ReleaseAll();
        MapZone? spring = FirstZone(ZoneKind.Spring);
        bool springOk = false;
        int springWait = 0;
        if (spring != null)
        {
            player.SetHpForSmoke(3);
            player.GlobalPosition = spring.GlobalPosition;
            player.ResetMotion();
            // 先站一小会儿（未吸满），看进度确实在涨。
            await SmokeFlags.WaitPhysicsFrames(this, 45);
            float partialProgress = spring.AbsorbProgress;
            // 离开：进度应快速倒退。
            player.GlobalPosition = GameDefs.PlayerSpawnPos;
            player.ResetMotion();
            await SmokeFlags.WaitPhysicsFrames(this, 30);
            float afterLeave = spring.AbsorbProgress;
            bool revertOk = partialProgress > 0f && afterLeave < partialProgress;
            // 再站到吸满：血盘回满血并消失。
            player.SetHpForSmoke(3);
            player.GlobalPosition = spring.GlobalPosition;
            player.ResetMotion();
            while (player.Hp < GameDefs.MasterMaxHp && springWait < 300 && spring.IsActive)
            {
                player.GlobalPosition = spring.GlobalPosition;
                await SmokeFlags.WaitPhysicsFrames(this, 1);
                springWait++;
            }
            springOk = player.Hp == GameDefs.MasterMaxHp && !spring.IsActive && revertOk;
        }

        // 6) 荆棘：主角进去扣血；怪进去也扣血
        MapZone? thorn = FirstZone(ZoneKind.Thorns);
        bool thornPlayerOk = false, thornMonsterOk = false;
        if (thorn != null)
        {
            player.SetHpForSmoke(GameDefs.MasterMaxHp);
            player.GlobalPosition = thorn.GlobalPosition;
            player.ResetMotion();
            int wait = 0;
            while (player.Hp == GameDefs.MasterMaxHp && wait < 30) { await SmokeFlags.WaitPhysicsFrames(this, 1); wait++; }
            thornPlayerOk = player.Hp == GameDefs.MasterMaxHp - GameDefs.ThornsDamage;
            player.GlobalPosition = GameDefs.PlayerSpawnPos;
            player.ResetMotion();
            player.SetHpForSmoke(GameDefs.MasterMaxHp);
            Monster? pricked = monsters.SpawnAt(thorn.GlobalPosition);
            wait = 0;
            while (pricked != null && pricked.Hp == GameDefs.MonsterHp && wait < 30)
            { await SmokeFlags.WaitPhysicsFrames(this, 1); wait++; }
            thornMonsterOk = pricked != null && pricked.Hp < GameDefs.MonsterHp;
        }

        // 7) 疾风带：顺风更快、逆风更慢、站着不漂（每帧按回带子中心）
        MapZone? wind = FirstZone(ZoneKind.Wind);
        float withWind = 0f, againstWind = 0f, idleDrift = 0f;
        bool windOk = false;
        if (wind != null)
        {
            Vector2 dir = wind.WindDir;
            void Hold(bool with)
            {
                Input.ActionRelease("move_left"); Input.ActionRelease("move_right");
                Input.ActionRelease("move_up"); Input.ActionRelease("move_down");
                float x = with ? dir.X : -dir.X, y = with ? dir.Y : -dir.Y;
                if (x > 0.3f) Input.ActionPress("move_right"); else if (x < -0.3f) Input.ActionPress("move_left");
                if (y > 0.3f) Input.ActionPress("move_down"); else if (y < -0.3f) Input.ActionPress("move_up");
            }
            for (int i = 0; i < 30; i++)
            {
                player.GlobalPosition = wind.GlobalPosition;
                await SmokeFlags.WaitPhysicsFrames(this, 1);
            }
            idleDrift = player.Velocity.Length();
            Hold(true);
            for (int i = 0; i < 30; i++)
            {
                player.GlobalPosition = wind.GlobalPosition;
                await SmokeFlags.WaitPhysicsFrames(this, 1);
            }
            withWind = player.Velocity.Length();
            Hold(false);
            for (int i = 0; i < 30; i++)
            {
                player.GlobalPosition = wind.GlobalPosition;
                await SmokeFlags.WaitPhysicsFrames(this, 1);
            }
            againstWind = player.Velocity.Length();
            Hold(true);
            Input.ActionRelease("move_left"); Input.ActionRelease("move_right");
            Input.ActionRelease("move_up"); Input.ActionRelease("move_down");
            windOk = idleDrift < 0.05f && withWind > playerSpeedNormal * 1.05f && againstWind < playerSpeedNormal * 0.8f;
        }

        // 8) 宝箱：走过去 +ChestSouls 魂魄，宝箱消失
        MapChest? chest = ChestAt(0);
        bool chestOk = false;
        int soulsBefore = SaveGame.Data.Souls;
        if (chest != null)
        {
            player.GlobalPosition = chest.GlobalPosition;
            player.ResetMotion();
            int wait = 0;
            while (SaveGame.Data.Souls == soulsBefore && wait < 30) { await SmokeFlags.WaitPhysicsFrames(this, 1); wait++; }
            await SmokeFlags.WaitPhysicsFrames(this, 25);   // 开箱反馈播完 → 回池
            chestOk = SaveGame.Data.Souls == soulsBefore + GameDefs.ChestSouls && !chest.IsActive;
        }

        // 9) 枯木：怪朝站在枯木另一侧的玩家走过来 → 撞碎 → 不再挡路
        int wood = -1;
        for (int i = 0; i < ObstacleCount && wood < 0; i++)
            if (IsObstacleAlive(i) && ObstacleKindOf(i) == ObstacleKind.Deadwood) wood = i;
        bool deadwoodOk = false;
        if (wood >= 0)
        {
            Vector2 woodPos = ObstaclePos(wood);
            Vector2 dir = Vector2.Left;
            Monster? breaker = monsters.SpawnAt(woodPos + dir * 2.2f);
            player.SetHpForSmoke(GameDefs.MasterMaxHp);
            player.GlobalPosition = woodPos - dir * 4f;
            player.ResetMotion();
            int wait = 0;
            while (IsObstacleAlive(wood) && wait < 180) { await SmokeFlags.WaitPhysicsFrames(this, 1); wait++; }
            await SmokeFlags.WaitPhysicsFrames(this, 3);   // 碰撞取消是延迟到帧末生效的
            deadwoodOk = !IsObstacleAlive(wood) && IsFree(woodPos, 0.2f) && BrokenDeadwood >= 1;
        }

        // 10) 魂魄避刺：落在荆棘里的落点会被挪到荆棘外的安全点。
        bool soulAvoidsThornsOk = true;
        if (thorn != null && monsters.Souls != null)
        {
            Vector2 safe = monsters.Souls.SafeDropPos(thorn.GlobalPosition);
            MapZone? landed = ZoneAt(safe);
            soulAvoidsThornsOk = landed == null || landed.Kind != ZoneKind.Thorns;
        }

        var assertions = new Dictionary<string, bool>
        {
            ["map_budget_ok"] = budgetOk,
            ["map_passable_ok"] = passableOk,
            ["map_seed_stable_ok"] = seedStableOk,
            ["map_mud_slows_ok"] = playerMudOk,
            ["map_mud_slows_monster_ok"] = monsterMudOk,
            ["map_spring_heals_ok"] = springOk,
            ["map_thorns_damage_ok"] = thornPlayerOk && thornMonsterOk,
            ["map_wind_boosts_ok"] = windOk,
            ["map_chest_opens_ok"] = chestOk,
            ["map_deadwood_breaks_ok"] = deadwoodOk,
            ["map_soul_avoids_thorns_ok"] = soulAvoidsThornsOk,
        };
        bool ok = assertions.Values.All(v => v);
        SaveGame.SetSoulsForSmoke(soulsSnapshot);   // 还原存档魂魄（开箱测试的净零证明见报告）

        var report = new Dictionary<string, object>
        {
            ["project"] = "山海幻灵",
            ["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
            ["scene"] = "PlaneField",
            ["result"] = ok ? "PASS" : "FAIL",
            ["seed"] = Seed,
            ["formations"] = FormationCount,
            ["blockers"] = ObstacleCount,
            ["rocks"] = rocks,
            ["ponds"] = ponds,
            ["deadwood"] = woods,
            ["zones"] = $"{mud} mud / {springs} spring / {thorns} thorns / {winds} wind",
            ["chests"] = ChestTotal,
            ["min_gap_margin"] = (float)Math.Round(minGap, 3),        // ≥ 0：所有挡路物都满足空隙规则
            ["player_speed_normal"] = (float)Math.Round(playerSpeedNormal, 2),
            ["player_speed_mud"] = (float)Math.Round(playerSpeedMud, 2),
            ["monster_speed_mud"] = (float)Math.Round(monsterSpeedMud, 2),
            ["spring_wait_frames"] = springWait,
            ["wind_with"] = (float)Math.Round(withWind, 2),
            ["wind_against"] = (float)Math.Round(againstWind, 2),
            ["wind_idle_drift"] = (float)Math.Round(idleDrift, 3),
            ["souls_snapshot_restored"] = SaveGame.Data.Souls == soulsSnapshot,
            ["assertions"] = assertions,
        };
        GD.Print("MAP_SMOKE_JSON_BEGIN");
        GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
        GD.Print("MAP_SMOKE_JSON_END");
        GD.Print($"[MAP] smoke result={(ok ? "PASS" : "FAIL")}");
        tree.Quit(ok ? 0 : 1);
    }

    /// <summary>效果区整片范围内没有挡路物（冒烟断言用；与摆放时的判据同一段代码）。</summary>
    public bool IsZoneClear(MapZone zone) => ZoneClearOfBlockers(
        zone.GlobalPosition, zone.Radius, zone.Length, zone.WindDir == Vector2.Zero ? 0f : zone.WindDir.Angle());
}
