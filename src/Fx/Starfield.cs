using Godot;

namespace Rosinante.Fx;

/// <summary>
/// Seeded star backdrop with per-star parallax. Positions wrap around the camera
/// focus, so the field is infinite and stars slide opposite to ship motion.
/// All stars are drawn as one multiline call: thousands of DrawCircle calls were
/// the single largest per-frame cost with a busy screen.
/// </summary>
public partial class Starfield : Node2D
{
    private const int StarCount = 180;
    private const float Span = 2000f;

    private readonly Vector2[] _points = new Vector2[StarCount];
    private readonly float[] _parallax = new float[StarCount];
    private readonly float[] _sizes = new float[StarCount];
    private readonly Vector2[] _segments = new Vector2[StarCount * 2];

    /// <summary>Camera position, set by the run each tick.</summary>
    public Vector2 Focus { get; set; }

    public override void _Ready()
    {
        var random = new System.Random(20261121);
        for (int i = 0; i < StarCount; i++)
        {
            _points[i] = new Vector2(
                (float)random.NextDouble() * Span,
                (float)random.NextDouble() * Span);
            _parallax[i] = 0.25f + (float)random.NextDouble() * 0.65f;
            _sizes[i] = 0.6f + (float)random.NextDouble() * 1.4f;
        }
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        for (int i = 0; i < StarCount; i++)
        {
            Vector2 offset = _points[i] - Focus * _parallax[i];
            offset.X = Wrap(offset.X);
            offset.Y = Wrap(offset.Y);

            Vector2 point = Focus + offset;
            _segments[i * 2] = point;
            _segments[i * 2 + 1] = point + new Vector2(_sizes[i], _sizes[i]);
        }

        DrawMultiline(_segments, new Color(0.75f, 0.85f, 1f, 0.55f), 1f, false);
    }

    /// <summary>Wrap into [-Span/2, Span/2) so the field tiles without seams.</summary>
    private static float Wrap(float value) => value - Span * Mathf.Floor(value / Span + 0.5f);
}
