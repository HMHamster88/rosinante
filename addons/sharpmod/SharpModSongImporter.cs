#if TOOLS
using Godot;
using System;
using FileAccess = Godot.FileAccess;

namespace SharpModGodot;

/// <summary>
/// Imports tracker modules into <see cref="SharpModSong"/> resources so they can
/// be referenced from scenes and packed into exported games like any other asset.
/// The module bytes are embedded in the generated resource.
/// </summary>
[Tool]
public partial class SharpModSongImporter : EditorImportPlugin {
	private const string ImporterName = "sharpmod.song";

	public override string _GetImporterName() => ImporterName;
	public override string _GetVisibleName() => "SharpMod Song";
	public override string[] _GetRecognizedExtensions() =>
		["mod", "s3m", "xm", "stm", "669"];
	public override string _GetSaveExtension() => "res";
	// Script-based resources are saved as plain Resource files with the script
	// attached; declaring "SharpModSong" here makes ResourceLoader reject the
	// binary loader, which only claims native types such as "Resource".
	public override string _GetResourceType() => nameof(Resource);
	public override float _GetPriority() => 1.0f;
	public override int _GetImportOrder() => 0;
	public override int _GetFormatVersion() => 3;

	// Parsing a module touches no mutable static state, so imports can run on
	// Godot's import worker threads.
	// Rosinante: threaded import crashed ResourceSaver (0xC0000005) on real XM/S3M
	// files, so imports run on the main thread instead.
	public override bool _CanImportThreaded() => false;

	public override Godot.Collections.Array<Godot.Collections.Dictionary> _GetImportOptions(string path, int presetIndex) {
		return [];
	}

	public override bool _GetOptionVisibility(string path, StringName optionName, Godot.Collections.Dictionary options) {
		return true;
	}

	public override Error _Import(string sourceFile, string savePath, Godot.Collections.Dictionary options,
			Godot.Collections.Array<string> platformVariants, Godot.Collections.Array<string> genFiles) {
		byte[] data;
		try {
			data = FileAccess.GetFileAsBytes(sourceFile);
		} catch(Exception ex) {
			GD.PushError($"SharpMod: cannot read '{sourceFile}': {ex.Message}");
			return Error.Failed;
		}

		SharpModSong? song = SharpModSong.FromBytes(data);
		if(song == null) {
			GD.PushError($"SharpMod: '{sourceFile}' is not a valid MOD/S3M/XM/STM/669 module.");
			return Error.Failed;
		}
		song.SourceFile = sourceFile;

		Error err = ResourceSaver.Save(song, $"{savePath}.{_GetSaveExtension()}");
		if(err != Error.Ok) {
			GD.PushError($"SharpMod: could not save the imported resource for '{sourceFile}': {err}.");
			return err;
		}
		return Error.Ok;
	}
}
#endif
