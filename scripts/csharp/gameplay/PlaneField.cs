using System.Collections.Generic;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace PLANE-001 俯视平面世界（v0.001，替代旧的横板随机方块地图）。
/// 以篝火为原点的有界正方形地面，按种子铺地图。
/// @trace PLANE-002 v0.0011 地图内容：形态组合（石环 / 断墙 / 巨石阵 / 水塘）+ 散点 + 可撞碎枯木
/// （本文件与 Formations 分片）+ 四种效果区与宝箱（Zones 分片）。
/// 外观采用零贴图程序化青绿山水国风绘制：苔原砂石晕染 + 八卦青石灵坛庭院 + 四方青石步道 + 草簇红枫落叶 +
/// 皴法灵石 / 荷叶睡莲寒潭 / 年轮沉香枯木桩（一次性 _Draw 缓存，游玩中零重绘开销）。
/// </summary>
public partial class PlaneField : Node2D
{
    /// <summary>挡路物种类：决定外观；只有枯木能被撞碎。</summary>
    public enum ObstacleKind { Rock, Pond, Deadwood }

    private const string PlaneSeedDomain = "plane";

    private readonly List<StaticBody2D> _obstacles = new();
    private readonly List<ObstacleArt> _obstacleArts = new();
    private readonly List<float> _radii = new();
    private readonly List<ObstacleKind> _kinds = new();
    private readonly List<int> _formationOf = new();   // 所属形态 id：> 0 同一形态，< 0 互不相干的散点
    private readonly List<bool> _alive = new();
    private readonly List<Area2D> _breakAreas = new();
    private Sprite2D _ground = null!;
    private GridLines _grid = null!;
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
        // 地面景观层（苔原晕染 / 古庭石板 / 细格线 / 草叶红枫 / 界碑回纹）：每局 Build 只画一次，不随帧重绘
        _grid = new GridLines { ZIndex = -9 };
        AddChild(_grid);
        _ground.ZIndex = -10;

        // 挡路物池：预先建满（石头 / 水塘 / 枯木共用），摆位时只改形状半径与视觉。
        // 每个节点三件套：碰撞圆（半径摆位时设）+ 多边形视觉（内挂程序化山水细节层）+ 破碎感应区（只有枯木启用）。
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
            Polygon2D disc = MakeDisc(GameDefs.PlaneObstacleTint, index, ObstacleKind.Rock);
            var art = new ObstacleArt();
            disc.AddChild(art);
            body.AddChild(disc);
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
            _obstacleArts.Add(art);
            _radii.Add(1f);
            _kinds.Add(ObstacleKind.Rock);
            _formationOf.Add(0);
            _alive.Add(false);
            _breakAreas.Add(area);
        }

        EnsureZonePools();   // 效果区 / 宝箱池（Zones 分片）
        if (SmokeFlags.Has("--map-smoke")) CallDeferred(new StringName(nameof(RunMapSmoke)));
    }

    /// <summary>按种子铺地图：形态 → 效果区与宝箱 → 散点（含枯木）→ 刷新地面山水装饰。</summary>
    public void Build(int seed)
    {
        Seed = seed;
        _rng.Seed = (ulong)Rng.Stream(seed, PlaneSeedDomain).Seed;   // 同一种子必然同图
        ObstacleCount = 0;
        BrokenDeadwood = 0;
        BuildFormations();
        BuildZones();      // 先摆效果区：长条形的疾风带需要一整块空地，等散点撒完就很难找到
        Scatter();         // 散点避开效果区
        _grid?.SetVisualSeed(seed);
    }

    /// <summary>昼夜切换：整体叠色调（地面 / 格线 / 障碍一起变，替代旧的侧视背景图）。</summary>
    public void SetNight(bool night) => Modulate = night ? GameDefs.NightBackdropTint : GameDefs.PlaneDayTint;

    // ---------------------------------------------------------------- 挡路物：摆放
    /// <summary>
    /// 摆一个挡路物。规则：不进篝火净空圈；不贴世界边；与已有挡路物留空隙——
    /// 同一形态内 ≥ FormationStoneGap，其余 ≥ PlaneObstacleSpacing（保证人钻得过去、不会被围死）。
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
        // 只改形状半径与视觉缩放，不动刚体 Scale
        ((CircleShape2D)body.GetChild<CollisionShape2D>(0).Shape!).Radius = radius;
        body.GetChild<CollisionShape2D>(0).SetDeferred(CollisionShape2D.PropertyName.Disabled, false);
        Polygon2D visual = body.GetChild<Polygon2D>(1);
        visual.Modulate = Colors.White;
        visual.Scale = Vector2.One * radius;
        visual.Polygon = BuildContour(index + Seed * 7, kind);
        visual.Color = kind switch
        {
            ObstacleKind.Pond => GameDefs.PlanePondTint,
            ObstacleKind.Deadwood => GameDefs.PlaneDeadwoodTint,
            _ => GameDefs.PlaneObstacleTint,
        };
        _obstacleArts[index].Configure(kind, index + Seed * 13);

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

    public Vector2 ObstaclePos(int index) => _obstacles[index].GlobalPosition;
    public float ObstacleRadius(int index) => _radii[index];
    public ObstacleKind ObstacleKindOf(int index) => _kinds[index];
    public bool IsObstacleAlive(int index) => _alive[index];
    public int ObstacleFormation(int index) => _formationOf[index];

    public bool TryObstacleApproach(int from, out int index, out Vector2 start, out Vector2 dir)
    {
        index = -1;
        start = Vector2.Zero;
        dir = Vector2.Zero;
        Vector2[] axes = { Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down };
        for (int i = Mathf.Max(0, from); i < ObstacleCount; i++)
        {
            if (!_alive[i] || _kinds[i] == ObstacleKind.Deadwood) continue;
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

    // ---------------------------------------------------------------- 程序化青绿山水：挡路物造型与地面古庭景观
    private static Polygon2D MakeDisc(Color color, int variant, ObstacleKind kind)
        => new() { Polygon = BuildContour(variant, kind), Color = color };

    private static Vector2[] BuildContour(int variant, ObstacleKind kind)
    {
        float p1 = (variant & 31) * 0.37f;
        float p2 = ((variant >> 3) & 31) * 0.53f;
        if (kind == ObstacleKind.Rock)
        {
            // 14 面自然山石棱角轮廓（半径收在 0.88~1.02 内，严格贴合碰撞圆）
            var pts = new Vector2[14];
            for (int i = 0; i < pts.Length; i++)
            {
                float a = Mathf.Tau * i / pts.Length;
                float r = 0.94f + 0.06f * Mathf.Sin(a * 3f + p1) + 0.04f * Mathf.Cos(a * 5f + p2);
                pts[i] = Vector2.FromAngle(a) * r;
            }
            return pts;
        }
        if (kind == ObstacleKind.Deadwood)
        {
            // 带树根突起的古木桩横截面
            var pts = new Vector2[18];
            for (int i = 0; i < pts.Length; i++)
            {
                float a = Mathf.Tau * i / pts.Length;
                float rootBump = 0.065f * Mathf.Max(0f, Mathf.Sin(a * 4f + p1));
                pts[i] = Vector2.FromAngle(a) * (0.90f + rootBump);
            }
            return pts;
        }
        // Pond：圆润蜿蜒的自然水岸线
        var pond = new Vector2[24];
        for (int i = 0; i < pond.Length; i++)
        {
            float a = Mathf.Tau * i / pond.Length;
            float r = 0.95f + 0.045f * Mathf.Sin(a * 2f + p1) + 0.03f * Mathf.Cos(a * 3f + p2);
            pond[i] = Vector2.FromAngle(a) * r;
        }
        return pond;
    }

    /// <summary>挡路物表面青绿山水细节（灵石皴面与灵脉 / 寒潭荷叶睡莲 / 古木桩年轮与秋叶），一次性 _Draw。</summary>
    private sealed partial class ObstacleArt : Node2D
    {
        private ObstacleKind _kind;
        private int _variant;

        public void Configure(ObstacleKind kind, int variant)
        {
            _kind = kind;
            _variant = variant;
            QueueRedraw();
        }

        public override void _Draw()
        {
            float phase = (_variant & 63) * 0.29f;
            switch (_kind)
            {
                case ObstacleKind.Rock:
                    DrawRockDetail(phase);
                    break;
                case ObstacleKind.Pond:
                    DrawPondDetail(phase);
                    break;
                case ObstacleKind.Deadwood:
                    DrawDeadwoodDetail(phase);
                    break;
            }
        }

        private void DrawRockDetail(float phase)
        {
            // 右下落地投影 + 背光深黛面 + 左上青绿受光皴面 + 灵脉细光 + 石脚青苔红叶
            DrawCircle(new Vector2(0.10f, 0.16f), 0.90f, new Color(0.03f, 0.06f, 0.10f, 0.28f));
            var darkFacet = new[]
            {
                new Vector2(-0.15f, 0.10f), new Vector2(0.62f, -0.22f),
                new Vector2(0.84f, 0.34f), new Vector2(0.28f, 0.84f), new Vector2(-0.42f, 0.72f),
            };
            DrawColoredPolygon(darkFacet, new Color(0.13f, 0.20f, 0.26f, 0.68f));

            var jadeFacet = new[]
            {
                new Vector2(-0.76f, -0.18f), new Vector2(-0.32f, -0.78f),
                new Vector2(0.36f, -0.66f), new Vector2(0.14f, -0.06f), new Vector2(-0.34f, 0.18f),
            };
            DrawColoredPolygon(jadeFacet, new Color(0.36f, 0.58f, 0.55f, 0.76f));

            var ridgeHighlight = new[]
            {
                new Vector2(-0.56f, -0.28f), new Vector2(-0.24f, -0.68f),
                new Vector2(0.16f, -0.52f), new Vector2(-0.16f, -0.18f),
            };
            DrawColoredPolygon(ridgeHighlight, new Color(0.60f, 0.82f, 0.74f, 0.48f));

            // 金青灵石裂脉
            var veinColor = new Color(0.68f, 0.96f, 0.88f, 0.46f);
            Vector2 v0 = new(-0.28f, -0.26f);
            Vector2 v1 = new(0.04f, -0.02f);
            Vector2 v2 = new(0.26f, 0.24f);
            DrawLine(v0, v1, veinColor, 0.045f, true);
            DrawLine(v1, v2, veinColor, 0.035f, true);

            // 石脚苔藓垫与一点枫红
            Vector2 mossPos = Vector2.FromAngle(1.1f + (phase % 1.4f)) * 0.72f;
            DrawCircle(mossPos, 0.20f, new Color(0.38f, 0.64f, 0.44f, 0.82f));
            DrawCircle(mossPos + new Vector2(0.12f, 0.04f), 0.12f, new Color(0.50f, 0.74f, 0.50f, 0.75f));
            if ((_variant & 1) == 0)
                DrawCircle(new Vector2(-0.58f, 0.58f), 0.085f, new Color(0.88f, 0.34f, 0.24f, 0.85f));
        }

        private void DrawPondDetail(float phase)
        {
            // 青石湿岸边圈 + 浅滩碧玉带 + 深潭幽心 + 水波涟漪 + 荷叶与粉白睡莲
            DrawArc(Vector2.Zero, 0.94f, 0f, Mathf.Tau, 36, new Color(0.22f, 0.33f, 0.33f, 0.88f), 0.09f, true);
            DrawArc(Vector2.Zero, 0.84f, 0f, Mathf.Tau, 32, new Color(0.46f, 0.84f, 0.84f, 0.40f), 0.06f, true);
            DrawCircle(new Vector2(0.06f, 0.06f), 0.62f, new Color(0.08f, 0.32f, 0.44f, 0.68f));
            DrawCircle(new Vector2(-0.20f, -0.22f), 0.26f, new Color(0.62f, 0.95f, 0.94f, 0.18f));

            // 涟漪弧线
            var ripple = new Color(0.86f, 0.98f, 0.98f, 0.36f);
            DrawArc(new Vector2(-0.14f, 0.10f), 0.36f, 0.4f, 2.5f, 16, ripple, 0.028f, true);
            DrawArc(new Vector2(0.18f, -0.12f), 0.24f, 3.3f, 5.6f, 14, ripple, 0.025f, true);

            // 两片浮水荷叶 + 一朵粉玉睡莲
            Vector2 pad1 = Vector2.FromAngle(phase) * 0.44f;
            Vector2 pad2 = Vector2.FromAngle(phase + 2.2f) * 0.50f;
            DrawCircle(pad1, 0.19f, new Color(0.26f, 0.62f, 0.44f, 0.92f));
            DrawArc(pad1, 0.19f, 0f, Mathf.Tau, 16, new Color(0.48f, 0.80f, 0.58f, 0.65f), 0.022f, true);
            DrawCircle(pad2, 0.15f, new Color(0.22f, 0.56f, 0.40f, 0.90f));

            Vector2 lotus = pad1 + new Vector2(0.08f, -0.07f);
            DrawCircle(lotus, 0.085f, new Color(0.99f, 0.82f, 0.86f, 0.95f));
            DrawCircle(lotus, 0.042f, new Color(1.00f, 0.92f, 0.56f, 0.95f));
        }

        private void DrawDeadwoodDetail(float phase)
        {
            // 落地阴影 + 深褐老树皮外圈 + 暖杏木芯 + 三圈年轮与裂纹 + 侧枝秋叶（醒目标示可撞碎）
            DrawCircle(new Vector2(0.09f, 0.13f), 0.88f, new Color(0.04f, 0.05f, 0.08f, 0.26f));
            DrawArc(Vector2.Zero, 0.84f, 0f, Mathf.Tau, 24, new Color(0.27f, 0.16f, 0.10f, 0.92f), 0.14f, true);
            DrawCircle(Vector2.Zero, 0.70f, new Color(0.70f, 0.51f, 0.32f, 0.94f));

            var ringColor = new Color(0.45f, 0.28f, 0.16f, 0.62f);
            DrawArc(Vector2.Zero, 0.50f, 0.2f, 5.9f, 20, ringColor, 0.038f, true);
            DrawArc(Vector2.Zero, 0.31f, 0.8f, 6.4f, 16, ringColor, 0.035f, true);
            DrawCircle(Vector2.Zero, 0.11f, ringColor);

            // 木芯放射裂隙
            Vector2 crackDir = Vector2.FromAngle(phase);
            DrawLine(Vector2.Zero, crackDir * 0.66f, new Color(0.28f, 0.16f, 0.09f, 0.75f), 0.05f, true);

            // 残枝与两片暖金枫叶
            Vector2 twigStart = Vector2.FromAngle(phase + 2.4f) * 0.72f;
            Vector2 twigEnd = twigStart + Vector2.FromAngle(phase + 2.1f) * 0.34f;
            DrawLine(twigStart, twigEnd, new Color(0.34f, 0.20f, 0.12f, 0.92f), 0.08f, true);
            DrawCircle(twigEnd, 0.12f, new Color(0.95f, 0.62f, 0.24f, 0.92f));
            DrawCircle(twigEnd + new Vector2(-0.10f, 0.08f), 0.09f, new Color(0.90f, 0.36f, 0.22f, 0.90f));
        }
    }

    /// <summary>地面青绿山水景观层：苔原晕染 + 八卦青石灵坛 + 四向石板道 + 细格线 + 草簇花叶 + 界碑回纹（一次性 _Draw）。</summary>
    private sealed partial class GridLines : Node2D
    {
        private int _visualSeed = 20261113;

        public void SetVisualSeed(int seed)
        {
            _visualSeed = seed;
            QueueRedraw();
        }

        public override void _Draw()
        {
            float half = GameDefs.WorldHalfSize;
            float step = GameDefs.PlaneGridStep;

            var vrng = new RandomNumberGenerator { Seed = (ulong)((long)_visualSeed * 1103515245L + 98765L) };

            // 1) 山海苔原与青绿地貌大色块晕染（打破纯色平板感）
            Color[] patchColors =
            {
                new(0.32f, 0.48f, 0.41f, 0.34f), // 深竹苔绿
                new(0.52f, 0.63f, 0.47f, 0.24f), // 暖阳草甸
                new(0.29f, 0.49f, 0.50f, 0.22f), // 石青薄雾
                new(0.56f, 0.58f, 0.46f, 0.18f), // 浅砂苔痕
            };
            for (int i = 0; i < 42; i++)
            {
                var pos = new Vector2(vrng.RandfRange(-half + 3f, half - 3f), vrng.RandfRange(-half + 3f, half - 3f));
                float r = vrng.RandfRange(2.4f, 5.8f);
                DrawCircle(pos, r, patchColors[i % patchColors.Length]);
            }

            // 2) 极淡古庭暗格线（保留空间参照，不再像工程方格纸）
            var color = GameDefs.PlaneGridTint;
            for (float v = -half + step; v < half; v += step)
            {
                DrawLine(new Vector2(v, -half), new Vector2(v, half), color);
                DrawLine(new Vector2(-half, v), new Vector2(half, v), color);
            }

            // 3) 中央篝火八卦青石灵坛 + 四方残破古石板步道（全在净空圈内及延伸线，纯地面不挡路）
            DrawSanctuaryCourtyard();

            // 4) 原野微景观：草叶小簇、山海小灵花、红枫落叶、溪石碎砾
            DrawMeadowDetails(vrng, half);

            // 5) 山海古卷界碑双层描金回纹边框
            DrawWorldFrame(half);
        }

        private void DrawSanctuaryCourtyard()
        {
            Vector2 c = GameDefs.CampfirePos;
            float rOuter = GameDefs.PlaneClearRadius - 0.15f; // ~4.85 格

            // 八角青石地坪基底
            var octOuter = MakeRegularPolygon(c, rOuter, 8, Mathf.Pi / 8f);
            var octMid = MakeRegularPolygon(c, rOuter - 0.42f, 8, Mathf.Pi / 8f);
            var octInner = MakeRegularPolygon(c, 2.35f, 8, Mathf.Pi / 8f);
            DrawColoredPolygon(octOuter, new Color(0.28f, 0.36f, 0.36f, 0.46f));
            DrawColoredPolygon(octMid, new Color(0.58f, 0.61f, 0.55f, 0.44f));
            DrawColoredPolygon(octInner, new Color(0.42f, 0.54f, 0.51f, 0.42f));

            // 四方延伸青石板踏步（东/南/西/北各 4 块渐变淡出的石板）
            Vector2[] cardinals = { Vector2.Right, Vector2.Down, Vector2.Left, Vector2.Up };
            var slabFill = new Color(0.60f, 0.63f, 0.57f, 0.40f);
            var slabEdge = new Color(0.26f, 0.34f, 0.34f, 0.36f);
            foreach (Vector2 dir in cardinals)
            {
                Vector2 perp = new(-dir.Y, dir.X);
                for (int s = 0; s < 4; s++)
                {
                    float dist = rOuter + 0.55f + s * 1.05f;
                    float fade = 1f - s * 0.20f;
                    float halfW = (0.72f - s * 0.06f);
                    float halfL = 0.36f;
                    Vector2 sc = c + dir * dist;
                    var pts = new[]
                    {
                        sc - dir * halfL - perp * halfW,
                        sc + dir * halfL - perp * halfW,
                        sc + dir * halfL + perp * halfW,
                        sc - dir * halfL + perp * halfW,
                    };
                    DrawColoredPolygon(pts, new Color(slabFill.R, slabFill.G, slabFill.B, slabFill.A * fade));
                    DrawPolyline(new[] { pts[0], pts[1], pts[2], pts[3], pts[0] },
                        new Color(slabEdge.R, slabEdge.G, slabEdge.B, slabEdge.A * fade), 0.035f, true);
                }
            }

            // 石板砖缝与鎏金八卦阵纹
            var seam = new Color(0.24f, 0.32f, 0.33f, 0.34f);
            var goldLine = new Color(0.98f, 0.84f, 0.48f, 0.36f);
            var jadeLine = new Color(0.56f, 0.94f, 0.88f, 0.30f);
            DrawArc(c, rOuter, 0f, Mathf.Tau, 64, goldLine, 0.075f, true);
            DrawArc(c, rOuter - 0.42f, 0f, Mathf.Tau, 64, seam, 0.045f, true);
            DrawArc(c, 3.25f, 0f, Mathf.Tau, 56, jadeLine, 0.045f, true);
            DrawArc(c, GameDefs.CampfireRange, 0f, Mathf.Tau, 48, new Color(1.0f, 0.80f, 0.38f, 0.34f), 0.055f, true);
            DrawArc(c, 0.92f, 0f, Mathf.Tau, 36, new Color(0.32f, 0.26f, 0.22f, 0.45f), 0.08f, true);

            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.Pi * 0.25f;
                Vector2 dir = Vector2.FromAngle(a);
                DrawLine(c + dir * 0.95f, c + dir * (rOuter - 0.42f), seam, 0.035f, true);
                // 八方鎏金符刻短线
                Vector2 perp = new(-dir.Y, dir.X);
                Vector2 mark = c + dir * (rOuter - 0.21f);
                DrawLine(mark - perp * 0.24f, mark + perp * 0.24f, goldLine, 0.055f, true);
            }

            // 商人摊位（篝火右侧 MerchantHomeOffset）脚下的小竹席青毡垫
            Vector2 stall = c + GameDefs.MerchantHomeOffset;
            DrawCircle(stall, 0.78f, new Color(0.68f, 0.58f, 0.38f, 0.36f));
            DrawArc(stall, 0.78f, 0f, Mathf.Tau, 28, new Color(0.95f, 0.80f, 0.46f, 0.42f), 0.045f, true);
        }

        private void DrawMeadowDetails(RandomNumberGenerator vrng, float half)
        {
            var grassDark = new Color(0.24f, 0.42f, 0.34f, 0.65f);
            var grassLight = new Color(0.56f, 0.76f, 0.54f, 0.62f);
            var mapleRed = new Color(0.88f, 0.32f, 0.22f, 0.78f);
            var ginkgoGold = new Color(0.96f, 0.78f, 0.32f, 0.76f);
            var flowerWhite = new Color(0.96f, 0.97f, 0.88f, 0.82f);
            var pebbleCol = new Color(0.34f, 0.40f, 0.40f, 0.48f);

            for (int i = 0; i < 240; i++)
            {
                var p = new Vector2(vrng.RandfRange(-half + 1.2f, half - 1.2f), vrng.RandfRange(-half + 1.2f, half - 1.2f));
                // 净空石坛中央不长杂草，只撒少量落叶
                bool inCourtyard = p.Length() < GameDefs.PlaneClearRadius - 0.3f;
                int roll = i % 10;
                if (inCourtyard)
                {
                    if (roll < 3)
                        DrawCircle(p, 0.075f, (i & 1) == 0 ? mapleRed : ginkgoGold);
                    continue;
                }

                if (roll < 5)
                {
                    // 三叶灵草簇
                    Color gc = (i & 1) == 0 ? grassLight : grassDark;
                    DrawLine(p, p + new Vector2(-0.12f, -0.22f), gc, 0.045f, true);
                    DrawLine(p, p + new Vector2(0.02f, -0.27f), gc, 0.045f, true);
                    DrawLine(p, p + new Vector2(0.14f, -0.20f), gc, 0.045f, true);
                }
                else if (roll < 7)
                {
                    // 红枫 / 金杏落叶
                    Color lc = (i & 1) == 0 ? mapleRed : ginkgoGold;
                    DrawCircle(p, 0.085f, lc);
                    DrawCircle(p + new Vector2(0.16f, 0.09f), 0.06f, lc);
                }
                else if (roll < 9)
                {
                    // 山海碎玉野花
                    DrawCircle(p + new Vector2(-0.06f, 0f), 0.055f, flowerWhite);
                    DrawCircle(p + new Vector2(0.06f, 0f), 0.055f, flowerWhite);
                    DrawCircle(p + new Vector2(0f, -0.06f), 0.055f, flowerWhite);
                    DrawCircle(p + new Vector2(0f, 0.06f), 0.055f, flowerWhite);
                    DrawCircle(p, 0.04f, ginkgoGold);
                }
                else
                {
                    // 小溪砾
                    DrawCircle(p, 0.09f, pebbleCol);
                    DrawCircle(p + new Vector2(0.15f, 0.05f), 0.06f, pebbleCol);
                }
            }
        }

        private void DrawWorldFrame(float half)
        {
            var abyssBand = new Color(0.05f, 0.09f, 0.14f, 0.55f);
            var goldOuter = new Color(0.94f, 0.78f, 0.44f, 0.58f);
            var jadeInner = new Color(0.54f, 0.90f, 0.84f, 0.36f);

            DrawRect(new Rect2(-half, -half, half * 2f, half * 2f), abyssBand, false, 0.45f);
            DrawRect(new Rect2(-half, -half, half * 2f, half * 2f), GameDefs.PlaneOutsideTint, false, 0.22f);
            DrawRect(new Rect2(-half + 0.28f, -half + 0.28f, (half - 0.28f) * 2f, (half - 0.28f) * 2f), goldOuter, false, 0.07f);
            DrawRect(new Rect2(-half + 0.58f, -half + 0.58f, (half - 0.58f) * 2f, (half - 0.58f) * 2f), jadeInner, false, 0.045f);

            // 四角古典回纹折角装饰
            Vector2[] corners = { new(-1, -1), new(1, -1), new(1, 1), new(-1, 1) };
            foreach (Vector2 s in corners)
            {
                Vector2 c = new(s.X * (half - 0.28f), s.Y * (half - 0.28f));
                Vector2 dx = new(-s.X, 0f);
                Vector2 dy = new(0f, -s.Y);
                DrawLine(c, c + dx * 2.2f, goldOuter, 0.11f, true);
                DrawLine(c, c + dy * 2.2f, goldOuter, 0.11f, true);
                Vector2 inner = c + (dx + dy) * 0.65f;
                DrawCircle(inner, 0.18f, goldOuter);
            }
        }

        private static Vector2[] MakeRegularPolygon(Vector2 center, float radius, int sides, float startAngle)
        {
            var pts = new Vector2[sides];
            for (int i = 0; i < sides; i++)
                pts[i] = center + Vector2.FromAngle(startAngle + Mathf.Tau * i / sides) * radius;
            return pts;
        }
    }
}
