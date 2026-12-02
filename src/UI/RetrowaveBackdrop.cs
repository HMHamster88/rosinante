using System;
using Godot;

namespace Rosinante.UI;

/// <summary>
/// Full-rect Retrowave backdrop: indigo gradient, neon sun, perspective grid,
/// stars and scanlines. Draws behind a menu or loadout; it never takes input.
/// </summary>
public partial class RetrowaveBackdrop : Control
{
    public bool ShowSun = true;
    public float HorizonFraction = 0.62f;

    /// <summary>Slow star twinkle and grid drift; harmless to disable.</summary>
    public bool Animate = true;

    private float _time;
    private readonly float[] _starX;
    private readonly float[] _starY;
    private readonly float[] _starR;
    private readonly float[] _starA;
    private ImageTexture? _sunTexture;

    public RetrowaveBackdrop()
    {
        MouseFilter = MouseFilterEnum.Ignore;

        var random = new Random(1986);
        const int count = 150;
        _starX = new float[count];
        _starY = new float[count];
        _starR = new float[count];
        _starA = new float[count];

        for (int i = 0; i < count; i++)
        {
            _starX[i] = (float)random.NextDouble();
            _starY[i] = (float)random.NextDouble() * 0.58f;
            _starR[i] = 0.6f + (float)random.NextDouble() * 1.3f;
            _starA[i] = 0.18f + (float)random.NextDouble() * 0.5f;
        }

        Resized += QueueRedraw;
    }

    public override void _Process(double delta)
    {
        if (!Animate) return;
        _time += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        if (size.X <= 1f || size.Y <= 1f) return;

        // Deep indigo wash.
        const int bands = 28;
        for (int i = 0; i < bands; i++)
        {
            float t = i / (float)(bands - 1);
            Color color = RetrowaveTheme.Deep.Lerp(RetrowaveTheme.Void, t);
            DrawRect(new Rect2(0f, size.Y * i / bands, size.X, size.Y / bands + 1f), color);
        }

        // Stars.
        for (int i = 0; i < _starX.Length; i++)
        {
            Vector2 point = new(_starX[i] * size.X, _starY[i] * size.Y);
            float twinkle = Animate ? 0.72f + 0.28f * Mathf.Sin(_time * 1.5f + i * 1.7f) : 1f;
            DrawCircle(point, _starR[i],
                new Color(0.88f, 0.97f, 1f, _starA[i] * twinkle));
        }

        if (ShowSun) DrawSun(size);

        // Perspective grid.
        float horizon = size.Y * HorizonFraction;
        DrawLine(new Vector2(0f, horizon), new Vector2(size.X, horizon),
            RetrowaveTheme.Fade(RetrowaveTheme.Cyan, 0.32f), 1f);

        const int columns = 20;
        for (int i = 0; i <= columns; i++)
        {
            float t = i / (float)columns;
            float x = size.X * (-0.35f + t * 1.7f);
            Color color = i % 4 == 0
                ? RetrowaveTheme.Fade(RetrowaveTheme.Magenta, 0.16f)
                : RetrowaveTheme.Fade(RetrowaveTheme.Cyan, 0.12f);
            DrawLine(new Vector2(size.X * 0.5f, horizon), new Vector2(x, size.Y), color, 1f);
        }

        const int rows = 15;
        float drift = Animate ? _time * 0.04f : 0f;
        for (int i = 1; i <= rows; i++)
        {
            float t = i / (float)rows + drift;
            t -= Mathf.Floor(t);
            float y = horizon + (size.Y - horizon) * Mathf.Pow(t, 1.7f);
            Color color = i % 4 == 0
                ? RetrowaveTheme.Fade(RetrowaveTheme.Magenta, 0.2f)
                : RetrowaveTheme.Fade(RetrowaveTheme.Cyan, 0.14f);
            DrawLine(new Vector2(0f, y), new Vector2(size.X, y), color, 1f);
        }

        // Scanlines.
        for (float y = 0f; y < size.Y; y += 4f)
            DrawLine(new Vector2(0f, y), new Vector2(size.X, y),
                new Color(1f, 1f, 1f, 0.022f), 1f);
    }

    private void DrawSun(Vector2 size)
    {
        float cx = size.X * 0.78f;
        float cy = size.Y * 0.34f;
        float radius = Mathf.Min(size.X, size.Y) * 0.2f;
        DrawTextureRect(SunTexture(), new Rect2(cx - radius, cy - radius,
            radius * 2f, radius * 2f), false);
    }

    private ImageTexture SunTexture()
    {
        if (_sunTexture is not null) return _sunTexture;

        const int resolution = 512;
        var image = Image.CreateEmpty(resolution, resolution, false, Image.Format.Rgba8);
        Color top = new("ffe66d");
        Color middle = new("ff9e3d");
        Color bottom = new("ff2e97");

        for (int y = 0; y < resolution; y++)
        {
            float ny = (y + 0.5f) / resolution * 2f - 1f;
            float t = (ny + 1f) * 0.5f;
            Color color = t < 0.5f
                ? top.Lerp(middle, t * 2f)
                : middle.Lerp(bottom, (t - 0.5f) * 2f);

            bool cut = t > 0.55f && ((int)(t * 28f) % 3 == 0);
            for (int x = 0; x < resolution; x++)
            {
                float nx = (x + 0.5f) / resolution * 2f - 1f;
                float distance = nx * nx + ny * ny;
                if (distance > 1f || cut)
                {
                    image.SetPixel(x, y, new Color(0f, 0f, 0f, 0f));
                    continue;
                }

                image.SetPixel(x, y, color);
            }
        }

        _sunTexture = ImageTexture.CreateFromImage(image);
        return _sunTexture;
    }
}
