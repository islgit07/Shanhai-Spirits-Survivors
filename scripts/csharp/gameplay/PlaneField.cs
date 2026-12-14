using System.Collections.Generic;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-001 俯视平面世界（v0.001，替代旧的横板随机方块地图）。
/// 以篝火为原点的有界正方形地面，按种子铺地图。
/// @trace PLANE-002 v0.0011 地图内容：形态组合（石环 / 断墙 / 巨石阵 / 水塘）+ 散点 + 可撞碎枯木
/// （本文件与 Formations 分片）+ 四种效果区与宝箱（Zones 分片）。
/// 玩法口径（用户确认）：八方向自由移动，无重力 / 无跳跃 / 无平台层。
/// 对象池口径：挡路物 / 效果区 / 宝箱实例在 _Ready 一次建满，Build(seed) 只重摆位置与显隐，游玩中零 Instantiate。
/// 边界不建碰撞体：各移动体 MoveAndSlide 后自行调 GameDefs.ClampToWorld 夹回世界内。
/// 拆分（partial，同一个类）：本文件 = 地面 / 挡路物池 / 空位查询 / 破碎；
/// 形态与散点生成在 PlaneField.Formations.cs；效果区与宝箱在 PlaneField.Zones.cs。
/// </summary>
public partial class PlaneField : Node2D
{
    /// <summary>挡路物种类：决定颜色；只有枯木能被撞碎。</summary>
    public enum ObstacleKind { Rock, Pond, Deadwood }

    private const string PlaneSeedDomain = "plane";

    private readonly List<StaticBody2D> _obstacles = new();
    private readonly List<float> _radii = new();
    private readonly List<ObstacleKind> _kinds = new();
    private readonly List<int> _formationOf = new();   // 所属形态 id：> 0 同一形态，< 0 互不相干的散点
    private readonly List<bool> _alive = new();
    private readonly List<Area2D> _breakAreas = new();
    private Sprite2D _ground = null!;
    private readonly RandomNumberGenerator _rng = new();

    /// <summary>当前地图种子（Build 时记录，种子徽章与冒烟核对用）。</summary>
    public int Seed { get; private set; }

    /// <summary>当前摆出来的挡路物数量（含已被撞碎的枯木；冒烟 / 调试读取）。</summary>
    public int ObstacleCount { get; private set; }

    /// <summary>还在挡路的挡路物数量（枯木碎一个少一个）。</summary>
    public int AliveBlockerCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < ObstacleCount; i++) if (_alive[i]) n++;
            return n;
        }
    }

    /// <summary>被撞碎的枯木数量。</summary>
    public int BrokenDeadwood { get; private set; }

    public int CountOf(ObstacleKind kind)
    {
        int n = 0;
        for (int i = 0; i < ObstacleCount; i++) if (_kinds[i] == kind) n++;
        return n;
    }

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

        // 挡路物池：预先建满（石头 / 水塘 / 枯木共用），摆位时只改形状半径与视觉。
        // 每个节点三件套：碰撞圆（半径摆位时设）+ 正多边形视觉 + 破碎感应区（只有枯木启用）。
        for (int i = 0; i < GameDefs.PlaneObstacleCount; i++)
        {
            int index = i;
            var body = new StaticBody2D
            {
                CollisionLayer = GameDefs.LayerSolid,
                CollisionMask = 0,
            };
            var shape = new CircleShape2D { Radius = 1f };
            body.AddChild(new CollisionShape2D { Shape = shape });
            body.AddChild(MakeDisc(GameDefs.PlaneObstacleTint));
            var area = new Area2D
            {
                CollisionLayer = 0,
                CollisionMask = GameDefs.LayerActor,
                Monitoring = false,
            };
            area.AddChild(new CollisionShape2D { Shape = new CircleShape2D { Radius = 1f } });
            area.BodyEntered += node => OnBreakEntered(index, node);
            body.AddChild(area);
            body.Visible = false;
            AddChild(body);
            _obstacles.Add(body);
            _radii.Add(1f);
            _kinds.Add(ObstacleKind.Rock);
            _formationOf.Add(0);
            _alive.Add(false);
            _breakAreas.Add(area);
        }

        EnsureZonePools();   // 效果区 / 宝箱池（Zones 分片）
        if (SmokeFlags.Has("--map-smoke")) CallDeferred(new StringName(nameof(RunMapSmoke)));
    }

    /// <summary>按种子铺地图：形态 → 散点（含枯木）→ 效果区 → 宝箱。</summary>
    public void Build(int seed)
    {
        Seed = seed;
        _rng.Seed = (ulong)Rng.Stream(seed, PlaneSeedDomain).Seed;   // 同一种子必然同图
        ObstacleCount = 0;
        BrokenDeadwood = 0;
        BuildFormations();
        BuildZones();      // 先摆效果区：长条形的疾风带需要一整块空地，等散点撒完就很难找到
        Scatter();         // 散点避开效果区
    }

    /// <summary>昼夜切换：整体叠色调（地面 / 格线 / 障碍一起变，替代旧的侧视背景图）。</summary>
    public void SetNight(bool night) => Modulate = night ? GameDefs.NightBackdropTint : GameDefs.PlaneDayTint;

    // ---------------------------------------------------------------- 挡路物：摆放
    /// <summary>
    /// 摆一个挡路物。规则：不进篝火净空圈；不贴世界边；与已有挡路物留空隙——
    /// 同一形态内 ≥ FormationStoneGap，其余 ≥ PlaneObstacleSpacing（保证人钻得过去、不会被围死）。
    /// 池满直接拒绝（调用方按「摆不下就算了」处理）。
    /// </summary>
    private bool TryAddObstacle(Vector2 pos, float radius, ObstacleKind kind, int formationId)
    {
        if (ObstacleCount >= _obstacles.Count) return false;
        float limit = GameDefs.WorldHalfSize - GameDefs.PlaneEdgeMargin - radius;
        if (Mathf.Abs(pos.X) > limit || Mathf.Abs(pos.Y) > limit) return false;
        if (pos.Length() < GameDefs.PlaneClearRadius + radius) return false;
        for (int i = 0; i < ObstacleCount; i++)
        {
            if (!_alive[i]) continue;
            float gap = formationId > 0 && _formationOf[i] == formationId
                ? GameDefs.FormationStoneGap : GameDefs.PlaneObstacleSpacing;
            float need = radius + _radii[i] + gap;
            if (pos.DistanceSquaredTo(_obstacles[i].GlobalPosition) < need * need) return false;
        }

        int index = ObstacleCount;
        StaticBody2D body = _obstacles[index];
        body.GlobalPosition = pos;
        body.Visible = true;
        // 只改形状半径与视觉缩放，不动刚体 Scale（缩放碰撞体在物理里属于容易出怪行为的那类操作）
        ((CircleShape2D)body.GetChild<CollisionShape2D>(0).Shape!).Radius = radius;
        body.GetChild<CollisionShape2D>(0).SetDeferred(CollisionShape2D.PropertyName.Disabled, false);
        Polygon2D visual = body.GetChild<Polygon2D>(1);
        visual.Scale = Vector2.One * radius;
        visual.Color = kind switch
        {
            ObstacleKind.Pond => GameDefs.PlanePondTint,
            ObstacleKind.Deadwood => GameDefs.PlaneDeadwoodTint,
            _ => GameDefs.PlaneObstacleTint,
        };
        Area2D area = _breakAreas[index];
        // 只有枯木有破碎感应：比碰撞圆大一圈，撞上就碎，不用顶住
        area.Monitoring = area.Monitorable = kind == ObstacleKind.Deadwood;
        if (kind == ObstacleKind.Deadwood)
        {
            ((CircleShape2D)area.GetChild<CollisionShape2D>(0).Shape!).Radius = radius + GameDefs.DeadwoodBreakPad;
            area.GetChild<CollisionShape2D>(0).SetDeferred(CollisionShape2D.PropertyName.Disabled, false);
        }
        _radii[index] = radius;
        _kinds[index] = kind;
        _formationOf[index] = formationId;
        _alive[index] = true;
        ObstacleCount++;
        return true;
    }

    /// <summary>把挡路物列表回退到 count 个（一个形态没摆完整就整体作废，不留下半截）。</summary>
    private void TruncateObstacles(int count)
    {
        for (int i = ObstacleCount - 1; i >= count; i--)
        {
            _obstacles[i].Visible = false;
            _breakAreas[i].Monitoring = _breakAreas[i].Monitorable = false;
            _alive[i] = false;
        }
        ObstacleCount = count;
    }

    /// <summary>枯木被撞碎：取消碰撞、移出挡路物（之后刷怪也能刷在这里）。</summary>
    private void OnBreakEntered(int index, Node body)
    {
        if (index >= ObstacleCount || !_alive[index] || _kinds[index] != ObstacleKind.Deadwood) return;
        if (body is not Master && body is not Monster) return;
        _alive[index] = false;
        BrokenDeadwood++;
        StaticBody2D obstacle = _obstacles[index];
        // 在物理回调里改碰撞状态必须延迟到帧末（否则报「正在 flush queries」）
        obstacle.GetChild<CollisionShape2D>(0).SetDeferred(CollisionShape2D.PropertyName.Disabled, true);
        Area2D area = _breakAreas[index];
        area.SetDeferred(Area2D.PropertyName.Monitoring, false);
        area.GetChild<CollisionShape2D>(0).SetDeferred(CollisionShape2D.PropertyName.Disabled, true);
        Polygon2D visual = obstacle.GetChild<Polygon2D>(1);
        var tw = visual.CreateTween();
        tw.TweenProperty(visual, "scale", visual.Scale * 1.6f, 0.15f);
        tw.Parallel().TweenProperty(visual, "modulate:a", 0.0f, 0.15f);
        tw.TweenCallback(Callable.From(() => { if (IsInstanceValid(obstacle)) obstacle.Visible = false; }));
    }

    // ---------------------------------------------------------------- 挡路物：查询
    /// <summary>
    /// 通行性余量（冒烟断言用）：所有挡路物对里「实际空隙 − 规则要求的空隙」的最小值。
    /// ≥ 0 = 全部满足（同形态内 ≥ FormationStoneGap，其余 ≥ PlaneObstacleSpacing）；
    /// 有挡路物进了篝火净空圈则直接返回 −1。
    /// </summary>
    public float MinGapMargin()
    {
        float worst = float.MaxValue;
        for (int i = 0; i < ObstacleCount; i++)
        {
            if (ObstaclePos(i).Length() < GameDefs.PlaneClearRadius + ObstacleRadius(i)) return -1f;
            for (int j = i + 1; j < ObstacleCount; j++)
            {
                float gap = ObstaclePos(i).DistanceTo(ObstaclePos(j)) - ObstacleRadius(i) - ObstacleRadius(j);
                float need = ObstacleFormation(i) > 0 && ObstacleFormation(i) == ObstacleFormation(j)
                    ? GameDefs.FormationStoneGap : GameDefs.PlaneObstacleSpacing;
                worst = Mathf.Min(worst, gap - need);
            }
        }
        return worst;
    }

    /// <summary>某点周围 radius 范围内没有挡路物（刷怪 / 传送前核对用，不走物理查询）。</summary>
    public bool IsFree(Vector2 pos, float radius)
    {
        for (int i = 0; i < ObstacleCount; i++)
        {
            if (!_alive[i]) continue;
            if (pos.DistanceSquaredTo(_obstacles[i].GlobalPosition)
                < (radius + _radii[i]) * (radius + _radii[i])) return false;
        }
        return true;
    }

    /// <summary>
    /// 在世界内找一个离 center 至少 minDist、且不压在挡路物上的点（最多试 PlaneSpotAttempts 次，
    /// 都不行就退到「沿 +X 方向 minDist 处硬夹进世界」——保证调用方永远拿到一个合法坐标）。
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

    /// <summary>第 index 个挡路物的圆心（冒烟核对布局 / 传送到障碍旁用）。</summary>
    public Vector2 ObstaclePos(int index) => _obstacles[index].GlobalPosition;

    /// <summary>第 index 个挡路物的半径（格）。</summary>
    public float ObstacleRadius(int index) => _radii[index];

    /// <summary>第 index 个挡路物的种类。</summary>
    public ObstacleKind ObstacleKindOf(int index) => _kinds[index];

    /// <summary>第 index 个挡路物是否还在挡路（枯木被撞碎后为 false）。</summary>
    public bool IsObstacleAlive(int index) => _alive[index];

    /// <summary>第 index 个挡路物所属的形态 id（> 0 同一形态；< 0 散点）。</summary>
    public int ObstacleFormation(int index) => _formationOf[index];

    /// <summary>
    /// 冒烟辅助：找一个「站在挡路物旁、朝它走 1.2 格会撞上」的起始位——从第 from 个挡路物起逐个试，
    /// 沿四个轴向各试一次，起点必须自身是空位、在世界内、且不在任何效果区里（效果区会改变移速）。
    /// dir = 从起点指向挡路物的方向（轴向单位向量）。
    /// </summary>
    public bool TryObstacleApproach(int from, out int index, out Vector2 start, out Vector2 dir)
    {
        index = -1;
        start = Vector2.Zero;
        dir = Vector2.Zero;
        Vector2[] axes = { Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down };
        for (int i = Mathf.Max(0, from); i < ObstacleCount; i++)
        {
            if (!_alive[i] || _kinds[i] == ObstacleKind.Deadwood) continue;   // 枯木一撞就碎，测不了「被挡住」
            Vector2 center = _obstacles[i].GlobalPosition;
            float reach = _radii[i] + GameDefs.MasterBodyRadius + 1.2f;
            foreach (Vector2 axis in axes)
            {
                Vector2 candidate = center - axis * reach;
                if (Mathf.Abs(candidate.X) > GameDefs.WorldHalfSize - GameDefs.PlaneEdgeMargin
                    || Mathf.Abs(candidate.Y) > GameDefs.WorldHalfSize - GameDefs.PlaneEdgeMargin) continue;
                if (!IsFree(candidate, GameDefs.MasterBodyRadius) || IsInAnyZone(candidate)) continue;
                index = i;
                start = candidate;
                dir = axis;
                return true;
            }
        }
        return false;
    }

    // ---------------------------------------------------------------- 地面
    /// <summary>单位圆正 20 边形（缩放后即挡路物半径），纯顶点数据零贴图。</summary>
    private static Polygon2D MakeDisc(Color color)
    {
        var points = new Vector2[20];
        for (int i = 0; i < points.Length; i++)
            points[i] = Vector2.FromAngle(Mathf.Tau * i / points.Length);
        return new Polygon2D { Polygon = points, Color = color };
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
            // 古风篝火净空法阵：双层细金同心圆 + 八方刻度（零贴图，仅装饰不挡路）
            var ringOuter = new Color(0.96f, 0.82f, 0.46f, 0.24f);
            var ringInner = new Color(0.56f, 0.90f, 0.86f, 0.18f);
            DrawArc(GameDefs.CampfirePos, GameDefs.PlaneClearRadius, 0f, Mathf.Tau, 72, ringOuter, 0.08f, true);
            DrawArc(GameDefs.CampfirePos, GameDefs.PlaneClearRadius - 0.55f, 0f, Mathf.Tau, 64, ringInner, 0.045f, true);
            DrawArc(GameDefs.CampfirePos, GameDefs.CampfireRange, 0f, Mathf.Tau, 48, new Color(1.0f, 0.78f, 0.36f, 0.22f), 0.05f, true);
            for (int i = 0; i < 8; i++)
            {
                Vector2 dir = Vector2.FromAngle(i * Mathf.Pi * 0.25f);
                DrawLine(GameDefs.CampfirePos + dir * (GameDefs.PlaneClearRadius - 0.55f),
                    GameDefs.CampfirePos + dir * GameDefs.PlaneClearRadius, ringOuter, 0.05f, true);
            }
            // 世界边框：双层描金界线，标出可活动范围
            DrawRect(new Rect2(-half, -half, half * 2f, half * 2f), GameDefs.PlaneOutsideTint, false, 0.28f);
            DrawRect(new Rect2(-half + 0.32f, -half + 0.32f, (half - 0.32f) * 2f, (half - 0.32f) * 2f),
                new Color(0.92f, 0.76f, 0.44f, 0.32f), false, 0.06f);
        }
    }
}
