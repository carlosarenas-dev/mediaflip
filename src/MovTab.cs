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
    /// <summary>
    /// Pestaña "MOV a MP4".
    ///  - Idéntico (por defecto): copia el video si cabe en MP4; si no, lo comprime sin pérdida.
    ///    Al terminar compara fotograma a fotograma (MD5) que el resultado es idéntico.
    ///  - Visualmente idéntico: H.264/HEVC con calidad fija (CRF), mucho más ligero y compatible.
    ///  - Peso exacto: dos pasadas para clavar el tamaño pedido.
    /// La lógica de qué códec y opciones usar está en MovPlan.cs.
    /// </summary>
    internal class MovTab : UserControl
    {
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;
        const string AppName = "MediaFlip";
        const AnchorStyles TLR = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        const AnchorStyles TR = AnchorStyles.Top | AnchorStyles.Right;

        string ffmpeg;
        TextBox txtIn, txtOut;
        RadioButton rIdent, rCrf, rSize;
        CheckBox chkVerify;
        NumericUpDown numMB, numCrf;
        Label lblInfo, lblIdent, lblEst, lblStatus;
        ProgressBar bar;
        Button btnConv, btnEst;
        VideoInfo info;
        VideoPlan vplan;
        AudioPlan aplan;
        volatile Process cur;
        volatile bool cancel;
        bool busy;
        readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000 };

        public MovTab()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Base;
            AutoScroll = true;
            AutoScrollMinSize = new Size(1060, 660);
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
            rIdent = Theme.Rad("Idéntico: sin ninguna pérdida ni cambio de color (recomendado)", 14, 34, 610, true);
            rIdent.Font = Theme.Bold;
            lblIdent = Theme.Hint("Si el video ya está en H.264/HEVC se copia tal cual (instantáneo, mismo peso). Si no (ProRes, Animation...), se comprime sin pérdida.", 32, 56, 596, 40);
            lblIdent.Font = Theme.Small;
            lblIdent.AutoEllipsis = true;
            chkVerify = Theme.Chk("Comprobar al terminar que es idéntico, fotograma a fotograma", 32, 96, 560, true);
            rCrf = Theme.Rad("Visualmente idéntico, mucho más ligero y compatible   CRF:", 14, 130, 360, false);
            numCrf = Theme.Num(378, 128, 56, 0, 35, 16);
            rSize = Theme.Rad("Re-codificar a un peso exacto (MB):", 14, 162, 360, false);
            numMB = Theme.Num(378, 160, 80, 1, 100000, 25);
            numMB.DecimalPlaces = 1;
            var hintCrf = Theme.Hint("CRF: 0 = sin pérdida, 16 = imposible de distinguir a la vista; más alto = más ligero.", 32, 196, 596, 20);
            cMode.Controls.AddRange(new Control[] { rIdent, lblIdent, chkVerify, rCrf, numCrf, rSize, numMB, hintCrf });

            // ---- estimación ----
            var cEst = new Card("Peso estimado", 668, 158, 378, 236);
            cEst.Anchor = TR;
            lblEst = new Label { Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = Theme.AccentDark, Text = "—" };
            lblEst.SetBounds(14, 40, 350, 130);
            btnEst = Theme.Btn("Calcular peso", 14, 188, 150, 32, false);
            btnEst.Click += delegate { Estimate(); };
            cEst.Controls.AddRange(new Control[] { lblEst, btnEst });

            EventHandler upd = delegate { chkVerify.Enabled = rIdent.Checked; if (info != null) QuickEstimate(); };
            rIdent.CheckedChanged += upd; rCrf.CheckedChanged += upd; rSize.CheckedChanged += upd;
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

            // ---- acción ----
            bar = new ProgressBar { Minimum = 0, Maximum = 100 };
            bar.SetBounds(14, 600, 890, 14);
            bar.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lblStatus = new Label { ForeColor = Theme.Muted, AutoEllipsis = true };
            lblStatus.SetBounds(14, 618, 890, 36);
            lblStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            btnConv = Theme.Btn("Convertir", 916, 592, 130, 40, true);
            btnConv.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnConv.Click += delegate { if (busy) Cancel(); else Convert(); };

            Controls.AddRange(new Control[] { cIn, cMode, cEst, cOut, bar, lblStatus, btnConv });
        }

        public void Shutdown() { Cancel(); }

        // ---------- análisis ----------
        public void LoadFile(string path)
        {
            if (!File.Exists(ffmpeg)) { MessageBox.Show(this, "Falta tools\\ffmpeg.exe", AppName); return; }
            if (busy) return;
            txtIn.Text = path;
            txtOut.Text = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + (path.ToLower().EndsWith(".mp4") ? "_conv" : "") + ".mp4");
            info = MovPlan.Parse(RunCapture("-hide_banner -i \"" + path + "\""), new FileInfo(path).Length);
            vplan = MovPlan.Identical(info);
            aplan = MovPlan.Audio(info);

            string col = info.Prim != "" ? info.Prim + (info.Trc != info.Prim ? "/" + info.Trc : "") : info.Space != "" ? info.Space : "sin etiqueta";
            lblInfo.Text = string.Format("Video: {0} ({1}, color {2})     Audio: {3}\nDuración: {4}     Peso: {5}",
                info.VCodec, info.PixFmt, col, info.HasAudio ? info.ACodec : "no", TimeSpan.FromSeconds(Math.Round(info.Dur)), MB(info.Size));

            string how = "Este video: " + vplan.Describe + "; " + aplan.Describe + ".";
            if (!vplan.Copy) how += " Ojo: el MP4 sin pérdida se ve en VLC, mpv, DaVinci o Premiere, no en navegadores, QuickTime ni móviles (para compartir: «Visualmente idéntico»).";
            if (vplan.Note != "") how += " " + vplan.Note;
            lblIdent.Text = how;
            tips.SetToolTip(lblIdent, how);
            QuickEstimate();
        }

        // ---------- estimación ----------
        void QuickEstimate()
        {
            if (rIdent.Checked)
            {
                if (vplan.Copy)
                {
                    string extra = aplan.Copy ? "\n(el video se copia tal cual)" : "\n(el audio " + info.ACodec + " pasa a " + (aplan.Exact ? "ALAC sin pérdida" : "AAC") + ": suele pesar algo menos)";
                    lblEst.Text = "~" + MB(info.Size) + extra;
                }
                else lblEst.Text = "Pulsa «Calcular peso»\n(prueba la compresión sin pérdida\nen unos tramos del video)";
            }
            else if (rSize.Checked)
            {
                double vk = VideoKbps();
                lblEst.Text = vk < 100 ? "Demasiado pequeño para esta duración" : "~" + numMB.Value.ToString("0.#") + " MB\n(" + (int)vk + " kbps de video)";
            }
            else lblEst.Text = "Pulsa «Calcular peso»\n(prueba unos tramos del video)";
        }

        double AudioKbps() { return !info.HasAudio ? 0 : 192; }
        double VideoKbps() { return info.Dur <= 0 ? 0 : (double)numMB.Value * 8 * 1024 * 0.985 / info.Dur - AudioKbps(); }

        void Estimate()
        {
            if (info == null || busy) return;
            if (rSize.Checked || (rIdent.Checked && vplan.Copy)) { QuickEstimate(); return; }
            // codifica hasta 3 muestras de 4 s y extrapola
            btnEst.Enabled = false; lblEst.Text = "Calculando...";
            string inp = txtIn.Text;
            string v = rIdent.Checked ? vplan.Args : MovPlan.Visual(info, (int)numCrf.Value);
            string aud = rIdent.Checked ? aplan.Args : VisualAudioArgs();
            new Thread(() =>
            {
                double sampleLen = Math.Min(4, info.Dur), total = 0; int n = info.Dur > 20 ? 3 : 1;
                string tmp = Path.Combine(Path.GetTempPath(), "mediaflip_est.mp4");
                for (int i = 0; i < n; i++)
                {
                    double ss = n == 1 ? 0 : info.Dur * (i + 1) / (n + 1);
                    RunCapture(string.Format(IC, "-hide_banner -y -ss {0} -t {1} -i \"{2}\" -map 0:v:0 -map 0:a? {3} {4} \"{5}\"", ss, sampleLen, inp, v, aud, tmp));
                    if (File.Exists(tmp)) total += new FileInfo(tmp).Length;
                }
                try { File.Delete(tmp); } catch { }
                long est = (long)(total / (n * sampleLen) * info.Dur);
                string txt = "~" + MB(est) + "\n(" + (100.0 * est / info.Size).ToString("0", IC) + " % del original)";
                BeginInvoke((MethodInvoker)delegate { lblEst.Text = txt; btnEst.Enabled = true; });
            }) { IsBackground = true }.Start();
        }

        // ---------- conversión ----------
        string VisualAudioArgs()
        {
            if (!info.HasAudio) return "-an";
            if (MovPlan.CanCopyAudio(info)) return "-c:a copy";
            return rSize.Checked ? "-c:a aac -b:a " + AudioKbps() + "k" : "-c:a aac -b:a 320k";
        }

        void Convert()
        {
            if (info == null) { MessageBox.Show(this, "Primero elige un video.", AppName); return; }
            string inp = txtIn.Text, outp = txtOut.Text;
            if (string.Equals(Path.GetFullPath(outp), Path.GetFullPath(inp), StringComparison.OrdinalIgnoreCase)) { MessageBox.Show(this, "La salida no puede ser el mismo archivo.", AppName); return; }
            if (File.Exists(outp) && MessageBox.Show(this, "Ya existe. ¿Reemplazar?", AppName, MessageBoxButtons.YesNo) != DialogResult.Yes) return;

            string pre = MovPlan.Prefix(inp);
            string tail = MovPlan.Tail(outp);
            string[] passes;
            bool ident = rIdent.Checked, verify = ident && chkVerify.Checked;
            if (ident)
                passes = new[] { MovPlan.IdenticalCommand(info, inp, outp, vplan, aplan) };
            else if (rCrf.Checked)
                passes = new[] { pre + MovPlan.Visual(info, (int)numCrf.Value) + " -fps_mode passthrough " + VisualAudioArgs() + tail };
            else
            {
                double vk = VideoKbps();
                if (vk < 100) { MessageBox.Show(this, "Ese peso es demasiado pequeño para la duración del video.", AppName); return; }
                string v = MovPlan.Visual(info, 0).Replace(" -crf 0", "") + " -b:v " + (int)vk + "k -fps_mode passthrough";
                string log = Path.Combine(Path.GetTempPath(), "mediaflip_pass");
                bool x265 = v.Contains("libx265");
                string stats = log.Replace("\\", "/").Replace(":", "\\:");
                string p1 = x265 ? v.Replace("log-level=error", "log-level=error:pass=1:stats='" + stats + "'") : v + " -pass 1 -passlogfile \"" + log + "\"";
                string p2 = x265 ? v.Replace("log-level=error", "log-level=error:pass=2:stats='" + stats + "'") : v + " -pass 2 -passlogfile \"" + log + "\"";
                passes = new[] { pre + p1 + " -an -f mp4 NUL", pre + p2 + " " + VisualAudioArgs() + tail };
            }

            VideoPlan vp = vplan; AudioPlan ap = aplan;
            busy = true; cancel = false;
            btnConv.Text = "Cancelar"; bar.Value = 0; btnEst.Enabled = false;
            new Thread(() =>
            {
                bool ok = true;
                int steps = passes.Length + (verify ? 1 : 0);
                for (int k = 0; k < passes.Length && ok && !cancel; k++)
                {
                    int kk = k;
                    string what = ident ? (vp.Copy ? "Copiando" : "Comprimiendo sin pérdida") : "Convirtiendo";
                    ok = RunProgress(passes[k], pct => SetUi((int)((kk * 100 + pct) / steps), what + (passes.Length > 1 ? " (pasada " + (kk + 1) + "/2)" : "") + "... " + (int)pct + "%"));
                }
                ok = ok && !cancel && File.Exists(outp);
                string result;
                if (!ok) result = cancel ? "Cancelado." : "Error al convertir.";
                else
                {
                    result = "Listo: " + MB(new FileInfo(outp).Length) + " (" + (100.0 * new FileInfo(outp).Length / info.Size).ToString("0", IC) + " % del original).";
                    if (verify)
                    {
                        string v = Verify(inp, outp, vp, ap, steps);
                        if (cancel) result += " Comprobación cancelada.";
                        else result += " " + v;
                    }
                    else if (ident && (!vp.Exact || !ap.Exact)) result += " Aviso: " + (!vp.Exact ? vp.Note : ap.Describe);
                }
                BeginInvoke((MethodInvoker)delegate
                {
                    busy = false; btnConv.Text = "Convertir"; btnEst.Enabled = true;
                    if (ok) bar.Value = 100;
                    lblStatus.Text = result;
                });
            }) { IsBackground = true }.Start();
        }

        /// <summary>Compara las huellas MD5 de video (y audio) del original y del resultado.</summary>
        string Verify(string inp, string outp, VideoPlan vp, AudioPlan ap, int steps)
        {
            int baseStep = steps - 1;
            Action<int, int, double> prog = (part, parts, pct) => SetUi((int)((baseStep * 100 + (part * 100 + pct) / parts) / steps), "Comprobando que es idéntico... " + (int)((part * 100 + pct) / parts) + "%");
            bool audio = info.HasAudio && ap.Exact;
            int parts = audio ? 4 : 2;
            string h1 = RunHash(MovPlan.HashArgs(inp, true, vp.Copy, vp.CmpPixFmt), p => prog(0, parts, p));
            if (cancel) return "";
            string h2 = RunHash(MovPlan.HashArgs(outp, true, vp.Copy, vp.CmpPixFmt), p => prog(1, parts, p));
            if (cancel) return "";
            bool vOk = h1 != null && h1 == h2;
            bool aOk = true;
            if (audio)
            {
                string a1 = RunHash(MovPlan.HashArgs(inp, false, ap.Copy, null), p => prog(2, parts, p));
                string a2 = RunHash(MovPlan.HashArgs(outp, false, ap.Copy, null), p => prog(3, parts, p));
                aOk = a1 != null && a1 == a2;
            }
            if (vOk && aOk)
            {
                string s = "Comprobado: " + (info.HasAudio && audio ? "video y audio idénticos" : "video idéntico") + " al original, fotograma a fotograma.";
                if (info.HasAudio && !ap.Exact) s += " (El audio " + info.ACodec + " no cabe sin pérdida en MP4: va en AAC 320k.)";
                if (vp.Note != "") s += " " + vp.Note;
                return s;
            }
            return "AVISO: la comprobación encontró diferencias en " + (!vOk ? "el video" : "el audio") + ".";
        }

        void SetUi(int v, string s) { BeginInvoke((MethodInvoker)delegate { bar.Value = Math.Max(0, Math.Min(100, v)); lblStatus.Text = s; }); }

        void Cancel()
        {
            cancel = true;
            try { var p = cur; if (p != null && !p.HasExited) p.Kill(); } catch { }
        }

        // ---------- ffmpeg ----------
        ProcessStartInfo Psi(string args)
        {
            return new ProcessStartInfo(ffmpeg, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Path.GetTempPath() };
        }

        string RunCapture(string args)
        {
            using (var p = Process.Start(Psi(args)))
            {
                ReadAllAsync(p.StandardOutput);
                string e = p.StandardError.ReadToEnd();
                p.WaitForExit();
                return e;
            }
        }

        /// <summary>Ejecuta ffmpeg leyendo el progreso (time=) de stderr. Devuelve stdout si terminó bien, o null.</summary>
        string RunWithProgress(string args, Action<double> prog)
        {
            var p = Process.Start(Psi(args));
            cur = p;
            var stdout = ReadAllAsync(p.StandardOutput);
            var rx = new Regex(@"time=(\d+):(\d+):([\d.]+)");
            var sb = new StringBuilder(); int c;
            while ((c = p.StandardError.Read()) >= 0)
            {
                if (c == '\r' || c == '\n')
                {
                    var m = rx.Match(sb.ToString()); sb.Length = 0;
                    if (m.Success && info.Dur > 0)
                        prog(Math.Min(100, (int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, IC)) * 100 / info.Dur));
                }
                else sb.Append((char)c);
            }
            p.WaitForExit();
            cur = null;
            stdout.Done.WaitOne();
            string o = stdout.Text;
            return p.ExitCode == 0 ? o : null;
        }

        /// <summary>Lee un flujo entero en segundo plano (para que ffmpeg no se bloquee al escribir).</summary>
        sealed class AsyncText
        {
            public string Text = "";
            public readonly ManualResetEvent Done = new ManualResetEvent(false);
        }

        static AsyncText ReadAllAsync(StreamReader r)
        {
            var t = new AsyncText();
            new Thread(() =>
            {
                try { t.Text = r.ReadToEnd(); } catch { }
                t.Done.Set();
            }) { IsBackground = true }.Start();
            return t;
        }

        bool RunProgress(string args, Action<double> prog) { return RunWithProgress(args, prog) != null; }

        string RunHash(string args, Action<double> prog)
        {
            string o = RunWithProgress(args, prog);
            if (o == null) return null;
            var m = Regex.Match(o, @"MD5=([0-9a-f]+)");
            return m.Success ? m.Groups[1].Value : null;
        }

        static string MB(long b) { return (b / 1048576.0).ToString("0.0", IC) + " MB"; }
    }
}
