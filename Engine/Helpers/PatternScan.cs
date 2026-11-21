using System;
using System.Collections.Generic;

namespace SharpMod {
    public partial class SoundFile {
        /// <summary>Number of parsed patterns.</summary>
        public int PatternCount => patterns?.Length ?? 0;

        /// <summary>
        /// Pattern indices in playback order. S3M uses 0xFE as a "skip this order"
        /// marker and 0xFF as end-of-song; other formats only know end-of-song.
        /// </summary>
        public int[] GetPlayablePatterns() {
            var list = new List<int>();

            for(int i = 0; i < order.Length; i++) {
                byte entry = order[i];
                if(entry == 0xFF) break;
                if(Type == Types.S3M && entry == 0xFE) continue;
                if(entry >= patterns.Length) break;
                list.Add(entry);
            }

            return list.ToArray();
        }

        /// <summary>
        /// Read-only view of one pattern cell for analysis (timeline scanning,
        /// editors). Returns false when the indices are out of range.
        /// </summary>
        public bool TryReadCell(int patternIndex, int row, int channel, out int instrument, out bool hasNote) {
            instrument = 0;
            hasNote = false;

            if((patterns == null) || (patternIndex < 0) || (patternIndex >= patterns.Length)) return false;
            if((row < 0) || (row >= 64) || (channel < 0) || (channel >= ActiveChannels)) return false;

            int inc = Type == Types.MOD ? 4 : 6;
            int index = (row * (int)ActiveChannels * inc) + (channel * inc);
            byte[] p = patterns[patternIndex];
            if((index < 0) || (index + inc > p.Length)) return false;

            if(Type == Types.MOD) {
                byte a0 = p[index], a1 = p[index + 1], a2 = p[index + 2];
                int period = ((a0 & 0x0F) << 8) | a1;
                instrument = (a2 >> 4) | (a0 & 0x10);
                hasNote = period != 0;
                return true;
            }

            byte mode = p[index];
            if(mode == 0) return true; // empty cell

            if((mode & 0x20) != 0) {
                byte note = p[index + 1];
                instrument = p[index + 2];
                hasNote = note < 0xF0; // 0xFE/0xFF are cut/off
            }

            return true;
        }
    }
}
