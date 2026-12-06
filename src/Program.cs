using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MediaFlip
{
    internal class MainWindow : Form
    {
        static readonly string[] VideoExt = { ".mov", ".mp4", ".m4v", ".mkv", ".avi", ".webm" };

        readonly Header header;
        readonly SwfTab swf;
        readonly MovTab mov;

        public MainWindow(string[] args)
        {
            Text = "MediaFlip";
            Font = Theme.Base;
            BackColor = Theme.Bg;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1060, 78 + 664);
            MinimumSize = new Size(1076, 78 + 664 + 39);
            AllowDrop = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            swf = new SwfTab();
            mov = new MovTab();
            header = new Header("Flash  →  GIF / WebP / APNG", "Video  →  MP4 / WebM");
            header.SelectedChanged += delegate { ShowTab(header.Selected); };

            // el orden importa: los controles Dock=Fill van antes que el Dock=Top
            Controls.Add(mov);
            Controls.Add(swf);
            Controls.Add(header);
            ShowTab(0);

            DragEnter += delegate(object s, DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += delegate(object s, DragEventArgs e) { Route((string[])e.Data.GetData(DataFormats.FileDrop)); };
            FormClosing += delegate { swf.Shutdown(); mov.Shutdown(); };

            // argumentos de linea de comandos: opciones de SWF (--auto, --fps=...) y archivos
            var files = new System.Collections.Generic.List<string>();
            foreach (string a in args)
            {
                if (a.StartsWith("--")) { if (swf.HandleFlag(a)) header.Selected = 0; }
                else files.Add(a);
            }
            Route(files.ToArray());
            Shown += delegate { if (header.Selected == 0) swf.OnShown(); };
        }

        void ShowTab(int i)
        {
            swf.Visible = i == 0;
            mov.Visible = i == 1;
        }

        static bool IsVideo(string f)
        {
            return Array.IndexOf(VideoExt, Path.GetExtension(f).ToLowerInvariant()) >= 0;
        }

        /// <summary>Reparte archivos arrastrados o recibidos por linea de comandos a la pestaña que corresponda.</summary>
        void Route(string[] paths)
        {
            bool movLoaded = false;
            foreach (string p in paths)
            {
                if (Directory.Exists(p)) { swf.AddFolder(p); header.Selected = 0; }
                else if (p.EndsWith(".swf", StringComparison.OrdinalIgnoreCase)) { swf.AddFile(p); header.Selected = 0; }
                else if (IsVideo(p) && !movLoaded) { mov.LoadFile(p); movLoaded = true; header.Selected = 1; }
            }
        }

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainWindow(args));
        }
    }
}
