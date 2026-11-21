using Godot;
using SharpMod;
using System;
using System.Collections.Generic;
using FileAccess = Godot.FileAccess;

namespace SharpModGodot;

/// <summary>
/// A tracker module (MOD / S3M / XM / STM / 669) plus the metadata the engine can
/// extract from it. Instances are created by <see cref="SharpModSongImporter"/> in
/// the editor, or at runtime from <see cref="FromFile"/>.
/// </summary>
[GlobalClass]
public partial class SharpModSong : Resource {
	/// <summary>Raw module file bytes. Embedded so exported games are self-contained.</summary>
	[Export] public byte[] Data { get; set; } = [];

	[Export] public string ModuleTitle { get; set; } = "";
	[Export] public string Tracker { get; set; } = "";
	/// <summary>"MOD", "S3M", "XM", "STM" or "669".</summary>
	[Export] public string Format { get; set; } = "";
	/// <summary>Project path the importer read the module from (informational).</summary>
	[Export] public string SourceFile { get; set; } = "";
	[Export] public int Channels { get; set; }
	[Export] public int SampleCount { get; set; }
	[Export] public double LengthSeconds { get; set; }
	[Export] public string[] InstrumentNames { get; set; } = [];

	// ---- Pattern timeline (see SharpModTimeline / PLAN §12) -----------------
	// Indexed by engine instrument index (0 = unused). FirstPlaySeconds is -1 for
	// samples that never play. InstrumentBuckets is [instrument * Buckets + bucket].
	[Export] public int TimelineBuckets { get; set; }
	[Export] public int TimelineTotalRows { get; set; }
	[Export] public float TimelineRowSeconds { get; set; }
	[Export] public float[] FirstPlaySeconds { get; set; } = [];
	[Export] public float[] MaxGapSeconds { get; set; } = [];
	[Export] public int[] InstrumentBuckets { get; set; } = [];

	/// <summary>
	/// Parses a module and fills the metadata fields. Returns <c>null</c> when the
	/// data is not a supported / valid module.
	/// </summary>
	public static SharpModSong? FromBytes(byte[] data, uint sampleRate = 44100) {
		if(data == null || data.Length == 0) return null;

		SoundFile sf;
		try {
			// A throwaway instance: the engine keeps no mutable static state, so
			// probing metadata cannot disturb playback of another instance.
			sf = new SoundFile(data, sampleRate, is16Bit: true, isStereo: true, loop: false);
		} catch(Exception ex) {
			GD.PushWarning($"SharpMod: could not parse module: {ex.Message}");
			return null;
		}
		if(!sf.IsValid) return null;

		string[] names;
		List<string> list = [];
		for(int i = 1; i < sf.Instruments.Length; i++) {
			SoundFile.ModInstrument inst = sf.Instruments[i];
			if(inst.Sample != null) list.Add(inst.Name);
		}
		names = list.ToArray();

		SharpModSong song = new SharpModSong {
			Data = data,
			ModuleTitle = sf.Title ?? "",
			Tracker = sf.TrackerName ?? "",
			Format = sf.Type == SoundFile.Types.C669 ? "669" : sf.Type.ToString(),
			Channels = (int)sf.ActiveChannels,
			SampleCount = (int)sf.ActiveSamples,
			LengthSeconds = sf.Length,
			InstrumentNames = names,
		};

		// Pattern scan for the loadout timeline (first play, gaps, density).
		// Runs at import/load time; runtime playback stays untouched.
		SharpModTimeline.Fill(song, sf);

		return song;
	}

	/// <summary>
	/// Loads a module from a Godot path (<c>res://</c>, <c>user://</c>) or an
	/// absolute filesystem path, returning <c>null</c> when it cannot be read.
	/// </summary>
	public static SharpModSong? FromFile(string path) {
		if(string.IsNullOrEmpty(path)) return null;

		byte[] data;
		try {
			data = path.StartsWith("res://") || path.StartsWith("user://")
				? FileAccess.GetFileAsBytes(path)
				: System.IO.File.ReadAllBytes(path);
		} catch(Exception ex) {
			GD.PushError($"SharpMod: cannot read '{path}': {ex.Message}");
			return null;
		}

		return FromBytes(data);
	}
}
