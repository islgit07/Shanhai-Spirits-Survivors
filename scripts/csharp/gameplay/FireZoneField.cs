using System.Collections.Generic;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace v0.0014 毕方火区对象池（MONSTER-BATCH1）：_Ready 预实例化 FireZonePoolSize 个火区，
/// 毕方死亡时从池取一个在原地点燃；全部走池，正常游玩零 Instantiate / QueueFree。
/// 纯逻辑管理器（Node2D），由 MonsterField 在 _Ready 里 AddChild，不挂 Main.tscn。
/// </summary>
public partial class FireZoneField : Node2D
{
    private const string FireZoneScenePath = "res://scenes/gameplay/fire_zone.tscn";
    private readonly List<FireZone> _pool = new();
    private PackedScene? _scene;

    /// <summary>池容量（冒烟核对）。</summary>
    public int PoolSize => _pool.Count;
    /// <summary>当前点燃中的火区数（实时查询池，避免定时器计数与回收时序不同步）。</summary>
    public int ActiveCount
    {
        get
        {
            int n = 0;
            foreach (FireZone z in _pool) if (z.IsActive) n++;
            return n;
        }
    }

    public override void _Ready()
    {
        _scene = GD.Load<PackedScene>(FireZoneScenePath);
        if (_scene == null)
        {
            GD.PushError($"[FIRE] 无法加载火区场景 {FireZoneScenePath}");
            return;
        }
        for (int i = 0; i < GameDefs.FireZonePoolSize; i++)
        {
            var zone = _scene.Instantiate<FireZone>();
            zone.Name = $"FireZone_{i}";
            AddChild(zone);
            _pool.Add(zone);
        }
    }

    /// <summary>在 center 点燃一个火区；池耗尽时 PushWarning 并拒绝（不静默扩容，开发期暴露容量问题）。</summary>
    public FireZone? IgniteAt(Vector2 center)
    {
        FireZone? zone = _pool.Find(z => !z.IsActive);
        if (zone == null)
        {
            GD.PushWarning($"[FIRE] 火区池耗尽（{GameDefs.FireZonePoolSize}），拒绝点燃");
            return null;
        }
        zone.Ignite(center);
        return zone;
    }

    /// <summary>清空所有火区（每局重开 / 天亮时调用）。</summary>
    public void ClearAll()
    {
        foreach (FireZone zone in _pool) zone.Deactivate();
    }
}
