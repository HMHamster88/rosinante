namespace SharpMod {
    public partial class SoundFile {
        public string Title { get => title; }
        public string TrackerName { get => trackerName; }
        public uint RestartPos { get; private set; }
        public Types Type { get; private set; }
        public uint Rate { get; }
        public uint ActiveChannels { get; private set; }
        public uint ActiveSamples { get; private set; }
        public uint MusicSpeed { get; private set; }
        public uint MusicTempo { get; private set; }
        public uint SpeedCount { get; private set; }
        public uint BufferCount { get; private set; }
        public uint Pattern { get; private set; }
        public uint CurrentPattern { get; private set; }
        public uint NextPattern { get; private set; }
        public uint Row { get; private set; }

        /// <summary>Row to jump to in the next pattern (0xFF = none), for Dxx breaks.</summary>
        private uint pendingBreakRow = 0xFF;

        /// <summary>Row to jump to within the current pattern (0xFF = none), for E6x / SBx loops.</summary>
        private uint pendingJumpRow = 0xFF;

        /// <summary>Extra row repeats requested by EEx / SEx pattern delay.</summary>
        private int pendingPatternDelay;

        /// <summary>Pattern-loop start row per channel (-1 = unset), for E6x / SBx loops.</summary>
        private readonly int[] patternLoopRow = new int[32];

        /// <summary>Remaining repeats for the active pattern loop, per channel.</summary>
        private readonly int[] patternLoopCount = new int[32];
        public bool Is16Bit { get; }
        public bool IsStereo { get; }
        public bool Loop { get; }
        public uint Length { get; private set; }
        public uint AverageTempo { get; private set; }
        public bool IsValid { get; private set; }
        public ModInstrument[] Instruments => instruments;
        public ModChannel[] Channels => channels;
        public byte[] Order => order;
        public byte[][] Patterns => patterns;

        public uint Position {
            get { return (CurrentPattern * 64) + Row; }
            set { SetCurrentPos(value); }
        }

        public uint PositionCount => GetTotalPos();

        public void ToggleMute(uint channelIndex) {
            if(channelIndex >= ActiveChannels) return;
            channels[channelIndex].Muted = !channels[channelIndex].Muted;
        }
    }
}