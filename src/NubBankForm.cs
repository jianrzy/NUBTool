using NAudio.Wave;
using NUBTool.Localizable;

namespace NUBTool
{
    /// <summary>
    /// Lists the streams of a multi-stream NUB. Each stream can be played from memory and
    /// extracted to WAV, one by one, as a selection, or all at once. Built in code (no designer).
    /// </summary>
    internal sealed class NubBankForm : Form
    {
        private readonly string path;
        private readonly List<NubBank.StreamInfo> streams;
        private readonly ListView list;
        private readonly Label status;
        private readonly Button btnPlay;
        private readonly Button btnStop;
        private readonly Button btnExtractSelected;
        private readonly Button btnExtractAll;
        private readonly Button btnClose;
        private readonly CheckBox chkBigEndian;

        private WaveOutEvent? output;
        private RawSourceWaveStream? reader;
        private int playingIndex = -1;

        public NubBankForm(string path, List<NubBank.StreamInfo> streams)
        {
            this.path = path;
            this.streams = streams;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = $"Multi-stream NUB - {Path.GetFileName(path)} ({streams.Count} streams)";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(640, 480);
            MinimumSize = new Size(540, 320);
            MinimizeBox = false;
            ShowInTaskbar = false;

            list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = true,
                HideSelection = false,
                GridLines = true
            };
            list.Columns.Add("#", 60, HorizontalAlignment.Right);
            list.Columns.Add("Size (KB)", 90, HorizontalAlignment.Right);
            list.Columns.Add("Duration (s)", 100, HorizontalAlignment.Right);
            list.Columns.Add("Sample rate", 90, HorizontalAlignment.Right);
            list.Columns.Add("Channels", 75, HorizontalAlignment.Right);
            list.Columns.Add("Bits", 55, HorizontalAlignment.Right);

            var items = new List<ListViewItem>(streams.Count);
            double totalSeconds = 0;
            foreach (var s in streams)
            {
                double seconds = DurationSeconds(s);
                totalSeconds += seconds;
                items.Add(new ListViewItem(new[]
                {
                    s.Index.ToString(),
                    (s.Size / 1024.0).ToString("0.0"),
                    seconds.ToString("0.00"),
                    s.SampleRate.ToString(),
                    s.Channels.ToString(),
                    s.Bits.ToString()
                })
                { Tag = s });
            }
            list.BeginUpdate();
            list.Items.AddRange(items.ToArray());
            list.EndUpdate();

            status = new Label
            {
                Dock = DockStyle.Bottom,
                AutoSize = false,
                Height = 24,
                Padding = new Padding(8, 4, 8, 0),
                Text = $"{streams.Count} streams, {totalSeconds:0.0} s in total. Double-click a stream to play it."
            };

            // Big-endian 16-bit PCM read as little-endian sounds like loud noise, so the byte order is
            // detected from the data and can be corrected here if the guess is wrong.
            bool bigEndian = NubBank.DetectBigEndianPcm(path, streams);
            chkBigEndian = new CheckBox
            {
                Text = "Big-endian PCM (swap bytes)",
                AutoSize = true,
                Checked = bigEndian,
                Margin = new Padding(14, 8, 3, 3)
            };
            if (bigEndian) status.Text += " Byte order: big-endian (detected).";

            btnPlay = MakeButton("Play");
            btnStop = MakeButton("Stop");
            btnExtractSelected = MakeButton("Extract selected...");
            btnExtractAll = MakeButton("Extract all...");
            btnClose = MakeButton("Close");
            btnClose.DialogResult = DialogResult.Cancel;
            CancelButton = btnClose;

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Padding = new Padding(6)
            };
            buttons.Controls.AddRange(new Control[] { btnPlay, btnStop, btnExtractSelected, btnExtractAll, btnClose, chkBigEndian });

            // Added last = docked first: buttons at the very bottom, then the status line, then the list fills the rest.
            Controls.Add(list);
            Controls.Add(status);
            Controls.Add(buttons);

            list.DoubleClick += (_, _) => PlaySelected();
            list.SelectedIndexChanged += (_, _) => UpdateButtons();
            list.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    PlaySelected();
                    e.Handled = true;
                }
            };
            btnPlay.Click += (_, _) => PlaySelected();
            btnStop.Click += (_, _) =>
            {
                StopPlayback();
                status.Text = "Stopped.";
                UpdateButtons();
            };
            btnExtractSelected.Click += (_, _) => ExtractStreams(GetSelected());
            btnExtractAll.Click += (_, _) => ExtractStreams(this.streams);
            chkBigEndian.CheckedChanged += (_, _) =>
            {
                StopPlayback();
                status.Text = "Byte order changed. Play the stream again to hear the difference.";
                UpdateButtons();
            };
            FormClosing += (_, _) => StopPlayback();

            if (list.Items.Count > 0) list.Items[0].Selected = true;
            UpdateButtons();
        }

        private static Button MakeButton(string text) => new()
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(8, 2, 8, 2)
        };

        private static double DurationSeconds(NubBank.StreamInfo s)
        {
            double bytesPerSecond = s.ByteRate > 0 ? s.ByteRate : (double)s.SampleRate * s.Channels * s.Bits / 8.0;
            return bytesPerSecond > 0 ? s.Size / bytesPerSecond : 0;
        }

        private List<NubBank.StreamInfo> GetSelected()
        {
            return list.SelectedItems.Cast<ListViewItem>()
                .Select(i => (NubBank.StreamInfo)i.Tag!)
                .OrderBy(x => x.Index)
                .ToList();
        }

        private void UpdateButtons()
        {
            int selected = list.SelectedItems.Count;
            btnPlay.Enabled = selected > 0;
            btnStop.Enabled = playingIndex >= 0;
            btnExtractSelected.Enabled = selected > 0;
            btnExtractSelected.Text = selected > 0 ? $"Extract selected ({selected})..." : "Extract selected...";
        }

        private void PlaySelected()
        {
            if (list.SelectedItems.Count == 0) return;
            Play((NubBank.StreamInfo)list.SelectedItems[0].Tag!);
        }

        private void Play(NubBank.StreamInfo s)
        {
            StopPlayback();

            if (s.Tag != 1 || s.Channels == 0 || s.SampleRate == 0 || s.Bits == 0)
            {
                status.Text = $"Stream {s.Index} is not PCM and cannot be played. It can still be extracted.";
                UpdateButtons();
                return;
            }

            try
            {
                byte[] data = NubBank.ReadStreamData(path, s);
                if (chkBigEndian.Checked && s.Bits == 16) NubBank.SwapBytes16(data);
                var format = new WaveFormat((int)s.SampleRate, s.Bits, s.Channels);
                reader = new RawSourceWaveStream(new MemoryStream(data), format);
                output = new WaveOutEvent();
                output.PlaybackStopped += OnPlaybackStopped;
                output.Init(reader);
                output.Play();
                playingIndex = s.Index;
                status.Text = $"Playing stream {s.Index}...";
            }
            catch (Exception ex)
            {
                StopPlayback();
                status.Text = "Cannot play this stream: " + ex.Message;
            }
            UpdateButtons();
        }

        private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
        {
            if (!ReferenceEquals(sender, output)) return; // a stale callback from an earlier stream
            int index = playingIndex;
            playingIndex = -1;
            status.Text = e.Exception != null
                ? "Playback error: " + e.Exception.Message
                : $"Finished stream {index}.";
            UpdateButtons();
        }

        private void StopPlayback()
        {
            if (output != null)
            {
                output.PlaybackStopped -= OnPlaybackStopped;
                try { output.Stop(); } catch { /* already stopped */ }
                output.Dispose();
                output = null;
            }
            reader?.Dispose();
            reader = null;
            playingIndex = -1;
        }

        private void ExtractStreams(IReadOnlyList<NubBank.StreamInfo> items)
        {
            if (items.Count == 0) return;

            using var dlg = new FolderBrowserDialog
            {
                Description = "Select the folder to extract the streams into",
                UseDescriptionForTitle = true,
                SelectedPath = Path.GetDirectoryName(path) ?? ""
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            string outDir = Path.Combine(dlg.SelectedPath, Path.GetFileNameWithoutExtension(path) + "_streams");
            if (Directory.Exists(outDir) && Directory.EnumerateFileSystemEntries(outDir).Any())
            {
                var overwrite = MessageBox.Show(this,
                    $"The folder already contains files:\r\n{outDir}\r\n\r\nOverwrite files with the same name?",
                    "Multi-stream NUB", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (overwrite != DialogResult.Yes) return;
            }

            try
            {
                Cursor = Cursors.WaitCursor;
                int n = NubBank.ExtractStreams(path, items, outDir, bigEndian: chkBigEndian.Checked);
                MessageBox.Show(this, $"Extracted {n} stream(s) to:\r\n{outDir}", "Done",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Localization.MSGBoxErrorCaption,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) StopPlayback();
            base.Dispose(disposing);
        }
    }
}
