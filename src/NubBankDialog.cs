using NUBTool.Localizable;

namespace NUBTool
{
    /// <summary>WinForms entry point for multi-stream NUB files.</summary>
    internal static class NubBankDialog
    {
        /// <summary>
        /// Called when a multi-stream NUB is opened. Shows the list of streams, where each one can be
        /// played and extracted to WAV. The caller must not continue loading the file afterwards.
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

            using var form = new NubBankForm(path, streams);
            form.ShowDialog(owner);
        }
    }
}
