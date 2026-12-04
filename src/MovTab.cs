using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace MediaFlip
{
    internal class VideoInfo
    {
        public double Dur;          // segundos
        public string VCodec = "", ACodec = "", PixFmt = "";
        public string Prim = "", Trc = "", Space = "", Range = "";
        public long Size;
        public bool HasAudio { get { return ACodec != ""; } }
    }

    /// <summary>Pestaña "MOV a MP4" (copia exacta o re-codificación con ffmpeg).</summary>
    internal class MovTab : UserControl
    {
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;
        const string AppName = "MediaFlip";
        const AnchorStyles TLR = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        const AnchorStyles TR = AnchorStyles.Top | AnchorStyles.Right;

        string ffmpeg;
        TextBox txtIn, txtOut;
        RadioButton rCopy, rCrf, rSize;
        NumericUpDown numMB, numCrf;
        Label lblInfo, lblEst, lblStatus;
        ProgressBar bar;
        Button btnConv, btnEst;
        VideoInfo info;
        Process cur;

        const string CopyText = "Copia exacta (sin re-codificar: mismos colores y calidad, pesa casi igual)";

        public MovTab()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Base;
            AutoScroll = true;
            AutoScrollMinSize = new Size(1060, 636);
            ffmpeg = Path.Combine(AppTools.Dir, "ffmpeg.exe");
            Build();
            if (!File.Exists(ffmpeg)) lblStatus.Text = "Falta tools\\ffmpeg.exe";
        }

        void Build()
        {
            // ---- entrada ----
            var cIn = new Card("Video de entrada  (arrastra aquí un .mov, .mp4, .mkv...)", 14, 10, 1032, 140);
            cIn.Anchor = TLR;
            txtIn = new TextBox { ReadOnly = true, BorderStyle = BorderStyle.FixedSingle };
            txtIn.SetBounds(12, 36, 900, 26);
            txtIn.Anchor = TLR;
            var bIn = Theme.Btn("Abrir...", 924, 34, 96, 30, true);
            bIn.Anchor = TR;
            bIn.Click += delegate
            {
                using (var d = new OpenFileDialog { Filter = "Videos|*.mov;*.mp4;*.m4v;*.mkv;*.avi;*.webm|Todos|*.*" })
                    if (d.ShowDialog() == DialogResult.OK) LoadFile(d.FileName);
            };
            lblInfo = new Label { ForeColor = Theme.Muted, Text = "Todavía no has elegido ningún video." };
            lblInfo.SetBounds(12, 74, 1000, 56);
            lblInfo.Anchor = TLR;
            cIn.Controls.AddRange(new Control[] { txtIn, bIn, lblInfo });

            // ---- modo ----
            var cMode = new Card("Modo de conversión", 14, 158, 640, 236);
            rCopy = Theme.Rad(CopyText, 14, 36, 610, true);
            rCrf = Theme.Rad("Re-codificar con calidad fija   CRF:", 14, 72, 250, false);
            numCrf = Theme.Num(268, 70, 56, 0, 35, 16);
            var hintCrf = Theme.Hint("(0 = sin pérdida, 16 = idéntico a la vista)", 332, 74, 300, 20);
            rSize = Theme.Rad("Re-codificar a un peso exacto (MB):", 14, 108, 250, false);
            numMB = Theme.Num(268, 106, 80, 1, 100000, 25);
            numMB.DecimalPlaces = 1;
            var help = Theme.Hint("Copia exacta no pierde nada y es casi instantánea.\nCon CRF, cuanto más bajo el número, más calidad y más peso.\nEl peso exacto usa dos pasadas para clavar el tamaño que pidas.", 14, 150, 610, 70);
            cMode.Controls.AddRange(new Control[] { rCopy, rCrf, numCrf, hintCrf, rSize, numMB, help });

            // ---- estimacion ----
            var cEst = new Card("Peso estimado", 668, 158, 378, 236);
            cEst.Anchor = TR;
            lblEst = new Label { Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = Theme.AccentDark, Text = "—" };
            lblEst.SetBounds(14, 40, 350, 110);
            btnEst = Theme.Btn("Calcular peso", 14, 188, 150, 32, false);
            btnEst.Click += delegate { Estimate(); };
            cEst.Controls.AddRange(new Control[] { lblEst, btnEst });

            EventHandler upd = delegate { if (info != null) QuickEstimate(); };
            rCopy.CheckedChanged += upd; rCrf.CheckedChanged += upd; rSize.CheckedChanged += upd;
            numMB.ValueChanged += upd; numCrf.ValueChanged += upd;

            // ---- salida ----
            var cOut = new Card("Guardar como", 14, 402, 1032, 86);
            cOut.Anchor = TLR;
            txtOut = new TextBox { BorderStyle = BorderStyle.FixedSingle };
            txtOut.SetBounds(12, 36, 900, 26);
            txtOut.Anchor = TLR;
            var bOut = Theme.Btn("Cambiar...", 924, 34, 96, 30, false);
            bOut.Anchor = TR;
            bOut.Click += delegate
            {
                using (var d = new SaveFileDialog { Filter = "MP4|*.mp4", FileName = Path.GetFileName(txtOut.Text) })
                    if (d.ShowDialog() == DialogResult.OK) txtOut.Text = d.FileName;
            };
            cOut.Controls.AddRange(new Control[] { txtOut, bOut });

            // ---- accion ----
            bar = new ProgressBar { Minimum = 0, Maximum = 100 };
            bar.SetBounds(14, 600, 890, 14);
            bar.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lblStatus = new Label { ForeColor = Theme.Muted, AutoEllipsis = true };
            lblStatus.SetBounds(14, 618, 890, 20);
            lblStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            btnConv = Theme.Btn("Convertir", 916, 592, 130, 40, true);
            btnConv.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnConv.Click += delegate { if (cur != null) Cancel(); else Convert(); };

            Controls.AddRange(new Control[] { cIn, cMode, cEst, cOut, bar, lblStatus, btnConv });
        }

        public void Shutdown() { Cancel(); }

        // ---------- analisis ----------
        public void LoadFile(string path)
        {
            if (!File.Exists(ffmpeg)) { MessageBox.Show(this, "Falta tools\\ffmpeg.exe", AppName); return; }
            txtIn.Text = path;
            txtOut.Text = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + (path.ToLower().EndsWith(".mp4") ? "_conv" : "") + ".mp4");
            string err = RunCapture("-hide_banner -i \"" + path + "\"");
            info = new VideoInfo { Size = new FileInfo(path).Length };
            var m = Regex.Match(err, @"Duration: (\d+):(\d+):([\d.]+)");
            if (m.Success) info.Dur = int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, IC);
            m = Regex.Match(err, @"Stream #[^\n]*Video: (\w+)[^,\n]*, (\w+)(?:\(([^)]*)\))?");
            if (m.Success)
            {
                info.VCodec = m.Groups[1].Value; info.PixFmt = m.Groups[2].Value;
                foreach (var p in m.Groups[3].Value.Split(','))
                {
                    string t = p.Trim();
                    if (t == "tv" || t == "pc") info.Range = t;
                    else if (t.Contains("/")) { var q = t.Split('/'); info.Space = q[0]; info.Prim = q[1]; info.Trc = q[2]; }
                    else if (t.StartsWith("bt") || t.StartsWith("smpte") || t.StartsWith("arib") || t == "iec61966-2-1") { info.Space = info.Prim = info.Trc = t; }
                }
                if (info.Space == "unknown") info.Space = "";
                if (info.Prim == "unknown") info.Prim = "";
                if (info.Trc == "unknown") info.Trc = "";
            }
            m = Regex.Match(err, @"Stream #[^\n]*Audio: (\w+)");
            if (m.Success) info.ACodec = m.Groups[1].Value;

            string col = info.Prim != "" ? info.Prim + (info.Trc != info.Prim ? "/" + info.Trc : "") : "sin etiqueta";
            lblInfo.Text = string.Format("Video: {0} ({1}, color {2})     Audio: {3}\nDuración: {4}     Peso: {5}",
                info.VCodec, info.PixFmt, col, info.HasAudio ? info.ACodec : "no", TimeSpan.FromSeconds(Math.Round(info.Dur)), MB(info.Size));
            if (!CanCopy()) { rCrf.Checked = true; rCopy.Enabled = false; rCopy.Text = "Copia exacta (no disponible: el códec " + info.VCodec + " no va en MP4)"; }
            else { rCopy.Enabled = true; rCopy.Text = CopyText; }
            QuickEstimate();
        }

        bool CanCopy() { return info != null && Array.IndexOf(new[] { "h264", "hevc", "av1", "mpeg4", "vp9" }, info.VCodec) >= 0; }
        bool AudioCopyOk() { return Array.IndexOf(new[] { "aac", "mp3", "alac", "ac3", "eac3", "opus", "flac" }, info.ACodec) >= 0; }

        // ---------- estimacion ----------
        void QuickEstimate()
        {
            if (rCopy.Checked)
            {
                long a = (info.HasAudio && !AudioCopyOk()) ? (long)(info.Dur * 320000 / 8) : 0;
                lblEst.Text = "~" + MB(a > 0 ? (long)(info.Size * 0.98) : info.Size) + (a > 0 ? "\n(audio " + info.ACodec + " → AAC 320k)" : "\n(idéntico al original)");
            }
            else if (rSize.Checked)
            {
                double vk = VideoKbps();
                lblEst.Text = vk < 100 ? "Demasiado pequeño para esta duración" : "~" + numMB.Value.ToString("0.#") + " MB\n(" + (int)vk + " kbps de video)";
            }
            else lblEst.Text = "Pulsa «Calcular peso»\n(prueba un tramo del video)";
        }

        double AudioKbps() { return !info.HasAudio ? 0 : 192; }
        double VideoKbps() { return info.Dur <= 0 ? 0 : (double)numMB.Value * 8 * 1024 * 0.985 / info.Dur - AudioKbps(); }

        void Estimate()
        {
            if (info == null) return;
            if (!rCrf.Checked) { QuickEstimate(); return; }
            // codifica hasta 3 muestras de 4 s y extrapola
            btnEst.Enabled = false; lblEst.Text = "Calculando...";
            string inp = txtIn.Text; int crf = (int)numCrf.Value; string aud = AudioArgs();
            new Thread(() =>
            {
                double sampleLen = Math.Min(4, info.Dur), total = 0; int n = info.Dur > 20 ? 3 : 1;
                string tmp = Path.Combine(Path.GetTempPath(), "mediaflip_est.mp4");
                for (int i = 0; i < n; i++)
                {
                    double ss = n == 1 ? 0 : info.Dur * (i + 1) / (n + 1);
                    RunCapture(string.Format(IC, "-hide_banner -y -ss {0} -t {1} -i \"{2}\" -map 0:v:0 -map 0:a? {3} {4} \"{5}\"", ss, sampleLen, inp, VideoArgs(crf), aud, tmp));
                    if (File.Exists(tmp)) total += new FileInfo(tmp).Length;
                }
                try { File.Delete(tmp); } catch { }
                string txt = "~" + MB((long)(total / (n * sampleLen) * info.Dur));
                BeginInvoke((MethodInvoker)delegate { lblEst.Text = txt; btnEst.Enabled = true; });
            }) { IsBackground = true }.Start();
        }

        // ---------- conversion ----------
        string ColorArgs()
        {
            var sb = new StringBuilder();
            if (info.Prim != "") sb.Append(" -color_primaries " + info.Prim);
            if (info.Trc != "") sb.Append(" -color_trc " + info.Trc);
            if (info.Space != "") sb.Append(" -colorspace " + info.Space);
            if (info.Range != "") sb.Append(" -color_range " + info.Range);
            return sb.ToString();
        }

        string VideoArgs(int crf)
        {
            // origen RGB (Animation, PNG, etc.): convertir a YUV con matriz BT.709 y etiquetarlo,
            // si no ffmpeg usa BT.601 y los reproductores lo muestran amarillento
            string pf = info.PixFmt;
            if (pf.Contains("rgb") || pf.Contains("bgr") || pf.StartsWith("gbr") || pf.StartsWith("pal"))
                return "-c:v libx264 -preset slow -crf " + crf +
                       " -vf scale=out_color_matrix=bt709:out_range=tv:flags=accurate_rnd+full_chroma_int,format=yuv420p" +
                       " -color_primaries bt709 -color_trc bt709 -colorspace bt709 -color_range tv -x264-params colorprim=bt709:transfer=bt709:colormatrix=bt709:range=tv";
            // mantiene la profundidad de color: 10 bits -> x265 10 bits, 8 bits -> x264
            bool tenBit = info.PixFmt.Contains("10") || info.PixFmt.Contains("12") || info.PixFmt.Contains("16");
            bool c444 = info.PixFmt.Contains("444"), c422 = info.PixFmt.Contains("422");
            string pix = (c444 ? "yuv444p" : c422 ? "yuv422p" : "yuv420p") + (tenBit ? "10le" : "");
            string enc = tenBit ? "-c:v libx265 -tag:v hvc1 -x265-params log-level=error" : "-c:v libx264";
            return enc + " -preset slow -crf " + crf + " -pix_fmt " + pix + ColorArgs();
        }

        string AudioArgs()
        {
            if (!info.HasAudio) return "-an";
            if (rCopy.Checked || rCrf.Checked) return AudioCopyOk() ? "-c:a copy" : "-c:a aac -b:a 320k";
            return "-c:a aac -b:a " + AudioKbps() + "k";
        }

        void Convert()
        {
            if (info == null) { MessageBox.Show(this, "Primero elige un video.", AppName); return; }
            string outp = txtOut.Text;
            if (string.Equals(Path.GetFullPath(outp), Path.GetFullPath(txtIn.Text), StringComparison.OrdinalIgnoreCase)) { MessageBox.Show(this, "La salida no puede ser el mismo archivo.", AppName); return; }
            if (File.Exists(outp) && MessageBox.Show(this, "Ya existe. ¿Reemplazar?", AppName, MessageBoxButtons.YesNo) != DialogResult.Yes) return;

            string i = "-hide_banner -y -i \"" + txtIn.Text + "\" -map 0:v:0 -map 0:a? -map_metadata 0 ";
            string tail = " -movflags +faststart \"" + outp + "\"";
            string[] passes;
            if (rCopy.Checked)
                passes = new[] { i + "-c:v copy" + (info.VCodec == "hevc" ? " -tag:v hvc1" : "") + " " + AudioArgs() + tail };
            else if (rCrf.Checked)
                passes = new[] { i + VideoArgs((int)numCrf.Value) + " " + AudioArgs() + tail };
            else
            {
                double vk = VideoKbps();
                if (vk < 100) { MessageBox.Show(this, "Ese peso es demasiado pequeño para la duración del video.", AppName); return; }
                string v = VideoArgs(0).Replace(" -crf 0", "") + " -b:v " + (int)vk + "k";
                string log = Path.Combine(Path.GetTempPath(), "mediaflip_pass");
                bool x265 = v.Contains("libx265");
                string p1 = x265 ? v.Replace("log-level=error", "log-level=error:pass=1:stats='" + log.Replace("\\", "/").Replace(":", "\\:") + "'") : v + " -pass 1 -passlogfile \"" + log + "\"";
                string p2 = x265 ? v.Replace("log-level=error", "log-level=error:pass=2:stats='" + log.Replace("\\", "/").Replace(":", "\\:") + "'") : v + " -pass 2 -passlogfile \"" + log + "\"";
                passes = new[] { i + p1 + " -an -f mp4 NUL", i + p2 + " " + AudioArgs() + tail };
            }

            btnConv.Text = "Cancelar"; bar.Value = 0;
            new Thread(() =>
            {
                bool ok = true;
                for (int k = 0; k < passes.Length && ok; k++)
                {
                    int kk = k;
                    ok = RunProgress(passes[k], pct => SetUi((int)((kk * 100 + pct) / passes.Length), "Convirtiendo" + (passes.Length > 1 ? " (pasada " + (kk + 1) + "/2)" : "") + "... " + (int)pct + "%"));
                }
                BeginInvoke((MethodInvoker)delegate
                {
                    btnConv.Text = "Convertir"; cur = null;
                    if (ok && File.Exists(outp)) { bar.Value = 100; lblStatus.Text = "Listo: " + MB(new FileInfo(outp).Length); }
                    else lblStatus.Text = "Cancelado o error.";
                });
            }) { IsBackground = true }.Start();
        }

        void SetUi(int v, string s) { BeginInvoke((MethodInvoker)delegate { bar.Value = Math.Max(0, Math.Min(100, v)); lblStatus.Text = s; }); }

        void Cancel() { try { if (cur != null && !cur.HasExited) cur.Kill(); } catch { } }

        // ---------- ffmpeg ----------
        ProcessStartInfo Psi(string args)
        {
            return new ProcessStartInfo(ffmpeg, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Path.GetTempPath() };
        }

        string RunCapture(string args)
        {
            using (var p = Process.Start(Psi(args))) { string e = p.StandardError.ReadToEnd(); p.WaitForExit(); return e; }
        }

        bool RunProgress(string args, Action<double> prog)
        {
            cur = Process.Start(Psi(args));
            var rx = new Regex(@"time=(\d+):(\d+):([\d.]+)");
            var sb = new StringBuilder(); int c;
            while ((c = cur.StandardError.Read()) >= 0)
            {
                if (c == '\r' || c == '\n')
                {
                    var m = rx.Match(sb.ToString()); sb.Clear();
                    if (m.Success && info.Dur > 0)
                        prog(Math.Min(100, (int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, IC)) * 100 / info.Dur));
                }
                else sb.Append((char)c);
            }
            cur.WaitForExit();
            return cur.ExitCode == 0;
        }

        static string MB(long b) { return (b / 1048576.0).ToString("0.0", IC) + " MB"; }
    }
}
