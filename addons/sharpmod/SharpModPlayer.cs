using Godot;
using SharpMod;
using System;

namespace SharpModGodot;

/// <summary>
/// Plays a <see cref="SharpModSong"/> through Godot's audio pipeline.
///
/// SharpMod is a push-based producer: every <c>_Process</c> reads the next PCM
/// chunk on the main thread (the engine is not thread-safe) and pushes it into an
/// <see cref="AudioStreamGeneratorPlayback"/>. The generator ring buffer provides
/// the back-pressure, so a slow frame only risks a short underrun, never a flood.
/// </summary>
[GlobalClass]
public partial class SharpModPlayer : AudioStreamPlayer {
	[Signal] public delegate void SongLoadedEventHandler();
	[Signal] public delegate void PatternChangedEventHandler(int order, int pattern, int row);
	[Signal] public delegate void RowChangedEventHandler(int row, Godot.Collections.Array<Godot.Collections.Dictionary> notes);

	/// <summary>Module resource to play. Takes precedence over <see cref="SongPath"/>.</summary>
	[Export] public SharpModSong? Song { get; set; }

	/// <summary>Fallback path (res://, user:// or absolute) when <see cref="Song"/> is null.</summary>
	[Export(PropertyHint.File, "*.mod, *.s3m, *.xm, *.stm, *.669")]
	public string SongPath { get; set; } = "";

	[Export] public bool PlayOnLoad { get; set; }
	[Export] public bool Loop { get; set; }

	/// <summary>Generator and engine sample rate. Applied when a module is loaded.</summary>
	[Export(PropertyHint.Range, "8000,192000,1")]
	public float MixRate { get; set; } = 44100f;

	/// <summary>Audio ahead of the playback cursor, in seconds.</summary>
	[Export(PropertyHint.Range, "0.05,2,0.01")]
	public float BufferLength { get; set; } = 0.15f;

	/// <summary>Frames generated per read. Applied when a module is loaded.</summary>
	[Export(PropertyHint.Range, "64,4096,1")]
	public int ChunkFrames { get; set; } = 512;

	private SoundFile? _song;
	private AudioStreamGenerator? _generator;
	private AudioStreamGeneratorPlayback? _playback;
	private byte[] _pcm = [];
	private Vector2[] _frames = [];
	private byte[]? _data;
	private int[]? _instrumentPlayCounts;
	private uint _lastRow = uint.MaxValue;
	private uint _lastPattern = uint.MaxValue;
	private bool _ended;

	public bool IsSongPlaying => _song != null && Playing && !StreamPaused && !_ended;
	public int CurrentPattern => _song == null ? -1 : (int)_song.Pattern;
	public int CurrentRow => _song == null ? -1 : (int)_song.Row;
	public int CurrentOrder => _song == null ? -1 : (int)_song.CurrentPattern;
	public int OrderCount => _song?.Order.Length ?? 0;
	public double SongLength => _song?.Length ?? 0;

	/// <summary>Generator underruns (skipped buffers) since the current stream started.</summary>
	public int UnderrunCount => _playback?.GetSkips() ?? 0;

	/// <summary>Approximate playback position in seconds (order/row based).</summary>
	public double PlaybackSeconds {
		get {
			if(_song == null || _song.PositionCount == 0) return 0;
			return (double)_song.Position / _song.PositionCount * _song.Length;
		}
	}

	public override void _Ready() {
		SetProcess(false);

		if(Song != null) {
			Load(Song);
		} else if(!string.IsNullOrEmpty(SongPath)) {
			LoadFromFile(SongPath);
		}

		if(PlayOnLoad) PlaySong();
	}

	public override void _ExitTree() {
		SetProcess(false);
		if(Playing) Stop();
		ReleasePlayback();
		_song = null;
		Stream = null;
		_generator?.Dispose();
		_generator = null;
		// RefCounted wrappers release their native reference from the finalizer;
		// force that here so a quit in the middle of playback is leak-report clean.
		GC.Collect();
		GC.WaitForPendingFinalizers();
	}

	public override void _Process(double delta) {
		FillAvailable();
	}

	/// <summary>Loads a module resource. Returns false for null/empty/invalid songs.</summary>
	public bool Load(SharpModSong? song) {
		if(song == null || song.Data == null || song.Data.Length == 0) {
			GD.PushError("SharpMod: cannot load an empty song resource.");
			return false;
		}
		return LoadBytes(song.Data, song.ModuleTitle);
	}

	/// <summary>Loads a module from a Godot or filesystem path.</summary>
	public bool LoadFromFile(string path) {
		SharpModSong? song = SharpModSong.FromFile(path);
		if(song == null) {
			GD.PushError($"SharpMod: cannot load module '{path}'.");
			return false;
		}
		Song = song;
		return Load(song);
	}

	private bool LoadBytes(byte[] data, string label) {
		SoundFile sf;
		try {
			sf = new SoundFile(data, (uint)Math.Max(8000f, MixRate), is16Bit: true, isStereo: true, loop: Loop);
		} catch(Exception ex) {
			GD.PushError($"SharpMod: failed to parse '{label}': {ex.Message}");
			return false;
		}
		if(!sf.IsValid) {
			GD.PushError($"SharpMod: unsupported or corrupt module '{label}'.");
			return false;
		}

		StopSong();

		int chunk = Math.Clamp(ChunkFrames, 64, 4096);
		_data = data;
		_song = sf;
		_instrumentPlayCounts = null;
		_pcm = new byte[chunk * 4];
		_frames = new Vector2[chunk];
		_lastRow = uint.MaxValue;
		_lastPattern = uint.MaxValue;
		_ended = false;

		_generator = new AudioStreamGenerator {
			MixRate = Math.Max(8000f, MixRate),
			BufferLength = Math.Max(0.05f, BufferLength),
		};
		Stream = _generator;

		EmitSignal(SignalName.SongLoaded);
		return true;
	}

	/// <summary>Starts (or resumes) playback, loading the configured song if needed.</summary>
	public void PlaySong() {
		if(_song == null) {
			if(Song != null) {
				if(!Load(Song)) return;
			} else if(!string.IsNullOrEmpty(SongPath)) {
				if(!LoadFromFile(SongPath)) return;
			} else {
				return;
			}
		}

		if(_song == null) return;

		if(_ended) {
			// Replaying after the end must rewind; the engine keeps the final
			// position otherwise and would finish again on the first chunk.
			_song.Position = 0;
			_lastRow = uint.MaxValue;
			_lastPattern = uint.MaxValue;
		}

		if(!Playing) Play();
		ReleasePlayback();
		_playback = GetStreamPlayback() as AudioStreamGeneratorPlayback;
		if(_playback == null) {
			GD.PushError("SharpMod: the audio generator is unavailable (is the stream assigned?).");
			return;
		}

		StreamPaused = true;
		_ended = false;
		SetProcess(true);
		// Fill the ring before unmuting so playback does not start against an
		// empty buffer (each skipped mix block shows up in UnderrunCount).
		FillAvailable();
		StreamPaused = false;
	}

	public void PauseSong() {
		if(_song == null || !Playing || _ended) return;
		StreamPaused = true;
		SetProcess(false);
	}

	public void ResumeSong() {
		if(_song == null || _ended) return;
		if(!Playing || _playback == null) {
			PlaySong();
			return;
		}
		StreamPaused = false;
		SetProcess(true);
		FillAvailable();
	}

	/// <summary>Stops playback and rewinds to the start of the module.</summary>
	public void StopSong() {
		SetProcess(false);
		if(Playing) Stop();
		ReleasePlayback();
		_ended = false;
		if(_song != null) _song.Position = 0;
	}

	/// <summary>Re-parses the module with a new loop setting (Loop is ctor-only in SharpMod).</summary>
	public void SetLoop(bool loop) {
		if(Loop == loop) return;
		Loop = loop;
		if(_data == null || _song == null) return;

		bool wasPlaying = IsSongPlaying;
		LoadBytes(_data, Song?.ModuleTitle ?? "module");
		if(wasPlaying) PlaySong();
	}

	public void SeekToOrderRow(int order, int row) {
		if(_song == null) return;

		int maxOrder = Math.Max(0, _song.Order.Length - 1);
		order = Math.Clamp(order, 0, maxOrder);
		// Order lists may contain 0xFF end markers (and malformed pattern
		// indices); seeking onto those would immediately stop playback.
		while(order > 0 && (_song.Order[order] == 0xFF || _song.Order[order] >= _song.Patterns.Length)) order--;
		if(_song.Order[order] == 0xFF || _song.Order[order] >= _song.Patterns.Length) return;

		row = Math.Clamp(row, 0, 63);
		uint pos = (uint)(order * 64 + row);
		if(_song.PositionCount > 0) pos = Math.Min(pos, _song.PositionCount - 1);

		_song.Position = pos;
		_lastRow = uint.MaxValue;
		_lastPattern = uint.MaxValue;
		_ended = false;

		// AudioStreamGeneratorPlayback.clear_buffer() refuses to run while the
		// generator is active, so restart the stream to drop the stale queue.
		if(Playing) {
			bool paused = StreamPaused;
			if(!RecreatePlayback(paused)) return;
			if(!paused) FillAvailable();
		}
	}

	/// <summary>Seeks by fraction of the song's reported length (approximate).</summary>
	public void SeekToSeconds(double seconds) {
		if(_song == null || _song.Length <= 0 || _song.PositionCount == 0) return;
		double fraction = Math.Clamp(seconds / _song.Length, 0.0, 1.0);
		SeekToOrderRow((int)(fraction * _song.Order.Length), 0);
	}

	/// <summary>Mutes/unmutes one engine channel without stopping playback.</summary>
	public void SetChannelMute(int channel, bool muted) {
		if(_song == null || channel < 0 || channel >= _song.Channels.Length) return;
		_song.Channels[channel].Muted = muted;
	}

	/// <summary>Returns the current mute state of an engine channel.</summary>
	public bool GetChannelMute(int channel) {
		if(_song == null || channel < 0 || channel >= _song.Channels.Length) return false;
		return _song.Channels[channel].Muted;
	}

	private void ReleasePlayback() {
		_playback?.Dispose();
		_playback = null;
	}

	/// <summary>Stops and restarts the generator, flushing the queued audio.</summary>
	private bool RecreatePlayback(bool paused) {
		if(Playing) Stop();
		ReleasePlayback();
		Play();
		_playback = GetStreamPlayback() as AudioStreamGeneratorPlayback;
		if(_playback == null) {
			GD.PushError("SharpMod: the audio generator is unavailable after a stream restart.");
			return false;
		}
		// Prime before unmuting (see PlaySong) so seeking does not count as an
		// underrun; leave the stream paused when the caller was paused.
		StreamPaused = true;
		FillAvailable();
		StreamPaused = paused;
		return true;
	}

	private void FillAvailable() {
		if(_playback == null || _frames.Length == 0) return;
		// Keep the ring buffer topped up. Pushing full chunks keeps the reusable
		// frame array exactly sized, so the hot path allocates nothing.
		int guard = 0;
		while(_playback.GetFramesAvailable() >= _frames.Length && guard++ < 128) {
			if(!PushChunk()) return;
		}
	}

	private bool PushChunk() {
		if(_song == null || _playback == null) return false;

		uint read = _song.Read(_pcm, (uint)_pcm.Length);
		if(read == 0) {
			// SharpMod only returns 0 at end-of-song (or for an invalid file);
			// with Loop enabled it restarts internally and keeps producing data.
			if(!_song.Loop) {
				FinishSong();
				return false;
			}
			Array.Clear(_pcm, 0, _pcm.Length);
		} else if(read < _pcm.Length) {
			Array.Clear(_pcm, (int)read, _pcm.Length - (int)read);
		}

		SharpModAudio.S16StereoToFrames(_pcm, _frames);
		_playback.PushBuffer(_frames);
		EmitPositionSignals();
		return true;
	}

	private void EmitPositionSignals() {
		if(_song == null) return;

		uint row = _song.Row;
		uint pattern = _song.CurrentPattern;
		if(pattern != _lastPattern) {
			_lastPattern = pattern;
			EmitSignal(SignalName.PatternChanged, (int)pattern, (int)_song.Pattern, (int)row);
		}
		if(row != _lastRow) {
			_lastRow = row;
			EmitSignal(SignalName.RowChanged, (int)row, BuildRowNotes(row));
		}
	}

	/// <summary>
	/// Notes triggered on the current pattern row. Each entry is a Dictionary with:
	/// channel (0-based), order, pattern, row, note ("C-5", "OFF", "CUT"),
	/// note_number, instrument, instrument_name, frequency (Hz), duration
	/// (seconds; -1 = loops indefinitely), looping, volume.
	/// </summary>
	public Godot.Collections.Array<Godot.Collections.Dictionary> GetRowNotes() {
		return BuildRowNotes(_song?.Row ?? 0);
	}

	/// <summary>
	/// Instruments (samples) available in the current module. Each entry is a
	/// Dictionary with: index, name, length (frames), loop_start, loop_end,
	/// volume, is16bit, isstereo. Slot 0 and empty instrument slots are skipped.
	/// </summary>
	public Godot.Collections.Array<Godot.Collections.Dictionary> GetInstruments() {
		var instruments = new Godot.Collections.Array<Godot.Collections.Dictionary>();
		if(_song == null) return instruments;

		for(int i = 1; i < _song.Instruments.Length; i++) {
			SoundFile.ModInstrument inst = _song.Instruments[i];
			if(inst.Sample == null || inst.Sample.Length == 0) continue;
			instruments.Add(new Godot.Collections.Dictionary {
				{ "index", i },
				{ "name", inst.Name ?? "" },
				{ "length", (int)inst.Length },
				{ "loop_start", (int)inst.LoopStart },
				{ "loop_end", (int)inst.LoopEnd },
				{ "volume", inst.Volume },
				{ "is16bit", inst.Is16Bit },
				{ "isstereo", inst.IsStereo },
			});
		}
		return instruments;
	}

	/// <summary>
	/// Instrument indices currently producing sound (unmuted, audible, sample not
	/// finished), sorted ascending. Cheap enough to poll for UI highlighting.
	/// </summary>
	public int[] GetPlayingInstruments() {
		if(_song == null) return [];

		int count = _song.Instruments.Length;
		bool[] seen = new bool[count];
		int unique = 0;
		int channels = (int)Math.Min(_song.ActiveChannels, (uint)_song.Channels.Length);
		for(int ch = 0; ch < channels; ch++) {
			SoundFile.ModChannel c = _song.Channels[ch];
			if(c.Muted || c.Sample == null || c.Length == 0 || c.Volume <= 0) continue;
			int index = (int)c.InstrumentIndex;
			if(index > 0 && index < count && !seen[index]) {
				seen[index] = true;
				unique++;
			}
		}

		if(unique == 0) return [];
		int[] result = new int[unique];
		int n = 0;
		for(int i = 1; i < count; i++) {
			if(seen[i]) result[n++] = i;
		}
		return result;
	}

	/// <summary>
	/// Number of times each instrument is triggered across the whole module.
	/// The order list is scanned linearly (pattern jump/loop effects are not
	/// simulated); notes without an instrument use the channel's last one.
	/// Returns one entry per non-empty sample: index, name, count.
	/// </summary>
	public Godot.Collections.Array<Godot.Collections.Dictionary> GetInstrumentPlayCounts() {
		var counts = new Godot.Collections.Array<Godot.Collections.Dictionary>();
		if(_song == null) return counts;

		_instrumentPlayCounts ??= ComputeInstrumentPlayCounts(_song);
		for(int i = 1; i < _song.Instruments.Length; i++) {
			SoundFile.ModInstrument inst = _song.Instruments[i];
			if(inst.Sample == null || inst.Sample.Length == 0) continue;
			counts.Add(new Godot.Collections.Dictionary {
				{ "index", i },
				{ "name", inst.Name ?? "" },
				{ "count", _instrumentPlayCounts[i] },
			});
		}
		return counts;
	}

	/// <summary>Whole-track play count for one instrument slot (0 when empty/out of range).</summary>
	public int GetInstrumentPlayCount(int instrumentIndex) {
		if(_song == null || instrumentIndex <= 0 || instrumentIndex >= _song.Instruments.Length) return 0;
		_instrumentPlayCounts ??= ComputeInstrumentPlayCounts(_song);
		return _instrumentPlayCounts[instrumentIndex];
	}

	private static int[] ComputeInstrumentPlayCounts(SoundFile sf) {
		int slots = sf.Instruments.Length;
		int[] counts = new int[slots];
		int[] lastInstrument = new int[32];
		int channels = (int)Math.Min(sf.ActiveChannels, (uint)sf.Channels.Length);
		if(channels <= 0) return counts;

		int stride = sf.Type == SoundFile.Types.MOD ? 4 : 6;
		byte[] order = sf.Order;
		for(int orderIndex = 0; orderIndex < order.Length; orderIndex++) {
			int pattern = order[orderIndex];
			if(pattern == 0xFF) break; // end marker (loaders pad the order list with it)
			if(pattern >= sf.Patterns.Length) continue;

			byte[] data = sf.Patterns[pattern];
			int rowBytes = channels * stride;
			for(int row = 0; row < 64; row++) {
				int baseIndex = row * rowBytes;
				if(baseIndex + rowBytes > data.Length) break;

				for(int ch = 0; ch < channels; ch++) {
					int o = baseIndex + ch * stride;
					bool hasNote;
					uint instrument;

					if(sf.Type == SoundFile.Types.MOD) {
						uint period = (uint)(((data[o] & 0x0F) << 8) | data[o + 1]);
						instrument = (uint)((data[o] & 0xF0) | (data[o + 2] >> 4));
						hasNote = period != 0;
					} else {
						int mode = data[o];
						instrument = data[o + 2];
						hasNote = (mode & 0x20) != 0 && data[o + 1] < 0xF0; // FE/FF = cut/off
					}

					// Instrument-only cells change the sample an instrument-less note will use.
					if(instrument != 0) lastInstrument[ch] = (int)instrument;
					if(!hasNote) continue;

					int index = instrument != 0 ? (int)instrument : lastInstrument[ch];
					if(index <= 0 || index >= slots) continue;
					if(sf.Instruments[index].Sample == null) continue;
					counts[index]++;
				}
			}
		}
		return counts;
	}

	private static readonly string[] NoteNames =
		["C-", "C#", "D-", "D#", "E-", "F-", "F#", "G-", "G#", "A-", "A#", "B-"];

	private static string NoteName(int note) {
		if(note < 0) note = 0;
		return NoteNames[note % 12] + (note / 12).ToString();
	}

	private Godot.Collections.Array<Godot.Collections.Dictionary> BuildRowNotes(uint row) {
		var notes = new Godot.Collections.Array<Godot.Collections.Dictionary>();
		if(_song == null) return notes;

		uint pattern = _song.Pattern;
		if(pattern >= (uint)_song.Patterns.Length) return notes;
		byte[] data = _song.Patterns[pattern];

		uint activeChannels = _song.ActiveChannels;
		int stride = _song.Type == SoundFile.Types.MOD ? 4 : 6;
		int baseIndex = (int)(row * activeChannels * (uint)stride);
		if(baseIndex < 0 || baseIndex >= data.Length) return notes;

		int channels = (int)Math.Min(activeChannels, (uint)_song.Channels.Length);
		for(int ch = 0; ch < channels; ch++) {
			int o = baseIndex + ch * stride;
			if(o + stride > data.Length) break;

			bool hasNote = false;
			bool noteOff = false;
			bool noteCut = false;
			int cellNote = 0;
			uint cellInstrument = 0;

			if(_song.Type == SoundFile.Types.MOD) {
				uint period = (uint)(((data[o] & 0x0F) << 8) | data[o + 1]);
				cellInstrument = (uint)((data[o] & 0xF0) | (data[o + 2] >> 4));
				if(period != 0) {
					hasNote = true;
					// The engine maps every format onto Amiga-style periods; 0x1AB is C-5.
					cellNote = (int)Math.Round(60.0 - 12.0 * Math.Log2(period / 427.0));
				}
			} else {
				int mode = data[o];
				if((mode & 0x20) != 0) {
					int note = data[o + 1];
					cellInstrument = data[o + 2];
					if(note == 0xFE) { hasNote = true; noteCut = true; }
					else if(note == 0xFF) { hasNote = true; noteOff = true; }
					else if(note < 0xF0) {
						hasNote = true;
						// Same conversion ReadNote() applies (engine note 60 = C-5).
						cellNote = (note & 0x0F) + 12 * (note >> 4) + 12;
					}
				}
			}

			if(!hasNote) continue;

			SoundFile.ModChannel channel = _song.Channels[ch];
			uint instrument = cellInstrument != 0 ? cellInstrument : channel.InstrumentIndex;
			string instrumentName = "";
			if(instrument > 0 && instrument < (uint)_song.Instruments.Length) {
				instrumentName = _song.Instruments[instrument].Name ?? "";
			}

			bool mute = noteOff || noteCut;
			bool looping = !mute && channel.LoopEnd > 0;
			double duration;
			if(mute) duration = 0.0;
			else if(looping) duration = -1.0; // the sample loop never ends on its own
			else if(channel.Inc > 0 && channel.Length > channel.Pos) {
				// Length/Pos/Inc are all Q10, so the quotient is output frames.
				duration = (channel.Length - channel.Pos) / (double)channel.Inc / _song.Rate;
			} else duration = 0.0;

			// Inc is Q10 sample frames per output frame, so this is the playback pitch.
			double frequency = channel.Inc > 0 ? _song.Rate * channel.Inc / 1024.0 : 0.0;

			notes.Add(new Godot.Collections.Dictionary {
				{ "channel", ch },
				{ "order", (int)_song.CurrentPattern },
				{ "pattern", (int)pattern },
				{ "row", (int)row },
				{ "note", mute ? (noteOff ? "OFF" : "CUT") : NoteName(cellNote) },
				{ "note_number", mute ? 0 : cellNote },
				{ "instrument", (int)instrument },
				{ "instrument_name", instrumentName },
				{ "frequency", frequency },
				{ "duration", duration },
				{ "looping", looping },
				{ "volume", channel.Volume },
			});
		}

		return notes;
	}

	private void FinishSong() {
		_ended = true;
		SetProcess(false);
		StreamPaused = true;
		// AudioStreamPlayer's own "finished" signal — the generator itself never ends.
		EmitSignal(AudioStreamPlayer.SignalName.Finished);
	}
}
