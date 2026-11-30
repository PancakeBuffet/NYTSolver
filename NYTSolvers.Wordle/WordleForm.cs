using System;
using System.Drawing;
using System.Windows.Forms;

namespace NYTSolvers.Wordle
{
    public class SuggestionOverlay : Form
    {
        private Label _titleLabel;
        private Label _suggestionLabel;
        private Label _statusLabel;

        public SuggestionOverlay()
        {
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            // --- Form setup ---
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.BackColor = Color.FromArgb(30, 30, 30);
            this.Size = new Size(260, 180);
            this.Location = new Point(20, 200); // left side of screen

            // --- Title ---
            _titleLabel = new Label
            {
                Text = "NEXT GUESS",
                ForeColor = Color.Gainsboro,
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Top,
                Height = 24
            };

            // --- Big suggestion word ---
            _suggestionLabel = new Label
            {
                Text = "-----",
                ForeColor = Color.White,
                BackColor = Color.FromArgb(60, 60, 60),
                Font = new Font("Consolas", 32, FontStyle.Bold),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Top,
                Height = 80
            };

            // --- Status / info ---
            _statusLabel = new Label
            {
                Text = "Watching...",
                ForeColor = Color.LightGray,
                Font = new Font("Segoe UI", 8),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Dock = DockStyle.Fill,
                Padding = new Padding(8, 4, 8, 4)
            };

            this.Controls.Add(_statusLabel);
            this.Controls.Add(_suggestionLabel);
            this.Controls.Add(_titleLabel);

            // --- Allow dragging the window with the mouse ---
            this.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    NativeMethods.ReleaseCapture();
                    NativeMethods.SendMessage(this.Handle, 0xA1, 0x2, 0);
                }
            };
        }

        /// <summary>Update the big word displayed.</summary>
        public void UpdateSuggestion(string word)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(() => UpdateSuggestion(word)));
                return;
            }
            _suggestionLabel.Text = word ?? "-----";
        }

        /// <summary>Update the small status text below the suggestion.</summary>
        public void UpdateStatus(string status)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(() => UpdateStatus(status)));
                return;
            }
            _statusLabel.Text = status ?? "";
        }

        private static class NativeMethods
        {
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            public static extern bool ReleaseCapture();

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            public static extern IntPtr SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);
        }
    }
}