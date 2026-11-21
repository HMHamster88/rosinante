using Godot;

namespace Rosinante.Enemies;

/// <summary>
/// M1 target dummy: orbits the arena, takes hits, briefly pops and respawns.
/// Exists to make note-triggered shots observable before real enemies (M3).
/// </summary>
public partial class DummyTarget : Node2D
{
    private static readonly Color AliveColor = new("ff6b9d");
    private static readonly Color FlashColor = new("ffffff");

    public float Radius = 16f;
    public float OrbitRadius = 260f;
    public float OrbitSpeed = 0.55f;
    public float Phase;

    public int Hp { get; private set; } = 40;
    public int MaxHp { get; private set; } = 40;
    public int Hits { get; private set; }
    public int Kills { get; private set; }
    public bool Alive => _respawn <= 0f;

    private float _flash;
    private float _respawn;
    private readonly System.Random _random = new(12345);

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (_respawn > 0f)
        {
            _respawn -= dt;
            if (_respawn <= 0f)
            {
                Hp = MaxHp;
                OrbitRadius = 140f + (float)_random.NextDouble() * 220f;
                OrbitSpeed = 0.3f + (float)_random.NextDouble() * 0.5f;
                Phase = (float)_random.NextDouble() * Mathf.Tau;
                Visible = true;
            }
            return;
        }

        Phase += OrbitSpeed * dt;
        Position = new Vector2(Mathf.Cos(Phase), Mathf.Sin(Phase)) * OrbitRadius;
        Rotation += dt * 0.6f;

        _flash = Mathf.Max(0f, _flash - dt * 6f);
        QueueRedraw();
    }

    public void Hit(int damage)
    {
        if (!Alive) return;

        Hits++;
        _flash = 1f;
        Hp -= damage;

        if (Hp <= 0)
        {
            Kills++;
            _respawn = 1.2f;
            Visible = false;
        }
    }

    public override void _Draw()
    {
        Color color = AliveColor.Lerp(FlashColor, _flash);
        DrawCircle(Vector2.Zero, Radius, new Color(color, 0.22f));
        DrawArc(Vector2.Zero, Radius, 0f, Mathf.Tau, 24, color, 2f, true);

        float health = MaxHp > 0 ? (float)Hp / MaxHp : 0f;
        DrawArc(Vector2.Zero, Radius + 4f, -Mathf.Pi * 0.5f,
            -Mathf.Pi * 0.5f + Mathf.Tau * health, 24, color with { A = 0.8f }, 2f, true);

        DrawCircle(Vector2.Zero, 3f, color);
        DrawLine(new Vector2(-6, 0), new Vector2(6, 0), color with { A = 0.35f }, 1f);
        DrawLine(new Vector2(0, -6), new Vector2(0, 6), color with { A = 0.35f }, 1f);
    }
}
