using System;
using System.IO;
using Rosinante.Tracker.IO;
using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class ByteReaderTests
{
    [Fact]
    public void ReadsLittleEndianIntegers()
    {
        var reader = new ByteReader(new byte[] { 0x34, 0x12, 0x78, 0x56, 0x34, 0x12 });

        Assert.Equal(0x1234, reader.U16Le());
        Assert.Equal(0x12345678u, reader.U32Le());
        Assert.True(reader.EndOfData);
    }

    [Fact]
    public void ReadsBigEndianIntegers()
    {
        var reader = new ByteReader(new byte[] { 0x12, 0x34, 0xAB, 0xCD });

        Assert.Equal(0x1234, reader.U16Be());
        Assert.Equal(0xABCDu, reader.U16Be());
    }

    [Fact]
    public void TextTrimsNulAndTrailingSpaces()
    {
        var reader = new ByteReader(new byte[] { (byte)'S', (byte)'o', (byte)'n', (byte)'g',
            (byte)' ', 0, (byte)'x', (byte)'y' });

        Assert.Equal("Song", reader.Text(8));
        Assert.True(reader.EndOfData);
    }

    [Fact]
    public void TextUsesLatin1()
    {
        var reader = new ByteReader(new byte[] { 0xE9, (byte)'t', (byte)'e' });
        Assert.Equal("éte", reader.Text(3));
    }

    [Fact]
    public void ReadsSignedBytes()
    {
        var reader = new ByteReader(new byte[] { 0x7F, 0x80, 0xFF });
        Assert.Equal(127, reader.S8());
        Assert.Equal(-128, reader.S8());
        Assert.Equal(-1, reader.S8());
    }

    [Fact]
    public void OverrunThrowsFormatException()
    {
        Assert.Throws<BinaryFormatException>(static () =>
        {
            var reader = new ByteReader(new byte[2]);
            reader.U32Le();
        });
    }

    [Fact]
    public void SeekAndSkipUpdatePosition()
    {
        var reader = new ByteReader(new byte[10]);
        reader.Skip(4);
        Assert.Equal(4, reader.Position);
        Assert.Equal(6, reader.Remaining);
        reader.Seek(9);
        Assert.Equal(1, reader.Remaining);
    }

    [Fact]
    public void InvalidSeekThrows()
    {
        Assert.Throws<BinaryFormatException>(static () =>
        {
            var reader = new ByteReader(new byte[4]);
            reader.Seek(5);
        });
        Assert.Throws<BinaryFormatException>(static () =>
        {
            var reader = new ByteReader(new byte[4]);
            reader.Seek(-1);
        });
    }

    [Fact]
    public void BytesReturnsSliceWithoutCopy()
    {
        byte[] data = { 1, 2, 3, 4 };
        var reader = new ByteReader(data);
        ReadOnlySpan<byte> span = reader.Bytes(2);
        Assert.Equal(2, span.Length);
        Assert.Equal(2, reader.Position);
        Assert.Equal(new byte[] { 1, 2 }, span.ToArray());
    }
}
