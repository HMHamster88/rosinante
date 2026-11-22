#if TOOLS
using Godot;
using System;
using FileAccess = Godot.FileAccess;

namespace Rosinante.TrackerGodot;

/// <summary>
/// Imports tracker modules into <see cref="TrackerSong"/> resources so they can
/// be referenced from scenes and packed into exported games like any other asset.
/// The module bytes are embedded in the generated resource.
/// </summary>
[Tool]
public partial class TrackerSongImporter : EditorImportPlugin
{
    private const string ImporterName = "rosinante.tracker";

    public override string _GetImporterName() => ImporterName;
    public override string _GetVisibleName() => "Rosinante Tracker Song";
    public override string[] _GetRecognizedExtensions() => ["mod", "s3m", "xm", "it", "umx"];
    public override string _GetSaveExtension() => "res";
    // Script-based resources are saved as plain Resource files with the script
    // attached; declaring "TrackerSong" here makes ResourceLoader reject the
    // binary loader, which only claims native types such as "Resource".
    public override string _GetResourceType() => nameof(Resource);
    public override float _GetPriority() => 1.0f;
    public override int _GetImportOrder() => 0;
    public override int _GetFormatVersion() => 9;

    // Parsing a module touches no mutable static state, so imports could run on
    // a worker thread; Rosinante keeps them on the main thread because
    // ResourceSaver crashed (0xC0000005) with threaded imports on real XM/S3M
    // files.
    public override bool _CanImportThreaded() => false;

    public override Godot.Collections.Array<Godot.Collections.Dictionary> _GetImportOptions(string path, int presetIndex)
    {
        return [];
    }

    public override bool _GetOptionVisibility(string path, StringName optionName, Godot.Collections.Dictionary options)
    {
        return true;
    }

    public override Error _Import(string sourceFile, string savePath, Godot.Collections.Dictionary options,
            Godot.Collections.Array<string> platformVariants, Godot.Collections.Array<string> genFiles)
    {
        byte[] data;
        try
        {
            data = FileAccess.GetFileAsBytes(sourceFile);
        }
        catch (Exception ex)
        {
            GD.PushError($"Tracker: cannot read '{sourceFile}': {ex.Message}");
            return Error.Failed;
        }

        TrackerSong? song = TrackerSong.FromBytes(data);
        if (song == null)
        {
            GD.PushError($"Tracker: '{sourceFile}' is not a valid MOD/S3M/XM/IT/UMX module.");
            return Error.Failed;
        }
        song.SourceFile = sourceFile;

        Error err = ResourceSaver.Save(song, $"{savePath}.{_GetSaveExtension()}");
        if (err != Error.Ok)
        {
            GD.PushError($"Tracker: could not save the imported resource for '{sourceFile}': {err}.");
            return err;
        }
        return Error.Ok;
    }
}
#endif
