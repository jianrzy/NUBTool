using NUBTool.Localizable;

namespace NUBTool
{
    /// <summary>WinForms front end for <see cref="NubBank"/>.</summary>
    internal static class NubBankDialog
    {
        /// <summary>
        /// Called when a multi-stream NUB is opened. Offers to extract all streams to WAV.
        /// The caller must not continue loading the file afterwards.
        /// </summary>
        public static void Show(IWin32Window owner, string path)
        {
            var streams = NubBank.ReadStreams(path, out string err);
            if (streams == null)
            {
                MessageBox.Show(owner, "Cannot read this multi-stream NUB:\r\n" + err,
                    Localization.MSGBoxErrorCaption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            long totalBytes = streams.Sum(x => (long)x.Size);
            var ask = MessageBox.Show(owner,
                $"This NUB contains {streams.Count} streams ({totalBytes / 1024} KB of audio).\r\n\r\n" +
                "Extract all streams to WAV files?",
                "Multi-stream NUB", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ask != DialogResult.Yes) return;

            using var dlg = new FolderBrowserDialog
            {
                Description = "Select the folder to extract the streams into",
                UseDescriptionForTitle = true,
                SelectedPath = Path.GetDirectoryName(path) ?? ""
            };
            if (dlg.ShowDialog(owner) != DialogResult.OK) return;

            string outDir = Path.Combine(dlg.SelectedPath, Path.GetFileNameWithoutExtension(path) + "_streams");
            if (Directory.Exists(outDir) && Directory.EnumerateFileSystemEntries(outDir).Any())
            {
                var overwrite = MessageBox.Show(owner,
                    $"The folder already contains files:\r\n{outDir}\r\n\r\nOverwrite files with the same name?",
                    "Multi-stream NUB", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (overwrite != DialogResult.Yes) return;
            }

            try
            {
                Cursor.Current = Cursors.WaitCursor;
                int n = NubBank.ExtractAll(path, outDir);
                MessageBox.Show(owner, $"Extracted {n} streams to:\r\n{outDir}", "Done",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, ex.Message, Localization.MSGBoxErrorCaption,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor.Current = Cursors.Default;
            }
        }
    }
}
