using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace SPIRIT-FOLLOW 场上的随从实体队伍：本命（槽位 0）+ 局内领取的队友（槽位 1..N）。
///
/// 数据源是 GameRoot.ChosenSpirit 与 GameRoot.Companions（RunRoster，当局临时）。
/// RunRoster 一变（开局清空 / 三选一领取 / 同名合成）就调用 Refresh()：
///   · 新成员 → 从 spirit_pet.tscn 生成实体并接入跟随；
///   · 成员消失（换局）→ 释放实体；
///   · 已有成员 → 只同步等级 / 资质，实体不重建（避免打断跟随手感）；
///   · 槽位按列表顺序重排（个人落点跟着变，队伍自然散开）。
///
/// 队友还没有专属定义卡与美术，用占位色板区分；技能 / 属性效果一律不做。
/// </summary>
public partial class SpiritFollowGroup : Node2D
{
    private const string PetScenePath = "res://scenes/spirits/spirit_pet.tscn";

    // 队友占位色（与三本命的身份色区分开；只用于占位美术）
    private static readonly Color[] PlaceholderTints =
    {
        new(0.98f, 0.72f, 0.35f),
        new(0.55f, 0.85f, 0.70f),
        new(0.78f, 0.62f, 0.95f),
        new(0.95f, 0.55f, 0.55f),
        new(0.55f, 0.78f, 0.95f),
        new(0.92f, 0.90f, 0.55f),
    };

    private readonly List<SpiritPet> _pets = new();
    private Master? _player;
    private PackedScene? _petScene;

    /// <summary>当前场上的随从实体（顺序 = 槽位顺序）。</summary>
    public IReadOnlyList<SpiritPet> Pets => _pets;

    /// <summary>本命实体（槽位 0）。</summary>
    public SpiritPet? Primary => _pets.FirstOrDefault(p => p.IsFate);

    /// <summary>局内领取的队友数量（不含本命）。</summary>
    public int Followers => _pets.Count(p => !p.IsFate);

    public override void _Ready()
    {
        _petScene = GD.Load<PackedScene>(PetScenePath);
        if (_petScene == null) GD.PushError($"[SPIRIT] 无法加载随从场景 {PetScenePath}");
        if (IsFollowSmokeRequested()) CallDeferred(new StringName(nameof(RunSmoke)));
    }

    // ---------------------------------------------------------------- 无头冒烟
    private static bool IsFollowSmokeRequested() => SmokeFlags.Has("--follow-smoke");

    private async void RunSmoke()
    {
        GameRoot? root = GameRoot.Instance;
        if (_player == null || root == null)
        {
            GD.PushError("[SPIRIT] follow-smoke 缺少主角或 GameRoot");
            GetTree().Quit(1);
            return;
        }

        // 1) 队伍注入 A/B/C/D 满编 → 场上 = 本命 + 4 队友，共 5 只（验证环绕落点互不重叠）
        root.Companions.Clear();
        root.Companions.TryApply("A", out _);
        root.Companions.TryApply("B", out _);
        root.Companions.TryApply("C", out _);
        root.Companions.TryApply("D", out _);
        Refresh();
        await Frames(4);
        bool countOk = _pets.Count == 5 && Primary != null && Followers == 4;

        // 2) 归位：都应收敛到主角 3.5 格内，且不与主角、彼此重叠
        await Frames(40);
        bool convergeOk = _pets.All(p => p.GlobalPosition.DistanceTo(_player.GlobalPosition) < 3.5f);
        bool noOverlapOk = _pets.All(p => !Overlaps(p.GlobalPosition, _player.GlobalPosition));
        bool petsApartOk = PetsApart();

        // 3) 主角瞬移 7 格 → 随从越远越快追上（1 秒内收敛到 4 格内）
        _player.GlobalPosition = GameDefs.PlayerSpawnPos + new Vector2(3f, 0f);
        _player.ResetMotion();
        await Frames(60);
        bool catchUpOk = _pets.All(p => p.GlobalPosition.DistanceTo(_player.GlobalPosition) < 4.0f);
        bool stillNoOverlap = _pets.All(p => !Overlaps(p.GlobalPosition, _player.GlobalPosition));

        // 4) 挡路实测：主角放回出生点（篝火净空圈内，无障碍），随从摆在主角正左方（前进通道里），
        //    按住左键 45 帧 —— 随从不与主角碰撞，主角应能正常走过去，且随从会让到通道侧面。
        _player.GlobalPosition = GameDefs.PlayerSpawnPos;
        _player.ResetMotion();
        await Frames(15);
        SpiritPet blocker = _pets[0];
        blocker.GlobalPosition = _player.GlobalPosition + new Vector2(-0.45f, 0f);
        await Frames(3);
        float startX = _player.GlobalPosition.X;
        Input.ActionPress("move_left");
        await Frames(45);
        Input.ActionRelease("move_left");
        float yieldTravel = startX - _player.GlobalPosition.X;
        bool yieldOk = yieldTravel > 2.0f;

        // 5) 穿障碍（平面版新增）：随从不参与碰撞——把全部随从放到第一个障碍的一侧、
        //    主角放到另一侧，直线必须穿过障碍圆；随从应在 45 帧内全部到达主角身边。
        bool throughOk = false;
        if (root.Plane.TryObstacleApproach(0, out int obstacle, out Vector2 approach, out Vector2 dir))
        {
            Vector2 center = root.Plane.ObstaclePos(obstacle);
            float radius = root.Plane.ObstacleRadius(obstacle);
            Vector2 farSide = center + dir * (radius + 0.6f);   // 障碍另一侧、圆边外 0.6 格
            _player.GlobalPosition = approach;
            _player.ResetMotion();
            Vector2 side = dir.Orthogonal();
            for (int i = 0; i < _pets.Count; i++)
                _pets[i].GlobalPosition = farSide + side * (i * 0.15f);
            await Frames(45);
            throughOk = _pets.All(p => p.GlobalPosition.DistanceTo(approach) < 2.5f);
        }

        // 6) 掉队召回：挪到 20 格外（超过瞬移阈值），几帧内应被瞬移回主角身边。
        //    朝世界中心方向放：否则靠边时随从会先被世界边界夹近，达不到 13 格的召回线。
        SpiritPet far = _pets[0];
        Vector2 inward = _player.GlobalPosition.X >= 0f ? Vector2.Left : Vector2.Right;
        far.GlobalPosition = _player.GlobalPosition + inward * 20f;
        await Frames(6);
        bool recallOk = far.GlobalPosition.DistanceTo(_player.GlobalPosition) < 4.0f;

        // 7) 碰撞规则（平面版）：随从 layer=Spirit、mask=0（幻灵不与任何东西碰撞）；
        //    主角 layer=Actor、mask 含障碍与 Actor、不含 Spirit（随从永远不挡路）。
        bool layersOk = _pets.All(p => p.CollisionLayer == GameDefs.LayerSpirit && p.CollisionMask == 0u)
                        && _player.CollisionLayer == GameDefs.LayerActor
                        && (_player.CollisionMask & GameDefs.LayerSolid) != 0u
                        && (_player.CollisionMask & GameDefs.LayerActor) != 0u
                        && (_player.CollisionMask & GameDefs.LayerSpirit) == 0u;

        // 8) 随从保留真实碰撞体形状（占位 / 查询用），但不再有头顶踩踏平台
        bool bodyOk = _pets.All(p => p.GetNodeOrNull<CollisionShape2D>("CollisionShape2D")?.Shape != null
                                     && p.GetNodeOrNull<StaticBody2D>("SpiritTop") == null);

        var assertions = new Dictionary<string, bool>
        {
            ["fate_plus_roster"] = countOk,
            ["converge_near_player"] = convergeOk,
            ["never_overlap"] = noOverlapOk && stillNoOverlap,
            ["catch_up_when_far"] = catchUpOk,
            ["yield_no_block"] = yieldOk,
            ["spirit_no_overlap"] = petsApartOk,
            ["follow_through_obstacle"] = throughOk,
            ["recall_when_lost"] = recallOk,
            ["actor_layers"] = layersOk,
            ["has_collision_body"] = bodyOk,
        };
        bool ok = assertions.Values.All(v => v);
        var report = new Dictionary<string, object>
        {
            ["project"] = "山海幻灵",
            ["version"] = ProjectSettings.GetSetting("application/config/version", "dev").AsString(),
            ["scene"] = "SpiritFollowGroup",
            ["result"] = ok ? "PASS" : "FAIL",
            ["pets"] = _pets.Count,
            ["followers"] = Followers,
            ["fate_id"] = Primary?.SpiritId ?? "",
            ["max_distance"] = _pets.Count > 0
                ? (float)Math.Round(_pets.Max(p => p.GlobalPosition.DistanceTo(_player.GlobalPosition)), 3) : -1f,
            ["yield_travel"] = (float)Math.Round(yieldTravel, 3),   // 挡路位形下主角按住左键 45 帧走出的距离
            ["min_pet_distance"] = (float)Math.Round(MinPetDistance(), 3),   // 随从两两最小中心距（≥0.62 即不重叠）
            ["pet_body_width"] = GameDefs.SpiritBodyWidth,
            ["ring_radius"] = GameDefs.SpiritRingRadius,
            ["pet_mask"] = _pets.Count > 0 ? _pets[0].CollisionMask : 999u,
            ["assertions"] = assertions,
        };
        GD.Print("FOLLOW_SMOKE_JSON_BEGIN");
        GD.Print(JsonSerializer.Serialize(report, SmokeFlags.IndentedJson));
        GD.Print("FOLLOW_SMOKE_JSON_END");
        GD.Print($"[SPIRIT] smoke result={(ok ? "PASS" : "FAIL")}");
        root.Companions.Clear();
        GetTree().Quit(ok ? 0 : 1);
    }

    private System.Threading.Tasks.Task Frames(int count) => SmokeFlags.WaitPhysicsFrames(this, count);

    /// <summary>批量开关场上随从的近战攻击组件（--monster-smoke 确定性用；平时随 Refresh 常开）。</summary>
    public void SetMeleeEnabled(bool on)
    {
        foreach (SpiritPet pet in _pets)
            pet.GetNodeOrNull<SpiritFollow>("Follow")
               ?.GetNodeOrNull<SpiritMeleeAttack>("MeleeAttack")?.SetEnabled(on);
    }

    /// <summary>随从两两之间是否互相重叠（平面版按圆算：中心距 ≥ 碰撞宽即不重叠）。</summary>
    private bool PetsApart() => MinPetDistance() >= GameDefs.SpiritBodyWidth;

    /// <summary>所有随从对之间的最小中心距（重叠诊断用）。</summary>
    private float MinPetDistance()
    {
        float min = float.MaxValue;
        for (int i = 0; i < _pets.Count; i++)
            for (int j = i + 1; j < _pets.Count; j++)
            {
                float dist = _pets[i].GlobalPosition.DistanceTo(_pets[j].GlobalPosition);
                if (dist < min) min = dist;
            }
        return min;
    }

    /// <summary>随从与某角色是否重叠（平面版按圆算：中心距 < 两者的半宽之和即重叠）。
    /// 与 SpiritFollow.SeparateFrom 同一口径，GameRoot 冒烟断言复用。</summary>
    public static bool Overlaps(Vector2 a, Vector2 b) =>
        a.DistanceTo(b) < (GameDefs.SpiritBodyWidth + GameDefs.MasterSize.X) * 0.5f;

    /// <summary>由 GameRoot 在主角就绪后调用：绑定跟随对象。</summary>
    public void Bind(Master player)
    {
        _player = player;
    }

    /// <summary>按「本命 + 当局队伍」同步实体；幂等，可随时调用。</summary>
    public void Refresh()
    {
        GameRoot? root = GameRoot.Instance;
        if (_player == null || !IsInstanceValid(_player) || root == null) return;
        _petScene ??= GD.Load<PackedScene>(PetScenePath);
        if (_petScene == null) return;

        SpiritDef? fate = root.ChosenSpirit;
        RunRoster roster = root.Companions;

        // 期望序列：本命固定 0 号位，队友按领取顺序排在后面。
        var wanted = new List<(string Key, SpiritDef? Def, RunCompanion? Member)>();
        if (fate != null) wanted.Add(($"fate:{fate.Id}", fate, null));
        foreach (RunCompanion m in roster.Members) wanted.Add(($"member:{m.Id}", null, m));

        // 1) 移除不在期望里的实体
        for (int i = _pets.Count - 1; i >= 0; i--)
        {
            if (wanted.Exists(w => w.Key == KeyOf(_pets[i]))) continue;
            SpiritPet gone = _pets[i];
            _pets.RemoveAt(i);
            gone.QueueFree();
        }

        // 2) 按期望顺序补齐 / 同步，并重排槽位
        for (int i = 0; i < wanted.Count; i++)
        {
            (string Key, SpiritDef? Def, RunCompanion? Member) w = wanted[i];
            SpiritPet? pet = _pets.Find(p => KeyOf(p) == w.Key);
            if (pet == null)
            {
                pet = _petScene.Instantiate<SpiritPet>();
                if (w.Def != null) pet.Setup(w.Def);
                else pet.SetupCompanion(w.Member!.Id, w.Member.DisplayName,
                                        w.Member.Level, w.Member.Quality, TintFor(w.Member.Id));
                pet.Name = $"Spirit_{w.Member?.Id ?? w.Def!.Id}";
                AddChild(pet);
                _pets.Add(pet);
            }
            else if (w.Member != null)
            {
                pet.UpdateCompanionStats(w.Member.Level, w.Member.Quality);
            }

            SpiritFollow? follow = pet.GetNodeOrNull<SpiritFollow>("Follow");
            if (follow == null) continue;
            bool firstBind = !follow.Enabled;
            follow.Enable(_player, i);
            if (firstBind) follow.SnapToTarget();   // 新实体直接落位，不从远处跑过来

            // MONSTER-001：随从近战攻击（独立组件，移动/跟随行为不受影响；伤害数值在 GameDefs）
            pet.GetNodeOrNull<SpiritFollow>("Follow")
               ?.GetNodeOrNull<SpiritMeleeAttack>("MeleeAttack")?.Enable(root.MonsterField);
        }

        // 3) 列表顺序与槽位保持一致（后续冒烟 / 界面按顺序读）
        _pets.Sort((a, b) =>
            wanted.FindIndex(w => w.Key == KeyOf(a)).CompareTo(wanted.FindIndex(w => w.Key == KeyOf(b))));
    }

    private static string KeyOf(SpiritPet p) =>
        p.IsFate ? $"fate:{p.SpiritId}" : $"member:{p.SpiritId}";

    private static Color TintFor(string id)
    {
        int idx = System.Array.IndexOf(RunRoster.CandidateIds, id);
        return PlaceholderTints[(idx >= 0 ? idx : 0) % PlaceholderTints.Length];
    }
}
