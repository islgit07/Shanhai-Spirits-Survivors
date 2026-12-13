using System.Collections.Generic;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-002 地图形态（v0.0011）：PlaneField 的生成分片。
/// 先摆 3~5 个形态（石环 / 断墙 / 巨石阵 / 水塘），再补散点石头和可撞碎的枯木。
/// 所有摆位都走 PlaneField.TryAddObstacle 的拒绝采样——
/// 同一形态内石头之间留 FormationStoneGap，其余之间留 PlaneObstacleSpacing，所以石环也钻得过去、不会围死人。
/// 一个形态没摆完整就整体作废（TruncateObstacles），不留半截。
/// </summary>
public partial class PlaneField
{
    private enum Formation { Ring, Wall, Boulders, Pond }

    private readonly List<(Vector2 Center, float Extent)> _formations = new();
    private readonly List<Formation> _formationKinds = new();

    /// <summary>是否四种形态（石环 / 断墙 / 巨石阵 / 水塘）都有（冒烟断言用）。</summary>
    public bool HasAllFormationKinds => _formationKinds.Contains(Formation.Ring)
                                       && _formationKinds.Contains(Formation.Wall)
                                       && _formationKinds.Contains(Formation.Boulders)
                                       && _formationKinds.Contains(Formation.Pond);

    /// <summary>本张图摆出来的形态数量。</summary>
    public int FormationCount => _formations.Count;

    /// <summary>第 index 个形态的中心（冒烟核对形态间距用）。</summary>
    public Vector2 FormationCenter(int index) => _formations[index].Center;

    private static float ExtentOf(Formation kind) => kind switch
    {
        Formation.Ring => GameDefs.RingRadius + 0.8f,
        Formation.Wall => GameDefs.WallStoneStep * (GameDefs.WallStoneCountMax - 1) * 0.5f + 0.9f,
        Formation.Boulders => GameDefs.BoulderSpread + 1.4f,
        _ => GameDefs.PondRadiusMax,
    };

    private void BuildFormations()
    {
        _formations.Clear();
        _formationKinds.Clear();
        int wanted = _rng.RandiRange(GameDefs.FormationCountMin, GameDefs.FormationCountMax);
        // 形态顺序 = 四种形态洗牌后依次取：每张图四种形态各至少一个（多而不杂——不会连着几张图都是石头没有水塘），
        // 第 5 个（如果有）再随机补一种。
        var bag = new List<Formation> { Formation.Ring, Formation.Wall, Formation.Boulders, Formation.Pond };
        for (int i = bag.Count - 1; i > 0; i--)
        {
            int j = _rng.RandiRange(0, i);
            (bag[i], bag[j]) = (bag[j], bag[i]);
        }
        bag.Add((Formation)_rng.RandiRange(0, (int)Formation.Pond));
        for (int f = 0; f < wanted; f++)
        {
            Formation kind = bag[f];
            bool placed = false;
            for (int attempt = 0; attempt < 5000 && !placed; attempt++)
            {
                // 摆不下就逐步放宽形态间距：先按规则试 300 次，再放宽到 60%，最后 30%。
                // 放宽的只是「形态之间离多远」；篝火净空圈与挡路物通行空隙（TryAddObstacle）从不放宽。
                float relax = attempt < 300 ? 1f : attempt < 600 ? 0.6f : 0.3f;
                float extent = ExtentOf(kind);
                float limit = GameDefs.WorldHalfSize - GameDefs.PlaneEdgeMargin - extent;
                var center = new Vector2(_rng.RandfRange(-limit, limit), _rng.RandfRange(-limit, limit));
                // 篝火净空圈外、离其它形态足够远
                if (center.Length() < GameDefs.PlaneClearRadius + extent + 1.0f) continue;
                bool crowded = false;
                foreach ((Vector2 other, float otherExtent) in _formations)
                    if (center.DistanceTo(other) < (GameDefs.FormationMinDist + extent + otherExtent) * relax) crowded = true;
                if (crowded) continue;

                int before = ObstacleCount;
                if (!PlaceFormation(kind, center, f + 1))
                {
                    TruncateObstacles(before);
                    continue;
                }
                _formations.Add((center, extent));
                _formationKinds.Add(kind);
                placed = true;
            }
            // 正常情况下四个形态都能摆下；万一 5000 次仍失败（理论上不会），形态数会低于下限，由 --map-smoke 的预算断言暴露。
        }
    }

    /// <summary>摆一个形态；返回 false = 石头没摆够（调用方负责回退）。</summary>
    private bool PlaceFormation(Formation kind, Vector2 center, int id)
    {
        switch (kind)
        {
            case Formation.Ring:
            {
                // 沿圆周步进摆石头，留出 RingOpening 的开口。步长必须按「弦长」反算：
                // 相邻石头的空隙判定用的是两圆心的直线距离（弦），弦比弧短，按弧长步进会让每块石头
                // 都被前一块按「空隙不足」拒掉（曾导致石环在任何位置都摆不出来）。
                float openingAngle = GameDefs.RingOpening / GameDefs.RingRadius;
                float start = _rng.RandfRange(0f, Mathf.Tau);
                int placed = 0;
                const float stone = 0.62f;
                float need = stone * 2f + GameDefs.FormationStoneGap + 0.05f;   // 相邻圆心最小直线距离
                float step = 2f * Mathf.Asin(Mathf.Min(1f, need / (2f * GameDefs.RingRadius)));
                for (float a = openingAngle * 0.5f; a < Mathf.Tau - openingAngle * 0.5f; a += step)
                {
                    if (TryAddObstacle(center + Vector2.FromAngle(start + a) * GameDefs.RingRadius, stone, ObstacleKind.Rock, id))
                        placed++;
                }
                return placed >= 6;
            }
            case Formation.Wall:
            {
                int count = _rng.RandiRange(GameDefs.WallStoneCountMin, GameDefs.WallStoneCountMax);
                Vector2 dir = Vector2.FromAngle(_rng.RandfRange(0f, Mathf.Tau));
                int placed = 0;
                for (int k = 0; k < count; k++)
                {
                    if (k == count / 2) continue;   // 正中留一个缺口
                    float radius = _rng.RandfRange(0.6f, 0.9f);
                    Vector2 pos = center + dir * ((k - (count - 1) * 0.5f) * GameDefs.WallStoneStep);
                    if (TryAddObstacle(pos, radius, ObstacleKind.Rock, id)) placed++;
                }
                return placed >= count - 1;
            }
            case Formation.Boulders:
            {
                int count = _rng.RandiRange(GameDefs.BoulderCountMin, GameDefs.BoulderCountMax);
                float offset = _rng.RandfRange(0f, Mathf.Tau);
                int placed = 0;
                for (int k = 0; k < count; k++)
                {
                    float radius = _rng.RandfRange(1.0f, 1.3f);
                    Vector2 pos = center + Vector2.FromAngle(offset + Mathf.Tau * k / count) * GameDefs.BoulderSpread;
                    if (TryAddObstacle(pos, radius, ObstacleKind.Rock, id)) placed++;
                }
                return placed >= GameDefs.BoulderCountMin;
            }
            default:
                return TryAddObstacle(center, _rng.RandfRange(GameDefs.PondRadiusMin, GameDefs.PondRadiusMax), ObstacleKind.Pond, id);
        }
    }

    /// <summary>散点：先撒枯木（DeadwoodCountMin~Max 根），再用石头把挡路物预算填到上限或尝试次数用完。
    /// 在效果区之后调用：散点不落进任何效果区（效果区必须是能走进去的空地）。</summary>
    private void Scatter()
    {
        int deadwoodWanted = _rng.RandiRange(GameDefs.DeadwoodCountMin, GameDefs.DeadwoodCountMax);
        int deadwood = 0;
        for (int attempt = 0; attempt < GameDefs.PlaneObstacleCount * 30 && ObstacleCount < GameDefs.PlaneObstacleCount; attempt++)
        {
            float radius = deadwood < deadwoodWanted
                ? GameDefs.DeadwoodRadius
                : _rng.RandfRange(GameDefs.PlaneObstacleRadiusMin, GameDefs.PlaneObstacleRadiusMax);
            float limit = GameDefs.WorldHalfSize - GameDefs.PlaneEdgeMargin - radius;
            var pos = new Vector2(_rng.RandfRange(-limit, limit), _rng.RandfRange(-limit, limit));
            if (ZoneTouches(pos, radius + 0.2f)) continue;
            if (!TryAddObstacle(pos, radius,
                    deadwood < deadwoodWanted ? ObstacleKind.Deadwood : ObstacleKind.Rock, -(attempt + 1))) continue;
            if (deadwood < deadwoodWanted) deadwood++;
        }
    }
}
