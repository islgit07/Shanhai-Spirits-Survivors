using System.Collections.Generic;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-001 俯视平面世界（v0.001，替代横板方块地图 BlockField）。
/// 以篝火为原点的有界正方形地面，按种子散布圆形障碍（白箱色块，零 PNG）。
/// 玩法口径（用户确认）：八方向自由移动，无重力 / 无跳跃 / 无平台层。
/// 对象池口径：障碍实例在 _Ready 一次建满，Build(seed) 只重摆位置与显隐，游玩中零 Instantiate。
/// 边界不建碰撞体：各移动体 MoveAndSlide 后自行调 GameDefs.ClampToWorld 夹回世界内。
/// </summary>
public partial class PlaneField : Node2D
{
    private const string PlaneSeedDomain = "plane";

    private readonly List<StaticBody2D> _obstacles = new();
    private readonly List<float> _radii = new();
    private Sprite2D _ground = null!;

    /// <summary>当前地图种子（Build 时记录，种子徽章与冒烟核对用）。</summary>
    public int Seed { get; private set; }

    /// <summary>当前摆出来的障碍数量（≤ GameDefs.PlaneObstacleCount，摆不下时留少）。</summary>
    public int ObstacleCount { get; private set; }

    public override void _Ready()
    {
        // 世界按 Y 排深度：脚底在下的角色 / 障碍画在上面（谁在下面谁挡住上面的）
        YSortEnabled = true;
        // 世界外圈：更大更暗的一层底，用来看出世界边界（z 压到最底，不参与 Y 排深度）
        var outside = ArtBank.MakeBox(
            new Vector2(GameDefs.WorldHalfSize + 24f, GameDefs.WorldHalfSize + 24f) * 2f,
            GameDefs.PlaneOutsideTint);
        outside.ZIndex = -11;
        AddChild(outside);
        // 地面
        _ground = ArtBank.MakeBox(
            new Vector2(GameDefs.WorldHalfSize, GameDefs.WorldHalfSize) * 2f, GameDefs.PlaneGroundTint);
        AddChild(_ground);
        // 格线：只画一次，不随帧重绘（z 在地面之上、所有角色之下）
        var grid = new GridLines { ZIndex = -9 };
        AddChild(grid);
        _ground.ZIndex = -10;

        // 障碍池：预先建满，摆位时只改形状半径与视觉缩放（免得每次 Build 重建节点）
        for (int i = 0; i < GameDefs.PlaneObstacleCount; i++)
        {
            var body = new StaticBody2D
            {
                CollisionLayer = GameDefs.LayerSolid,
                CollisionMask = 0,
            };
            var shape = new CircleShape2D { Radius = 1f };
            body.AddChild(new CollisionShape2D { Shape = shape });
            body.AddChild(MakeDisc(GameDefs.PlaneObstacleTint));
            body.Visible = false;
            AddChild(body);
            _obstacles.Add(body);
            _radii.Add(1f);
        }
    }

    /// <summary>按种子铺地图：拒绝采样摆障碍——篝火净空圈内不放、障碍之间留空隙、不贴世界边。</summary>
    public void Build(int seed)
    {
        Seed = seed;
        RandomNumberGenerator rng = Rng.Stream(seed, PlaneSeedDomain);
        float limit = GameDefs.WorldHalfSize - GameDefs.PlaneEdgeMargin;
        int count = 0;

        for (int attempt = 0; attempt < GameDefs.PlaneObstacleCount * 40 && count < _obstacles.Count; attempt++)
        {
            float radius = rng.RandfRange(GameDefs.PlaneObstacleRadiusMin, GameDefs.PlaneObstacleRadiusMax);
            var pos = new Vector2(rng.RandfRange(-limit, limit), rng.RandfRange(-limit, limit));
            if (!Fits(pos, radius, count)) continue;

            StaticBody2D body = _obstacles[count];
            body.GlobalPosition = pos;
            body.Visible = true;
            // 只改形状半径与视觉缩放，不动刚体 Scale（缩放碰撞体在物理里属于容易出怪行为的那类操作）
            ((CircleShape2D)body.GetChild<CollisionShape2D>(0).Shape!).Radius = radius;
            body.GetChild<Polygon2D>(1).Scale = Vector2.One * radius;
            _radii[count] = radius;
            count++;
        }

        for (int i = count; i < _obstacles.Count; i++)
        {
            _obstacles[i].Visible = false;
            _obstacles[i].GlobalPosition = new Vector2(-10000f, -10000f);
        }
        ObstacleCount = count;
    }

    /// <summary>昼夜切换：整体叠色调（地面 / 格线 / 障碍一起变，替代旧的侧视背景图）。</summary>
    public void SetNight(bool night) => Modulate = night ? GameDefs.NightBackdropTint : GameDefs.BackdropTint;

    /// <summary>某点周围 radius 范围内没有障碍（刷怪 / 传送前核对用，不走物理查询）。</summary>
    public bool IsFree(Vector2 pos, float radius)
    {
        for (int i = 0; i < ObstacleCount; i++)
        {
            if (pos.DistanceSquaredTo(_obstacles[i].GlobalPosition)
                < (radius + _radii[i]) * (radius + _radii[i])) return false;
        }
        return true;
    }

    /// <summary>
    /// 在世界内找一个离 center 至少 minDist、且不压在障碍上的点（最多试 PlaneSpotAttempts 次，
    /// 都不行就退到「沿 minDist 方向硬夹进世界」——保证调用方永远拿到一个合法坐标）。
    /// </summary>
    public Vector2 FindFreeSpot(Vector2 center, float minDist, float radius, RandomNumberGenerator rng)
    {
        for (int i = 0; i < GameDefs.PlaneSpotAttempts; i++)
        {
            var dir = Vector2.FromAngle(rng.RandfRange(0f, Mathf.Tau));
            Vector2 pos = GameDefs.ClampToWorld(center + dir * minDist, GameDefs.PlaneEdgeMargin);
            if (IsFree(pos, radius)) return pos;
        }
        return GameDefs.ClampToWorld(center + Vector2.Right * minDist, GameDefs.PlaneEdgeMargin);
    }

    /// <summary>第 index 个障碍的圆心（冒烟核对布局 / 传送到障碍旁用）。</summary>
    public Vector2 ObstaclePos(int index) => _obstacles[index].GlobalPosition;

    /// <summary>第 index 个障碍的半径（格）。</summary>
    public float ObstacleRadius(int index) => _radii[index];

    /// <summary>
    /// 冒烟辅助：找一个「站在障碍旁、朝障碍走 1.2 格会撞上」的起始位——沿四个轴向各试一次，
    /// 起点必须自身是空位且在世界内。dir = 从起点指向障碍的方向（轴向单位向量）。
    /// </summary>
    public bool TryObstacleApproach(int index, out Vector2 start, out Vector2 dir)
    {
        start = Vector2.Zero;
        dir = Vector2.Zero;
        if (index < 0 || index >= ObstacleCount) return false;
        Vector2 center = _obstacles[index].GlobalPosition;
        float reach = _radii[index] + GameDefs.MasterBodyRadius + 1.2f;
        Vector2[] axes = { Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down };
        foreach (Vector2 axis in axes)
        {
            Vector2 candidate = center - axis * reach;
            if (Mathf.Abs(candidate.X) > GameDefs.WorldHalfSize - GameDefs.PlaneEdgeMargin
                || Mathf.Abs(candidate.Y) > GameDefs.WorldHalfSize - GameDefs.PlaneEdgeMargin) continue;
            if (!IsFree(candidate, GameDefs.MasterBodyRadius)) continue;
            start = candidate;
            dir = axis;
            return true;
        }
        return false;
    }

    /// <summary>单位圆正 20 边形（缩放后即障碍半径），纯顶点数据零贴图。</summary>
    private static Polygon2D MakeDisc(Color color)
    {
        var points = new Vector2[20];
        for (int i = 0; i < points.Length; i++)
            points[i] = Vector2.FromAngle(Mathf.Tau * i / points.Length);
        return new Polygon2D { Polygon = points, Color = color };
    }

    private bool Fits(Vector2 pos, float radius, int count)
    {
        if (pos.Length() < GameDefs.PlaneClearRadius + radius) return false;   // 篝火 / 出生点净空
        for (int i = 0; i < count; i++)
        {
            float gap = radius + _radii[i] + GameDefs.PlaneObstacleSpacing;
            if (pos.DistanceSquaredTo(_obstacles[i].GlobalPosition) < gap * gap) return false;
        }
        return true;
    }

    /// <summary>地面格线：一次性 _Draw，零逐帧开销。</summary>
    private sealed partial class GridLines : Node2D
    {
        public override void _Draw()
        {
            float half = GameDefs.WorldHalfSize;
            float step = GameDefs.PlaneGridStep;
            var color = GameDefs.PlaneGridTint;
            for (float v = -half + step; v < half; v += step)
            {
                DrawLine(new Vector2(v, -half), new Vector2(v, half), color);
                DrawLine(new Vector2(-half, v), new Vector2(half, v), color);
            }
            // 世界边框：粗一点的线，标出可活动范围
            DrawRect(new Rect2(-half, -half, half * 2f, half * 2f), GameDefs.PlaneOutsideTint, false, 0.12f);
        }
    }
}
