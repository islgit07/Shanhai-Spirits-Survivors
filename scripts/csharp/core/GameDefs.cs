using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// v0.001 平面化后的集中数值表（数值唯一来源）。四大块：
///   ① 俯视平面世界（世界尺寸 / 障碍地图 / 碰撞层 / 主角移动）
///   ② 随从跟随（环绕落点 + 闲逛 + 越远越快 + 让路 + 分离）
///   ③ 怪物与昼夜波次（追击 / 接触伤害 / 魂魄 / 20 波 / 篝火）
///   ④ 相机与局外成长存档
/// 横板平台时代的常量（重力 / 跳跃 / 方块地图 / 粘液 / 弹床）已随平面化整体移除，见 tag v0.001。
/// </summary>
public static class GameDefs
{
    // ---------------------------------------------------------------- 俯视平面世界（PLANE-001 v0.001）
    // 以篝火为原点的有界正方形地面；按种子散布圆形障碍。无重力 / 无跳跃 / 无平台层。
    public const float WorldHalfSize = 28.0f;          // 世界半宽（格）：可活动范围 [-28, +28]²
    public const int PlaneObstacleCount = 80;          // 障碍对象池容量 = 一张图的挡路物上限（石头 / 水塘 / 枯木共用）
    public const float PlaneObstacleRadiusMin = 0.6f;  // 障碍半径下限（格）
    public const float PlaneObstacleRadiusMax = 1.3f;  // 障碍半径上限（格）
    public const float PlaneObstacleSpacing = 2.0f;    // 障碍之间的最小空隙（格）——主角怪随从都钻得过
    public const float PlaneClearRadius = 5.0f;        // 篝火 / 出生点周围的净空半径（格），障碍不进
    public const float PlaneEdgeMargin = 1.5f;         // 障碍与刷怪点离世界边的最小距离（格）
    public const float PlaneGridStep = 2.0f;           // 地面格线间距（格）
    public const int PlaneSpotAttempts = 12;           // 找空位最多试几次
    public static readonly Color PlaneGroundTint = new(0.985f, 0.985f, 0.975f);     // 地面底色（明亮水墨宣纸）
    public static readonly Color PlaneGridTint = new(0.08f, 0.08f, 0.075f, 0.035f);  // 格线（黑白淡墨线）
    public static readonly Color PlaneObstacleTint = new(0.12f, 0.12f, 0.115f);   // 障碍（焦墨苍岩）
    public static readonly Color PlaneOutsideTint = new(0.72f, 0.72f, 0.70f);    // 世界之外（浅灰墨边）
    public static readonly Color PlaneDayTint = new(1.00f, 1.00f, 0.995f);        // 白天：宣纸清透白光

    /// <summary>把坐标夹回世界内（留 margin 给身体半径）。边界不做碰撞体，各移动体移动后自己调。</summary>
    public static Vector2 ClampToWorld(Vector2 pos, float margin)
    {
        float limit = WorldHalfSize - margin;
        return new Vector2(Mathf.Clamp(pos.X, -limit, limit), Mathf.Clamp(pos.Y, -limit, limit));
    }

    // ---------------------------------------------------------------- 地图内容（PLANE-002 v0.0011）
    // 「预算 + 规则」保证多而不杂：
    //   ① 每种内容都有数量上下限（下面各 *CountMin / *CountMax）；
    //   ② 篝火净空圈（PlaneClearRadius）内什么都不放；
    //   ③ 挡路物两两留空隙：同一形态内 ≥ FormationStoneGap，其余 ≥ PlaneObstacleSpacing——人不会被围死。
    public const int FormationCountMin = 4;           // 每张图的形态数量下限 = 4：石环 / 断墙 / 巨石阵 / 水塘四种各至少一个
    public const int FormationCountMax = 5;           // 上限
    public const float FormationMinDist = 6.0f;       // 形态中心之间的最小距离（格）；实际还要加上两边的自身半径
    public const float FormationStoneGap = 1.0f;      // 同一形态内石头的最小空隙（格）：> 主角直径 0.7，钻得过
    public const float RingRadius = 3.4f;             // 石环半径
    public const float RingOpening = 3.0f;            // 石环开口弧长
    public const int WallStoneCountMin = 4;           // 断墙石头数下限
    public const int WallStoneCountMax = 6;           // 上限
    public const float WallStoneStep = 3.0f;          // 断墙石头间距：> 两块最大石头半径和 1.8 + 形态内空隙 1.0，否则相邻石头会被自己的规则拒掉
    public const int BoulderCountMin = 3;             // 巨石阵石头数下限
    public const int BoulderCountMax = 4;             // 上限
    public const float BoulderSpread = 2.6f;          // 巨石阵石头离簇中心的距离
    public const float PondRadiusMin = 2.0f;          // 水塘半径下限
    public const float PondRadiusMax = 3.0f;          // 上限
    public const int DeadwoodCountMin = 6;            // 可撞碎枯木数量下限
    public const int DeadwoodCountMax = 10;           // 上限
    public const float DeadwoodRadius = 0.7f;         // 枯木碰撞圆半径（格）
    public const float DeadwoodBreakPad = 0.15f;      // 枯木破碎感应区比碰撞圆大多少（撞上就碎，不用顶住）
    public const int ZoneMudCountMin = 3;             // 泥地片数下限
    public const int ZoneMudCountMax = 5;             // 上限
    public const float ZoneMudRadiusMin = 2.0f;
    public const float ZoneMudRadiusMax = 3.5f;
    public const float MudSpeedMul = 0.7f;            // 泥地里的移动倍率（主角与怪一样）
    public const int ZoneSpringCount = 2;             // 灵泉数量（固定 2 个：全图唯一的回血点）
    public const float ZoneSpringRadius = 1.5f;
    public const float SpringHealInterval = 3.0f;     // （旧）灵泉回血间隔（秒）
    public const float SpringAbsorbTime = 3.0f;       // 血盘吸满所需持续站立秒数
    public const float SpringRevertSpeed = 2.0f;      // 离开血盘后进度每秒倒退的倍率（快速退回）
    public const int ZoneThornsCountMin = 3;          // 荆棘片数下限
    public const int ZoneThornsCountMax = 5;          // 上限
    public const float ZoneThornsRadiusMin = 1.2f;
    public const float ZoneThornsRadiusMax = 2.0f;
    public const int ThornsDamage = 1;                // 荆棘每次伤害（主角与怪一样）
    public const float ThornsInterval = 1.0f;         // 荆棘扣血间隔（秒），进入即扣一次
    public const int ZoneWindCountMin = 1;            // 疾风带条数下限
    public const int ZoneWindCountMax = 2;            // 上限
    public const float ZoneWindLengthMin = 8.0f;
    public const float ZoneWindLengthMax = 12.0f;
    public const float ZoneWindWidth = 2.5f;
    public const float WindSpeedMul = 0.4f;           // 疾风带：顺风 +40% / 逆风 −40%（按自身速度算，站着不漂）
    public const float ZoneGap = 0.5f;                // 效果区之间的最小间隔（泥地除外，泥地可以挨着别的）
    public const int ChestCountMin = 2;               // 宝箱数量下限
    public const int ChestCountMax = 3;               // 上限
    public const int ChestSouls = 30;                 // 每个宝箱的魂魄
    public static readonly Vector2 ChestSize = new(0.9f, 0.72f);   // 宝箱贴图归一化到的世界尺寸（chest.png 原图很大）
    public static readonly Color PlanePondTint = new(0.62f, 0.70f, 0.72f);       // 水塘（水墨寒潭）
    public static readonly Color PlaneDeadwoodTint = new(0.24f, 0.24f, 0.22f);   // 枯木（焦墨枯桩）
    public static readonly Color ZoneMudTint = new(0.18f, 0.18f, 0.17f, 0.42f);  // 泥沼（泼墨湿泥）
    public static readonly Color ZoneSpringTint = new(0.70f, 0.78f, 0.80f, 0.52f); // 灵泉（石青水墨泉）
    public static readonly Color ZoneThornsTint = new(0.18f, 0.18f, 0.17f, 0.62f); // 荆棘（焦墨赤棘）
    public static readonly Color ZoneWindTint = new(0.28f, 0.30f, 0.31f, 0.16f);   // 疾风（飞白墨风痕）

    // ---------------------------------------------------------------- 碰撞层
    // 平面口径（2026-12-13 平面化）：地形 / 角色 / 幻灵三层。
    //   LayerSolid  = 障碍：主角与怪都会被挡；
    //   LayerActor  = 主角与怪：主角 mask 含它 → 被怪顶住；怪 mask 不含它 → 怪与怪互不碰撞（为大量刷怪留余量）；
    //   LayerSpirit = 随从：mask = 0，幻灵不与任何东西碰撞（穿障碍穿怪，靠落点散布 + 圆分离保证不重叠）。
    // 怪物 Touch / 魂魄拾取 / 篝火感应区都按 LayerActor 识别角色。
    public const uint LayerSolid = 1u;
    public const uint LayerActor = 4u;
    public const uint LayerSpirit = 8u;

    // ---------------------------------------------------------------- 主角移动（平面）
    // 八方向自由移动：朝输入方向加速、松键刹车，斜走由 Input.GetVector 归一化（不会更快）。
    public static readonly Vector2 MasterSize = new(0.8f, 1.2f);   // 视觉占位尺寸（宽 × 高，脚底为原点）
    public const float MasterBodyRadius = 0.35f;       // 主角脚底碰撞圆半径（格）：节点原点 = 脚底
    public const float MasterMoveSpeed = 8.0f;         // 顶速（格/秒）
    public const float MasterGroundAccel = 90.0f;      // 起步加速：0→满速 ≈0.09s
    public const float MasterGroundDecel = 110.0f;     // 松键刹车：满速→0 ≈0.07s

    // ---------------------------------------------------------------- 随从跟随（SPIRIT-FOLLOW，平面版）
    // 参考 BoneraiserGodot 的随从编队：黄金角环绕落点 + 闲逛漂移 + 越远越快追赶 + 死区停。
    public const float SpiritBodyWidth = 0.62f;        // 随从身体宽（格）：圆分离与落点间距的基准
    public const float SpiritFollowBaseSpeed = 6.4f;   // 落点附近的最低速度
    public const float SpiritFollowCatchUp = 3.0f;     // 每 1 格差距追加的速度（越远越快）
    public const float SpiritFollowMaxSpeed = 16.0f;   // 追赶速度上限（不瞬移）
    public const float SpiritFollowAccel = 80.0f;      // 加速度（跟手）
    public const float SpiritFollowStopRadius = 0.16f; // 落点死区（小于此值不动，防抖）
    public const float SpiritFollowWanderRange = 0.22f;// 闲逛漂移幅度
    public const float SpiritRingRadius = 1.10f;       // 落点环基础半径（格）
    public const float SpiritRingStep = 0.22f;         // 落点半径按序号外扩的档距（格）
    public const float SpiritFollowTeleportDist = 13.0f; // 掉队超过此距离 → 回到主角身边
    public const float SpiritAvoidRadius = 0.85f;      // 贴身兜底：与主角小于此距离 → 径向退开（不叠）
    public const float SpiritYieldLaneLength = 1.90f;  // 让路通道：主角前进方向前方的长度（格）
    public const float SpiritYieldLaneHalfWidth = 0.95f; // 让路通道半宽（格）
    public const float SpiritYieldBehind = 0.60f;      // 让路时退到主角身后的距离（格）
    public const float SpiritYieldMinSpeed = 0.6f;     // 主角速度超过此值才算「在走」（才启用通道让路）
    public const float SpiritPushMargin = 0.12f;       // 硬分离额外余量：提前推开
    public const float SpiritBobHeight = 0.07f;        // 视觉呼吸幅度（只动 Sprite）
    public const string SpiritGroup = "spirit";        // 随从节点组（冒烟 / 查询用）
    // 角色组名：怪物加入 EnemyGroup（查询 / 冒烟用）。
    public const string MasterGroup = "master";
    public const string EnemyGroup = "enemy";

    // ---------------------------------------------------------------- 怪物系统（MONSTER-001 v0.0007，平面版 v0.001）
    // 平面追击怪（enemy_shambler.png）：朝玩家二维直追，被障碍挡住沿切线绕行；接触造成伤害
    // （无敌帧由 Master 消化）。怪与怪、怪与随从互不碰撞，为以后大量刷怪留余量。
    public static readonly Vector2 MonsterSize = new(0.6f, 0.9f);  // 视觉占位尺寸（按高度等比缩放贴图）
    public const float MonsterBodyRadius = 0.30f;      // 怪脚底碰撞圆半径（格）——只是默认值；实际以 monster_shambler.tscn 里的圆为准（编辑器可调），Monster.BodyRadius
    public const int MasterMaxHp = 8;              // 玩家血量（接触一次扣 1，归零死亡回开始页）
    public const float MasterInvulnTime = 1.25f;    // 受击无敌窗口（秒）：窗口内不再扣血
    public const int MonsterContactDamage = 1;     // 接触伤害（每次有效接触扣的血量）
    public const float MonsterMoveSpeed = 2.2f;    // 追击顶速（玩家 8.0：明确追不上；用户实测 3.0 偏高，降为 2.2）
    public const float MonsterStuckTime = 0.3f;    // 想走却走不动多久后开始绕行
    public const float MonsterSteerTime = 0.8f;     // 每次绕行持续多久（期间不再触发）
    public const float MonsterSpawnMinDist = 4.0f; // 刷怪圆环：与玩家的最小距离（格）
    public const float MonsterSpawnMaxDist = 8.0f; // 刷怪圆环：与玩家的最大距离（格）
    public const int MonsterPoolSize = 160;        // 预留死亡淡出与回池周转空间
    public const int MonsterMaxActive = 128;        // 活跃与预警中的怪合计上限
    public const float DeathRestartDelay = 1.0f;   // 玩家死亡后多久出现「确认 · 返回主页」按钮（秒）——先看清 YOU DIED，且防止连按跳过
    public const int MonsterHp = 2;                // 基础怪血量；后续波次按 MonsterHpForWave 增长
    public static int MonsterHpForWave(int wave) => MonsterHp + Mathf.Max(0, (wave - 3) / 4);
    public const int ArmorFirstWave = 2;
    public const int RangedFirstWave = 3;
    public const int SlowFirstWave = 4;
    public const int MonsterArmor = 2;
    public const float RangedReach = 3.0f;
    public const float RangedRadius = 0.85f;
    public const float RangedWindup = 0.9f;
    public const float RangedCooldown = 2.4f;
    public const int RangedDamage = 1;
    public const float ChillDuration = 2f;
    public const float ChillSpeedMul = 0.65f;
    public const float ChillRecovery = 4f;
    public static readonly Color ChillTint = new(0.46f, 0.88f, 1f);

    // ---- 第一批新怪（v0.0014，机制展示优先：数值温和，实测再调）
    public const int ZhengFirstWave = 6;         // 狰 · 蓄力突进
    public const float DashTriggerRange = 4.0f;  // 狰进入蓄力的距离（格）
    public const float DashChargeTime = 0.5f;    // 蓄力停步时长（秒，有 tint 预警）
    public const float DashDuration = 0.4f;      // 冲刺持续（秒）
    public const float DashSpeed = 7.0f;         // 冲刺速度（玩家 8.0，略慢可躲）
    public const float DashCooldown = 3.0f;      // 冲刺冷却（秒）
    public static readonly Color ChargeTint = new(1f, 0.62f, 0.32f);   // 蓄力预警色（橙）
    public const int QinyuanFirstWave = 8;       // 钦原 · 接触中毒
    public const float PoisonDuration = 3f;      // 中毒时长（秒）
    public const float PoisonTickInterval = 1.5f;// 毒伤跳间隔（秒）→ 3 秒共 2 跳
    public const int PoisonDamage = 1;           // 每跳伤害（DoT 绕过无敌帧）
    public static readonly Color PoisonTint = new(0.78f, 0.45f, 1f);    // 中毒染色（紫）
    public const int BifangFirstWave = 10;       // 毕方 · 死亡留火区
    public const float FireZoneRadius = 1.0f;    // 火区半径（格）
    public const float FireZoneDuration = 3f;    // 火区持续（秒）
    public const float FireZoneTickInterval = 1.2f; // 火区灼烧跳间隔（秒）
    public const int FireZoneDamage = 1;         // 火区每跳伤害
    public const int FireZonePoolSize = 12;      // 火区池容量（预实例化，游玩中零 Instantiate）
    public static readonly Color FireZoneTint = new(0.76f, 0.20f, 0.12f); // 火区色（朱砂烬火）

    // ---- 第二批新怪（v0.0014，机制展示优先）
    public const int MengjiFirstWave = 12;       // 孟极 · 潜伏伏击
    public const float LurkTriggerRange = 2.5f;  // 玩家进入此半径才扑出（格）
    public static readonly Color LurkTint = new(0.55f, 0.6f, 0.68f);   // 潜伏色（灰，低调）
    public const int ZiyuFirstWave = 14;         // 足訾 · 号角增益友军
    public const float HornInterval = 3.0f;      // 号角周期（秒）
    public const float HornRadius = 3.0f;        // 号角影响半径（格）
    public const float HornSpeedMul = 1.4f;      // 号角加速倍数
    public const float HornBuffDuration = 2.0f;  // 加速持续（秒，不叠加只刷新）
    public static readonly Color HornTint = new(1f, 0.85f, 0.4f);      // 号角色（金黄）
    public const int ZhujianFirstWave = 16;      // 诸犍 · 周期吼退玩家
    public const float RoarInterval = 4.0f;      // 吼叫周期（秒）
    public const float RoarRadius = 2.0f;        // 吼叫半径（格）
    public const float RoarKnockback = 1.5f;     // 击退距离（格）
    public const float KnockbackDuration = 0.25f;// 击退位移时长（秒）
    public static readonly Color RoarTint = new(0.95f, 0.55f, 0.85f);  // 吼叫色（粉）

    public const float MonsterDeathFadeTime = 0.25f;  // 死亡淡出时长（秒），淡出后回池
    public const int SpiritAttackDamage = 2;       // 随从近战单次伤害（用户指定近战；技能系统由用户后续设计）
    public const float SpiritAttackRange = 1.0f;   // 近战攻击范围（格，随从中心到怪中心）
    public const float SpiritAttackCooldown = 1.0f;// 单只随从的攻击间隔（秒）
    public const float SpiritEngageRange = 4.0f;       // 迎击范围：怪在此距离内随从主动贴近（超出则跟队）
    public const float SpiritEngageMaxOffset = 1.2f;   // 迎击时偏离跟随落点的上限（格）
    public const int SoulPickupPoolSize = 64;      // 魂魄拾取物对象池容量 = 地上同时能放多少枚；满了不丢，新的并入最早的一枚（价值 +1）
    public const int SoulPickupValue = 1;          // 每枚魂魄拾取物加的魂魄数
    public static readonly Vector2 SoulPickupSize = new(0.5f, 0.5f);  // 拾取物贴图等比缩放到的世界尺寸（coin.png 原图很大，必须归一化）

    // ---------------------------------------------------------------- 昼夜波次（NIGHT v0.0008）
    // 节奏循环：白天安静 → 玩家在篝火旁按 E 点燃 → 黑夜 20 波怪一波一波来袭（首波12只，后期平方递增，
    // 不断加怪，波间长休整）→ 玩家随时可在篝火旁长按 E 祈祷（需持续不受伤）→ 天亮：
    // 全场怪消散成魂魄 + 随从三选一弹窗（升级）→ 再按 E 点燃 = 下一夜，波次进度不清零
    // （v0.0009：跨夜接着打；第 20 波清完 = 这一局胜利）。
    public const int NightWaveTotal = 20;             // 一局总波数（首波12只，数量平方增长；20波清完=胜利）
    public const int InitialMonstersPerWave = 12;
    public const int MonstersPerWaveLinear = 3;
    public const int MonstersPerWaveQuadraticDivisor = 4;
    public static int MonstersForWave(int wave) => wave <= 0 ? 0 : InitialMonstersPerWave + wave * MonstersPerWaveLinear + (3 * wave * wave) / MonstersPerWaveQuadraticDivisor;
    public static int WaveBatch(int wave) => 3 + Mathf.CeilToInt(wave / 2f);
    public static float WaveSpawnInterval(int wave) => Mathf.Max(0.55f, 1.05f - 0.025f * (wave - 1));
    public static float WaveSpawnSpread(int wave) => Mathf.Max(0f, (MonstersForWave(wave) - 1) * WaveSpawnInterval(wave));
    public static int WaveInitialBurst(int wave) => Mathf.Min(4, 1 + wave / 3);
    public const float WaveBreatherTime = 5.0f;       // 清波后留出祈祷时间
    public const float CampfireHoldTime = 3.0f;       // 祈祷天亮的长按时长（秒），期间受伤即重置
    public const float CampfireRange = 2.0f;          // 篝火交互半径（格，Area2D 感应区）
    public static readonly Vector2 CampfirePos = Vector2.Zero;      // 篝火位置 = 世界原点（平面净空圈中心）
    public static readonly Vector2 PlayerSpawnPos = new(0f, 1.5f); // 主角出生点：篝火正下方 1.5 格
    public static readonly Color NightBackdropTint = new(0.90f, 0.91f, 0.92f);   // 黑夜世界整体变冷但保持可读亮度
    public const float VictoryRestartDelay = 3.0f;   // 胜利定格时长（秒），之后切回开始页

    // ---------------------------------------------------------------- 局内等级（RUN-LEVEL，v0.0011 内）
    // 经验与魂魄是两套东西：经验 = 杀怪立刻到手（被随从打死 / 被荆棘扎死）；魂魄 = 掉在地上、走过去捡才算你的。
    // 天亮消散的怪不算杀怪：不掉经验，只掉魂魄。
    // 20 波不重打共 3015 只（12 + 3k + 3k²/4），经验仍按实际击杀结算。
    public const int LevelXpPerKill = 1;      // 每杀一只怪的经验
    public const int LevelXpBase = 25;        // 1 → 2 级所需经验
    public const int LevelXpStep = 15;        // 每升一级，下一级所需经验再加多少
    public const int LevelMax = 30;           // 等级上限（到了就不再累积）

    // ---------------------------------------------------------------- 手感与反馈（FEEL-001 v0.0012）
    // 刷怪预警：怪出现前 MonsterSpawnWarnTime 秒，落点上有一个闪烁的红叉——玩家来得及躲开。
    public const float MonsterSpawnWarnTime = 0.8f;   // 预警叉停留多久后怪才出现（秒）
    public const float WarnBlinkRate = 10f;           // 预警叉闪烁速度（弧度 / 秒）
    public const float WarnMarkerSize = 0.55f;        // 预警叉半边长（格）
    public static readonly Color WarnTint = new(0.12f, 0.12f, 0.115f, 0.88f);
    // 宝箱：随机给魂魄（= 金币）或回血
    public const float ChestHealChance = 0.5f;        // 开到回血的概率（其余给 ChestSouls 魂魄）
    public const int ChestHealAmount = 2;             // 回血宝箱回几血（满血时开到回血改给魂魄，不浪费）
    // 篝火交互提示：走进篝火旁，头顶出现按键提示（键鼠 = E，手柄 = A）
    public static readonly Vector2 CampfirePromptOffset = new(0f, -1.35f);   // 提示离篝火中心的偏移（格）
    public const string PromptKeyInteract = "E";
    public const string PromptPadInteract = "A";
    // 主角受击：屏幕轻震 + 红色闪屏 + 主角染红闪烁
    public const float PlayerHitShakeTime = 0.25f;    // 震动持续（秒）
    public const float PlayerHitShakeStrength = 0.16f;// 震动幅度（格，随时间线性衰减）
    public const float PlayerHitFlashTime = 0.3f;     // 红闪淡出时长（秒）
    public static readonly Color HurtFlashTint = new(0.12f, 0.12f, 0.115f, 0.22f);
    public static readonly Color MasterHurtTint = new(0.32f, 0.32f, 0.30f, 1f);
    // 怪物死亡：缩小淡出之外，原地炸开一小团粒子
    public const int MonsterDeathBurstCount = 10;     // 粒子数
    public const float MonsterDeathBurstLife = 0.35f; // 粒子寿命（秒）
    public static readonly Color MonsterDeathBurstTint = new(0.10f, 0.10f, 0.095f, 0.80f);

    // ---------------------------------------------------------------- 相机
    public const float CameraViewHalfHeight = 6.5f;
    public const float CameraSmooth = 6.0f;

    // ---------------------------------------------------------------- v0.0005 成长 / 存档（第 3 块）
    // 魂魄 = 怪物死亡掉落物（用户定义：「金币换了个名字」）。
    public const int InitialSouls = 300;
    // ---- 商人（v0.0019+）：每昼（一次天黑→天亮循环）4 件货，每件当昼限购 1 次；白天从屏外赶来，天黑跑走
    public const int MerchantDailyStock = 4;               // 每昼上架货物件数
    public const int MerchantDailyStockPerItem = 1;        // 每件货当昼限购数
    public const float MerchantInteractRadius = 1.8f;      // 靠近商人的交互距离（格）
    public static readonly Vector2 MerchantHomeOffset = new(2.4f, 0.6f);   // 商人相对篝火的位置（篝火右侧，净空圈内）
    public static readonly Vector2 MerchantArriveDir = new(0.96f, -0.28f); // 白天商人从屏幕右上方小跑赶来的方向
    public const float MerchantArriveStartDist = 14.5f;    // 白天入场起点距摊位距离（> 16:9 视野半宽 11.55，确保屏外进场）
    public const float MerchantArriveSpeed = 12.0f;        // 白天商人赶来摊位的速度（格/秒）
    public const float MerchantArriveSlowRadius = 2.2f;    // 靠近摊位多少格开始平滑收步
    public const float MerchantFleeSpeed = 30f;            // 天黑后商人逃跑速度（格/秒，足够快速出视野）
    public const float MerchantFleeHideDist = 16f;         // 离玩家超过该距离后隐藏（出视野）
    public const float GalgameTypewriterSpeed = 56f;       // Galgame 对话逐字显现速度（字/秒）
    // 随从局外成长：本命各自继承存档的初始数值，只在局外界面升级；局内玩法留后续块。
    public const int GrowthBaseLevel = 1;
    public const int GrowthBaseHp = 100;
    public const int GrowthBaseAttack = 10;
    public const int GrowthBaseAgility = 5;
    public const int GrowthStepLevel = 1;     // 初始等级每次 +1
    public const int GrowthStepHp = 10;       // 初始血量每次 +10
    public const int GrowthStepAttack = 2;    // 初始攻击每次 +2
    public const int GrowthStepAgility = 2;   // 初始敏捷每次 +2
    public const int GrowthMaxStep = 20;      // 单项最多加 20 级（防无限点）
    public const int GrowthStepCost = 50;     // 每加一级消耗魂魄

    // ---------------------------------------------------------------- FATE-001 灵兽与本命（v0.0021）
    // 灵兽线：N → R → SR → SSR，两只同名同稀有度合成一只高一档；下标 = (int)BeastRarity。
    // 数值内容为平衡起点（用户定规则，具体数字实测后在这里调）。
    public const int BeastMaxSlots = 6;                        // 队伍格数（RunRoster.MaxSlots 与它一致）
    public const int BeastSpecialMinRarity = 1;                // 特殊技能从 R（=1）起生效
    public static readonly int[] BeastDamage = { 2, 3, 4, 6 };            // 近战每次伤害
    public static readonly float[] BeastCooldown = { 1.0f, 0.85f, 0.7f, 0.55f };   // 近战间隔（秒）
    public static readonly float[] BeastRange = { 1.0f, 1.1f, 1.2f, 1.35f };       // 近战射程（格）
    // 吞噬（饕餮）：这只灵兽打死的怪给主角回血
    public static readonly int[] DevourHeal = { 0, 1, 1, 2 };
    // 迷雾（烛龙）：周期性让周围敌怪丢失目标（冷却 / 持续 / 半径，格）
    public static readonly float[] MistCooldown = { 0f, 14f, 11f, 9f };
    public static readonly float[] MistDuration = { 0f, 2.5f, 3.5f, 4.5f };
    public static readonly float[] MistRadius = { 0f, 3.2f, 4.0f, 5.0f };
    // 颠倒（穷奇）：命中概率让怪倒戈一段时间
    public static readonly float[] CharmChance = { 0f, 0.18f, 0.28f, 0.40f };
    public static readonly float[] CharmDuration = { 0f, 4f, 5f, 7f };
    public const int CharmBonusHp = 2;                         // 颠倒倒戈时补的生命
    // 倒戈单位（怪打怪）：追最近的敌怪、贴身互殴；被围殴掉血更快，打死即消失
    public const float AllyMoveSpeed = 2.2f;
    public const float AllyEngageRange = 7.0f;                 // 多远内有敌怪就上去打
    public const float AllyFollowDist = 2.4f;                  // 没敌怪时跟主角的距离
    public const float AllyStrikeRange = 0.75f;
    public const float AllyStrikeInterval = 0.8f;
    public const int AllyStrikeAmount = 1;
    public const float AllyHurtInterval = 1.0f;                // 贴身有敌怪时每隔这么久挨 1 下
    public const int AllyHurtStackMax = 3;                     // 最多按 3 只围殴计
    public const int AllyHurtAmount = 1;
    // 主角技能（本命树，局内；Lv1 有 1 点技能点，之后每升 1 级 +1 点，每局从零开始）
    public const float FatePowerMul = 1.4f;                    // 效果支每格：持续 ×1.4（穷奇 = 收服单位生命 +50%）
    public const float FatePowerHpMul = 1.5f;
    public const float FateHasteMul = 0.8f;                    // 冷却支每格：冷却 ×0.8
    // 吸血（饕餮）：一段时间内被击杀的怪给主角回血
    public const float LifestealDuration = 5.0f;
    public const float LifestealCooldown = 20.0f;
    public const int LifestealHeal = 1;
    public const int LifestealUltHeal = 2;                     // 顶层大强化：每次击杀回血翻倍
    public const float LifestealUltDurationMul = 1.5f;         // 顶层大强化：持续再 +50%
    // 隐形（烛龙）：怪丢失目标看不到你
    public const float InvisibleDuration = 4.0f;
    public const float InvisibleCooldown = 25.0f;
    public const float InvisibleUltDurationMul = 1.5f;         // 顶层大强化：持续再 +50%
    public const float InvisibleUltSpeedMul = 1.3f;            // 顶层大强化：隐形期间移速 +30%
    public const float UnseenAlpha = 0.38f;                    // 隐形时本体透明度
    // 吸收（穷奇）：收服一只普通怪成为己方单位，有血量，被打死就消失
    public const float RecruitCooldown = 30.0f;
    public const float RecruitRange = 6.0f;
    public const int RecruitMaxAllies = 2;                     // 同时最多几个收服单位
    public const int RecruitBonusHp = 6;                       // 收服时补的生命
    public const float RecruitUltRangeMul = 1.6f;              // 顶层大强化：范围 ×1.6
    public const int RecruitUltExtraAllies = 1;                // 顶层大强化：同时上限 +1
    public const float RecruitUltCooldownMul = 0.75f;          // 顶层大强化：冷却 −25%
}
