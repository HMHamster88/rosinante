using System;
using System.Collections.Generic;
using Godot;
using Rosinante.Core;
using Rosinante.TrackerGodot;

namespace Rosinante.UI;

/// <summary>One instrument row shown in the Loadout ribbon list.</summary>
public sealed class RibbonInstrument
{
    public int Index;
    public string Name = "";
    public int Plays;
    public float FirstSeconds = -1f;
    public int Slot; // 0 = unassigned, 1..4
    public bool Secondary; // bound as the slot's alternate (B)
    public Color Accent = new("4a6182");
    public bool Selected;
}

/// <summary>
/// Whole-track instrument ribbons. One row per instrument with density cells,
/// slot badges, first-play/order markers and a shared playhead.
/// </summary>
public partial class InstrumentRibbonList : Control
{
    private const int RowHeight = 30;
    private const int BadgeSize = 14;
    private const int BadgeGap = 4;
    private const int LabelWidth = 360;
    private const int RibbonPadding = 14;

    private static readonly Color Background = new(RetrowaveTheme.Deep, 0.94f);
    private static readonly Color RowA = new(RetrowaveTheme.Indigo, 0.32f);
    private static readonly Color RowB = new(RetrowaveTheme.Void, 0.32f);
    private static readonly Color GridLine = new(RetrowaveTheme.Dim, 0.45f);
    private static readonly Color Density = RetrowaveTheme.Cyan;
    private static readonly Color Muted = RetrowaveTheme.Muted;
    private static readonly Color Dim = RetrowaveTheme.Dim;
    private static readonly Color Text = RetrowaveTheme.Chrome;
    private static readonly Color Playhead = RetrowaveTheme.Teal;

    private const float MinWindowSeconds = 5f;
    private const int MaxColumns = 256;
    private const float HorizontalBarHeight = 6f;

    private readonly List<RibbonInstrument> _rows = new();
    private readonly Dictionary<int, float> _flash = new();
    private readonly Dictionary<int, int> _peaks = new();
    private TrackerSong? _song;
    private int _selected = -1;
    private bool _canSeek = true;
    private float _scroll;
    private float _scrollSeconds;
    private float _playheadSeconds;
    private float _zoom01; // 0 = whole track, 1 = five seconds
    private ulong _manualScrollUntilMs;
    private bool _draggingHorizontal;
    private float _horizontalGrabPx;

    public event Action<int>? InstrumentSelected;
    public event Action<double>? SeekRequested;
    public event Action<int, int, bool>? SlotBadgePressed; // instrument, slot (1..4), alternate
    public event Action<float>? ZoomChanged;

    public InstrumentRibbonList()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        CustomMinimumSize = new Vector2(0, 220);
        FocusMode = FocusModeEnum.Click;
    }

    public void Configure(TrackerSong? song, IReadOnlyList<RibbonInstrument> rows, int selected,
        bool canSeek)
    {
        _song = song;
        _rows.Clear();
        _rows.AddRange(rows);
        _selected = selected;
        _canSeek = canSeek;
        _scroll = 0;
        _scrollSeconds = 0f;
        _flash.Clear();
        RecomputePeaks();
        QueueRedraw();
    }

    /// <summary>Cached per-instrument density maxima so drawing stays cheap.</summary>
    private void RecomputePeaks()
    {
        _peaks.Clear();
        if (_song is null || _song.TimelineBuckets <= 0 || _song.InstrumentBuckets.Length == 0)
            return;

        int buckets = _song.TimelineBuckets;
        int stride = _song.InstrumentBuckets.Length / buckets;
        foreach (RibbonInstrument row in _rows)
        {
            if (row.Index <= 0 || row.Index >= stride) continue;
            int peak = 1;
            int offset = row.Index * buckets;
            for (int b = 0; b < buckets; b++)
                if (_song.InstrumentBuckets[offset + b] > peak)
                    peak = _song.InstrumentBuckets[offset + b];
            _peaks[row.Index] = peak;
        }
    }

    /// <summary>0 = whole track, 1 = a five second window.</summary>
    public void SetZoom(float zoom01)
    {
        float length = (float)(_song?.LengthSeconds ?? 0.0);
        float oldVisible = VisibleSeconds;
        float center = _scrollSeconds + oldVisible * 0.5f;

        _zoom01 = Mathf.Clamp(zoom01, 0f, 1f);

        float visible = VisibleSeconds;
        _scrollSeconds = length <= 0f
            ? 0f
            : Mathf.Clamp(center - visible * 0.5f, 0f, Mathf.Max(0f, length - visible));
        QueueRedraw();
    }

    public float Zoom01 => _zoom01;
    public float ScrollSeconds => _scrollSeconds;
    public float VisibleSeconds
    {
        get
        {
            float length = (float)(_song?.LengthSeconds ?? 0.0);
            if (length <= 0f) return 0f;
            float min = Mathf.Min(MinWindowSeconds, length);
            return length * Mathf.Pow(min / length, _zoom01);
        }
    }

    public int RowCount => _rows.Count;

    /// <summary>Badge slot (1..4, 0 = unassigned) shown for an instrument.</summary>
    public int SlotFor(int instrument)
    {
        foreach (RibbonInstrument row in _rows)
            if (row.Index == instrument)
                return row.Slot;
        return 0;
    }

    public void SetSelection(int instrument)
    {
        _selected = instrument;
        EnsureVisible(instrument);
        QueueRedraw();
    }

    public void SetPlayhead(double seconds, bool follow)
    {
        float value = (float)seconds;
        if (Math.Abs(value - _playheadSeconds) < 0.001) return;
        _playheadSeconds = value;
        if (follow) FollowPlayhead();
        QueueRedraw();
    }

    private void FollowPlayhead()
    {
        float length = (float)(_song?.LengthSeconds ?? 0.0);
        float visible = VisibleSeconds;
        if (length <= 0f || visible <= 0f || visible >= length - 0.001f) return;
        if (Time.GetTicksMsec() < _manualScrollUntilMs) return;
        if (_playheadSeconds >= _scrollSeconds && _playheadSeconds <= _scrollSeconds + visible)
            return;

        _scrollSeconds = Mathf.Clamp(_playheadSeconds - visible * 0.35f,
            0f, Mathf.Max(0f, length - visible));
    }

    public void Flash(int instrument)
    {
        _flash[instrument] = 1f;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_flash.Count == 0) return;

        var finished = new List<int>();
        foreach (int key in _flash.Keys)
        {
            float value = _flash[key] - (float)delta * 4f;
            if (value <= 0f) finished.Add(key);
            else _flash[key] = value;
        }

        foreach (int key in finished) _flash.Remove(key);
        QueueRedraw();
    }

    private readonly record struct RibbonView(
        float X,
        float Width,
        float Scroll,
        float Visible,
        float PixelsPerSecond,
        int Buckets,
        float BucketSeconds,
        int FirstBucket,
        int LastBucket,
        int Aggregation,
        int Columns);

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Background);
        if (_rows.Count == 0)
        {
            DrawString(RetrowaveTheme.BodyFont, new Vector2(16, 24),
                Loc.T("loadout.noAudible"), HorizontalAlignment.Left, -1, 12, Muted);
            return;
        }

        float ribbonX = LabelWidth;
        float ribbonWidth = Math.Max(40f, Size.X - LabelWidth - RibbonPadding);
        float length = (float)(_song?.LengthSeconds ?? 0.0);
        float visible = VisibleSeconds;
        float maxScroll = Mathf.Max(0f, length - visible);
        _scrollSeconds = Mathf.Clamp(_scrollSeconds, 0f, maxScroll);

        float pixelsPerSecond = visible > 0f ? ribbonWidth / visible : 0f;
        int buckets = _song?.TimelineBuckets ?? 0;
        float bucketSeconds = buckets > 0 && length > 0f ? length / buckets : 0f;

        RibbonView view;
        if (buckets > 0 && bucketSeconds > 0f && pixelsPerSecond > 0f)
        {
            int first = Math.Max(0, (int)Math.Floor(_scrollSeconds / bucketSeconds));
            int end = Math.Min(buckets,
                (int)Math.Ceiling((_scrollSeconds + visible) / bucketSeconds) + 1);
            int visibleBuckets = Math.Max(1, end - first);
            int aggregation = Math.Max(1, (int)Math.Ceiling(visibleBuckets / (float)MaxColumns));
            int columns = Math.Max(1, (end - first + aggregation - 1) / aggregation);
            view = new RibbonView(ribbonX, ribbonWidth, _scrollSeconds, visible,
                pixelsPerSecond, buckets, bucketSeconds, first, end, aggregation, columns);
        }
        else
        {
            view = new RibbonView(ribbonX, ribbonWidth, 0f, 0f, 0f, 0, 0f, 0, 0, 1, 0);
        }

        int firstRow = Math.Max(0, (int)(_scroll / RowHeight));
        int lastRow = Math.Min(_rows.Count - 1, (int)((_scroll + Size.Y) / RowHeight) + 1);

        for (int rowIndex = firstRow; rowIndex <= lastRow; rowIndex++)
        {
            RibbonInstrument row = _rows[rowIndex];
            float y = rowIndex * RowHeight - _scroll;
            DrawRow(row, rowIndex, y, view);
        }

        DrawScrollbars(view, length, maxScroll);
        DrawPlayhead(view);
    }

    private void DrawRow(RibbonInstrument row, int rowIndex, float y, RibbonView view)
    {
        bool selected = row.Selected || row.Index == _selected;
        Color background = selected
            ? new Color(RetrowaveTheme.Indigo, 0.85f)
            : rowIndex % 2 == 0 ? RowA : RowB;
        DrawRect(new Rect2(0, y, Size.X, RowHeight - 3), background);

        if (selected || row.Slot > 0)
        {
            Color accent = row.Accent;
            DrawRect(new Rect2(0, y, selected ? 3 : 2, RowHeight - 3), accent);
        }

        // Slot badges.
        for (int slot = 1; slot <= 5; slot++)
        {
            float bx = 10 + (slot - 1) * (BadgeSize + BadgeGap);
            float by = y + (RowHeight - 3 - BadgeSize) / 2f;
            bool active = row.Slot == slot;
            bool alternate = active && row.Secondary;
            DrawRect(new Rect2(bx, by, BadgeSize, BadgeSize),
                active && !alternate
                    ? row.Accent
                    : new Color(RetrowaveTheme.PanelRaised, 0.9f));
            DrawRect(new Rect2(bx, by, BadgeSize, 1), active ? row.Accent : GridLine);
            DrawRect(new Rect2(bx, by + BadgeSize - 1, BadgeSize, 1),
                active ? row.Accent : GridLine);
            DrawRect(new Rect2(bx, by, 1, BadgeSize), active ? row.Accent : GridLine);
            DrawRect(new Rect2(bx + BadgeSize - 1, by, 1, BadgeSize),
                active ? row.Accent : GridLine);
            DrawString(RetrowaveTheme.BodyFont, new Vector2(bx + 4, by + 11),
                slot.ToString(), HorizontalAlignment.Left, -1, 9,
                active && !alternate ? RetrowaveTheme.Void
                    : active ? row.Accent : Dim);
        }

        // Labels.
        string name = row.Name.Length > 24 ? row.Name[..24] : row.Name;
        DrawString(RetrowaveTheme.BodyFont, new Vector2(100, y + 19), name,
            HorizontalAlignment.Left, -1, 12,
            selected ? Text : new Color(RetrowaveTheme.Chrome, 0.86f));
        DrawString(RetrowaveTheme.BodyFont, new Vector2(266, y + 19),
            $"{row.Plays}×", HorizontalAlignment.Right, 44, 10, Muted);
        DrawString(RetrowaveTheme.BodyFont, new Vector2(312, y + 19),
            row.FirstSeconds < 0 ? "—" : Clock(row.FirstSeconds),
            HorizontalAlignment.Right, 44, 10, Muted);

        // Ribbon.
        float ry = y + (RowHeight - 3 - 18) / 2f;
        DrawRect(new Rect2(view.X, ry, view.Width, 18),
            new Color(RetrowaveTheme.Panel, 0.9f));
        if (_song is not null && view.Buckets > 0 && view.Columns > 0)
        {
            int stride = _song.InstrumentBuckets.Length / view.Buckets;
            int instrument = row.Index;
            if (instrument > 0 && instrument < stride)
            {
                int peak = _peaks.TryGetValue(instrument, out int cachedPeak) && cachedPeak > 0
                    ? cachedPeak
                    : 1;

                int offset = instrument * view.Buckets;
                for (int column = 0; column < view.Columns; column++)
                {
                    int bucket = view.FirstBucket + column * view.Aggregation;
                    if (bucket >= view.Buckets) break;

                    int end = Math.Min(bucket + view.Aggregation, view.Buckets);
                    int count = 0;
                    for (int b = bucket; b < end; b++)
                        count += _song.InstrumentBuckets[offset + b];
                    if (count <= 0) continue;

                    float x = view.X + (bucket * view.BucketSeconds - view.Scroll)
                        * view.PixelsPerSecond;
                    float width = Mathf.Max(1f,
                        (end - bucket) * view.BucketSeconds * view.PixelsPerSecond - 0.6f);
                    if (x + width < view.X || x > view.X + view.Width) continue;

                    float reference = peak * view.Aggregation;
                    float ratio = Mathf.Clamp(Mathf.Log(1f + count) /
                        Mathf.Log(1f + reference), 0f, 1f);
                    float h = Mathf.Max(2f, 16f * ratio);
                    Color density = row.Slot > 0 ? row.Accent : Density;
                    DrawRect(new Rect2(x, ry + 17 - h, width, h),
                        new Color(density, 0.25f + 0.65f * ratio));
                }
            }
        }

        // First-play marker.
        if (row.FirstSeconds >= 0 && view.Visible > 0f && view.PixelsPerSecond > 0f)
        {
            float x = view.X + (row.FirstSeconds - view.Scroll) * view.PixelsPerSecond;
            if (x >= view.X && x <= view.X + view.Width)
                DrawRect(new Rect2(x, ry - 2, 1.5f, 22), row.Accent);
        }

        // Order separators.
        if (_song is not null && view.Visible > 0f &&
            _song.OrderStartSeconds.Length > 0 && _song.LengthSeconds > 0)
        {
            foreach (float start in _song.OrderStartSeconds)
            {
                if (start < 0f) continue;
                float x = view.X + (start - view.Scroll) * view.PixelsPerSecond;
                if (x <= view.X || x >= view.X + view.Width) continue;
                DrawRect(new Rect2(x, ry, 1, 18), new Color(RetrowaveTheme.Dim, 0.35f));
            }
        }

        // Flash on the row when the instrument sounds.
        if (_flash.TryGetValue(row.Index, out float flash) && flash > 0f)
        {
            DrawRect(new Rect2(0, y, Size.X, RowHeight - 3), new Color(row.Accent, 0.10f * flash));
        }
    }

    private void DrawPlayhead(RibbonView view)
    {
        if (_song is null || view.Visible <= 0f || view.PixelsPerSecond <= 0f) return;

        float x = view.X + (_playheadSeconds - view.Scroll) * view.PixelsPerSecond;
        if (x < view.X || x > view.X + view.Width) return;

        DrawRect(new Rect2(x, 0, 1.4f, Size.Y), new Color(Playhead, 0.9f));
        DrawCircle(new Vector2(x + 0.7f, 2), 3f, Playhead);
    }

    private void DrawScrollbars(RibbonView view, float length, float maxScroll)
    {
        if (_rows.Count * RowHeight > Size.Y)
        {
            float total = _rows.Count * RowHeight;
            float height = Mathf.Max(24f, Size.Y * Size.Y / total);
            float y = _scroll / Mathf.Max(1f, total - Size.Y) * (Size.Y - height);
            DrawRect(new Rect2(Size.X - 7, 0, 5, Size.Y),
                new Color(RetrowaveTheme.Panel, 0.92f));
            DrawRect(new Rect2(Size.X - 7, y, 5, height),
                new Color(RetrowaveTheme.Cyan, 0.5f));
        }

        if (maxScroll > 0f && view.Width > 0f && length > 0f)
        {
            float thumbWidth = Mathf.Max(24f, view.Width * view.Visible / length);
            float thumbX = view.X + _scrollSeconds / maxScroll *
                Mathf.Max(1f, view.Width - thumbWidth);
            float y = Size.Y - HorizontalBarHeight;
            DrawRect(new Rect2(view.X, y, view.Width, HorizontalBarHeight),
                new Color(RetrowaveTheme.Panel, 0.92f));
            DrawRect(new Rect2(thumbX, y, thumbWidth, HorizontalBarHeight),
                new Color(RetrowaveTheme.Cyan, 0.5f));
        }
    }

    private void HorizontalMetrics(out float x, out float width, out float thumbWidth,
        out float maxScroll)
    {
        float length = (float)(_song?.LengthSeconds ?? 0.0);
        float visible = VisibleSeconds;
        x = LabelWidth;
        width = Mathf.Max(40f, Size.X - LabelWidth - RibbonPadding);
        maxScroll = Mathf.Max(0f, length - visible);
        thumbWidth = length > 0f ? Mathf.Max(24f, width * visible / length) : 0f;
    }

    private bool IsInHorizontalBar(Vector2 position)
    {
        HorizontalMetrics(out float x, out float width, out _, out float maxScroll);
        return maxScroll > 0f &&
               position.X >= x && position.X <= x + width &&
               position.Y >= Size.Y - HorizontalBarHeight && position.Y <= Size.Y;
    }

    private void BeginHorizontalDrag(Vector2 position)
    {
        HorizontalMetrics(out float x, out float width, out float thumbWidth, out float maxScroll);
        if (maxScroll <= 0f) return;

        float thumbX = x + _scrollSeconds / maxScroll * Mathf.Max(1f, width - thumbWidth);
        _horizontalGrabPx = position.X >= thumbX && position.X <= thumbX + thumbWidth
            ? position.X - thumbX
            : thumbWidth * 0.5f;
        _draggingHorizontal = true;
        DragHorizontalTo(position.X);
    }

    private void DragHorizontalTo(float pointerX)
    {
        HorizontalMetrics(out float x, out float width, out float thumbWidth, out float maxScroll);
        if (maxScroll <= 0f) return;

        float track = Mathf.Max(1f, width - thumbWidth);
        float thumbX = Mathf.Clamp(pointerX - _horizontalGrabPx, x, x + track);
        _scrollSeconds = (thumbX - x) / track * maxScroll;
        _manualScrollUntilMs = Time.GetTicksMsec() + 1500;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && _draggingHorizontal)
        {
            DragHorizontalTo(motion.Position.X);
            AcceptEvent();
            return;
        }

        if (@event is InputEventMouseButton button)
        {
            if (button.ButtonIndex == MouseButton.Left && !button.Pressed)
            {
                if (!_draggingHorizontal) return;
                _draggingHorizontal = false;
                AcceptEvent();
                return;
            }

            float horizontalStep = Mathf.Max(0.5f, VisibleSeconds * 0.1f);

            if (button.Pressed &&
                (button.ButtonIndex == MouseButton.WheelLeft ||
                 button.ButtonIndex == MouseButton.WheelRight))
            {
                ScrollHorizontal(button.ButtonIndex == MouseButton.WheelLeft
                    ? -horizontalStep
                    : horizontalStep);
                AcceptEvent();
                return;
            }

            if (button.Pressed && button.ButtonIndex == MouseButton.WheelUp)
            {
                if (button.CtrlPressed) CycleZoom(-1);
                else if (button.ShiftPressed) ScrollHorizontal(-horizontalStep);
                else ScrollVertical(-RowHeight * 3);
                AcceptEvent();
                return;
            }

            if (button.Pressed && button.ButtonIndex == MouseButton.WheelDown)
            {
                if (button.CtrlPressed) CycleZoom(1);
                else if (button.ShiftPressed) ScrollHorizontal(horizontalStep);
                else ScrollVertical(RowHeight * 3);
                AcceptEvent();
                return;
            }

            if (button.Pressed && button.ButtonIndex == MouseButton.Left)
            {
                _draggingHorizontal = false;
                if (IsInHorizontalBar(button.Position))
                {
                    BeginHorizontalDrag(button.Position);
                    AcceptEvent();
                    return;
                }

                HandleClick(button.Position);
                AcceptEvent();
            }
        }
    }

    public override void _ShortcutInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;

        switch (key.Keycode)
        {
            case Key.Equal:
            case Key.KpAdd:
                CycleZoom(1);
                AcceptEvent();
                break;
            case Key.Minus:
            case Key.KpSubtract:
                CycleZoom(-1);
                AcceptEvent();
                break;
            case Key.Up:
                SelectRelative(-1);
                AcceptEvent();
                break;
            case Key.Down:
                SelectRelative(1);
                AcceptEvent();
                break;
            case Key.Key1:
            case Key.Key2:
            case Key.Key3:
            case Key.Key4:
            case Key.Key5:
                if (_selected > 0)
                {
                    SlotBadgePressed?.Invoke(_selected,
                        (int)(key.Keycode - Key.Key1) + 1, key.ShiftPressed);
                    AcceptEvent();
                }
                break;
        }
    }

    private void CycleZoom(int direction)
    {
        float before = _zoom01;
        SetZoom(_zoom01 + direction * 0.1f);
        if (Math.Abs(_zoom01 - before) > 1e-4f)
            ZoomChanged?.Invoke(_zoom01);
    }

    public void AdjustZoom(int direction) => CycleZoom(direction);

    private void ScrollVertical(float delta)
    {
        float total = _rows.Count * RowHeight;
        _scroll = Mathf.Clamp(_scroll + delta, 0, Mathf.Max(0, total - Size.Y));
        QueueRedraw();
    }

    private void ScrollHorizontal(float seconds)
    {
        float length = (float)(_song?.LengthSeconds ?? 0.0);
        float visible = VisibleSeconds;
        float max = Mathf.Max(0f, length - visible);
        _scrollSeconds = Mathf.Clamp(_scrollSeconds + seconds, 0f, max);
        _manualScrollUntilMs = Time.GetTicksMsec() + 1500;
        QueueRedraw();
    }

    private void HandleClick(Vector2 position)
    {
        if (IsInHorizontalBar(position)) return;

        int rowIndex = (int)((position.Y + _scroll) / RowHeight);
        if (rowIndex < 0 || rowIndex >= _rows.Count) return;
        RibbonInstrument row = _rows[rowIndex];

        if (position.X < 100)
        {
            int slot = (int)((position.X - 10) / (BadgeSize + BadgeGap)) + 1;
            if (slot >= 1 && slot <= 5)
            {
                _selected = row.Index;
                SlotBadgePressed?.Invoke(row.Index, slot, Input.IsKeyPressed(Key.Shift));
                QueueRedraw();
            }
            return;
        }

        _selected = row.Index;
        InstrumentSelected?.Invoke(row.Index);

        float ribbonX = LabelWidth;
        float ribbonWidth = Math.Max(40f, Size.X - LabelWidth - RibbonPadding);
        float visible = VisibleSeconds;
        if (_canSeek && visible > 0f && position.X >= ribbonX && position.X <= ribbonX + ribbonWidth
            && _song is { LengthSeconds: > 0 })
        {
            float seconds = _scrollSeconds + (position.X - ribbonX) / ribbonWidth * visible;
            SeekRequested?.Invoke(Math.Clamp(seconds, 0f, _song.LengthSeconds));
        }

        QueueRedraw();
    }

    private void SelectRelative(int direction)
    {
        if (_rows.Count == 0) return;
        int index = 0;
        for (int i = 0; i < _rows.Count; i++)
            if (_rows[i].Index == _selected) { index = i; break; }
        index = Math.Clamp(index + direction, 0, _rows.Count - 1);
        _selected = _rows[index].Index;
        EnsureVisible(_selected);
        InstrumentSelected?.Invoke(_selected);
        QueueRedraw();
    }

    private void EnsureVisible(int instrument)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Index != instrument) continue;
            float top = i * RowHeight;
            float bottom = top + RowHeight;
            if (top < _scroll) _scroll = top;
            else if (bottom > _scroll + Size.Y) _scroll = bottom - Size.Y;
            _scroll = Mathf.Clamp(_scroll, 0, Mathf.Max(0, _rows.Count * RowHeight - Size.Y));
            return;
        }
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (IsInHorizontalBar(atPosition)) return default;

        int rowIndex = (int)((atPosition.Y + _scroll) / RowHeight);
        if (rowIndex < 0 || rowIndex >= _rows.Count) return default;

        RibbonInstrument row = _rows[rowIndex];
        if (atPosition.X < 100) return default;

        _selected = row.Index;
        QueueRedraw();

        var preview = new PanelContainer();
        var style = new StyleBoxFlat
        {
            BgColor = new Color(row.Accent, 0.92f),
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5,
            ContentMarginLeft = 10,
            ContentMarginTop = 5,
            ContentMarginRight = 10,
            ContentMarginBottom = 5,
        };
        preview.AddThemeStyleboxOverride("panel", style);
        var label = new Label
        {
            Text = Loc.T("loadout.dragPreview", row.Name, row.Plays),
            Modulate = RetrowaveTheme.Void,
        };
        label.AddThemeFontSizeOverride("font_size", 12);
        preview.AddChild(label);
        SetDragPreview(preview);

        return new Godot.Collections.Dictionary
        {
            { "instrument", row.Index },
            { "name", row.Name },
            { "plays", row.Plays },
        };
    }

    private static string Clock(float seconds)
    {
        if (seconds < 0f) return "—";
        int total = (int)seconds;
        return $"{total / 60}:{total % 60:00}";
    }
}
