using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// GameRoot 的 --smoke 无头冒烟 partial 部分（v0.001 俯视平面版）：固定种子、输入注入时序、
/// 传送辅助与 JSON 断言报告。本文件与 GameRoot.cs 是同一个类（partial），私有成员互通；
/// GameRoot.cs 只保留自举 + 相机 + 场景装配。
/// 注入必须发生在物理帧内（见 _PhysicsProcess 头部注释）；断言只增不减，报告键变更需同步 tools/check_project.py。
/// </summary>
public partial class GameRoot
{
    // ---------------------------------------------------------------- 冒烟状态
    private float _smokeTimer;
    private Vector2 _smokeStartPos;
    private Vector2 _posAfterRight, _posAfterUp, _posAfterDiag;   // 各移动阶段的终点
    private bool _obstacleSet;            // 已传送到障碍旁并注入朝障碍方向
    private int _obstacleIndex;
    private Vector2 _obstacleStart, _obstacleDir, _obstacleCenter;
    private float _obstacleTravel = -1f, _obstacleGap = -1f;
    private bool _clampSet;
    private float _clampEndX = -1f;

    /// <summary>把主角传送到 pos 并清空速度（传送后不带旧速度）。</summary>
    private void SmokeTeleport(Vector2 pos)
    {
        Player!.GlobalPosition = pos;
        Player.ResetMotion();
    }

    // ---------------------------------------------------------------- 无头冒烟
    // 注入项只在 --smoke 生效：固定种子 + 模拟输入（右 → 上 → 左上斜走 → 朝挡路物走 → 朝世界边走）。
    // 三段移动测试全程留在篝火净空圈内（半径 5，圈里没有任何挡路物和效果区），测的是纯移速。
    private void BeginSmoke()
    {
        _smokeStartPos = Player != null && IsInstanceValid(Player)
            ? Player.GlobalPosition : Vector2.Zero;
        Input.ActionPress("move_right");
        GD.Print("[SMOKE] start: move_right 注入");
    }

    // 注入必须发生在物理帧内（而非渲染帧）：ActionPress 记录的 JustPressed 物理帧号
    // 需与读取方（Master._PhysicsProcess）同帧；本节点先于子节点执行 → 同帧注入同帧生效。
    public override void _PhysicsProcess(double delta)
    {
        TickFate(delta);   // FATE-001：本命技能计时（非冒烟也要跑）
        if (!SmokeMode) return;
        _smokeTimer += (float)delta;
        bool hasPlayer = Player != null && IsInstanceValid(Player);

        // 0~0.5s：向右走（0,1.5 → 约 3.5,1.5）
        if (_smokeTimer > 0.5f && _posAfterRight == Vector2.Zero && hasPlayer)
        {
            _posAfterRight = Player!.GlobalPosition;
            Input.ActionRelease("move_right");
            Input.ActionPress("move_up");
            GD.Print("[SMOKE] move_up 注入");
        }
        // 0.5~1.0s：向上走（→ 约 3.5,-1.9）
        if (_smokeTimer > 1.0f && _posAfterUp == Vector2.Zero && hasPlayer)
        {
            _posAfterUp = Player!.GlobalPosition;
            Input.ActionRelease("move_up");
            Input.ActionPress("move_left");
            Input.ActionPress("move_up");
            GD.Print("[SMOKE] 左上斜走注入");
        }
        // 1.0~1.5s：左上斜走（→ 约 0.6,-5.0... 仍在圈内；验证斜向速度归一化：位移与单轴同量级，不是 √2 倍）
        if (_smokeTimer > 1.5f && _posAfterDiag == Vector2.Zero && hasPlayer)
        {
            _posAfterDiag = Player!.GlobalPosition;
            Input.ActionRelease("move_left");
            Input.ActionRelease("move_up");
        }
        // 2.1s：传送到第一个障碍旁，朝障碍方向走（起点离障碍圆边 1.2 格，走 0.9s 本应冲出 7 格）
        if (_smokeTimer > 2.1f && !_obstacleSet && hasPlayer)
        {
            _obstacleSet = true;
            // 从第一个挡路物起找一个四面至少有一面站得下、且不在效果区里的（效果区会改变移速）
            if (_plane.TryObstacleApproach(0, out _obstacleIndex, out _obstacleStart, out _obstacleDir))
            {
                _obstacleCenter = _plane.ObstaclePos(_obstacleIndex);
                SmokeTeleport(_obstacleStart);
                if (_obstacleDir.X > 0f) Input.ActionPress("move_right");
                else if (_obstacleDir.X < 0f) Input.ActionPress("move_left");
                else if (_obstacleDir.Y < 0f) Input.ActionPress("move_up");
                else Input.ActionPress("move_down");
                GD.Print($"[SMOKE] 障碍阻挡验证：朝 {_obstacleDir} 注入");
            }
            else GD.Print("[SMOKE] 障碍阻挡验证跳过（没找到合适的接近起点）");
        }
        if (_smokeTimer > 3.0f && _obstacleTravel < 0f && _obstacleSet && hasPlayer)
        {
            if (_obstacleDir.X > 0f) Input.ActionRelease("move_right");
            else if (_obstacleDir.X < 0f) Input.ActionRelease("move_left");
            else if (_obstacleDir.Y < 0f) Input.ActionRelease("move_up");
            else Input.ActionRelease("move_down");
            Vector2 moved = Player!.GlobalPosition - _obstacleStart;
            _obstacleTravel = moved.Dot(_obstacleDir);   // 朝障碍方向实际走过的距离
            if (_obstacleDir != Vector2.Zero) _obstacleGap = Player.GlobalPosition.DistanceTo(_obstacleCenter);
        }
        // 3.2s：传送到世界右边界附近，继续向右走 0.8s（应被夹在世界内）。
        //        沿途可能正好有水塘 / 效果区：逐行试，挑一条从起点到边界全程畅通的行。
        if (_smokeTimer > 3.2f && !_clampSet && hasPlayer)
        {
            _clampSet = true;
            float clampX = GameDefs.WorldHalfSize - 1.0f;
            float clampY = 0f;
            foreach (float y in new[] { 0f, 10f, -10f, 20f, -20f, 5f, -5f, 15f, -15f })
            {
                if (_plane.IsFree(new Vector2(clampX, y), 0.6f) && _plane.IsFree(new Vector2(clampX + 0.7f, y), 0.6f)
                    && !_plane.IsInAnyZone(new Vector2(clampX, y)) && !_plane.IsInAnyZone(new Vector2(clampX + 0.6f, y)))
                {
                    clampY = y;
                    break;
                }
            }
            SmokeTeleport(new Vector2(clampX, clampY));
            Input.ActionPress("move_right");
            GD.Print("[SMOKE] 世界边界验证：move_right 注入");
        }
        if (_smokeTimer > 4.0f && _clampEndX < 0f && _clampSet && hasPlayer)
        {
            Input.ActionRelease("move_right");
            _clampEndX = Player!.GlobalPosition.X;
        }

        // 4.4s 收尾：边界段走完再留 0.4s 给随从归位
        if (_smokeTimer > 4.4f) FinishSmoke();
    }

    private void FinishSmoke()
    {
        bool hasPlayer = Player != null && IsInstanceValid(Player);
        Vector2 now = hasPlayer ? Player!.GlobalPosition : Vector2.Zero;

        // 种子稳定：同一种子再铺一次，障碍位置逐个一致
        var layout = new List<Vector2>();
        for (int i = 0; i < _plane.ObstacleCount; i++) layout.Add(_plane.ObstaclePos(i));
        int countBefore = _plane.ObstacleCount;
        _plane.Build(_currentSeed);
        bool seedStable = _plane.ObstacleCount == countBefore
                          && layout.Select((pos, i) => pos == _plane.ObstaclePos(i)).All(same => same);

        // 移动口径（每段 0.5s × 8 格/秒 ≈ 3.5 格，扣除起步加速）
        Vector2 dRight = _posAfterRight - _smokeStartPos;
        Vector2 dUp = _posAfterUp - _posAfterRight;
        Vector2 dDiag = _posAfterDiag - _posAfterUp;
        float singleAxis = Mathf.Min(Mathf.Abs(dRight.X), Mathf.Abs(dUp.Y));   // 同时长单轴位移基准
        float diagLen = new Vector2(dDiag.X, dDiag.Y).Length();

        var assertions = new Dictionary<string, bool>
        {
            // PLANE-001 平面世界
            // 与 --map-smoke 同一判据：两两空隙满足规则、都不在篝火净空圈
            ["plane_obstacles_ok"] = _plane.ObstacleCount > 0 && _plane.MinGapMargin() >= 0f,
            ["plane_seed_stable"] = seedStable,
            ["monster_field_ready"] = _monsterField.PoolSize == GameDefs.MonsterPoolSize && _monsterField.Active.Count == 0,
            ["night_day_start"] = _night.Current == NightDirector.Phase.Day && _night.Wave == 0 && !_campfire.Lit,
            ["player_moved_right"] = dRight.X > 2.0f && Mathf.Abs(dRight.Y) < 0.05f,
            // （横向允许 <0.6 的刹车漂移：松开右键后速度要 ~0.07s 才归零，这段是正常的减速度）
            ["player_moved_up"] = dUp.Y < -2.0f && Mathf.Abs(dUp.X) < 0.6f,
            // 斜走：两轴都动了，且直线位移与单轴位移同量级（斜走不加速）
            ["player_diagonal_ok"] = dDiag.X < -2.0f && dDiag.Y < -2.0f
                                     && diagLen < singleAxis * 1.15f,
            // 被障碍挡住：朝障碍走 0.9s 却只走了不到 1.5 格，且没穿进障碍圆
            ["obstacle_blocks_ok"] = _obstacleTravel >= 0.3f && _obstacleTravel < 1.5f
                                     && _obstacleGap >= GameDefs.PlaneObstacleRadiusMin + GameDefs.MasterBodyRadius - 0.06f,
            // 世界边界：从离边 1 格处向右走 0.8s，X 不超过「世界半宽 - 身体半径」
            ["world_clamp_ok"] = _clampEndX > GameDefs.WorldHalfSize - 1.0f
                                 && _clampEndX <= GameDefs.WorldHalfSize - GameDefs.MasterBodyRadius + 0.01f,
            ["seed_ui_ok"] = SeedUiText() == UiSkin.SoulText(SaveGame.Data.Souls),
            // 随从系统第 1 块：目录含烛龙/饕餮/穷奇三张定义卡，Id 唯一且有序、身份字段非空
            ["spirits_catalog_ok"] = _spirits.Count >= 3
                                     && SpiritCatalog.Find("zhulong") != null
                                     && SpiritCatalog.Find("taotie") != null
                                     && SpiritCatalog.Find("qiongqi") != null
                                     && _spirits.All(s => !string.IsNullOrWhiteSpace(s.Id)
                                                          && !string.IsNullOrWhiteSpace(s.DisplayName)
                                                          && !string.IsNullOrWhiteSpace(s.Lore))
                                     && _spirits.Select(s => s.Id).Distinct().Count() == _spirits.Count
                                     && _spirits.Select(s => s.Id)
                                                .SequenceEqual(_spirits.Select(s => s.Id)
                                                                    .OrderBy(id => id, StringComparer.Ordinal)),
            // 随从系统第 2 块：三张卡各有互异的占位色（换色区分随从）
            ["spirits_tints_ok"] = _spirits.Count >= 3
                                   && _spirits.All(s => s.Tint.A > 0.99f)
                                   && _spirits.Select(s => s.Tint.ToHtml(false))
                                              .Distinct().Count() == _spirits.Count,
            // 选中本命后，实体从 tscn 实例化，贴图 = pet.png，且 modulate 套上了该随从的身份色
            ["fate_companion_ok"] = _chosenSpirit != null
                                    && _companion != null && IsInstanceValid(_companion)
                                    && _companion.SpiritId == _chosenSpirit.Id
                                    && _companion.TexturePath.EndsWith("/pet.png")
                                    && _companion.AppliedTint == _chosenSpirit.Tint,
            // 随从系统第 3 块：存档已加载（单槽 JSON + 版本号）+ 三本命树结构合法且互不相同
            ["save_loaded_ok"] = _save != null && _save.Version == SaveGame.SaveVersion
                                 && SaveGame.HasSave,
            ["upgrade_trees_ok"] = _spirits.Count >= 3 && UpgradeCatalog.All.Count >= 3
                                   && _spirits.All(s => UpgradeCatalog.Tree(s.Id).IsValid(out _)),
            // SPIRIT-FOLLOW：本命实体在场上、layer = Spirit、mask = 0（幻灵不参与碰撞）；且实体永远不与主角同位
            ["follow_entity_ok"] = _spiritGroup != null && _spiritGroup.Primary != null
                                   && _chosenSpirit != null
                                   && _spiritGroup.Primary.SpiritId == _chosenSpirit.Id
                                   && _spiritGroup.Primary.GetNodeOrNull<CollisionShape2D>("CollisionShape2D")?.Shape != null
                                   && _spiritGroup.Primary.CollisionLayer == GameDefs.LayerSpirit
                                   && _spiritGroup.Primary.CollisionMask == 0u,
            ["follow_no_overlap_ok"] = _spiritGroup != null && _spiritGroup.Pets.Count > 0
                                       && _spiritGroup.Pets.All(p =>
                                           !SpiritFollowGroup.Overlaps(p.GlobalPosition, Player!.GlobalPosition)),
        };
        bool ok = assertions.Values.All(v => v);
        var report = new Dictionary<string, object>
        {
            ["project"] = "山海幻灵",
            ["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
            ["mode"] = "headless-smoke",
            ["result"] = ok ? "PASS" : "FAIL",
            ["seed"] = _currentSeed,
            ["seed_ui"] = SeedUiText(),
            ["monsters_active"] = _monsterField.Active.Count,
            // PLANE-001 证据
            ["obstacles"] = _plane.ObstacleCount,
            ["obstacle_capacity"] = GameDefs.PlaneObstacleCount,
            ["world_half_size"] = GameDefs.WorldHalfSize,
            ["player_start"] = _smokeStartPos.ToString(),
            ["move_right_delta"] = dRight.ToString(),
            ["move_up_delta"] = dUp.ToString(),
            ["move_diag_delta"] = dDiag.ToString(),
            ["diag_length"] = Math.Round(diagLen, 3),
            ["single_axis_length"] = Math.Round(singleAxis, 3),
            ["obstacle_dir"] = _obstacleDir.ToString(),
            ["obstacle_travel"] = Math.Round(_obstacleTravel, 3),
            ["obstacle_gap"] = Math.Round(_obstacleGap, 3),
            ["clamp_end_x"] = Math.Round(_clampEndX, 3),
            ["clamp_limit_x"] = GameDefs.WorldHalfSize - GameDefs.MasterBodyRadius,
            // 随从系统第 1 块证据（主角养的灵兽身份目录，尚无技能/选择/跟随）
            ["spirits_count"] = _spirits.Count,
            ["spirits_ids"] = string.Join(",", _spirits.Select(s => s.Id)),
            ["spirits_names"] = string.Join(",", _spirits.Select(s => s.DisplayName)),
            ["spirits_tints"] = string.Join(",", _spirits.Select(s => s.Tint.ToHtml(false))),
            // 随从系统第 2 块证据（本命选择 + tscn 实体）
            ["fate_chosen_id"] = _chosenSpirit?.Id ?? "",
            ["fate_chosen_name"] = _chosenSpirit?.DisplayName ?? "",
            ["fate_companion_id"] = _companion?.SpiritId ?? "",
            ["fate_companion_texture"] = _companion?.TexturePath ?? "",
            ["fate_companion_tint"] = _companion != null ? _companion.AppliedTint.ToHtml(false) : "",
            // 随从系统第 3 块证据（单槽存档 + 升级树目录）
            ["save_souls"] = _save?.Souls ?? -1,
            ["save_version"] = _save?.Version ?? -1,
            ["upgrade_tree_ids"] = string.Join(",", UpgradeCatalog.All.Keys.OrderBy(k => k, StringComparer.Ordinal)),
            // SPIRIT-FOLLOW 证据（实体数量 / 本命 / 碰撞层）
            ["follow_pets"] = _spiritGroup?.Pets.Count ?? -1,
            ["follow_fate_id"] = _spiritGroup?.Primary?.SpiritId ?? "",
            ["follow_layers"] = _spiritGroup?.Primary != null
                ? $"layer={_spiritGroup.Primary.CollisionLayer} mask={_spiritGroup.Primary.CollisionMask}" : "",
            ["upgrade_tree_nodes"] = string.Join(",", _spirits.Select(s => $"{s.Id}:{UpgradeCatalog.Tree(s.Id).NodeCount}")),
            ["player_end"] = now.ToString(),
            ["assertions"] = assertions,
        };
        GD.Print("SMOKE_JSON_BEGIN");
        GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
        GD.Print("SMOKE_JSON_END");
        GetTree().Quit(ok ? 0 : 1);
    }
}
