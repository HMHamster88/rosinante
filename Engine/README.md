# Vendored SharpMod engine

This folder is a copy of the engine from `SharpMod/SharpMod` (the upstream library),
not a NuGet/project dependency. It is compiled as the local `SharpMod.Engine`
class library so the Godot addon is self-contained.

- Upstream: https://github.com/morphx666/SharpMod
- License: MIT (see `LICENSE` in this folder)
- Copied: 2026-11-21

The only change from upstream is the target framework (`net8.0`, required by
Godot 4.x .NET projects) and the .NET 8 `System.Text.Encoding.CodePages`
package version. Engine behaviour is untouched; keep it that way when updating.
