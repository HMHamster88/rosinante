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

    private readonly float[] _starX;
    private readonly float[] _starY;
    private readonly float[] _starR;
    private readonly float[] _starA;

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

        // Soft colour clouds.
        DrawCircle(new Vector2(size.X * 0.18f, size.Y * 0.2f), size.Y * 0.34f,
            RetrowaveTheme.Fade(RetrowaveTheme.Magenta, 0.045f));
        DrawCircle(new Vector2(size.X * 0.84f, size.Y * 0.28f), size.Y * 0.3f,
            RetrowaveTheme.Fade(RetrowaveTheme.Cyan, 0.035f));

        // Stars.
        for (int i = 0; i < _starX.Length; i++)
        {
            Vector2 point = new(_starX[i] * size.X, _starY[i] * size.Y);
            DrawCircle(point, _starR[i], new Color(0.88f, 0.97f, 1f, _starA[i]));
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
        for (int i = 1; i <= rows; i++)
        {
            float t = i / (float)rows;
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

        DrawCircle(new Vector2(cx, cy), radius * 1.55f,
            RetrowaveTheme.Fade(RetrowaveTheme.Magenta, 0.07f));

        // Horizontal colour bands clipped to the disc give the classic
        // sunset gradient without needing a texture.
        const int strips = 56;
        float stripHeight = radius * 2f / strips;
        Color top = new("ffe66d");
        Color middle = new("ff9e3d");
        Color bottom = new("ff2e97");

        for (int i = 0; i < strips; i++)
        {
            float t = i / (float)(strips - 1);
            float y = cy - radius + radius * 2f * t;
            float dy = y - cy;
            float half = Mathf.Sqrt(Mathf.Max(0f, radius * radius - dy * dy));
            if (half <= 0f) continue;

            Color color = t < 0.5f
                ? top.Lerp(middle, t * 2f)
                : middle.Lerp(bottom, (t - 0.5f) * 2f);
            DrawRect(new Rect2(cx - half, y, half * 2f, stripHeight + 1f), color);
        }

        // Dark cut-out stripes over the lower half.
        for (int i = 0; i < 9; i++)
        {
            float t = 0.52f + i * 0.055f;
            float y = cy - radius + radius * 2f * t;
            float dy = y - cy;
            float half = Mathf.Sqrt(Mathf.Max(0f, radius * radius - dy * dy));
            if (half <= 0f) continue;
            DrawRect(new Rect2(cx - half, y, half * 2f, radius * 0.018f + i * 1.4f),
                new Color(RetrowaveTheme.Deep, 0.92f));
        }
    }
}
