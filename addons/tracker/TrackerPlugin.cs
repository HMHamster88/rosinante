#if TOOLS
using Godot;

namespace Rosinante.TrackerGodot;

/// <summary>
/// Registers the module importer with the editor. .mod/.s3m/.xm files become
/// TrackerSong resources.
/// </summary>
[Tool]
public partial class TrackerPlugin : EditorPlugin
{
    private TrackerSongImporter? _importer;

    public override void _EnterTree()
    {
        _importer = new TrackerSongImporter();
        AddImportPlugin(_importer);
    }

    public override void _ExitTree()
    {
        if (_importer != null)
        {
            RemoveImportPlugin(_importer);
            _importer = null;
        }
    }
}
#endif
