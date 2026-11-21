#if TOOLS
using Godot;

namespace SharpModGodot;

/// <summary>
/// Editor entry point for the addon. Registers the module importer so
/// .mod/.s3m/.xm/.stm/.669 files become SharpModSong resources.
/// </summary>
[Tool]
public partial class SharpModPlugin : EditorPlugin {
	private SharpModSongImporter? _importer;

	public override void _EnterTree() {
		_importer = new SharpModSongImporter();
		AddImportPlugin(_importer);
	}

	public override void _ExitTree() {
		if(_importer != null) {
			RemoveImportPlugin(_importer);
			_importer = null;
		}
	}
}
#endif
