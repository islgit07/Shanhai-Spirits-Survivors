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
    private ShaderMaterial? _groundMat;
    private GridLines _grid = null!;
    private InkLandscape _landscape = null!;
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
        // 地面（古旧水墨宣纸 shader + PlaneGroundTint 叠色）
        _ground = ArtBank.MakeBox(
            new Vector2(GameDefs.WorldHalfSize, GameDefs.WorldHalfSize) * 2f, GameDefs.PlaneGroundTint);
        var groundShader = GD.Load<Shader>("res://shaders/ink_ground.gdshader");
        if (groundShader != null)
        {
            _groundMat = new ShaderMaterial { Shader = groundShader };
            _ground.Material = _groundMat;
        }
        AddChild(_ground);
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
        _groundMat?.SetShaderParameter("world_seed", (float)(seed & 4095));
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
            Color shadow = new(0.08f, 0.08f, 0.075f, 0.12f);
            Color edge = new(0.08f, 0.08f, 0.075f, 0.50f);
            Color face = new(0.72f, 0.72f, 0.70f, 0.82f);
            Color light = new(0.98f, 0.98f, 0.97f, 0.68f);
            DrawCircle(new Vector2(0.10f, 0.14f), 0.92f, shadow);
            var faceShape = new[]
            {
                new Vector2(-0.74f, 0.10f), new Vector2(-0.40f, -0.70f),
                new Vector2(0.32f, -0.62f), new Vector2(0.76f, 0.20f),
                new Vector2(0.32f, 0.72f), new Vector2(-0.52f, 0.60f),
            };
            DrawColoredPolygon(faceShape, face);
            DrawColoredPolygon(new[] { new Vector2(-0.40f, -0.70f), new Vector2(0.32f, -0.62f), new Vector2(0.05f, -0.06f), new Vector2(-0.54f, 0.08f) }, light);
            DrawArc(Vector2.Zero, 0.90f, 0.30f + phase, 5.55f + phase, 20, edge, 0.065f, true);
            DrawLine(new Vector2(-0.34f, -0.56f), new Vector2(-0.08f, -0.10f), edge, 0.045f, true);
            DrawLine(new Vector2(-0.08f, -0.10f), new Vector2(0.30f, 0.28f), edge, 0.04f, true);
            DrawCircle(Vector2.FromAngle(1.1f + (phase % 1.4f)) * 0.72f, 0.07f, new Color(0.08f, 0.08f, 0.075f, 0.30f));
        }


        private void DrawPondDetail(float phase)
        {
            Color edge = new(0.08f, 0.08f, 0.075f, 0.38f);
            Color water = new(0.68f, 0.76f, 0.78f, 0.58f);
            Color paper = new(0.98f, 0.98f, 0.97f, 0.62f);
            DrawCircle(new Vector2(0.08f, 0.10f), 0.96f, new Color(0.08f, 0.08f, 0.075f, 0.08f));
            DrawCircle(Vector2.Zero, 0.88f, water);
            DrawArc(Vector2.Zero, 0.92f, phase, phase + 5.7f, 36, edge, 0.065f, true);
            DrawArc(Vector2.Zero, 0.62f, 0.1f, 5.7f, 30, paper, 0.035f, true);
            Vector2 pad = Vector2.FromAngle(phase) * 0.40f;
            DrawCircle(pad, 0.20f, new Color(0.08f, 0.08f, 0.075f, 0.18f));
            DrawArc(pad, 0.20f, 0.3f, 5.9f, 16, edge, 0.025f, true);
            DrawCircle(pad + new Vector2(0.08f, -0.08f), 0.055f, paper);
            DrawArc(new Vector2(-0.16f, 0.12f), 0.28f, 0.4f, 2.5f, 16, paper, 0.028f, true);
        }


        private void DrawDeadwoodDetail(float phase)
        {
            Color shadow = new(0.08f, 0.08f, 0.075f, 0.12f);
            Color edge = new(0.08f, 0.08f, 0.075f, 0.56f);
            Color wood = new(0.62f, 0.62f, 0.59f, 0.78f);
            Color paper = new(0.98f, 0.98f, 0.97f, 0.58f);
            DrawCircle(new Vector2(0.10f, 0.14f), 0.90f, shadow);
            DrawCircle(Vector2.Zero, 0.72f, wood);
            DrawArc(Vector2.Zero, 0.84f, 0f, Mathf.Tau, 24, edge, 0.10f, true);
            DrawArc(Vector2.Zero, 0.50f, 0.2f, 5.8f, 20, edge, 0.035f, true);
            DrawArc(Vector2.Zero, 0.30f, 0.9f, 6.3f, 16, edge, 0.03f, true);
            DrawCircle(Vector2.Zero, 0.085f, edge);
            Vector2 crackDir = Vector2.FromAngle(phase);
            DrawLine(Vector2.Zero, crackDir * 0.66f, edge, 0.045f, true);
            Vector2 twigStart = Vector2.FromAngle(phase + 2.4f) * 0.72f;
            Vector2 twigEnd = twigStart + Vector2.FromAngle(phase + 2.1f) * 0.36f;
            DrawLine(twigStart, twigEnd, edge, 0.06f, true);
            DrawCircle(twigEnd, 0.09f, paper);
        }

    }

    /// <summary>地面水墨画卷景观层：泼墨山脉浅晕 + 干笔皴擦山脊 + 乌丝栏细格 + 水墨八卦古坛 + 墨竹落梅点苔 + 卷轴回纹框（一次性 _Draw）。</summary>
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

            // 1) 泼墨与赭石淡染地貌（浓淡墨分五彩，净空圈外舒展铺陈）
            Color[] washColors =
            {
                new(0.14f, 0.12f, 0.10f, 0.11f), // 淡宿墨晕
                new(0.46f, 0.37f, 0.26f, 0.10f), // 浅赭石染
                new(0.22f, 0.26f, 0.25f, 0.09f), // 花青石绿薄晕
                new(0.92f, 0.87f, 0.76f, 0.13f), // 宣纸云雾留白
            };
            for (int i = 0; i < 46; i++)
            {
                var pos = new Vector2(vrng.RandfRange(-half + 3f, half - 3f), vrng.RandfRange(-half + 3f, half - 3f));
                if (pos.Length() < GameDefs.PlaneClearRadius + 1.5f) continue;
                float r = vrng.RandfRange(2.8f, 6.4f);
                DrawCircle(pos, r, washColors[i % washColors.Length]);
            }

            // 干笔折带皴地脉笔触（古画山脊走势线，纯地面不挡路）
            var ridgeInk = new Color(0.12f, 0.10f, 0.08f, 0.15f);
            for (int i = 0; i < 22; i++)
            {
                var p0 = new Vector2(vrng.RandfRange(-half + 4f, half - 4f), vrng.RandfRange(-half + 4f, half - 4f));
                if (p0.Length() < GameDefs.PlaneClearRadius + 2.2f) continue;
                float ang = vrng.RandfRange(-0.55f, 0.55f);
                Vector2 p1 = p0 + Vector2.FromAngle(ang) * vrng.RandfRange(1.8f, 3.6f);
                Vector2 p2 = p1 + Vector2.FromAngle(ang + vrng.RandfRange(-0.45f, 0.45f)) * vrng.RandfRange(1.2f, 2.6f);
                DrawLine(p0, p1, ridgeInk, 0.11f, true);
                DrawLine(p1, p2, new Color(ridgeInk.R, ridgeInk.G, ridgeInk.B, 0.09f), 0.07f, true);
            }

            // 2) 古卷乌丝栏极淡暗格线（保留空间移动参照感）
            var color = GameDefs.PlaneGridTint;
            for (float v = -half + step; v < half; v += step)
            {
                DrawLine(new Vector2(v, -half), new Vector2(v, half), color);
                DrawLine(new Vector2(-half, v), new Vector2(half, v), color);
            }

            // 3) 中央篝火水墨八卦古坛 + 四方水墨残石踏步 + 朱砂阵印
            DrawSanctuaryCourtyard();

            // 4) 原野写意小品：墨竹叶簇、焦墨枯苇、朱砂红梅落叶、飞白苔点
            DrawMeadowDetails(vrng, half);

            // 5) 山海长卷装裱双栏墨框 + 四角朱砂印记
            DrawWorldFrame(half);
        }

        private void DrawSanctuaryCourtyard()
        {
            Vector2 c = GameDefs.CampfirePos;
            float r = GameDefs.PlaneClearRadius - 0.24f;
            Color wash = new(0.08f, 0.08f, 0.075f, 0.055f);
            Color ink = new(0.08f, 0.08f, 0.075f, 0.36f);
            Color soft = new(0.08f, 0.08f, 0.075f, 0.12f);
            DrawCircle(c + new Vector2(0.12f, 0.18f), r, wash);
            DrawArc(c, r, 0.08f, Mathf.Tau - 0.16f, 96, ink, 0.07f, true);
            DrawArc(c, r - 0.32f, 0.2f, Mathf.Tau - 0.2f, 96, soft, 0.035f, true);
            DrawArc(c, 2.45f, 0f, Mathf.Tau, 64, ink, 0.045f, true);
            // 太极式中心圆，给篝火一个干净的中国风视觉锚点。
            DrawCircle(c, 1.18f, new Color(0.98f, 0.98f, 0.97f, 0.68f));
            DrawCircle(c + new Vector2(0f, -0.29f), 0.59f, new Color(0.08f, 0.08f, 0.075f, 0.72f));
            DrawCircle(c + new Vector2(0f, 0.29f), 0.59f, new Color(0.98f, 0.98f, 0.97f, 0.72f));
            DrawCircle(c + new Vector2(0f, -0.29f), 0.10f, new Color(0.98f, 0.98f, 0.97f, 0.88f));
            DrawCircle(c + new Vector2(0f, 0.29f), 0.10f, new Color(0.08f, 0.08f, 0.075f, 0.82f));
            // 四道留白步线，暗示方位与水脉，不堆叠装饰块。
            foreach (Vector2 dir in new[] { Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down })
            {
                Vector2 a = c + dir * (r + 0.20f);
                Vector2 b = c + dir * (r + 2.40f);
                DrawLine(a, b, new Color(0.08f, 0.08f, 0.075f, 0.10f), 0.08f, true);
                DrawLine(a + new Vector2(-dir.Y, dir.X) * 0.18f, b + new Vector2(-dir.Y, dir.X) * 0.18f,
                    new Color(0.08f, 0.08f, 0.075f, 0.045f), 0.035f, true);
            }
            Vector2 stall = c + GameDefs.MerchantHomeOffset;
            DrawCircle(stall, 0.62f, new Color(0.08f, 0.08f, 0.075f, 0.07f));
            DrawArc(stall, 0.72f, 0.15f, Mathf.Pi - 0.15f, 32, new Color(0.08f, 0.08f, 0.075f, 0.25f), 0.045f, true);
        }


        private void DrawMeadowDetails(RandomNumberGenerator vrng, float half)
        {
            // 留白优先的极简写意，只保留少量远景草痕和墨点，避免地图像贴满了装饰贴纸。
            Color ink = new(0.08f, 0.08f, 0.075f, 0.22f);
            Color faint = new(0.08f, 0.08f, 0.075f, 0.11f);
            for (int i = 0; i < 72; i++)
            {
                Vector2 p = new(vrng.RandfRange(-half + 1.5f, half - 1.5f), vrng.RandfRange(-half + 1.5f, half - 1.5f));
                if (p.Length() < GameDefs.PlaneClearRadius + 1.1f) continue;
                float lean = vrng.RandfRange(-0.18f, 0.18f);
                DrawLine(p, p + new Vector2(lean, -vrng.RandfRange(0.18f, 0.34f)), (i % 3 == 0) ? ink : faint, 0.045f, true);
                if (i % 4 == 0) DrawCircle(p + new Vector2(0.16f, 0.05f), 0.035f, ink);
            }
        }


        private void DrawWorldFrame(float half)
        {
            Color outer = new(0.08f, 0.08f, 0.075f, 0.30f);
            Color inner = new(0.08f, 0.08f, 0.075f, 0.12f);
            DrawRect(new Rect2(-half, -half, half * 2f, half * 2f), outer, false, 0.22f);
            DrawRect(new Rect2(-half + 0.34f, -half + 0.34f, (half - 0.34f) * 2f, (half - 0.34f) * 2f), inner, false, 0.05f);
            // 四角只留两笔干墨，不再使用跳出的朱砂印记。
            foreach (Vector2 sign in new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f) })
            {
                Vector2 c = sign * (half - 0.34f);
                DrawLine(c, c + new Vector2(-sign.X * 1.3f, 0f), outer, 0.07f, true);
                DrawLine(c, c + new Vector2(0f, -sign.Y * 1.3f), outer, 0.07f, true);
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

    /// <summary>
    /// 水墨地图的远景层。它只画不碰撞，不改变刷怪、寻路或可通行规则。
    /// 远山压住世界边缘，墨溪给地图一条可识别的视觉主轴，竹林 / 亭台 / 流雾提供远近层次。
    /// 所有位置都由地图种子生成，避免重开同种子时地貌构图漂移。
    /// </summary>
    private sealed partial class InkLandscape : Node2D
    {
        private const int MistCount = 10;
        private const int BambooCount = 8;
        private const int ShrineCount = 4;
        private const int RiverPointCount = 9;
        private const int MountainPointCount = 17;

        private readonly Vector2[] _mist = new Vector2[MistCount];
        private readonly float[] _mistRadius = new float[MistCount];
        private readonly float[] _mistPhase = new float[MistCount];
        private readonly Vector2[] _bamboo = new Vector2[BambooCount];
        private readonly float[] _bambooScale = new float[BambooCount];
        private readonly float[] _bambooLean = new float[BambooCount];
        private readonly Vector2[] _shrines = new Vector2[ShrineCount];
        private readonly Vector2[] _river = new Vector2[RiverPointCount];
        private readonly Vector2[] _riverLeft = new Vector2[RiverPointCount];
        private readonly Vector2[] _riverRight = new Vector2[RiverPointCount];
        private readonly Vector2[] _mountainFar = new Vector2[MountainPointCount];
        private readonly Vector2[] _mountainNear = new Vector2[MountainPointCount];
        private readonly Vector2[] _mountainFarPolygon = new Vector2[MountainPointCount + 2];
        private readonly Vector2[] _mountainNearPolygon = new Vector2[MountainPointCount + 2];
        private readonly Vector2[] _mountainFarRidge = new Vector2[MountainPointCount];
        private readonly Vector2[] _mountainNearRidge = new Vector2[MountainPointCount];
        private readonly RandomNumberGenerator _rng = new();
        private float _time;
        private bool _hasSeed;

        public override void _Ready()
        {
            SetProcess(false);
        }

        public void SetVisualSeed(int seed)
        {
            _time = 0f;
            _rng.Seed = unchecked((ulong)(uint)seed * 747796405UL + 2891336453UL);
            BuildRiver();
            BuildMountains();
            BuildBamboo();
            BuildShrines();
            BuildMist();
            _hasSeed = true;
            SetProcess(true);
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (!Visible) return;
            _time += (float)delta;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (!_hasSeed) return;
            float half = GameDefs.WorldHalfSize;
            DrawMountainRange(_mountainFarPolygon, _mountainFarRidge, new Color(0.10f, 0.09f, 0.08f, 0.13f));
            DrawMountainRange(_mountainNearPolygon, _mountainNearRidge, new Color(0.07f, 0.06f, 0.055f, 0.20f));
            DrawRiver();
            DrawBambooGroves();
            DrawShrines();
            DrawMist(half);
        }

        private void BuildRiver()
        {
            // 墨溪沿地图下半部蜿蜒，避开篝火净空圈，作为远景主轴而非新的碰撞地形。
            float baseY = _rng.RandfRange(10.5f, 14.5f);
            for (int i = 0; i < RiverPointCount; i++)
            {
                float t = i / (float)(RiverPointCount - 1);
                float x = Mathf.Lerp(-GameDefs.WorldHalfSize - 3.5f, GameDefs.WorldHalfSize + 3.5f, t);
                float y = baseY + Mathf.Sin(t * Mathf.Pi * 1.25f + _rng.RandfRange(-0.35f, 0.35f)) * 3.0f;
                _river[i] = new Vector2(x, y);
                _riverLeft[i] = _river[i] + new Vector2(0f, -0.44f);
                _riverRight[i] = _river[i] + new Vector2(0f, 0.44f);
            }
        }

        private void BuildMountains()
        {
            float half = GameDefs.WorldHalfSize;
            for (int i = 0; i < MountainPointCount; i++)
            {
                float x = Mathf.Lerp(-half - 2f, half + 2f, i / (float)(MountainPointCount - 1));
                float farY = -half + 1.5f + _rng.RandfRange(0.8f, 2.8f);
                float nearY = -half + 0.4f + _rng.RandfRange(0.7f, 2.2f);
                _mountainFar[i] = new Vector2(x, farY);
                _mountainNear[i] = new Vector2(x, nearY);
                _mountainFarRidge[i] = _mountainFar[i];
                _mountainNearRidge[i] = _mountainNear[i];
            }
            _mountainFarPolygon[^2] = new Vector2(half + 3f, -half - 0.1f);
            _mountainFarPolygon[^1] = new Vector2(-half - 3f, -half - 0.1f);
            _mountainNearPolygon[^2] = new Vector2(half + 3f, -half - 0.1f);
            _mountainNearPolygon[^1] = new Vector2(-half - 3f, -half - 0.1f);
            for (int i = 0; i < MountainPointCount; i++)
            {
                _mountainFarPolygon[i] = _mountainFar[i];
                _mountainNearPolygon[i] = _mountainNear[i];
            }
        }

        private void BuildBamboo()
        {
            int placed = 0;
            for (int attempt = 0; attempt < 400 && placed < BambooCount; attempt++)
            {
                var p = new Vector2(
                    _rng.RandfRange(-GameDefs.WorldHalfSize + 2f, GameDefs.WorldHalfSize - 2f),
                    _rng.RandfRange(-GameDefs.WorldHalfSize + 2f, GameDefs.WorldHalfSize - 2f));
                if (p.Length() < GameDefs.PlaneClearRadius + 2.5f) continue;
                _bamboo[placed] = p;
                _bambooScale[placed] = _rng.RandfRange(0.72f, 1.25f);
                _bambooLean[placed] = _rng.RandfRange(-0.22f, 0.22f);
                placed++;
            }
            while (placed < BambooCount)
            {
                _bamboo[placed] = new Vector2(18f + placed * 0.6f, -18f + placed * 0.4f);
                _bambooScale[placed] = 0.9f;
                _bambooLean[placed] = 0f;
                placed++;
            }
        }

        private void BuildShrines()
        {
            Vector2[] anchors =
            {
                new(-18f, -17f), new(18f, -18f), new(-19f, 18f), new(19f, 17f),
            };
            for (int i = 0; i < ShrineCount; i++)
            {
                Vector2 jitter = new(_rng.RandfRange(-1.8f, 1.8f), _rng.RandfRange(-1.8f, 1.8f));
                _shrines[i] = anchors[i] + jitter;
            }
        }

        private void BuildMist()
        {
            int placed = 0;
            for (int attempt = 0; attempt < 500 && placed < MistCount; attempt++)
            {
                var p = new Vector2(
                    _rng.RandfRange(-GameDefs.WorldHalfSize + 3f, GameDefs.WorldHalfSize - 3f),
                    _rng.RandfRange(-GameDefs.WorldHalfSize + 3f, GameDefs.WorldHalfSize - 3f));
                if (p.Length() < GameDefs.PlaneClearRadius + 1.3f) continue;
                _mist[placed] = p;
                _mistRadius[placed] = _rng.RandfRange(0.55f, 1.55f);
                _mistPhase[placed] = _rng.RandfRange(0f, Mathf.Tau);
                placed++;
            }
            while (placed < MistCount)
            {
                _mist[placed] = new Vector2(-20f + placed, 12f);
                _mistRadius[placed] = 0.8f;
                _mistPhase[placed] = placed;
                placed++;
            }
        }

        private void DrawMountainRange(Vector2[] polygon, Vector2[] ridge, Color color)
        {
            DrawColoredPolygon(polygon, color);
            DrawPolyline(ridge, new Color(0.08f, 0.08f, 0.075f, color.A * 0.85f), 0.045f, true);
        }


        private void DrawRiver()
        {
            Color bank = new(0.08f, 0.08f, 0.075f, 0.12f);
            Color water = new(0.22f, 0.24f, 0.25f, 0.12f);
            Color light = new(0.98f, 0.98f, 0.97f, 0.48f);
            DrawPolyline(_riverLeft, bank, 0.10f, true);
            DrawPolyline(_riverRight, bank, 0.10f, true);
            DrawPolyline(_river, water, 0.56f, true);
            DrawPolyline(_river, light, 0.035f, true);
            for (int i = 1; i < _river.Length - 1; i += 3)
            {
                Vector2 p = _river[i] + new Vector2(Mathf.Sin(_time * 0.42f + i) * 0.18f, 0.08f);
                DrawArc(p, 0.18f, 0.1f, 2.6f, 12, new Color(light, 0.52f), 0.025f, true);
            }
        }


        private void DrawBambooGroves()
        {
            Color stem = new(0.08f, 0.08f, 0.075f, 0.28f);
            Color leaf = new(0.08f, 0.08f, 0.075f, 0.18f);
            for (int i = 0; i < _bamboo.Length; i++)
            {
                Vector2 p = _bamboo[i];
                float scale = _bambooScale[i];
                Vector2 top = p + new Vector2(_bambooLean[i], -1.75f * scale);
                DrawLine(p, top, stem, 0.06f * scale, true);
                DrawLine(top, top + new Vector2(-0.5f * scale, 0.10f), leaf, 0.035f * scale, true);
                DrawLine(top, top + new Vector2(0.42f * scale, 0.16f), leaf, 0.035f * scale, true);
            }
        }


        private void DrawShrines()
        {
            Color ink = new(0.08f, 0.08f, 0.075f, 0.30f);
            Color paper = new(0.98f, 0.98f, 0.97f, 0.58f);
            foreach (Vector2 p in _shrines)
            {
                DrawCircle(p + new Vector2(0.08f, 0.12f), 0.56f, new Color(0.08f, 0.08f, 0.075f, 0.08f));
                DrawLine(p + new Vector2(-0.42f, 0.32f), p + new Vector2(0.42f, 0.32f), ink, 0.07f, true);
                DrawLine(p + new Vector2(-0.30f, -0.02f), p + new Vector2(0.30f, -0.02f), ink, 0.06f, true);
                DrawLine(p + new Vector2(-0.34f, -0.30f), p + new Vector2(0.34f, -0.30f), ink, 0.07f, true);
                DrawCircle(p + new Vector2(0f, -0.12f), 0.13f, paper);
            }
        }


        private void DrawMist(float half)
        {
            Color wash = new(0.98f, 0.98f, 0.97f, 0.055f);
            Color edge = new(0.08f, 0.08f, 0.075f, 0.07f);
            for (int i = 0; i < _mist.Length; i++)
            {
                Vector2 drift = new(Mathf.Sin(_time * 0.10f + _mistPhase[i]) * 0.26f,
                    Mathf.Cos(_time * 0.08f + _mistPhase[i] * 1.3f) * 0.14f);
                Vector2 p = _mist[i] + drift;
                if (Mathf.Abs(p.X) > half || Mathf.Abs(p.Y) > half) continue;
                float radius = _mistRadius[i] * (0.94f + 0.06f * Mathf.Sin(_time * 0.25f + _mistPhase[i]));
                DrawCircle(p, radius, wash);
                DrawArc(p + new Vector2(radius * 0.18f, 0f), radius * 0.78f, 0.2f, 2.6f, 16, edge, 0.025f, true);
            }
        }

    }
}
