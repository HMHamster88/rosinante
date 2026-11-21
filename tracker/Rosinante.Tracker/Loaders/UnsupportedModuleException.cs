using System;

namespace Rosinante.Tracker.Loaders;

/// <summary>Raised when a module's container is recognised but cannot be loaded.</summary>
public sealed class UnsupportedModuleException : Exception
{
    public UnsupportedModuleException(string message) : base(message) { }

    public UnsupportedModuleException(string message, Exception? innerException)
        : base(message, innerException) { }
}
