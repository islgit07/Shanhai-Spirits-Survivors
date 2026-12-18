using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// 灵兽实体（v0.0005，FATE-001 v0.0021 接上稀有度）。第 2 块只管「长什么样」，SPIRIT-FOLLOW 给它接上跟随组件：
///
/// · 根节点是 CharacterBody2D + CapsuleShape2D —— 保留真实碰撞体形状（占位 / 冒烟核对用），
///   但 mask = 0：平面版幻灵不参与物理碰撞，穿障碍穿怪，位置由 SpiritFollow 直接积分。
/// · 跟随行为在子节点 Follow（SpiritFollow）里，UI 预览不启用它，所以选择页里实体静止不动。
/// · 外观仍来自 spirit_pet.tscn 的 Sprite2D（pet.png 占位），换美术只改场景贴图，代码不动。
/// · 碰撞体尺寸固定，Sprite 缩放只影响视觉——两者解耦，换成任意比例的美术都不会改变角色占位。
/// · 稀有度（N/R/SR/SSR）决定近战数值与特殊技能强弱：数值在 GameDefs.Beast*，由 RunRoster 同步进来。
/// · 迷雾（烛龙）：R 起周期性展开一圈雾，雾内敌怪丢失目标；雾圈用 _Draw 画（不建节点）。
/// </summary>
[GlobalClass]
public partial class SpiritPet : CharacterBody2D
{
    /// <summary>占位贴图在场景里引用的路径（供静态自检 / 冒烟核对「确实来自 pet.png」）。</summary>
    public const string PetArtPath = "res://assets/art/pet.png";

    [ExportGroup("外观")]

    /// <summary>迷雾圈颜色（编辑器里调）。</summary>
    [Export] public Color MistColor { get; set; } = new(0.62f, 0.78f, 1f, 0.22f);

    private Sprite2D _sprite = null!;
    private Vector2 _baseScale = Vector2.One;
    private bool _hasBaseScale;   // 进树后才知道场景里的基准缩放；在那之前不许动 Scale

    /// <summary>本实例对应的灵兽 Id（未 Setup 前为空）。</summary>
    public string SpiritId { get; private set; } = "";
    /// <summary>显示名（本命取定义卡 DisplayName，其余取灵兽名单）。</summary>
    public string DisplayName { get; private set; } = "";
    /// <summary>稀有度 0=N 1=R 2=SR 3=SSR。</summary>
    public int Rarity { get; private set; }
    /// <summary>特殊技能（R 起生效；None = 占位近战）。</summary>
    public BeastSpecial Special { get; private set; }
    /// <summary>是否为开局选的本命（队伍第一格）。</summary>
    public bool IsFate { get; private set; }
    /// <summary>对应的 RunCompanion.Key（实体槽位键，合成后保持不变）。</summary>
    public int MemberKey { get; set; }

    /// <summary>外观 Sprite（SpiritFollow 用它做呼吸浮动与朝向，不碰物理）。</summary>
    public Sprite2D Sprite => _sprite;

    // 迷雾
    private MonsterField? _field;
    private float _mistTimer;
    private float _mistActive;
    private float _mistRadius;
    private const int MistArcPts = 40;
    private Vector2[] _mistArc = System.Array.Empty<Vector2>();

    public override void _Ready()
    {
        _sprite = GetNode<Sprite2D>("Sprite2D");
        _baseScale = _sprite.Scale;
        _hasBaseScale = true;
        AddToGroup(GameDefs.SpiritGroup);

        // 平面版：layer = Spirit（保留身份位，供查询 / 冒烟核对），mask = 0 —— 幻灵不与任何东西碰撞。
        // 不重叠由 SpiritFollow 的落点散布 + 每帧圆分离保证，不再靠物理体硬顶。
        CollisionLayer = GameDefs.LayerSpirit;
        CollisionMask = 0;
        MotionMode = MotionModeEnum.Floating;
        SetProcess(false);
        ApplySize();
    }

    /// <summary>
    /// 本命配置：套身份色 Tint，并按 pet.png 像素尺寸等比缩放到指定高度。
    /// def 为只读共享资源，此处只读它的 Tint / Id，不写回。
    /// displayHeight &gt; 0 时（界面卡片用）——选择界面卡片用像素高度（UI 无相机缩放），
    /// 游戏内实例用默认世界高度（1 单位）。两种场景复用同一个 .tscn 实体。
    /// </summary>
    public void Setup(SpiritDef def, float displayHeight = -1f)
    {
        SpiritId = def.Id;
        DisplayName = def.DisplayName;
        Rarity = 0;
        IsFate = true;
        SyncSpecial();
        ApplyLook(def.Tint, displayHeight);
    }

    /// <summary>队伍里的一格（本命或抽到的灵兽）：名字、身份色、稀有度来自 RunRoster。</summary>
    public void SetupCompanion(string id, int rarity, bool isFate, Color tint)
    {
        SpiritId = id;
        DisplayName = BeastCatalog.NameOf(id);
        Rarity = rarity;
        IsFate = isFate;
        SyncSpecial();
        ApplyLook(tint, -1f);
        ApplySize();
    }

    /// <summary>合成升档后同步稀有度（实体不重建，避免打断跟随）。</summary>
    public void UpdateRarity(int rarity)
    {
        Rarity = rarity;
        SyncSpecial();
        ApplySize();
    }

    private void SyncSpecial()
    {
        Special = Rarity >= GameDefs.BeastSpecialMinRarity
            ? BeastCatalog.Find(SpiritId)?.Special ?? BeastSpecial.None
            : BeastSpecial.None;
        if (Special != BeastSpecial.Mist) _mistActive = 0f;
        _mistTimer = 0.15f;   // 刚升到 R：很快放第一圈，玩家立刻看到变化
        SetProcess(Special == BeastSpecial.Mist && IsInsideTree());
        QueueRedraw();
    }

    /// <summary>高稀有度略大一圈（N → SSR：×1.0 → ×1.18），一眼看出谁合成过；基准是场景里的缩放。</summary>
    private void ApplySize()
    {
        if (_sprite == null || !_hasBaseScale) return;   // 入树前 _baseScale 还不是场景值，按 1 倍缩放会把灵兽放大几百倍
        float s = 1f + 0.06f * Mathf.Clamp(Rarity, 0, 3);
        _sprite.Scale = _baseScale * s;
    }

    /// <summary>接入怪物池（迷雾要告诉怪物「丢失目标」）；由 SpiritFollowGroup 在实体入队时调用。</summary>
    public void BindField(MonsterField field)
    {
        _field = field;
        SetProcess(Special == BeastSpecial.Mist && IsInsideTree());
    }

    public override void _Process(double delta)
    {
        if (Special != BeastSpecial.Mist || _field == null) return;
        float dt = (float)delta;
        _mistTimer -= dt;
        if (_mistTimer <= 0f)
        {
            int r = Mathf.Clamp(Rarity, 0, GameDefs.MistCooldown.Length - 1);
            _mistTimer = GameDefs.MistCooldown[r];
            _mistActive = GameDefs.MistDuration[r];
            _mistRadius = GameDefs.MistRadius[r];
            _field.BlindAround(GlobalPosition, _mistRadius, _mistActive);
        }
        if (_mistActive > 0f)
        {
            _mistActive = Mathf.Max(0f, _mistActive - dt);
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_mistActive <= 0f || _mistRadius <= 0f) return;
        // 雾圈单位点缓存一次，之后只按半径缩放（每帧零分配）
        if (_mistArc.Length != MistArcPts)
        {
            _mistArc = new Vector2[MistArcPts];
            for (int i = 0; i < MistArcPts; i++)
                _mistArc[i] = Vector2.FromAngle(Mathf.Tau * i / MistArcPts);
        }
        float r = _mistRadius * (0.6f + 0.4f * Mathf.Min(1f, (1f - _mistActive / Mathf.Max(0.01f, GameDefs.MistDuration[Mathf.Clamp(Rarity, 0, 3)])) * 2.5f));
        for (int i = 0; i < MistArcPts; i++)
            DrawLine(_mistArc[i] * r, _mistArc[(i + 1) % MistArcPts] * r, MistColor, 0.12f);
        DrawCircle(Vector2.Zero, r, new Color(MistColor.R, MistColor.G, MistColor.B, MistColor.A * 0.35f));
    }

    private void ApplyLook(Color tint, float displayHeight)
    {
        if (_sprite == null) _sprite = GetNode<Sprite2D>("Sprite2D");
        _sprite.Modulate = tint;

        // 世界里的灵兽：大小以场景为准（spirit_pet.tscn 的 Sprite2D.scale，高 1 格），编辑器里看到的就是游戏里的大小。
        // 只有界面卡片（displayHeight > 0，没有相机缩放）才在这里按像素高度算。
        var tex = _sprite.Texture;
        if (tex != null && displayHeight > 0f)
        {
            float uniform = displayHeight / Mathf.Max(1f, tex.GetHeight());
            _sprite.Scale = new Vector2(uniform, uniform);   // 等比：pet.png 是 512×508，不会拉伸变形
        }
        else ApplySize();
    }

    /// <summary>当前实际使用的身份色（冒烟核对「换色区分」用）。</summary>
    public Color AppliedTint => _sprite != null ? _sprite.Modulate : Colors.White;

    /// <summary>实体引用的贴图路径（冒烟核对「来自 pet.png 场景」用）。</summary>
    public string TexturePath => _sprite?.Texture?.ResourcePath ?? "";

    /// <summary>迷雾是否正展开（冒烟核对）。</summary>
    public bool MistActiveForSmoke => _mistActive > 0f;
}
