using System;

namespace Rosinante.Tracker.IO;

/// <summary>
/// Bounds-checked binary reader over a byte span. All tracker formats are
/// little-endian except the Amiga/MOD header fields, which are big-endian;
/// both variants are provided so loaders never hand-roll shifts.
/// </summary>
public ref struct ByteReader
{
    private readonly ReadOnlySpan<byte> _data;
    private int _position;

    public ByteReader(ReadOnlySpan<byte> data)
    {
        _data = data;
        _position = 0;
    }

    public readonly int Position => _position;
    public readonly int Length => _data.Length;
    public readonly int Remaining => _data.Length - _position;
    public readonly bool EndOfData => _position >= _data.Length;

    public void Seek(int position)
    {
        if ((uint)position > (uint)_data.Length)
            throw new BinaryFormatException($"seek to {position} is outside the {_data.Length}-byte input");
        _position = position;
    }

    public void Skip(int count)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count));
        Ensure(count);
        _position += count;
    }

    public byte U8()
    {
        Ensure(1);
        return _data[_position++];
    }

    public sbyte S8() => unchecked((sbyte)U8());

    public ushort U16Le()
    {
        Ensure(2);
        ushort value = (ushort)(_data[_position] | (_data[_position + 1] << 8));
        _position += 2;
        return value;
    }

    public ushort U16Be()
    {
        Ensure(2);
        ushort value = (ushort)((_data[_position] << 8) | _data[_position + 1]);
        _position += 2;
        return value;
    }

    public uint U32Le()
    {
        Ensure(4);
        uint value = (uint)(_data[_position]
            | (_data[_position + 1] << 8)
            | (_data[_position + 2] << 16)
            | (_data[_position + 3] << 24));
        _position += 4;
        return value;
    }

    public ReadOnlySpan<byte> Bytes(int count)
    {
        Ensure(count);
        ReadOnlySpan<byte> slice = _data.Slice(_position, count);
        _position += count;
        return slice;
    }

    public byte[] BytesCopy(int count) => Bytes(count).ToArray();

    /// <summary>
    /// Fixed-width Latin-1 text (the de-facto tracker encoding for titles and
    /// sample names), trimmed at the first NUL and then at trailing spaces.
    /// </summary>
    public string Text(int count)
    {
        ReadOnlySpan<byte> raw = Bytes(count);
        int length = raw.IndexOf((byte)0);
        if (length >= 0) raw = raw[..length];
        return System.Text.Encoding.Latin1.GetString(raw).TrimEnd(' ');
    }

    private readonly void Ensure(int count)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count));
        if (_position > _data.Length - count)
            throw new BinaryFormatException(
                $"need {count} bytes at offset {_position}, only {Remaining} remain");
    }
}
