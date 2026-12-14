using System.Collections.Generic;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace MONSTER-001 魂魄拾取物对象池（v0.0007 追加）：怪物死亡原地掉一枚魂魄
/// （用户定义：魂魄 = 怪物死亡掉落物），留在地上等玩家自己走过去捡——不追踪、不磁吸。
/// 拾取即 SaveGame.AddSouls（养成界面的货币同一份）。对象池预实例化，激活全量重置，
/// 回收隐藏屏外，正常游玩绝不 Instantiate / QueueFree（与 MonsterField 同一套池规范）。
/// </summary>
public partial class SoulField : Node2D
{
    private const string SoulScenePath = "res://scenes/fx/soul_pickup.tscn";

    private readonly List<SoulPickup> _pool = new();
    private readonly List<SoulPickup> _groundOrder = new();   // 地上的魂魄，按掉落先后（池满时并入最早的一枚）
    private Master? _player;
    private PlaneField? _plane;   // 魂魄落点避开荆棘（不好捡不起来）
    private PackedScene? _soulScene;

    /// <summary>当前地上等待拾取的魂魄数（诊断 / 冒烟读取）。</summary>
    public int ActiveCount { get; private set; }

    /// <summary>本次运行累计掉落的魂魄总数（只增；顺路被捡也不影响，冒烟断言用）。</summary>
    public int SpawnedCount { get; private set; }

    public override void _Ready()
    {
        _soulScene = GD.Load<PackedScene>(SoulScenePath);
        if (_soulScene == null)
        {
            GD.PushError($"[SOUL] 无法加载魂魄场景 {SoulScenePath}");
            return;
        }
        // 池预实例化（加载期批量生成，游玩中零 Instantiate）
        for (int i = 0; i < GameDefs.SoulPickupPoolSize; i++)
        {
            var soul = _soulScene.Instantiate<SoulPickup>();
            soul.Name = $"Soul_{i}";
            AddChild(soul);
            _pool.Add(soul);
        }
    }

    /// <summary>绑定收集者（GameRoot 调用一次）。</summary>
    public void Bind(Master player) => _player = player;

    /// <summary>绑定平面世界：掉落时把落在荆棘上的落点挪到最近安全点（不好捡）。</summary>
    public void BindPlane(PlaneField plane) => _plane = plane;

    /// <summary>地上最早掉落的那枚魂魄的价值（冒烟核对「池满并入」用）。</summary>
    public int OldestValue => _groundOrder.Count > 0 ? _groundOrder[0].Value : 0;

    /// <summary>
    /// 在怪物死亡位置掉一枚魂魄。地上魂魄满了（没人去捡的太多）也不丢：
    /// 这一枚并入地上最早的那枚，它的价值 +1——天亮时一整批怪消散的掉落照样一分不少。
    /// </summary>
    public void SpawnAt(Vector2 pos)
    {
        SoulPickup? soul = _pool.Find(s => !s.Active);
        if (soul == null)
        {
            _groundOrder[0].AddValue(GameDefs.SoulPickupValue);
            SpawnedCount++;
            GD.Print($"[SOUL] 地上魂魄已满（{GameDefs.SoulPickupPoolSize}），本次掉落并入最早的一枚 → 价值 {_groundOrder[0].Value}");
            return;
        }
        soul.GlobalPosition = SafeDropPos(pos);
        soul.Activate(_player!);
        _groundOrder.Add(soul);
        ActiveCount++;
        SpawnedCount++;
        GD.Print($"[SOUL] drop at ({pos.X:F1},{pos.Y:F1}) on_ground={ActiveCount}");
    }

    /// <summary>
    /// 魂魄落点：落在荆棘区（不好捡、还会被扎）就沿离开该区的方向挪到最近的非荆棘安全点。
    /// 优先保持原位置（绝大多数掉落不受影响）；没有场景引用或已经是安全点时原样返回。
    /// </summary>
    public Vector2 SafeDropPos(Vector2 pos)
    {
        if (_plane == null || _plane.ZoneAt(pos) is not MapZone zone || zone.Kind != ZoneKind.Thorns)
            return pos;
        // 从荆棘圆心指向落点的方向再推一点：走到区外并避开挡路物。
        Vector2 dir = pos - zone.GlobalPosition;
        if (dir.LengthSquared() < 0.0001f) dir = Vector2.Right;
        dir = dir.Normalized();
        float radius = zone.Radius + 0.6f;
        Vector2 center = zone.GlobalPosition;
        var rng = new RandomNumberGenerator { Seed = 12345 };
        for (int i = 0; i < 14; i++)
        {
            float angle = Mathf.Atan2(dir.Y, dir.X) + i * 0.42f * (i % 2 == 0 ? 1f : -1f);
            Vector2 candidate = GameDefs.ClampToWorld(center + Vector2.FromAngle(angle) * radius, GameDefs.PlaneEdgeMargin);
            if (!_plane.IsFree(candidate, 0.35f)) continue;
            MapZone? at = _plane.ZoneAt(candidate);
            if (at == null || at.Kind != ZoneKind.Thorns) return candidate;
        }
        return pos;   // 找不到更安全的位置：保持原位（不丢魂魄）
    }

    /// <summary>回收一枚魂魄（玩家拾取后由 SoulPickup 回调，或开局清空）。</summary>
    public void Release(SoulPickup soul)
    {
        if (!soul.Active) return;
        soul.Deactivate();
        soul.GlobalPosition = new Vector2(-10000f, -10000f);
        _groundOrder.Remove(soul);
        ActiveCount--;
    }

    /// <summary>清空地上魂魄（每局开始时调用；池实例保留复用）。</summary>
    public void ReleaseAll()
    {
        foreach (SoulPickup s in _pool) Release(s);
        SpawnedCount = 0;
    }
}
