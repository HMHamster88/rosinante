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

    private static readonly Color Background = new(0.035f, 0.055f, 0.09f, 0.95f);
    private static readonly Color RowA = new("0d1524");
    private static readonly Color RowB = new("0b111d");
    private static readonly Color GridLine = new("#162238");
    private static readonly Color Density = new("#4d8bd6");
    private static readonly Color Muted = new("#7d91ad");
    private static readonly Color Dim = new("#4a6182");
    private static readonly Color Text = new("#dbe7f5");
    private static readonly Color Playhead = new("#62fff0");

    private readonly List<RibbonInstrument> _rows = new();
    private readonly Dictionary<int, float> _flash = new();
    private readonly Dictionary<int, int> _peaks = new();
    private TrackerSong? _song;
    private int _selected = -1;
    private bool _canSeek = true;
    private float _scroll;
    private float _horizontalScroll;
    private float _playheadSeconds;
    private int _zoom; // 0 coarse, 1 auto, 2 fine

    public event Action<int>? InstrumentSelected;
    public event Action<double>? SeekRequested;
    public event Action<int, int>? SlotBadgePressed; // instrument, slot (1..4)
    public event Action<int>? ZoomChanged;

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
        _horizontalScroll = 0;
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

    public void SetZoom(int zoom)
    {
        _zoom = Math.Clamp(zoom, 0, 2);
        _horizontalScroll = 0;
        QueueRedraw();
    }

    public int Zoom => _zoom;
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

    public void SetPlayhead(double seconds)
    {
        float value = (float)seconds;
        if (Math.Abs(value - _playheadSeconds) < 0.001) return;
        _playheadSeconds = value;
        QueueRedraw();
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

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Background);
        if (_rows.Count == 0)
        {
            DrawString(ThemeDB.FallbackFont, new Vector2(16, 24),
                Loc.T("loadout.noAudible"), HorizontalAlignment.Left, -1, 12, Muted);
            return;
        }

        float ribbonX = LabelWidth;
        float ribbonWidth = Math.Max(40f, Size.X - LabelWidth - RibbonPadding);
        float cellWidth = _zoom == 2 ? 2f : Math.Max(2f, ribbonWidth / 220f);
        int baseBuckets = _song?.TimelineBuckets ?? 0;
        int aggregation = _zoom == 2 ? 1 : _zoom == 0 ? 16 : 4;
        if (baseBuckets <= 0) aggregation = 1;
        int columns = Math.Max(1, baseBuckets / aggregation);
        float contentWidth = Math.Max(ribbonWidth, columns * cellWidth);
        float maxScroll = Math.Max(0, contentWidth - ribbonWidth);
        _horizontalScroll = Mathf.Clamp(_horizontalScroll, 0f, maxScroll);

        int firstRow = Math.Max(0, (int)(_scroll / RowHeight));
        int lastRow = Math.Min(_rows.Count - 1, (int)((_scroll + Size.Y) / RowHeight) + 1);

        for (int rowIndex = firstRow; rowIndex <= lastRow; rowIndex++)
        {
            RibbonInstrument row = _rows[rowIndex];
            float y = rowIndex * RowHeight - _scroll;
            DrawRow(row, rowIndex, y, ribbonX, ribbonWidth, contentWidth, cellWidth,
                aggregation, columns);
        }

        DrawScrollbars(contentWidth, ribbonWidth, maxScroll);
        DrawPlayhead(ribbonX, contentWidth, maxScroll);
    }

    private void DrawRow(RibbonInstrument row, int rowIndex, float y, float ribbonX,
        float ribbonWidth, float contentWidth, float cellWidth, int aggregation, int columns)
    {
        bool selected = row.Selected || row.Index == _selected;
        Color background = selected ? new Color("111d2f") : rowIndex % 2 == 0 ? RowA : RowB;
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
            DrawRect(new Rect2(bx, by, BadgeSize, BadgeSize),
                active ? row.Accent : new Color("#121d2e"));
            DrawRect(new Rect2(bx, by, BadgeSize, 1), active ? row.Accent : GridLine);
            DrawRect(new Rect2(bx, by + BadgeSize - 1, BadgeSize, 1),
                active ? row.Accent : GridLine);
            DrawRect(new Rect2(bx, by, 1, BadgeSize), active ? row.Accent : GridLine);
            DrawRect(new Rect2(bx + BadgeSize - 1, by, 1, BadgeSize),
                active ? row.Accent : GridLine);
            DrawString(ThemeDB.FallbackFont, new Vector2(bx + 4, by + 11),
                slot.ToString(), HorizontalAlignment.Left, -1, 9,
                active ? new Color("#071018") : Dim);
        }

        // Labels.
        string name = row.Name.Length > 24 ? row.Name[..24] : row.Name;
        DrawString(ThemeDB.FallbackFont, new Vector2(100, y + 19), name,
            HorizontalAlignment.Left, -1, 12, selected ? Text : new Color("#c8d6e8"));
        DrawString(ThemeDB.FallbackFont, new Vector2(266, y + 19),
            $"{row.Plays}×", HorizontalAlignment.Right, 44, 10, Muted);
        DrawString(ThemeDB.FallbackFont, new Vector2(312, y + 19),
            row.FirstSeconds < 0 ? "—" : Clock(row.FirstSeconds),
            HorizontalAlignment.Right, 44, 10, Muted);

        // Ribbon.
        float ry = y + (RowHeight - 3 - 18) / 2f;
        DrawRect(new Rect2(ribbonX, ry, ribbonWidth, 18), new Color("#09101c"));
        if (_song is not null && _song.TimelineBuckets > 0 && _song.InstrumentBuckets.Length > 0)
        {
            int buckets = _song.TimelineBuckets;
            int stride = _song.InstrumentBuckets.Length / buckets;
            int instrument = row.Index;
            if (instrument > 0 && instrument < stride)
            {
                int peak = _peaks.TryGetValue(instrument, out int cachedPeak) && cachedPeak > 0
                    ? cachedPeak
                    : 1;

                float scrollBuckets = _horizontalScroll / cellWidth * aggregation;
                int firstBucket = Math.Max(0, (int)scrollBuckets);
                int lastBucket = Math.Min(buckets, firstBucket + (int)(ribbonWidth / cellWidth) * aggregation + aggregation);

                for (int column = 0; column < columns; column++)
                {
                    int bucket = column * aggregation;
                    if (bucket + aggregation <= firstBucket || bucket >= lastBucket) continue;

                    int count = 0;
                    for (int b = bucket; b < Math.Min(bucket + aggregation, buckets); b++)
                        count += _song.InstrumentBuckets[instrument * buckets + b];
                    if (count <= 0) continue;

                    float x = ribbonX + column * cellWidth - _horizontalScroll;
                    if (x + cellWidth < ribbonX || x > ribbonX + ribbonWidth) continue;

                    float ratio = Mathf.Clamp(Mathf.Log(1f + count) / Mathf.Log(1f + peak), 0f, 1f);
                    float h = Mathf.Max(2f, 16f * ratio);
                    float width = Mathf.Max(1f, cellWidth - 0.6f);
                    DrawRect(new Rect2(x, ry + 17 - h, width, h), new Color(Density, 0.25f + 0.65f * ratio));
                }
            }
        }

        // First-play marker.
        if (row.FirstSeconds >= 0 && _song is { LengthSeconds: > 0 })
        {
            float x = ribbonX + (float)(row.FirstSeconds / _song.LengthSeconds) * contentWidth - _horizontalScroll;
            if (x >= ribbonX && x <= ribbonX + ribbonWidth)
                DrawRect(new Rect2(x, ry - 2, 1.5f, 22), row.Accent);
        }

        // Order separators.
        if (_song is not null && _song.OrderStartSeconds.Length > 0 && _song.LengthSeconds > 0)
        {
            foreach (float start in _song.OrderStartSeconds)
            {
                if (start < 0f) continue;
                float x = ribbonX + (start / (float)_song.LengthSeconds) * contentWidth - _horizontalScroll;
                if (x <= ribbonX || x >= ribbonX + ribbonWidth) continue;
                DrawRect(new Rect2(x, ry, 1, 18), new Color("#20324a", 0.55f));
            }
        }

        // Flash on the row when the instrument sounds.
        if (_flash.TryGetValue(row.Index, out float flash) && flash > 0f)
        {
            DrawRect(new Rect2(0, y, Size.X, RowHeight - 3), new Color(row.Accent, 0.10f * flash));
        }
    }

    private void DrawPlayhead(float ribbonX, float contentWidth, float maxScroll)
    {
        if (_song is null || _song.LengthSeconds <= 0) return;

        float x = ribbonX + _playheadSeconds / (float)_song.LengthSeconds * contentWidth - _horizontalScroll;
        if (x < ribbonX || x > ribbonX + (Size.X - LabelWidth - RibbonPadding)) return;

        DrawRect(new Rect2(x, 0, 1.4f, Size.Y), new Color(Playhead, 0.9f));
        DrawCircle(new Vector2(x + 0.7f, 2), 3f, Playhead);
    }

    private void DrawScrollbars(float contentWidth, float ribbonWidth, float maxScroll)
    {
        if (_rows.Count * RowHeight > Size.Y)
        {
            float total = _rows.Count * RowHeight;
            float height = Mathf.Max(24f, Size.Y * Size.Y / total);
            float y = _scroll / Mathf.Max(1f, total - Size.Y) * (Size.Y - height);
            DrawRect(new Rect2(Size.X - 7, 0, 5, Size.Y), new Color("#0f1a2b"));
            DrawRect(new Rect2(Size.X - 7, y, 5, height), new Color("#2f4665"));
        }

        if (maxScroll > 0f)
        {
            float width = Mathf.Max(24f, Size.X * ribbonWidth / contentWidth);
            float x = _horizontalScroll / maxScroll * Mathf.Max(1f, Size.X - width);
            DrawRect(new Rect2(0, Size.Y - 4, Size.X, 3), new Color("#0f1a2b"));
            DrawRect(new Rect2(x, Size.Y - 4, width, 3), new Color("#2f4665"));
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton button)
        {
            if (button.Pressed && button.ButtonIndex == MouseButton.WheelUp)
            {
                if (button.CtrlPressed) CycleZoom(-1);
                else if (button.ShiftPressed) ScrollHorizontal(-80f);
                else ScrollVertical(-RowHeight * 3);
                AcceptEvent();
                return;
            }

            if (button.Pressed && button.ButtonIndex == MouseButton.WheelDown)
            {
                if (button.CtrlPressed) CycleZoom(1);
                else if (button.ShiftPressed) ScrollHorizontal(80f);
                else ScrollVertical(RowHeight * 3);
                AcceptEvent();
                return;
            }

            if (button.Pressed && button.ButtonIndex == MouseButton.Left)
            {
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
                    SlotBadgePressed?.Invoke(_selected, (int)(key.Keycode - Key.Key1) + 1);
                    AcceptEvent();
                }
                break;
        }
    }

    private void CycleZoom(int direction)
    {
        _zoom = Math.Clamp(_zoom + direction, 0, 2);
        _horizontalScroll = 0;
        ZoomChanged?.Invoke(_zoom);
        QueueRedraw();
    }

    public void AdjustZoom(int direction) => CycleZoom(direction);

    private void ScrollVertical(float delta)
    {
        float total = _rows.Count * RowHeight;
        _scroll = Mathf.Clamp(_scroll + delta, 0, Mathf.Max(0, total - Size.Y));
        QueueRedraw();
    }

    private void ScrollHorizontal(float delta)
    {
        if (_zoom != 2) return;
        _horizontalScroll += delta;
        QueueRedraw();
    }

    private void HandleClick(Vector2 position)
    {
        int rowIndex = (int)((position.Y + _scroll) / RowHeight);
        if (rowIndex < 0 || rowIndex >= _rows.Count) return;
        RibbonInstrument row = _rows[rowIndex];

        if (position.X < 100)
        {
            int slot = (int)((position.X - 10) / (BadgeSize + BadgeGap)) + 1;
            if (slot >= 1 && slot <= 5)
            {
                _selected = row.Index;
                SlotBadgePressed?.Invoke(row.Index, slot);
                QueueRedraw();
            }
            return;
        }

        _selected = row.Index;
        InstrumentSelected?.Invoke(row.Index);

        float ribbonX = LabelWidth;
        float ribbonWidth = Math.Max(40f, Size.X - LabelWidth - RibbonPadding);
        if (_canSeek && position.X >= ribbonX && position.X <= ribbonX + ribbonWidth
            && _song is { LengthSeconds: > 0 })
        {
            float cellWidth = _zoom == 2 ? 2f : Math.Max(2f, ribbonWidth / 220f);
            int aggregation = _zoom == 2 ? 1 : _zoom == 0 ? 16 : 4;
            int columns = Math.Max(1, (_song.TimelineBuckets) / aggregation);
            float contentWidth = Math.Max(ribbonWidth, columns * cellWidth);
            float fraction = (position.X - ribbonX + _horizontalScroll) / contentWidth;
            SeekRequested?.Invoke(Math.Clamp(fraction, 0f, 1f) * _song.LengthSeconds);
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
            Modulate = new Color("#071018"),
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
