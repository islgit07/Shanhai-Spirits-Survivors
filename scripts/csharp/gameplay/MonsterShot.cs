using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>每个怪物池位自带一个落点和弹体。由怪物在物理帧推进，死亡、天亮和回收同步取消。</summary>
public partial class MonsterShot : Node2D
{
    private Polygon2D _orb = null!;
    private Polygon2D _target = null!;
    private Vector2 _origin;
    private float _elapsed;

    public override void _Ready()
    {
        _orb = GetNode<Polygon2D>("Orb");
        _target = GetNode<Polygon2D>("Target");
        _target.Scale = Vector2.One * GameDefs.RangedRadius;
    }

    public void Launch(Vector2 origin, Vector2 target)
    {
        GlobalPosition = target;
        _origin = origin - target;
        _elapsed = 0f;
        _orb.Position = _origin;
        Visible = true;
    }

    public void Cancel() => Visible = false;

    public void Advance(float dt, Master player)
    {
        if (!Visible) return;
        _elapsed += dt;
        float t = Mathf.Min(1f, _elapsed / GameDefs.RangedWindup);
        _orb.Position = _origin * (1f - t) + Vector2.Up * Mathf.Sin(Mathf.Pi * t);
        if (t < 1f) return;
        Cancel();
        if (player.GlobalPosition.DistanceSquaredTo(GlobalPosition) <= GameDefs.RangedRadius * GameDefs.RangedRadius)
            player.TakeDamage(GameDefs.RangedDamage);
    }
}
