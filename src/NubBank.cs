using System.Text;

namespace NUBTool
{
    /// <summary>
    /// Reader/extractor for multi-stream NUB ("sound bank") files. No UI code in here.
    ///
    /// Layout (little endian):
    ///   0x0C  u16  number of streams
    ///   0x10  u32  header size (audio data starts here)
    ///   0x14  u32  audio data size
    ///   0x18  u32  offset of the entry table (normally 0x20)
    ///   table      u32[count] offsets to each entry (entries are 0xD0 bytes)
    /// Entry:
    ///   +0x14 u32  stream size in bytes
    ///   +0x18 u32  stream offset, relative to the audio data start
    ///   +0xBC      WAVEFORMAT: u16 tag, u16 channels, u32 sampleRate,
    ///              u32 byteRate, u16 blockAlign, u16 bitsPerSample
    /// </summary>
    internal static class NubBank
    {
        private const int EntrySize = 0xD0;

        public sealed class StreamInfo
        {
            public int Index;
            public uint Size;
            public long Offset;      // absolute file offset of the audio data
            public ushort Tag;
            public ushort Channels;
            public uint SampleRate;
            public uint ByteRate;
            public ushort BlockAlign;
            public ushort Bits;
        }

        /// <summary>True if the file is a NUB that holds more than one stream.</summary>
        public static bool IsMultiStream(string path)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (fs.Length < 0x20) return false;
                using var br = new BinaryReader(fs);
                fs.Seek(0x0C, SeekOrigin.Begin);
                return br.ReadUInt16() > 1;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Parses the entry table. Returns null (and a reason in error) if the file is not valid.</summary>
        public static List<StreamInfo>? ReadStreams(string path, out string error)
        {
            error = "";
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var br = new BinaryReader(fs);

                if (fs.Length < 0x20) { error = "File too small."; return null; }

                fs.Seek(0x0C, SeekOrigin.Begin);
                int count = br.ReadUInt16();
                fs.Seek(0x10, SeekOrigin.Begin);
                long headerSize = br.ReadUInt32();
                br.ReadUInt32(); // audio data size (not needed, every stream is bounds checked below)
                long tableOffset = br.ReadUInt32();

                if (count < 1) { error = "Stream count is zero."; return null; }
                if (headerSize > fs.Length) { error = "Header size is larger than the file."; return null; }
                if (tableOffset + 4L * count > fs.Length) { error = "Entry table is outside the file."; return null; }

                var offsets = new long[count];
                fs.Seek(tableOffset, SeekOrigin.Begin);
                for (int i = 0; i < count; i++) offsets[i] = br.ReadUInt32();

                var list = new List<StreamInfo>(count);
                for (int i = 0; i < count; i++)
                {
                    long e = offsets[i];
                    if (e + EntrySize > fs.Length) { error = $"Entry {i} is outside the file."; return null; }

                    var s = new StreamInfo { Index = i };

                    fs.Seek(e + 0x14, SeekOrigin.Begin);
                    s.Size = br.ReadUInt32();
                    long rel = br.ReadUInt32();
                    s.Offset = headerSize + rel;

                    fs.Seek(e + 0xBC, SeekOrigin.Begin);
                    s.Tag = br.ReadUInt16();
                    s.Channels = br.ReadUInt16();
                    s.SampleRate = br.ReadUInt32();
                    s.ByteRate = br.ReadUInt32();
                    s.BlockAlign = br.ReadUInt16();
                    s.Bits = br.ReadUInt16();

                    if (s.Offset + s.Size > fs.Length) { error = $"Stream {i} data is outside the file."; return null; }
                    list.Add(s);
                }
                return list;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        /// <summary>Reads the raw audio bytes of one stream.</summary>
        public static byte[] ReadStreamData(string path, StreamInfo s)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var data = new byte[s.Size];
            fs.Seek(s.Offset, SeekOrigin.Begin);
            fs.ReadExactly(data, 0, data.Length);
            return data;
        }

        /// <summary>
        /// Extracts every stream to outDir as WAV (PCM) or .raw (any other codec).
        /// Existing files with the same name are overwritten. Returns the number of streams written.
        /// </summary>
        public static int ExtractAll(string path, string outDir, IProgress<int>? progress = null, bool bigEndian = false)
        {
            var streams = ReadStreams(path, out string err);
            if (streams == null) throw new InvalidDataException(err);
            return ExtractStreams(path, streams, outDir, progress, bigEndian);
        }

        /// <summary>
        /// Extracts the given streams to outDir as WAV (PCM) or .raw (any other codec), named
        /// "&lt;file&gt;_&lt;index&gt;". Existing files with the same name are overwritten.
        /// Returns the number of streams written.
        /// </summary>
        public static int ExtractStreams(string path, IReadOnlyList<StreamInfo> streams, string outDir, IProgress<int>? progress = null, bool bigEndian = false)
        {
            Directory.CreateDirectory(outDir);
            string baseName = Path.GetFileNameWithoutExtension(path);
            int maxIndex = streams.Count == 0 ? 0 : streams.Max(x => x.Index);
            int digits = Math.Max(4, maxIndex.ToString().Length);

            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            int written = 0;
            foreach (var s in streams)
            {
                var data = new byte[s.Size];
                fs.Seek(s.Offset, SeekOrigin.Begin);
                fs.ReadExactly(data, 0, data.Length);
                if (bigEndian && s.Tag == 1 && s.Bits == 16) SwapBytes16(data);

                string name = $"{baseName}_{s.Index.ToString().PadLeft(digits, '0')}";
                if (s.Tag == 1 && s.Channels > 0 && s.SampleRate > 0 && s.Bits > 0)
                    WriteWav(Path.Combine(outDir, name + ".wav"), s, data);
                else
                    File.WriteAllBytes(Path.Combine(outDir, name + ".raw"), data);

                written++;
                progress?.Report(written);
            }
            return written;
        }

        /// <summary>Swaps the two bytes of every 16-bit sample (big-endian PCM to little-endian and back).</summary>
        public static void SwapBytes16(byte[] data)
        {
            for (int i = 0; i + 1 < data.Length; i += 2)
            {
                (data[i], data[i + 1]) = (data[i + 1], data[i]);
            }
        }

        /// <summary>
        /// Guesses the byte order of the 16-bit PCM in a bank. Real audio is smooth: neighbouring
        /// samples are strongly correlated when the bytes are read in the right order and look like
        /// random noise in the wrong one. Looks at the start of every stream and returns true if
        /// more streams are smooth as big-endian than as little-endian.
        /// </summary>
        public static bool DetectBigEndianPcm(string path, IReadOnlyList<StreamInfo> streams)
        {
            int big = 0, little = 0;
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                foreach (var s in streams)
                {
                    if (s.Tag != 1 || s.Bits != 16 || s.Size < 64) continue;
                    int bytes = (int)Math.Min(s.Size, 8192u) & ~1;
                    var buf = new byte[bytes];
                    fs.Seek(s.Offset, SeekOrigin.Begin);
                    fs.ReadExactly(buf, 0, bytes);

                    double asLittle = Lag1Correlation(buf, false);
                    double asBig = Lag1Correlation(buf, true);
                    if (asBig > 0.5 && asBig > asLittle) big++;
                    else if (asLittle > 0.5 && asLittle > asBig) little++;
                }
            }
            catch
            {
                return false;
            }
            return big > little;
        }

        private static double Lag1Correlation(byte[] buf, bool bigEndian)
        {
            int n = buf.Length / 2;
            if (n < 2) return 0;

            var x = new double[n];
            double mean = 0;
            for (int i = 0; i < n; i++)
            {
                int hi = bigEndian ? buf[2 * i] : buf[2 * i + 1];
                int lo = bigEndian ? buf[2 * i + 1] : buf[2 * i];
                x[i] = (short)((hi << 8) | lo);
                mean += x[i];
            }
            mean /= n;

            double num = 0, den = 0;
            for (int i = 0; i < n; i++)
            {
                double a = x[i] - mean;
                den += a * a;
                if (i + 1 < n) num += a * (x[i + 1] - mean);
            }
            return den > 0 ? num / den : 0;
        }

        private static void WriteWav(string file, StreamInfo s, byte[] pcm)
        {
            ushort blockAlign = s.BlockAlign != 0 ? s.BlockAlign : (ushort)(s.Channels * s.Bits / 8);
            uint byteRate = s.ByteRate != 0 ? s.ByteRate : s.SampleRate * blockAlign;

            using var fs = new FileStream(file, FileMode.Create, FileAccess.Write);
            using var bw = new BinaryWriter(fs);
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write((uint)(36 + pcm.Length));
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write((uint)16);
            bw.Write((ushort)1);
            bw.Write(s.Channels);
            bw.Write(s.SampleRate);
            bw.Write(byteRate);
            bw.Write(blockAlign);
            bw.Write(s.Bits);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write((uint)pcm.Length);
            bw.Write(pcm);
        }
    }
}
