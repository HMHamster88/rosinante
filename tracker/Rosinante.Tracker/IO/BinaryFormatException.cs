using System;

namespace Rosinante.Tracker.IO;

/// <summary>Raised when a module stream is truncated or structurally invalid.</summary>
public sealed class BinaryFormatException : Exception
{
    public BinaryFormatException(string message) : base(message) { }
    public BinaryFormatException(string message, Exception inner) : base(message, inner) { }
}
