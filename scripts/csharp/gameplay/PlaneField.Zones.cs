using System.Collections.Generic;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-002 效果区与宝箱的摆放（v0.0011）：PlaneField 的分片。
/// 摆放规则（拒绝采样，保证多而不杂）：
///   · 数量在 GameDefs 的上下限内随机；
///   · 不进篝火净空圈（荆棘尤其不能——祈祷天亮时不能被自己脚下的荆棘打断）；
///   · 不压在挡路物上（效果区是「可以走进去的地面」）；
///   · 效果区之间留 ZoneGap，互不重叠——泥地除外，泥地可以挨着别的；
///   · 宝箱另外要求不在任何效果区里、彼此至少隔 6 格。
/// 效果区按「线段 + 半径」统一处理：圆形 = 长度 0 的线段，疾风带 = 带方向的线段。
/// </summary>
public partial class PlaneField
{
    private const int ZonePoolSize = GameDefs.ZoneMudCountMax + GameDefs.ZoneSpringCount
                                   + GameDefs.ZoneThornsCountMax + GameDefs.ZoneWindCountMax;

    private readonly List<MapZone> _zones = new();
    private readonly List<ZoneKind> _zoneKinds = new();   // 与 _zones 前段一一对应：已摆出来的效果区种类
    private readonly List<MapChest> _chests = new();

    /// <summary>本张图摆出来的效果区总数。</summary>
    public int ZoneTotal { get; private set; }

    /// <summary>本张图摆出来的宝箱数量。</summary>
    public int ChestTotal { get; private set; }

    /// <summary>效果区与宝箱的场景文件（节点 / 碰撞 / 外观都在里面，编辑器可调）。</summary>
    private const string ZoneScenePath = "res://scenes/gameplay/map_zone.tscn";
    private const string ChestScenePath = "res://scenes/gameplay/map_chest.tscn";

    /// <summary>启动期把池建满（加载期 Instantiate，游玩中不再生成）。</summary>
    private void EnsureZonePools()
    {
        var zoneScene = GD.Load<PackedScene>(ZoneScenePath);
        var chestScene = GD.Load<PackedScene>(ChestScenePath);
        for (int i = 0; i < ZonePoolSize; i++)
        {
            var zone = zoneScene.Instantiate<MapZone>();
            zone.Name = $"Zone_{i}";
            AddChild(zone);
            _zones.Add(zone);
        }
        for (int i = 0; i < GameDefs.ChestCountMax; i++)
        {
            var chest = chestScene.Instantiate<MapChest>();
            chest.Name = $"Chest_{i}";
            AddChild(chest);
            _chests.Add(chest);
        }
    }

    private void BuildZones()
    {
        // 先把上一张图的全部收掉：还在区内的对象会在 Deactivate 里被收回效果
        foreach (MapZone zone in _zones) zone.Deactivate();
        foreach (MapChest chest in _chests) chest.Deactivate();
        _zoneKinds.Clear();

        int next = 0;
        next = PlaceZoneKind(ZoneKind.Mud, _rng.RandiRange(GameDefs.ZoneMudCountMin, GameDefs.ZoneMudCountMax), next);
        next = PlaceZoneKind(ZoneKind.Spring, GameDefs.ZoneSpringCount, next);
        next = PlaceZoneKind(ZoneKind.Thorns, _rng.RandiRange(GameDefs.ZoneThornsCountMin, GameDefs.ZoneThornsCountMax), next);
        next = PlaceZoneKind(ZoneKind.Wind, _rng.RandiRange(GameDefs.ZoneWindCountMin, GameDefs.ZoneWindCountMax), next);
        ZoneTotal = next;

        int chestWanted = _rng.RandiRange(GameDefs.ChestCountMin, GameDefs.ChestCountMax);
        int chests = 0;
        for (int attempt = 0; attempt < 200 && chests < chestWanted; attempt++)
        {
            float limit = GameDefs.WorldHalfSize - GameDefs.PlaneEdgeMargin - 1f;
            var pos = new Vector2(_rng.RandfRange(-limit, limit), _rng.RandfRange(-limit, limit));
            if (pos.Length() < GameDefs.PlaneClearRadius + 1f) continue;
            if (!IsFree(pos, 0.7f) || IsInAnyZone(pos)) continue;
            bool apart = true;
            for (int i = 0; i < chests && apart; i++)
                if (pos.DistanceTo(_chests[i].GlobalPosition) < 6f) apart = false;
            if (!apart) continue;
            _chests[chests].Activate(pos);
            chests++;
        }
        ChestTotal = chests;
    }

    /// <summary>摆 wanted 个某种效果区，从池的下标 next 开始放；返回摆完后的池下标。</summary>
    private int PlaceZoneKind(ZoneKind kind, int wanted, int next)
    {
        int placed = 0;
        for (int attempt = 0; attempt < 600 && placed < wanted; attempt++)
        {
            bool wind = kind == ZoneKind.Wind;
            float radius = kind switch
            {
                ZoneKind.Mud => _rng.RandfRange(GameDefs.ZoneMudRadiusMin, GameDefs.ZoneMudRadiusMax),
                ZoneKind.Spring => GameDefs.ZoneSpringRadius,
                ZoneKind.Thorns => _rng.RandfRange(GameDefs.ZoneThornsRadiusMin, GameDefs.ZoneThornsRadiusMax),
                _ => GameDefs.ZoneWindWidth * 0.5f,
            };
            float length = wind ? _rng.RandfRange(GameDefs.ZoneWindLengthMin, GameDefs.ZoneWindLengthMax) : 0f;
            float angle = wind ? _rng.RandfRange(0f, Mathf.Tau) : 0f;
            float extent = radius + length * 0.5f;
            float limit = GameDefs.WorldHalfSize - GameDefs.PlaneEdgeMargin - extent;
            var center = new Vector2(_rng.RandfRange(-limit, limit), _rng.RandfRange(-limit, limit));
            if (center.Length() < GameDefs.PlaneClearRadius + extent + 0.5f) continue;
            if (!ZoneClearOfBlockers(center, radius, length, angle)) continue;
            if (kind != ZoneKind.Mud && !ZoneApartFromOthers(center, radius, length, angle, next)) continue;

            MapZone zone = _zones[next + placed];
            zone.Setup(kind, center, radius, length, angle);
            zone.Activate();
            _zoneKinds.Add(kind);
            placed++;
        }
        return next + placed;
    }

    /// <summary>效果区的「轴线」：圆 = 中心到中心，疾风带 = 中心两端各伸长 length/2。</summary>
    private static (Vector2 A, Vector2 B) ZoneAxis(Vector2 center, float length, float angle)
    {
        Vector2 half = Vector2.FromAngle(angle) * (length * 0.5f);
        return (center - half, center + half);
    }

    /// <summary>效果区整片范围内没有挡路物（留 0.2 格余量）。</summary>
    private bool ZoneClearOfBlockers(Vector2 center, float radius, float length, float angle)
    {
        (Vector2 a, Vector2 b) = ZoneAxis(center, length, angle);
        for (int i = 0; i < ObstacleCount; i++)
        {
            if (!_alive[i]) continue;
            if (SegSegDist(a, b, _obstacles[i].GlobalPosition, _obstacles[i].GlobalPosition)
                < radius + _radii[i] + 0.2f) return false;
        }
        return true;
    }

    /// <summary>与已摆出来的效果区都不重叠（留 ZoneGap）。</summary>
    private bool ZoneApartFromOthers(Vector2 center, float radius, float length, float angle, int next)
    {
        (Vector2 a, Vector2 b) = ZoneAxis(center, length, angle);
        for (int i = 0; i < next; i++)
        {
            MapZone other = _zones[i];
            (Vector2 c, Vector2 d) = ZoneAxis(other.GlobalPosition, other.Length,
                other.WindDir == Vector2.Zero ? 0f : other.WindDir.Angle());
            if (SegSegDist(a, b, c, d) < radius + other.Radius + GameDefs.ZoneGap) return false;
        }
        return true;
    }

    /// <summary>以 pos 为圆心、radius 为半径的圆是否碰到任何效果区（散点摆放时避开效果区用）。</summary>
    public bool ZoneTouches(Vector2 pos, float radius)
    {
        for (int i = 0; i < ZoneTotal; i++)
        {
            MapZone zone = _zones[i];
            (Vector2 a, Vector2 b) = ZoneAxis(zone.GlobalPosition, zone.Length,
                zone.WindDir == Vector2.Zero ? 0f : zone.WindDir.Angle());
            if (SegSegDist(a, b, pos, pos) < radius + zone.Radius) return true;
        }
        return false;
    }

    /// <summary>某点是否落在任何效果区里（刷怪 / 冒烟传送前核对用）。</summary>
    public bool IsInAnyZone(Vector2 pos)
    {
        return ZoneAt(pos) != null;
    }

    /// <summary>某点所在的效果区（没有则 null）。</summary>
    public MapZone? ZoneAt(Vector2 pos)
    {
        for (int i = 0; i < ZoneTotal; i++)
        {
            MapZone zone = _zones[i];
            (Vector2 a, Vector2 b) = ZoneAxis(zone.GlobalPosition, zone.Length,
                zone.WindDir == Vector2.Zero ? 0f : zone.WindDir.Angle());
            if (SegSegDist(a, b, pos, pos) <= zone.Radius) return zone;
        }
        return null;
    }

    /// <summary>某种效果区的数量。</summary>
    public int ZoneCount(ZoneKind kind)
    {
        int n = 0;
        foreach (ZoneKind k in _zoneKinds) if (k == kind) n++;
        return n;
    }

    /// <summary>第一个某种效果区（冒烟传送用；没有则 null）。</summary>
    public MapZone? FirstZone(ZoneKind kind)
    {
        for (int i = 0; i < ZoneTotal; i++) if (_zoneKinds[i] == kind) return _zones[i];
        return null;
    }

    /// <summary>第 index 个宝箱。</summary>
    public MapChest? ChestAt(int index) => index >= 0 && index < ChestTotal ? _chests[index] : null;

    /// <summary>Smoke only: fix what every chest gives (random rewards cannot be asserted).</summary>
    public void ForceChestRewardForSmoke(MapChest.ChestReward? reward)
    {
        foreach (MapChest chest in _chests) chest.SetRewardForSmoke(reward);
    }

    /// <summary>两条线段的最短距离（Ericson《Real-Time Collision Detection》3.5 节；线段可以退化成点）。</summary>
    private static float SegSegDist(Vector2 p1, Vector2 q1, Vector2 p2, Vector2 q2)
    {
        Vector2 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = d1.Dot(d1), e = d2.Dot(d2), f = d2.Dot(r);
        if (a <= 1e-9f && e <= 1e-9f) return r.Length();
        if (a <= 1e-9f)
        {
            float s = Mathf.Clamp(f / e, 0f, 1f);
            return (p1 - (p2 + d2 * s)).Length();
        }
        float c = d1.Dot(r);
        if (e <= 1e-9f)
        {
            float s = Mathf.Clamp(-c / a, 0f, 1f);
            return ((p1 + d1 * s) - p2).Length();
        }
        float b = d1.Dot(d2);
        float denom = a * e - b * b;
        float ss = denom > 1e-9f ? Mathf.Clamp((b * f - c * e) / denom, 0f, 1f) : 0f;
        float t = (b * ss + f) / e;
        if (t < 0f)
        {
            t = 0f;
            ss = Mathf.Clamp(-c / a, 0f, 1f);
        }
        else if (t > 1f)
        {
            t = 1f;
            ss = Mathf.Clamp((b - c) / a, 0f, 1f);
        }
        return ((p1 + d1 * ss) - (p2 + d2 * t)).Length();
    }
}
