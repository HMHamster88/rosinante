using Godot;

namespace Rosinante.Fx;

/// <summary>
/// Static, seeded star backdrop. World-space so it parallaxes for free when the
/// ship drifts; M2+ adds scrolling layers and a nebula.
/// </summary>
public partial class Starfield : Node2D
{
    private const int StarCount = 320;
    private const float Span = 2200f;

    private readonly Vector2[] _stars = new Vector2[StarCount];
    private readonly float[] _sizes = new float[StarCount];
    private readonly float[] _alphas = new float[StarCount];

    public override void _Ready()
    {
        var random = new System.Random(20261121);
        for (int i = 0; i < StarCount; i++)
        {
            _stars[i] = new Vector2(
                (float)random.NextDouble() * Span - Span * 0.5f,
                (float)random.NextDouble() * Span - Span * 0.5f);
            _sizes[i] = 0.6f + (float)random.NextDouble() * 1.4f;
            _alphas[i] = 0.25f + (float)random.NextDouble() * 0.55f;
        }
    }

    public override void _Draw()
    {
        for (int i = 0; i < StarCount; i++)
        {
            DrawCircle(_stars[i], _sizes[i], new Color(0.75f, 0.85f, 1f, _alphas[i]));
        }
    }
}
