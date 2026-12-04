using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MediaFlip
{
	/// <summary>Pestaña "Flash a GIF / WebP / PNG animado".</summary>
	internal class SwfTab : UserControl
	{
		private class GifPlan
		{
			public double Scale;
			public double Fps;
			public double Est;
			public int OutW;
			public int OutH;
			public int Frames;
		}

		private class PngPlan
		{
			public double Scale;
			public double Fps;
			public double Est;
			public int OutW;
			public int OutH;
			public int Frames;
			public bool Pal;
		}

		private const double GifMaxFps = 50.0;
		private const string AppName = "MediaFlip";

		private ListBox lstFiles;
		private TextBox txtOut;
		private TextBox txtLog;
		private CheckBox chkSameDir;
		private CheckBox chkForever;
		private RadioButton rbGif;
		private RadioButton rbApng;
		private RadioButton rbBoth;
		private RadioButton rbLocal;
		private RadioButton rbGlobal;
		private NumericUpDown numColors;
		private NumericUpDown numLoops;
		private NumericUpDown numScale;
		private NumericUpDown numW;
		private NumericUpDown numH;
		private NumericUpDown numFrames;
		private NumericUpDown numFps;
		private ComboBox cmbDither;
		private Button btnMatte;
		private Button btnAdd;
		private Button btnRemove;
		private Button btnClear;
		private Button btnBrowse;
		private Button btnStart;
		private Button btnCancel;
		private Button btnOpen;
		private Panel pnlMatte;
		private ProgressBar bar;
		private Label lblStatus;
		private RadioButton rbGifski;
		private RadioButton rbLossless;
		private CheckBox chkWebp;
		private bool onlyWebp;
		private CheckBox chkInterp;
		private CheckBox chkLimit;
		private CheckBox chk5;
		private CheckBox chk10;
		private CheckBox chk15;
		private CheckBox chkCustom;
		private CheckBox chkLimGif;
		private CheckBox chkLimPng;
		private CheckBox chkGif60;
		private NumericUpDown numCustom;
		private PictureBox picPrev;
		private Label lblPrevInfo;
		private Button btnPrev;
		private Button btnZoom;
		private Image previewImage;
		private volatile bool prevBusy;
		private bool autoMode;
		private Thread worker;
		private volatile bool cancel;
		private volatile Process current;
		private string lastOutDir;
		private Color matte = Color.White;
		private Label lblSizeInfo;

		private static readonly string[][] Dithers = new string[7][]
		{
			new string[2] { "Difusión Sierra 2-4A (grano mínimo)", "sierra2_4a" },
			new string[2] { "Difusión Floyd-Steinberg", "floyd_steinberg" },
			new string[2] { "Difusión Sierra 3", "sierra3" },
			new string[2] { "Difusión Burkes", "burkes" },
			new string[2] { "Difusión Atkinson", "atkinson" },
			new string[2] { "Patrón (Bayer)", "bayer" },
			new string[2] { "Sin tramado (sin grano, pero con bandas)", "none" }
		};

		public SwfTab()
		{
			Dock = DockStyle.Fill;
			BackColor = Theme.Bg;
			ForeColor = Theme.Text;
			Font = Theme.Base;
			AutoScroll = true;
			AutoScrollMinSize = new Size(1060, 660);
			Build();
		}

		public bool AutoMode
		{
			get { return autoMode; }
			set { autoMode = value; }
		}

		public int FileCount
		{
			get { return lstFiles.Items.Count; }
		}

		/// <summary>Procesa una opcion de linea de comandos (--auto, --gifonly...). Devuelve true si la reconocio.</summary>
		public bool HandleFlag(string text)
		{
			switch (text)
			{
			case "--auto":
				autoMode = true;
				return true;
			case "--gifonly":
				rbGif.Checked = true;
				chkWebp.Checked = false;
				return true;
			case "--webponly":
				onlyWebp = true;
				chkWebp.Checked = true;
				return true;
			case "--nointerp":
				chkInterp.Checked = false;
				return true;
			case "--nolimgif":
				chkLimGif.Checked = false;
				return true;
			case "--nolimpng":
				chkLimPng.Checked = false;
				return true;
			case "--gif60":
				chkGif60.Checked = true;
				return true;
			case "--pngonly":
				rbApng.Checked = true;
				return true;
			case "--gifski":
				rbGifski.Checked = true;
				return true;
			case "--lossless":
				rbLossless.Checked = true;
				return true;
			}
			if (text.StartsWith("--fps="))
			{
				numFps.Value = (decimal)double.Parse(text.Substring(6), CultureInfo.InvariantCulture);
				return true;
			}
			if (text.StartsWith("--limit="))
			{
				chkLimit.Checked = true;
				chk5.Checked = chk10.Checked = chk15.Checked = false;
				foreach (string s in text.Substring(8).Split(','))
				{
					double num = double.Parse(s, CultureInfo.InvariantCulture);
					if (num == 5.0) chk5.Checked = true;
					else if (num == 10.0) chk10.Checked = true;
					else if (num == 15.0) chk15.Checked = true;
					else
					{
						chkCustom.Checked = true;
						numCustom.Value = (decimal)num;
					}
				}
				return true;
			}
			return false;
		}

		/// <summary>Llamar cuando la ventana ya se mostro (arranca solo con --auto, o muestra la vista previa).</summary>
		public void OnShown()
		{
			if (autoMode && lstFiles.Items.Count > 0) StartConversion();
			else if (lstFiles.Items.Count > 0) UpdatePreview();
		}

		private const AnchorStyles TL = AnchorStyles.Top | AnchorStyles.Left;
		private const AnchorStyles TR = AnchorStyles.Top | AnchorStyles.Right;
		private const AnchorStyles TLR = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
		private const AnchorStyles BL = AnchorStyles.Bottom | AnchorStyles.Left;
		private const AnchorStyles BLR = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
		private const AnchorStyles TBR = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Right;

		private void Build()
		{
			// ---- archivos ----
			var cFiles = new Card("Archivos SWF  (arrastra aquí o usa Añadir)", 14, 10, 760, 134);
			cFiles.Anchor = TLR;
			lstFiles = new ListBox { HorizontalScrollbar = true, SelectionMode = SelectionMode.MultiExtended, BorderStyle = BorderStyle.FixedSingle };
			lstFiles.SetBounds(12, 34, 640, 88);
			lstFiles.Anchor = TLR;
			btnAdd = Theme.Btn("Añadir...", 662, 34, 86, 28, true);
			btnRemove = Theme.Btn("Quitar", 662, 66, 86, 28, false);
			btnClear = Theme.Btn("Limpiar", 662, 98, 86, 28, false);
			btnAdd.Anchor = btnRemove.Anchor = btnClear.Anchor = TR;
			btnAdd.Click += delegate { AddDialog(); };
			btnRemove.Click += delegate { RemoveSelected(); };
			btnClear.Click += delegate { lstFiles.Items.Clear(); };
			cFiles.Controls.AddRange(new Control[] { lstFiles, btnAdd, btnRemove, btnClear });

			// ---- salida ----
			var cOut = new Card("Salida", 14, 152, 760, 84);
			cOut.Anchor = TLR;
			chkSameDir = Theme.Chk("Guardar junto a cada SWF", 12, 32, 260, true);
			txtOut = new TextBox { Enabled = false, BorderStyle = BorderStyle.FixedSingle };
			txtOut.SetBounds(12, 54, 640, 24);
			txtOut.Anchor = TLR;
			btnBrowse = Theme.Btn("Examinar...", 662, 52, 86, 28, false);
			btnBrowse.Enabled = false;
			btnBrowse.Anchor = TR;
			chkSameDir.CheckedChanged += delegate { txtOut.Enabled = btnBrowse.Enabled = !chkSameDir.Checked; };
			btnBrowse.Click += delegate
			{
				using (var d = new FolderBrowserDialog())
					if (d.ShowDialog() == DialogResult.OK) txtOut.Text = d.SelectedPath;
			};
			cOut.Controls.AddRange(new Control[] { chkSameDir, txtOut, btnBrowse });

			// ---- formato ----
			var cFmt = new Card("Formato", 14, 244, 240, 140);
			rbBoth = Theme.Rad("GIF y PNG animado", 14, 34, 210, false);
			rbGif = Theme.Rad("Solo GIF", 14, 60, 210, true);
			rbApng = Theme.Rad("Solo PNG animado (sin pérdida)", 14, 86, 220, false);
			chkWebp = Theme.Chk("+ WebP animado (mejor calidad/peso)", 14, 112, 222, false);
			cFmt.Controls.AddRange(new Control[] { rbBoth, rbGif, rbApng, chkWebp });

			// ---- animacion ----
			var cAnim = new Card("Animación", 262, 244, 250, 140);
			numFrames = Theme.Num(150, 32, 90, 0, 100000, 0);
			numFps = Theme.Num(150, 60, 90, 0, 240, 0);
			chkInterp = Theme.Chk("Interpolar movimiento (60 fps reales)", 12, 88, 234, false);
			chkForever = Theme.Chk("Repetir para siempre", 12, 114, 140, true);
			numLoops = Theme.Num(156, 112, 84, 1, 1000, 1);
			numLoops.Enabled = false;
			chkForever.CheckedChanged += delegate { numLoops.Enabled = !chkForever.Checked; };
			cAnim.Controls.AddRange(new Control[] {
				Theme.Lbl("Fotogramas (0 = auto):", 12, 36, 135), numFrames,
				Theme.Lbl("FPS de salida (0 = SWF):", 12, 64, 135), numFps,
				chkInterp, chkForever, numLoops });

			// ---- tamaño ----
			var cSize = new Card("Tamaño", 520, 244, 254, 140);
			cSize.Anchor = TLR;
			numScale = Theme.Num(150, 32, 90, 5, 800, 100);
			numW = Theme.Num(150, 60, 90, 0, 16000, 0);
			numH = Theme.Num(150, 86, 90, 0, 16000, 0);
			lblSizeInfo = new Label { ForeColor = Theme.Muted };
			lblSizeInfo.SetBounds(12, 114, 236, 20);
			cSize.Controls.AddRange(new Control[] {
				Theme.Lbl("Escala %:", 12, 36, 135), numScale,
				Theme.Lbl("Ancho px (0 = orig.):", 12, 64, 135), numW,
				Theme.Lbl("Alto px (0 = orig.):", 12, 90, 135), numH,
				lblSizeInfo });
			EventHandler sizeChanged = delegate { UpdateSizeInfo(); };
			numScale.ValueChanged += sizeChanged;
			numW.ValueChanged += sizeChanged;
			numH.ValueChanged += sizeChanged;
			lstFiles.SelectedIndexChanged += sizeChanged;

			// ---- calidad del GIF ----
			var cQ = new Card("Calidad del GIF", 14, 392, 760, 212);
			cQ.Anchor = TLR;
			numColors = Theme.Num(130, 34, 70, 2, 256, 256);
			cmbDither = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
			cmbDither.SetBounds(130, 64, 250, 24);
			foreach (string[] d in Dithers) cmbDither.Items.Add(d[0]);
			cmbDither.SelectedIndex = 0;
			pnlMatte = new Panel { BorderStyle = BorderStyle.FixedSingle, BackColor = matte };
			pnlMatte.SetBounds(130, 96, 40, 22);
			btnMatte = Theme.Btn("Elegir...", 178, 94, 80, 26, false);
			btnMatte.Click += delegate
			{
				using (var d = new ColorDialog { Color = matte, FullOpen = true })
					if (d.ShowDialog() == DialogResult.OK) { matte = d.Color; pnlMatte.BackColor = matte; }
			};
			rbLossless = Theme.Rad("Sin pérdida: colores exactos, sin grano ni bandas", 410, 60, 340, true);
			rbLossless.Font = Theme.Bold;
			rbGifski = Theme.Rad("gifski (muy buena calidad a poco peso)", 410, 84, 340, false);
			rbGlobal = Theme.Rad("Paleta global de ffmpeg (estable y ligera)", 410, 108, 340, false);
			rbLocal = Theme.Rad("Paleta por fotograma de ffmpeg (puede parpadear)", 410, 132, 340, false);
			EventHandler palChanged = delegate { numColors.Enabled = rbLocal.Checked || rbGlobal.Checked; };
			rbLossless.CheckedChanged += palChanged;
			rbGifski.CheckedChanged += palChanged;
			rbGlobal.CheckedChanged += palChanged;
			rbLocal.CheckedChanged += palChanged;
			numColors.Enabled = false;

			chkLimit = Theme.Chk("Por peso máximo:", 12, 156, 150, false);
			chk5 = Theme.Chk("5 MB", 166, 156, 62, true);
			chk10 = Theme.Chk("10 MB", 232, 156, 70, true);
			chk15 = Theme.Chk("15 MB", 306, 156, 70, true);
			chkCustom = Theme.Chk("Otro:", 380, 156, 56, false);
			numCustom = new NumericUpDown { DecimalPlaces = 1, Increment = 0.5m, Minimum = 0.5m, Maximum = 500m, Value = 8m };
			numCustom.SetBounds(438, 154, 66, 24);
			chk5.Enabled = chk10.Enabled = chk15.Enabled = chkCustom.Enabled = numCustom.Enabled = false;
			var lblMB = Theme.Lbl("MB", 508, 158, 28);
			var lblLimNote = Theme.Hint("Solo ajusta la resolución; los FPS son los de Animación.", 536, 152, 216, 30);
			lblLimNote.Font = Theme.Small;
			var lblApply = Theme.Lbl("Aplicar el límite a:", 12, 188, 130);
			chkLimGif = Theme.Chk("GIF", 150, 184, 52, true);
			chkLimPng = Theme.Chk("PNG animado", 206, 184, 112, true);
			chkGif60 = Theme.Chk("Permitir GIF a más de 50 fps (en navegadores se ve lento)", 330, 184, 420, false);
			chkLimGif.Enabled = chkLimPng.Enabled = false;
			chkCustom.CheckedChanged += delegate { numCustom.Enabled = chkCustom.Checked && chkLimit.Checked; };
			chkLimit.CheckedChanged += delegate
			{
				chk5.Enabled = chk10.Enabled = chk15.Enabled = chkCustom.Enabled = chkLimGif.Enabled = chkLimPng.Enabled = chkLimit.Checked;
				numCustom.Enabled = chkLimit.Checked && chkCustom.Checked;
			};
			cQ.Controls.AddRange(new Control[] {
				Theme.Lbl("Colores:", 12, 38, 110), numColors,
				Theme.Lbl("Tramado:", 12, 68, 110), cmbDither,
				Theme.Lbl("Mate (fondo):", 12, 98, 110), pnlMatte, btnMatte,
				Theme.Lbl("Método:", 410, 38, 100), rbLossless, rbGifski, rbGlobal, rbLocal,
				chkLimit, chk5, chk10, chk15, chkCustom, numCustom, lblMB, lblLimNote,
				lblApply, chkLimGif, chkLimPng, chkGif60 });

			// ---- vista previa ----
			var cPrev = new Card("Vista previa del GIF", 788, 10, 258, 366);
			cPrev.Anchor = TR;
			picPrev = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(235, 236, 242), Cursor = Cursors.Hand };
			picPrev.SetBounds(10, 34, 238, 132);
			picPrev.Click += delegate { ShowZoom(); };
			lblPrevInfo = new Label { Font = Theme.Small, Text = "Sin vista previa." };
			lblPrevInfo.SetBounds(10, 172, 238, 122);
			btnPrev = Theme.Btn("Actualizar vista previa", 10, 298, 238, 28, false);
			btnZoom = Theme.Btn("Ver al 100 %", 10, 330, 238, 28, false);
			btnZoom.Enabled = false;
			btnPrev.Click += delegate { UpdatePreview(); };
			btnZoom.Click += delegate { ShowZoom(); };
			cPrev.Controls.AddRange(new Control[] { picPrev, lblPrevInfo, btnPrev, btnZoom });

			// ---- registro ----
			var cLog = new Card("Registro", 788, 384, 258, 220);
			cLog.Anchor = TBR;
			txtLog = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White, Font = Theme.Mono, BorderStyle = BorderStyle.None };
			txtLog.SetBounds(12, 32, 234, 180);
			txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
			cLog.Controls.Add(txtLog);

			// ---- acciones ----
			btnStart = Theme.Btn("Convertir", 14, 614, 130, 38, true);
			btnCancel = Theme.Btn("Cancelar", 152, 614, 100, 38, false);
			btnOpen = Theme.Btn("Abrir carpeta de salida", 260, 614, 170, 38, false);
			btnStart.Anchor = btnCancel.Anchor = btnOpen.Anchor = BL;
			btnCancel.Enabled = false;
			btnOpen.Enabled = false;
			btnStart.Click += delegate { StartConversion(); };
			btnCancel.Click += delegate { CancelConversion(); };
			btnOpen.Click += delegate
			{
				if (lastOutDir != null && Directory.Exists(lastOutDir))
					Process.Start("explorer.exe", "\"" + lastOutDir + "\"");
			};
			bar = new ProgressBar { Maximum = 1000 };
			bar.SetBounds(446, 618, 600, 14);
			bar.Anchor = BLR;
			lblStatus = new Label { Text = "Listo.", ForeColor = Theme.Muted, AutoEllipsis = true };
			lblStatus.SetBounds(446, 636, 600, 20);
			lblStatus.Anchor = BLR;

			Controls.AddRange(new Control[] { cFiles, cOut, cFmt, cAnim, cSize, cQ, cPrev, cLog, btnStart, btnCancel, btnOpen, bar, lblStatus });
			UpdateSizeInfo();
		}

		private void AddDialog()
		{
			using (var d = new OpenFileDialog())
			{
				d.Filter = "Archivos Flash (*.swf)|*.swf|Todos los archivos|*.*";
				d.Multiselect = true;
				if (d.ShowDialog() == DialogResult.OK)
					foreach (string f in d.FileNames) AddFile(f);
			}
		}

		public void AddFile(string f)
		{
			if (!File.Exists(f) || lstFiles.Items.Contains(f)) return;
			lstFiles.Items.Add(f);
			if (lstFiles.Items.Count == 1)
			{
				UpdateSizeInfo();
				if (IsHandleCreated && !autoMode) UpdatePreview();
			}
		}

		public void AddFolder(string dir)
		{
			foreach (string f in Directory.GetFiles(dir, "*.swf")) AddFile(f);
		}

		private void RemoveSelected()
		{
			for (int i = lstFiles.SelectedIndices.Count - 1; i >= 0; i--)
				lstFiles.Items.RemoveAt(lstFiles.SelectedIndices[i]);
		}

		private void StartConversion()
		{
			if (worker != null && worker.IsAlive) return;
			if (lstFiles.Items.Count == 0)
			{
				MessageBox.Show(this, "Añade al menos un archivo SWF.", AppName);
				return;
			}
			if (!chkSameDir.Checked && txtOut.Text.Trim().Length == 0)
			{
				MessageBox.Show(this, "Elige una carpeta de salida.", AppName);
				return;
			}
			Options o = new Options();
			o.OutputDir = chkSameDir.Checked ? null : txtOut.Text.Trim();
			o.Gif = rbBoth.Checked || rbGif.Checked;
			o.Apng = rbBoth.Checked || rbApng.Checked;
			o.Webp = chkWebp.Checked;
			if (onlyWebp)
			{
				o.Gif = false;
				o.Apng = false;
			}
			o.Colors = (int)numColors.Value;
			o.LocalPalette = rbLocal.Checked;
			o.Gifski = rbGifski.Checked;
			o.Lossless = rbLossless.Checked;
			o.Dither = Dithers[cmbDither.SelectedIndex][1];
			o.Matte = matte;
			o.Loops = chkForever.Checked ? 0 : (int)numLoops.Value;
			o.Scale = (double)numScale.Value / 100.0;
			o.Width = (int)numW.Value;
			o.Height = (int)numH.Value;
			o.Frames = (int)numFrames.Value;
			o.Fps = (double)numFps.Value;
			o.Interpolate = chkInterp.Checked;
			o.Targets = LimitTargets();
			o.LimitGif = chkLimit.Checked && chkLimGif.Checked && o.Targets.Count > 0;
			o.LimitPng = chkLimit.Checked && chkLimPng.Checked && o.Targets.Count > 0;
			o.Gif60 = chkGif60.Checked;
			o.LimitWebp = chkLimit.Checked && o.Targets.Count > 0;
			List<string> files = new List<string>();
			foreach (object item in lstFiles.Items) files.Add((string)item);
			cancel = false;
			txtLog.Clear();
			SetBusy(true);
			worker = new Thread((ThreadStart)delegate { RunAll(files, o); });
			worker.IsBackground = true;
			worker.Start();
		}

		private void CancelConversion()
		{
			cancel = true;
			Process process = current;
			try
			{
				if (process != null && !process.HasExited) process.Kill();
			}
			catch
			{
			}
			Log("Cancelando...");
		}

		private void SetBusy(bool busy)
		{
			btnStart.Enabled = !busy;
			btnCancel.Enabled = busy;
			btnAdd.Enabled = btnRemove.Enabled = btnClear.Enabled = !busy;
			if (busy) btnOpen.Enabled = false;
		}

		private void Log(string s)
		{
			if (IsDisposed) return;
			BeginInvoke((MethodInvoker)delegate { txtLog.AppendText(s + Environment.NewLine); });
		}

		private void Status(string s, double frac)
		{
			if (IsDisposed) return;
			BeginInvoke((MethodInvoker)delegate
			{
				lblStatus.Text = s;
				int v = (int)(frac * 1000.0);
				if (v < 0) v = 0;
				if (v > 1000) v = 1000;
				bar.Value = v;
			});
		}

		private void RunAll(List<string> files, Options o)
		{
			int num = 0;
			int num2 = 0;
			for (int i = 0; i < files.Count; i++)
			{
				if (cancel)
				{
					break;
				}
				try
				{
					ConvertOne(files[i], o, i, files.Count);
					num++;
				}
				catch (Exception ex)
				{
					num2++;
					if (!cancel)
					{
						Log("ERROR (" + Path.GetFileName(files[i]) + "): " + ex.Message);
					}
				}
			}
			string s = (cancel ? "Cancelado." : $"Terminado: {num} correcto(s), {num2} con error.");
			Status(s, (!cancel) ? 1 : 0);
			Log(s);
			BeginInvoke((MethodInvoker)delegate
			{
				SetBusy(busy: false);
				btnOpen.Enabled = lastOutDir != null;
			});
		}

		private static string Tools()
		{
			return AppTools.Dir;
		}

		private static string FindFfmpeg()
		{
			return AppTools.FindFfmpeg();
		}

		private static string Inv(double d)
		{
			return d.ToString("0.######", CultureInfo.InvariantCulture);
		}

		private static double GifCap(Options o)
		{
			return o.Gif60 ? 1000.0 : 50.0;
		}

		private static string ExporterSizeArgs(Options o)
		{
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append(" --scale " + Inv(o.Scale));
			if (o.Width > 0)
			{
				stringBuilder.Append(" --width " + o.Width);
			}
			if (o.Height > 0)
			{
				stringBuilder.Append(" --height " + o.Height);
			}
			return stringBuilder.ToString();
		}

		private static string GifPaletteFilter(Options o)
		{
			string text = ((o.Dither == "bayer") ? "dither=bayer:bayer_scale=3" : ("dither=" + o.Dither));
			return o.LocalPalette ? ("palettegen=max_colors=" + o.Colors + ":stats_mode=single:reserve_transparent=0[p];[b][p]paletteuse=" + text + ":new=1") : ("palettegen=max_colors=" + o.Colors + ":stats_mode=full:reserve_transparent=0[p];[b][p]paletteuse=" + text);
		}

		private static string MatteBg(Options o, int w, int h, double rate)
		{
			return $"color=c=0x{o.Matte.R:X2}{o.Matte.G:X2}{o.Matte.B:X2}:s={w}x{h}:r={Inv(rate)}";
		}

		private void ConvertOne(string swf, Options o, int idx, int total)
		{
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(swf);
			string text = Path.Combine(Tools(), "exporter.exe");
			if (!File.Exists(text))
			{
				throw new FileNotFoundException("Falta tools\\exporter.exe");
			}
			string text2 = FindFfmpeg();
			string text3 = ((o.OutputDir != null) ? o.OutputDir : Path.GetDirectoryName(swf));
			Directory.CreateDirectory(text3);
			lastOutDir = text3;
			SwfInfo swfInfo = ReadSwfInfo(swf);
			int frames = ((o.Frames > 0) ? o.Frames : (swfInfo?.Frames ?? 0));
			if (frames <= 0)
			{
				throw new Exception("No pude leer la cabecera del SWF (¿comprimido con LZMA?). Indica Fotogramas manualmente.");
			}
			double num = ((swfInfo != null && swfInfo.Fps > 0.0) ? swfInfo.Fps : ((o.Fps > 0.0) ? o.Fps : 30.0));
			double num2 = ((o.Fps > 0.0) ? o.Fps : num);
			bool flag = o.Interpolate && num2 > num * 1.05;
			double fileBase = (double)idx / (double)total;
			double fileSpan = 1.0 / (double)total;
			double renderEnd = 0.3;
			double num3 = renderEnd + (flag ? 0.25 : 0.0);
			string title = $"[{idx + 1}/{total}] {fileNameWithoutExtension}";
			string tmp = Path.Combine(Path.GetTempPath(), "swf2gif_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(tmp);
			try
			{
				Log($"{title}: renderizando {frames} fotogramas (el SWF va a {Inv(num)} fps)...");
				string args = "\"" + swf + "\" \"" + tmp + "\" -f " + frames + " -s --force-play" + ExporterSizeArgs(o);
				int num4 = Run(text, args, null, delegate
				{
					int num17 = Directory.GetFiles(tmp, "*.png").Length;
					Status(title + ": renderizando " + num17 + "/" + frames, fileBase + fileSpan * renderEnd * Math.Min(1.0, (double)num17 / (double)frames));
				});
				if (cancel)
				{
					return;
				}
				if (num4 != 0)
				{
					throw new Exception("El exportador de Ruffle falló (código " + num4 + ").");
				}
				string[] files = Directory.GetFiles(tmp, "*.png");
				Array.Sort(files, StringComparer.OrdinalIgnoreCase);
				if (files.Length == 0)
				{
					throw new Exception("No se generaron fotogramas.");
				}
				int num5 = files.Length;
				int length = Path.GetFileNameWithoutExtension(files[0]).Length;
				string text4 = Path.Combine(tmp, "%0" + length + "d.png");
				string text5 = text4;
				Image val = Image.FromFile(files[0]);
				int width;
				int height;
				try
				{
					width = val.Width;
					height = val.Height;
				}
				finally
				{
					val?.Dispose();
				}
				Log($"{title}: {width}x{height}, {num5} fotogramas");
				double num6 = num;
				int num7 = num5;
				if (flag)
				{
					File.Copy(files[0], Path.Combine(tmp, num5.ToString("D" + length) + ".png"));
					int num8 = (int)Math.Round((double)num5 * num2 / num);
					string text6 = Path.Combine(tmp, "i_%05d.png");
					string args2 = "-y -hide_banner -loglevel error -nostats -progress pipe:1 -framerate " + Inv(num) + " -i \"" + text4 + "\" -f lavfi -i \"" + MatteBg(o, width, height, num) + "\" -filter_complex \"[1:v][0:v]overlay=shortest=1:format=auto,format=gbrp,minterpolate=fps=" + Inv(num2) + ":mi_mode=mci:mc_mode=aobmc:me_mode=bidir:vsbmc=1,format=rgb24\" -frames:v " + num8 + " \"" + text6 + "\"";
					Log(title + ": interpolando a " + Inv(num2) + " fps (puede tardar)...");
					double p = fileBase + fileSpan * renderEnd;
					double p2 = fileBase + fileSpan * num3;
					string text7 = RunFfmpeg(text2, args2, title + ": interpolando", num8, p, p2);
					if (cancel)
					{
						return;
					}
					if (text7 != null)
					{
						throw new Exception("ffmpeg (interpolación): " + text7);
					}
					text4 = text6;
					num6 = num2;
					num7 = Directory.GetFiles(tmp, "i_*.png").Length;
					Log(title + ": " + num7 + " fotogramas a " + Inv(num2) + " fps");
				}
				else if (num2 > num * 1.05)
				{
					Log(title + ": aviso: sin interpolar se mantiene a " + Inv(num) + " fps (el SWF es de " + Inv(num) + " fps).");
				}
				string text8 = MatteBg(o, width, height, num6);
				string text9 = "-y -hide_banner -loglevel error -nostats -progress pipe:1 -framerate " + Inv(num6) + " -i \"" + text4 + "\" -f lavfi -i \"" + text8 + "\" ";
				int num9 = (o.Gif ? ((!o.LimitGif) ? 1 : o.Targets.Count) : 0);
				int num10 = (o.Apng ? ((!o.LimitPng) ? 1 : o.Targets.Count) : 0);
				int num11 = (o.Webp ? ((!o.LimitWebp) ? 1 : o.Targets.Count) : 0);
				int num12 = num9 + num10 + num11;
				int num13 = 0;
				if (o.Gif && o.LimitGif)
				{
					Dictionary<int, double> cache = new Dictionary<int, double>();
					foreach (double target2 in o.Targets)
					{
						double target = target2;
						if (cancel)
						{
							return;
						}
						double s = fileBase + fileSpan * (num3 + (1.0 - num3) * (double)num13 / (double)num12);
						double s2 = fileBase + fileSpan * (num3 + (1.0 - num3) * (double)(num13 + 1) / (double)num12);
						double fps = Math.Min(Math.Min(num6, GifCap(o)), num2);
						EncodeGifTarget(text2, text4, num7, num6, width, height, o, target, cache, fps, text3, fileNameWithoutExtension, title, s, s2);
						if (cancel)
						{
							return;
						}
						num13++;
					}
				}
				if (o.Gif && !o.LimitGif)
				{
					double num14 = Math.Min(Math.Min(num6, GifCap(o)), num2);
					string text10 = ((num14 < num6 - 0.01) ? (",fps=" + Inv(num14)) : "");
					int frames2 = (int)Math.Ceiling((double)num7 * num14 / num6);
					string text11 = "[1:v][0:v]overlay=shortest=1:format=auto,format=rgb24" + text10 + ",split[a][b];[a]" + GifPaletteFilter(o);
					string text12 = Path.Combine(text3, fileNameWithoutExtension + ".gif");
					double s = fileBase + fileSpan * (num3 + (1.0 - num3) * (double)num13 / (double)num12);
					double s2 = fileBase + fileSpan * (num3 + (1.0 - num3) * (double)(num13 + 1) / (double)num12);
					Log(title + ": generando GIF (" + GifMethodName(o) + ", " + Inv(num14) + " fps)...");
					if (o.Gif60 && Math.Min(num6, num2) > 50.0)
					{
						Log("   aviso: GIF a " + Inv(Math.Min(num6, num2)) + " fps usa retardos de 1-2 cs; los navegadores reproducen los de 1 cs a 10 fps.");
					}
					if (!o.Gif60 && Math.Min(num6, num2) > 50.0)
					{
						Log("   (el GIF se limita a " + Inv(50.0) + " fps: los navegadores no reproducen bien más; el PNG animado sí va a " + Inv(num6) + ")");
					}
					string text13 = EncodeGifFile(text2, text4, num6, width, height, o, MakePlan(1.0, num14, num7, num6, width, height), text12, title + ": GIF", frames2, s, s2);
					if (cancel)
					{
						return;
					}
					if (text13 != null)
					{
						throw new Exception("ffmpeg (GIF): " + text13);
					}
					Log($"   -> {text12}  ({(double)new FileInfo(text12).Length / 1048576.0:N1} MB)");
					num13++;
				}
				if (o.Apng && o.LimitPng)
				{
					Dictionary<int, double[]> cache2 = new Dictionary<int, double[]>();
					foreach (double target3 in o.Targets)
					{
						double target = target3;
						if (cancel)
						{
							return;
						}
						double s = fileBase + fileSpan * (num3 + (1.0 - num3) * (double)num13 / (double)num12);
						double s2 = fileBase + fileSpan * (num3 + (1.0 - num3) * (double)(num13 + 1) / (double)num12);
						EncodePngTarget(text2, text4, num7, num6, width, height, o, target, cache2, Math.Min(num6, num2), text3, fileNameWithoutExtension, title, s, s2);
						if (cancel)
						{
							return;
						}
						num13++;
					}
				}
				if (o.Apng && !o.LimitPng)
				{
					string text14 = Path.Combine(text3, fileNameWithoutExtension + ".png");
					double num15 = Math.Min(num6, num2);
					string text15 = ((num15 < num6 - 0.01) ? (",fps=" + Inv(num15)) : "");
					int num16 = (int)Math.Ceiling((double)num7 * num15 / num6);
					double s = fileBase + fileSpan * (num3 + (1.0 - num3) * (double)num13 / (double)num12);
					double s2 = fileBase + fileSpan * (num3 + (1.0 - num3) * (double)(num13 + 1) / (double)num12);
					Log(title + ": generando PNG animado (sin pérdida, " + Inv(num6) + " fps)...");
					string text13 = RunFfmpeg(text2, text9 + "-filter_complex \"[1:v][0:v]overlay=shortest=1:format=auto,format=rgb24" + text15 + "\" -plays " + o.Loops + " -f apng -pred mixed -frames:v " + num16 + " \"" + text14 + "\"", title + ": PNG animado", num16, s, s2);
					if (cancel)
					{
						return;
					}
					if (text13 != null)
					{
						throw new Exception("ffmpeg (PNG animado): " + text13);
					}
					Log($"   -> {text14}  ({(double)new FileInfo(text14).Length / 1048576.0:N1} MB)");
				}
				if (o.Webp)
				{
					double fps2 = Math.Min(num6, num2);
					List<double> list = new List<double>();
					if (o.LimitWebp)
					{
						list.AddRange(o.Targets);
					}
					else
					{
						list.Add(0.0);
					}
					foreach (double item in list)
					{
						double target = item;
						if (cancel)
						{
							return;
						}
						double s = fileBase + fileSpan * (num3 + (1.0 - num3) * (double)num13 / (double)num12);
						double s2 = fileBase + fileSpan * (num3 + (1.0 - num3) * (double)(num13 + 1) / (double)num12);
						EncodeWebp(text2, text4, num7, num6, width, height, o, target, fps2, text3, fileNameWithoutExtension, title, s, s2);
						num13++;
					}
				}
				Status(title + ": completado", fileBase + fileSpan);
			}
			finally
			{
				try
				{
					Directory.Delete(tmp, recursive: true);
				}
				catch
				{
				}
			}
		}

		private long WebpOnce(string ffmpeg, string pattern, int nSeq, double rate, int w, int h, Options o, double fps, double scale, int q, string outPath, string label, double s0, double s1)
		{
			int num = (int)Math.Ceiling((double)nSeq * fps / rate);
			string text = "[1:v][0:v]overlay=shortest=1:format=auto,format=rgb24";
			if (fps < rate - 0.01)
			{
				text = text + ",fps=" + Inv(fps);
			}
			if (scale < 0.9999)
			{
				object obj = text;
				text = string.Concat(obj, ",scale=", Math.Max(2, (int)Math.Round((double)w * scale)) & -2, ":", Math.Max(2, (int)Math.Round((double)h * scale)) & -2, ":flags=lanczos");
			}
			string text2 = RunFfmpeg(ffmpeg, GifInputs(pattern, rate, w, h, o, "-progress pipe:1 ") + "-filter_complex \"" + text + "\" -c:v libwebp -lossless 0 -q:v " + q + " -compression_level 6 -preset picture -loop " + o.Loops + " -frames:v " + num + " \"" + outPath + "\"", label, num, s0, s1);
			if (cancel)
			{
				return 0L;
			}
			if (text2 != null)
			{
				throw new Exception("ffmpeg (WebP): " + text2);
			}
			return new FileInfo(outPath).Length;
		}

		private void EncodeWebp(string ffmpeg, string pattern, int nSeq, double rate, int w, int h, Options o, double target, double fps, string outDir, string name, string title, double s0, double s1)
		{
			string text = Path.Combine(outDir, name + ((target > 0.0) ? ("_" + Inv(target / 1048576.0) + "MB") : "") + ".webp");
			string text2 = text + ".tmp.webp";
			string text3 = title + ": WebP";
			try
			{
				if (target <= 0.0)
				{
					Log(title + ": generando WebP animado (color completo, " + Inv(fps) + " fps, calidad 85)...");
					long num = WebpOnce(ffmpeg, pattern, nSeq, rate, w, h, o, fps, 1.0, 85, text, text3, s0, s1);
					if (!cancel)
					{
						Log($"   -> {text}  ({FmtSize(num)})");
					}
					return;
				}
				Log($"{title}: WebP ≤ {FmtSize(target)} a {Inv(fps)} fps: busco la mayor calidad a máxima resolución...");
				double num2 = 1.0;
				bool flag = false;
				string text4 = text + ".best.webp";
				long num3 = 0L;
				int num4 = 0;
				double num5 = 1.0;
				for (int i = 0; i < 6; i++)
				{
					if (flag)
					{
						break;
					}
					if (cancel)
					{
						break;
					}
					int num6 = 25;
					int num7 = 95;
					int num8 = -1;
					while (num6 <= num7 && !cancel)
					{
						int num9 = (num6 + num7) / 2;
						long num = WebpOnce(ffmpeg, pattern, nSeq, rate, w, h, o, fps, num2, num9, text2, text3 + " q" + num9, s0, s1);
						if (cancel)
						{
							return;
						}
						Log($"   {(int)Math.Round(num2 * 100.0)}% resolución, calidad {num9}: {FmtSize(num)}");
						if ((double)num <= target)
						{
							num8 = num9;
							num3 = num;
							num4 = num9;
							num5 = num2;
							File.Copy(text2, text4, overwrite: true);
							if ((double)num >= target * 0.93)
							{
								break;
							}
							num6 = num9 + 1;
						}
						else
						{
							num7 = num9 - 1;
						}
					}
					if (num8 < 55 && (num8 < 0 || i < 3))
					{
						num2 = ((num8 < 0 || num2 != num5 || i != 0 || num8 >= 55) ? (num2 * 0.85) : (num2 * 0.85));
					}
					else
					{
						flag = true;
					}
				}
				if (!cancel)
				{
					if (num3 == 0 || !File.Exists(text4))
					{
						Log("   aviso: no se logró bajar del límite con WebP.");
						return;
					}
					File.Copy(text4, text, overwrite: true);
					Log($"   -> {text}  ({FmtSize(num3)}, {(int)Math.Round(num5 * 100.0)}% resolución, calidad {num4})");
				}
			}
			finally
			{
				try
				{
					File.Delete(text2);
				}
				catch
				{
				}
				try
				{
					File.Delete(text + ".best.webp");
				}
				catch
				{
				}
			}
		}

		private List<double> LimitTargets()
		{
			List<double> list = new List<double>();
			if (chkLimit == null || !chkLimit.Checked)
			{
				return list;
			}
			if (chk5.Checked)
			{
				list.Add(5242880.0);
			}
			if (chk10.Checked)
			{
				list.Add(10485760.0);
			}
			if (chk15.Checked)
			{
				list.Add(15728640.0);
			}
			if (chkCustom.Checked)
			{
				list.Add((double)numCustom.Value * 1048576.0);
			}
			return list;
		}

		private static GifPlan MakePlan(double scale, double fps, int nSrc, double srcFps, int w, int h)
		{
			GifPlan gifPlan = new GifPlan();
			gifPlan.Scale = scale;
			gifPlan.Fps = fps;
			gifPlan.OutW = Math.Max(2, (int)Math.Round((double)w * scale));
			gifPlan.OutH = Math.Max(2, (int)Math.Round((double)h * scale));
			gifPlan.Frames = (int)Math.Ceiling((double)nSrc * fps / srcFps);
			return gifPlan;
		}

		private static string DitherOpt(Options o)
		{
			return (o.Dither == "bayer") ? "dither=bayer:bayer_scale=3" : ("dither=" + o.Dither);
		}

		private static string GifPre(Options o, GifPlan p, double srcFps)
		{
			string text = "[1:v][0:v]overlay=shortest=1:format=auto,format=rgb24";
			if (p.Fps < srcFps - 0.01)
			{
				text = text + ",fps=" + Inv(p.Fps);
			}
			if (p.Scale < 0.9999)
			{
				object obj = text;
				text = string.Concat(obj, ",scale=", p.OutW, ":", p.OutH, ":flags=lanczos");
			}
			return text;
		}

		private string EncodeGifFile(string ffmpeg, string pattern, double rate, int w, int h, Options o, GifPlan plan, string outPath, string label, int frames, double s0, double s1)
		{
			if (o.Lossless)
			{
				return LosslessEncode(ffmpeg, pattern, rate, w, h, o, plan, outPath, label, frames, s0, s1);
			}
			if (UseGifski(o))
			{
				return GifskiEncode(ffmpeg, pattern, rate, w, h, o, plan, outPath, label, frames, s0, s1);
			}
			string text = null;
			try
			{
				string text2 = "";
				string text3;
				if (!o.LocalPalette)
				{
					text = Path.Combine(Path.GetTempPath(), "s2g_pal_" + Guid.NewGuid().ToString("N") + ".png");
					StringBuilder stringBuilder = new StringBuilder();
					int num = Run(ffmpeg, GifInputs(pattern, rate, w, h, o, "") + "-filter_complex \"" + GifPre(o, plan, rate) + ",palettegen=max_colors=" + o.Colors + ":stats_mode=full:reserve_transparent=0\" -frames:v 1 \"" + text + "\"", null, null, stringBuilder);
					if (cancel)
					{
						return null;
					}
					if (num != 0 || !File.Exists(text))
					{
						return "paleta: " + stringBuilder.ToString().Trim();
					}
					text3 = GifPre(o, plan, rate) + "[x];[x][2:v]paletteuse=" + DitherOpt(o);
					text2 = "-i \"" + text + "\" ";
				}
				else
				{
					text3 = GifFilter(o, plan, rate);
				}
				return RunFfmpeg(ffmpeg, GifInputs(pattern, rate, w, h, o, "-progress pipe:1 ") + text2 + "-filter_complex \"" + text3 + "\" -loop " + o.Loops + " -frames:v " + frames + " \"" + outPath + "\"", label, frames, s0, s1);
			}
			finally
			{
				if (text != null)
				{
					try
					{
						File.Delete(text);
					}
					catch
					{
					}
				}
			}
		}

		private static string GifMethodName(Options o)
		{
			if (o.Lossless) return "sin pérdida";
			if (UseGifski(o)) return "gifski";
			return (o.LocalPalette ? "paleta por fotograma" : "paleta global") + ", " + o.Colors + " colores";
		}

		/// <summary>
		/// GIF sin pérdida: ffmpeg prepara los fotogramas finales (fondo mate, fps y tamaño) en PNG
		/// y LosslessGif los escribe con paletas locales y subfotogramas (ver LosslessGif.cs).
		/// </summary>
		private string LosslessEncode(string ffmpeg, string pattern, double rate, int w, int h, Options o, GifPlan plan, string outPath, string label, int frames, double s0, double s1)
		{
			string dir = Path.Combine(Path.GetTempPath(), "s2g_ll_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dir);
			try
			{
				string extra = label != null ? "-progress pipe:1 " : "";
				double mid = s0 + (s1 - s0) * 0.3;
				string err = RunFfmpeg(ffmpeg, GifInputs(pattern, rate, w, h, o, extra) + "-filter_complex \"" + GifPre(o, plan, rate) + "\" -frames:v " + frames + " \"" + Path.Combine(dir, "%05d.png") + "\"", label != null ? label + " (preparando)" : "", frames, s0, mid);
				if (cancel)
				{
					return null;
				}
				if (err != null)
				{
					return "ffmpeg: " + err;
				}
				string[] pngs = Directory.GetFiles(dir, "*.png");
				Array.Sort(pngs, StringComparer.OrdinalIgnoreCase);
				if (pngs.Length == 0)
				{
					return "no se generaron fotogramas";
				}
				int minDelay = o.Gif60 ? 1 : 2;
				LosslessGif enc = null;
				using (FileStream fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
				{
					for (int i = 0; i < pngs.Length; i++)
					{
						if (cancel)
						{
							return null;
						}
						int fw, fh;
						int[] px = LoadRgb(pngs[i], out fw, out fh);
						if (enc == null)
						{
							enc = new LosslessGif(fs, fw, fh, o.Loops, minDelay);
						}
						int delay = (int)Math.Round((i + 1) * 100.0 / plan.Fps) - (int)Math.Round(i * 100.0 / plan.Fps);
						enc.AddFrame(px, delay);
						if (label != null)
						{
							Status(label + " (sin pérdida) " + (i + 1) + "/" + pngs.Length, mid + (s1 - mid) * (i + 1) / pngs.Length);
						}
					}
					enc.Finish();
				}
				if (label != null)
				{
					if (enc.ExactFrames == enc.TotalFrames)
					{
						Log("   sin pérdida: los " + enc.TotalFrames + " fotogramas son idénticos al original.");
					}
					else
					{
						Log("   sin pérdida: " + enc.ExactFrames + " de " + enc.TotalFrames + " fotogramas idénticos al original. El resto tiene degradados con más colores de los que caben en el tiempo de cada fotograma: quedan muy cerca (sin grano) y se afinan en los siguientes.");
						if (plan.Fps > 26.0)
						{
							Log("   consejo: con menos FPS (p. ej. 0 = los del SWF, sin interpolar) cada fotograma tiene más tiempo para quedar exacto.");
						}
					}
				}
				return null;
			}
			finally
			{
				try
				{
					Directory.Delete(dir, recursive: true);
				}
				catch
				{
				}
			}
		}

		private static int[] LoadRgb(string file, out int w, out int h)
		{
			using (Bitmap bmp = new Bitmap(file))
			{
				w = bmp.Width;
				h = bmp.Height;
				System.Drawing.Imaging.BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
				int[] px = new int[w * h];
				try
				{
					for (int y = 0; y < h; y++)
					{
						System.Runtime.InteropServices.Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), px, y * w, w);
					}
				}
				finally
				{
					bmp.UnlockBits(data);
				}
				for (int i = 0; i < px.Length; i++)
				{
					px[i] &= 0xFFFFFF;
				}
				return px;
			}
		}

		private static string GifskiExe()
		{
			return Path.Combine(Tools(), "gifski.exe");
		}

		private static bool UseGifski(Options o)
		{
			return o.Gifski && File.Exists(GifskiExe());
		}

		private string GifskiEncode(string ffmpeg, string pattern, double rate, int w, int h, Options o, GifPlan plan, string outPath, string label, int frames, double s0, double s1)
		{
			string text = Path.Combine(Path.GetTempPath(), "s2g_gs_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(text);
			try
			{
				GifPlan p = MakePlan(1.0, plan.Fps, frames, plan.Fps, w, h);
				string extra = ((label != null) ? "-progress pipe:1 " : "");
				string text2 = RunFfmpeg(ffmpeg, GifInputs(pattern, rate, w, h, o, extra) + "-filter_complex \"" + GifPre(o, p, rate) + "\" -frames:v " + frames + " \"" + Path.Combine(text, "%05d.png") + "\"", (label != null) ? (label + " (preparando)") : "", frames, s0, s0 + (s1 - s0) * 0.4);
				if (cancel)
				{
					return null;
				}
				if (text2 != null)
				{
					return "ffmpeg: " + text2;
				}
				if (label != null)
				{
					Status(label + " (gifski)...", s0 + (s1 - s0) * 0.4);
				}
				StringBuilder stringBuilder = new StringBuilder();
				int num = Run(GifskiExe(), "--quiet --fps " + Inv(plan.Fps) + " --width " + plan.OutW + " --quality 90 --repeat " + o.Loops + " -o \"" + outPath + "\" \"" + Path.Combine(text, "*.png") + "\"", null, null, stringBuilder);
				if (cancel)
				{
					return null;
				}
				if (num != 0 || !File.Exists(outPath))
				{
					return "gifski: " + stringBuilder.ToString().Trim();
				}
				return null;
			}
			finally
			{
				try
				{
					Directory.Delete(text, recursive: true);
				}
				catch
				{
				}
			}
		}

		private static string GifFilter(Options o, GifPlan p, double srcFps)
		{
			string text = "[1:v][0:v]overlay=shortest=1:format=auto,format=rgb24";
			if (p.Fps < srcFps - 0.01)
			{
				text = text + ",fps=" + Inv(p.Fps);
			}
			if (p.Scale < 0.9999)
			{
				object obj = text;
				text = string.Concat(obj, ",scale=", p.OutW, ":", p.OutH, ":flags=lanczos");
			}
			return text + ",split[a][b];[a]" + GifPaletteFilter(o);
		}

		private string GifInputs(string pattern, double srcFps, int w, int h, Options o, string extra)
		{
			return "-y -hide_banner -loglevel error -nostats " + extra + "-framerate " + Inv(srcFps) + " -i \"" + pattern + "\" -f lavfi -i \"" + MatteBg(o, w, h, srcFps) + "\" ";
		}

		private double SampleGifBytes(string ffmpeg, string pattern, int sampleN, double srcFps, int w, int h, Options o, double scale)
		{
			string text = Path.Combine(Path.GetTempPath(), "s2g_" + Guid.NewGuid().ToString("N") + ".gif");
			try
			{
				GifPlan gifPlan = MakePlan(scale, srcFps, sampleN, srcFps, w, h);
				if (o.Lossless)
				{
					string text2 = LosslessEncode(ffmpeg, pattern, srcFps, w, h, o, gifPlan, text, null, sampleN, 0.0, 0.0);
					if (text2 != null || !File.Exists(text))
					{
						throw new Exception("sin pérdida (muestra): " + text2);
					}
					return (double)new FileInfo(text).Length / (double)sampleN;
				}
				if (UseGifski(o))
				{
					string text2 = GifskiEncode(ffmpeg, pattern, srcFps, w, h, o, gifPlan, text, null, sampleN, 0.0, 0.0);
					if (text2 != null || !File.Exists(text))
					{
						throw new Exception("gifski (muestra): " + text2);
					}
					return (double)new FileInfo(text).Length / (double)sampleN;
				}
				StringBuilder stringBuilder = new StringBuilder();
				if (Run(ffmpeg, GifInputs(pattern, srcFps, w, h, o, "") + "-filter_complex \"" + GifFilter(o, gifPlan, srcFps) + "\" -loop 0 -frames:v " + sampleN + " \"" + text + "\"", null, null, stringBuilder) != 0 || !File.Exists(text))
				{
					throw new Exception("ffmpeg (muestra): " + stringBuilder.ToString().Trim());
				}
				return (double)new FileInfo(text).Length / (double)sampleN;
			}
			finally
			{
				try
				{
					File.Delete(text);
				}
				catch
				{
				}
			}
		}

		private GifPlan FitGif(string ffmpeg, string pattern, int sampleN, int nSeq, double rate, int w, int h, Options o, double target, double fps, Dictionary<int, double> cache)
		{
			if (cache == null)
			{
				cache = new Dictionary<int, double>();
			}
			Func<double, double> func = delegate(double sc)
			{
				int num5 = (int)Math.Round(sc * 1000.0);
				if (!cache.ContainsKey(num5))
				{
					cache[num5] = SampleGifBytes(ffmpeg, pattern, sampleN, rate, w, h, o, (double)num5 / 1000.0);
				}
				return cache[num5];
			};
			int num = (int)Math.Ceiling((double)nSeq * fps / rate);
			double num2 = target * 0.96;
			double num3;
			if (func(1.0) * (double)num <= num2)
			{
				num3 = 1.0;
			}
			else
			{
				num3 = Math.Round(Math.Max(0.08, Math.Min(1.0, Math.Pow(num2 / (func(1.0) * (double)num), 0.5263157894736842))), 3);
				for (int i = 0; i < 4; i++)
				{
					double num4 = func(num3) * (double)num;
					if (num4 <= target && num4 >= target * 0.88)
					{
						break;
					}
					num3 = Math.Round(Math.Max(0.08, Math.Min(1.0, num3 * Math.Pow(num2 / num4, 0.5263157894736842))), 3);
				}
			}
			GifPlan gifPlan = MakePlan(num3, fps, nSeq, rate, w, h);
			gifPlan.Est = func(num3) * (double)num;
			return gifPlan;
		}

		private void EncodeGifTarget(string ffmpeg, string pattern, int nSeq, double rate, int w, int h, Options o, double target, Dictionary<int, double> cache, double fps, string outDir, string name, string title, double s0, double s1)
		{
			Log($"{title}: ajustando la resolución para ≤ {FmtSize(target)} (a {Inv(fps)} fps)...");
			Status(title + ": analizando tamaño del GIF...", s0);
			GifPlan gifPlan = FitGif(ffmpeg, pattern, Math.Min(6, nSeq), nSeq, rate, w, h, o, target, fps, cache);
			if (cancel)
			{
				return;
			}
			string text = Path.Combine(outDir, name + "_" + Inv(target / 1048576.0) + "MB.gif");
			string text2 = null;
			for (int i = 0; i < 3; i++)
			{
				if (cancel)
				{
					break;
				}
				if (gifPlan.Scale < 0.25)
				{
					Log("   aviso: a esos FPS el GIF queda con una resolución muy baja; considera bajar los FPS o subir el límite.");
				}
				Log($"{title}: GIF {gifPlan.OutW}×{gifPlan.OutH} a {Inv(gifPlan.Fps)} fps ({gifPlan.Frames} fotogramas)...");
				string text3 = EncodeGifFile(ffmpeg, pattern, rate, w, h, o, gifPlan, text, title + ": GIF", gifPlan.Frames, s0, s1);
				if (cancel)
				{
					return;
				}
				if (text3 != null)
				{
					throw new Exception("ffmpeg (GIF): " + text3);
				}
				long length = new FileInfo(text).Length;
				Log($"   -> {text}  ({FmtSize(length)})");
				bool flag = (double)length > target;
				bool flag2 = (double)length < target * 0.88 && gifPlan.Scale < 0.999;
				if ((!flag && !flag2) || i == 2)
				{
					if (!flag)
					{
						break;
					}
					Log("   aviso: no se logró bajar del límite.");
					if (text2 != null)
					{
						try
						{
							File.Copy(text2, text, overwrite: true);
							Log("   se conserva el intento anterior (dentro del límite).");
						}
						catch
						{
						}
					}
					break;
				}
				if (!flag)
				{
					try
					{
						File.Copy(text, text2 = text + ".ok", overwrite: true);
					}
					catch
					{
					}
				}
				double value = Math.Min(1.0, Math.Max(0.06, gifPlan.Scale * Math.Pow(target * 0.95 / (double)length, 0.5882352941176471)));
				gifPlan = MakePlan(Math.Round(value, 3), gifPlan.Fps, nSeq, rate, w, h);
				Log(flag ? "   se pasa del límite: reajustando la resolución..." : "   sobra margen: subiendo la resolución...");
			}
			if (text2 == null)
			{
				return;
			}
			try
			{
				File.Delete(text2);
			}
			catch
			{
			}
		}

		private static PngPlan MakePngPlan(double scale, double fps, int nSeq, double rate, int w, int h, bool pal)
		{
			PngPlan pngPlan = new PngPlan();
			pngPlan.Scale = scale;
			pngPlan.Fps = fps;
			pngPlan.Pal = pal;
			pngPlan.OutW = Math.Max(2, (int)Math.Round((double)w * scale));
			pngPlan.OutH = Math.Max(2, (int)Math.Round((double)h * scale));
			pngPlan.Frames = (int)Math.Ceiling((double)nSeq * fps / rate);
			return pngPlan;
		}

		private static string PngFilter(Options o, PngPlan p, double rate)
		{
			string text = "[1:v][0:v]overlay=shortest=1:format=auto,format=rgb24";
			if (p.Fps < rate - 0.01)
			{
				text = text + ",fps=" + Inv(p.Fps);
			}
			if (p.Scale < 0.9999)
			{
				object obj = text;
				text = string.Concat(obj, ",scale=", p.OutW, ":", p.OutH, ":flags=lanczos");
			}
			if (p.Pal)
			{
				string text2 = DitherOpt(o);
				text = text + ",split[a][b];[a]palettegen=max_colors=256:stats_mode=full:reserve_transparent=0[pp];[b][pp]paletteuse=" + text2;
			}
			return text;
		}

		private double SamplePngBytes(string ffmpeg, string pattern, int k, double rate, int w, int h, Options o, double scale, bool pal)
		{
			string text = Path.Combine(Path.GetTempPath(), "s2p_" + Guid.NewGuid().ToString("N") + ".png");
			try
			{
				PngPlan p = MakePngPlan(scale, rate, k, rate, w, h, pal);
				StringBuilder stringBuilder = new StringBuilder();
				if (Run(ffmpeg, GifInputs(pattern, rate, w, h, o, "") + "-filter_complex \"" + PngFilter(o, p, rate) + "\" -plays 0 -f apng -pred mixed -frames:v " + k + " \"" + text + "\"", null, null, stringBuilder) != 0 || !File.Exists(text))
				{
					throw new Exception("ffmpeg (muestra PNG): " + stringBuilder.ToString().Trim());
				}
				return new FileInfo(text).Length;
			}
			finally
			{
				try
				{
					File.Delete(text);
				}
				catch
				{
				}
			}
		}

		private PngPlan FitPng(string ffmpeg, string pattern, int sampleN, int nSeq, double rate, int w, int h, Options o, double target, double fps, Dictionary<int, double[]> cache)
		{
			if (cache == null)
			{
				cache = new Dictionary<int, double[]>();
			}
			int j = (int)Math.Ceiling((double)nSeq * fps / rate);
			int i = Math.Max(1, sampleN);
			Func<bool, double, double> est = delegate(bool pal, double sc)
			{
				int num7 = (pal ? 1000000 : 0) + (int)Math.Round(sc * 1000.0);
				if (!cache.ContainsKey(num7))
				{
					double num8 = SamplePngBytes(ffmpeg, pattern, 1, rate, w, h, o, (double)(num7 % 1000000) / 1000.0, pal);
					double num9 = ((i > 1) ? SamplePngBytes(ffmpeg, pattern, i, rate, w, h, o, (double)(num7 % 1000000) / 1000.0, pal) : num8);
					cache[num7] = new double[2]
					{
						num8,
						(i > 1) ? Math.Max(0.0, (num9 - num8) / (double)(i - 1)) : num8
					};
				}
				double[] array = cache[num7];
				return array[0] + array[1] * (double)(j - 1);
			};
			Func<bool, double> func = delegate(bool pal)
			{
				double num4 = target * 0.96;
				if (est(pal, 1.0) <= num4)
				{
					return 1.0;
				}
				double num5 = Math.Round(Math.Max(0.06, Math.Min(1.0, Math.Pow(num4 / est(pal, 1.0), 2.0 / 3.0))), 3);
				for (int k = 0; k < 4; k++)
				{
					double num6 = est(pal, num5);
					if (num6 <= target && num6 >= target * 0.88)
					{
						break;
					}
					num5 = Math.Round(Math.Max(0.06, Math.Min(1.0, num5 * Math.Pow(num4 / num6, 2.0 / 3.0))), 3);
				}
				return num5;
			};
			double num = func(arg: false);
			bool flag = false;
			double num2 = num;
			if (num < 0.7)
			{
				double num3 = func(arg: true);
				if (num3 >= num * 1.2)
				{
					flag = true;
					num2 = num3;
				}
			}
			PngPlan pngPlan = MakePngPlan(num2, fps, nSeq, rate, w, h, flag);
			pngPlan.Est = est(flag, num2);
			return pngPlan;
		}

		private void EncodePngTarget(string ffmpeg, string pattern, int nSeq, double rate, int w, int h, Options o, double target, Dictionary<int, double[]> cache, double fps, string outDir, string name, string title, double s0, double s1)
		{
			Log($"{title}: ajustando el PNG animado para ≤ {FmtSize(target)} (a {Inv(fps)} fps)...");
			Status(title + ": analizando tamaño del PNG...", s0);
			PngPlan pngPlan = FitPng(ffmpeg, pattern, Math.Min(6, nSeq), nSeq, rate, w, h, o, target, fps, cache);
			if (cancel)
			{
				return;
			}
			string text = Path.Combine(outDir, name + "_" + Inv(target / 1048576.0) + "MB.png");
			string text2 = text + ".tmp";
			bool flag = false;
			for (int i = 0; i < 4; i++)
			{
				if (cancel)
				{
					break;
				}
				if (pngPlan.Scale < 0.25)
				{
					Log("   aviso: a esos FPS el PNG queda con una resolución muy baja; considera subir el límite.");
				}
				Log(string.Format("{0}: PNG animado {1}×{2} a {3} fps ({4} fotogramas, {5})...", title, pngPlan.OutW, pngPlan.OutH, Inv(pngPlan.Fps), pngPlan.Frames, pngPlan.Pal ? "256 colores con difusión" : "sin pérdida"));
				string text3 = (flag ? text2 : text);
				string text4 = RunFfmpeg(ffmpeg, GifInputs(pattern, rate, w, h, o, "-progress pipe:1 ") + "-filter_complex \"" + PngFilter(o, pngPlan, rate) + "\" -plays " + o.Loops + " -f apng -pred mixed -frames:v " + pngPlan.Frames + " \"" + text3 + "\"", title + ": PNG", pngPlan.Frames, s0, s1);
				if (cancel)
				{
					break;
				}
				if (text4 != null)
				{
					throw new Exception("ffmpeg (PNG animado): " + text4);
				}
				long length = new FileInfo(text3).Length;
				if (flag)
				{
					if ((double)length <= target)
					{
						File.Delete(text);
						File.Move(text2, text);
						Log($"   -> {text}  ({FmtSize(length)}) [ajustado]");
					}
					else
					{
						File.Delete(text2);
						Log("   se mantiene la versión anterior (la más grande no cabía).");
					}
					break;
				}
				Log($"   -> {text}  ({FmtSize(length)})");
				if ((double)length > target)
				{
					if (i >= 2)
					{
						Log("   aviso: no se logró bajar del límite.");
						break;
					}
					double value = Math.Max(0.05, pngPlan.Scale * Math.Pow(target * 0.97 / (double)length, 2.0 / 3.0));
					pngPlan = MakePngPlan(Math.Round(value, 3), pngPlan.Fps, nSeq, rate, w, h, pngPlan.Pal);
					Log("   se pasa del límite: reajustando la resolución...");
					continue;
				}
				if ((double)length < target * 0.75 && pngPlan.Scale < 0.999)
				{
					double value = Math.Min(1.0, pngPlan.Scale * Math.Pow(target * 0.97 / (double)length, 2.0 / 3.0));
					if (value > pngPlan.Scale * 1.03)
					{
						pngPlan = MakePngPlan(Math.Round(value, 3), pngPlan.Fps, nSeq, rate, w, h, pngPlan.Pal);
						flag = true;
						Log("   sobra margen: probando una resolución mayor...");
						continue;
					}
					break;
				}
				break;
			}
		}

		private Options CurrentOptions()
		{
			Options options = new Options();
			options.Colors = (int)numColors.Value;
			options.LocalPalette = rbLocal.Checked;
			options.Gifski = rbGifski.Checked;
			options.Lossless = rbLossless.Checked;
			options.Dither = Dithers[cmbDither.SelectedIndex][1];
			options.Matte = matte;
			options.Scale = (double)numScale.Value / 100.0;
			options.Width = (int)numW.Value;
			options.Height = (int)numH.Value;
			options.Gif = rbBoth.Checked || rbGif.Checked;
			options.Apng = rbBoth.Checked || rbApng.Checked;
			options.Frames = (int)numFrames.Value;
			options.Fps = (double)numFps.Value;
			options.Interpolate = chkInterp.Checked;
			options.Targets = LimitTargets();
			options.LimitGif = chkLimit.Checked && chkLimGif.Checked && options.Targets.Count > 0;
			options.LimitPng = chkLimit.Checked && chkLimPng.Checked && options.Targets.Count > 0;
			options.Gif60 = chkGif60.Checked;
			options.Loops = ((!chkForever.Checked) ? ((int)numLoops.Value) : 0);
			return options;
		}

		private string FirstFile()
		{
			if (lstFiles.Items.Count == 0)
			{
				return null;
			}
			if (lstFiles.SelectedItems.Count > 0)
			{
				return (string)lstFiles.SelectedItems[0];
			}
			return (string)lstFiles.Items[0];
		}

		private void UpdateSizeInfo()
		{
			if (lblSizeInfo == null)
			{
				return;
			}
			string text = FirstFile();
			SwfInfo swfInfo = ((text != null) ? ReadSwfInfo(text) : null);
			if (swfInfo == null || swfInfo.Width <= 0)
			{
				lblSizeInfo.Text = "Salida: = tamaño original";
				return;
			}
			int width = swfInfo.Width;
			int height = swfInfo.Height;
			int num = (int)numW.Value;
			int num2 = (int)numH.Value;
			if (num > 0 && num2 > 0)
			{
				width = num;
				height = num2;
			}
			else if (num > 0)
			{
				height = (int)Math.Round((double)swfInfo.Height * (double)num / (double)swfInfo.Width);
				width = num;
			}
			else if (num2 > 0)
			{
				width = (int)Math.Round((double)swfInfo.Width * (double)num2 / (double)swfInfo.Height);
				height = num2;
			}
			else
			{
				width = (int)Math.Round((double)swfInfo.Width * (double)numScale.Value / 100.0);
				height = (int)Math.Round((double)swfInfo.Height * (double)numScale.Value / 100.0);
			}
			lblSizeInfo.Text = $"Salida: {width} × {height} px (orig. {swfInfo.Width} × {swfInfo.Height})";
		}

		private void UpdatePreview()
		{
			if (prevBusy)
			{
				return;
			}
			string swf = FirstFile();
			if (swf == null)
			{
				lblPrevInfo.Text = "Añade un SWF para ver la vista previa.";
				return;
			}
			prevBusy = true;
			btnPrev.Enabled = false;
			lblPrevInfo.Text = "Renderizando vista previa...";
			Options o = CurrentOptions();
			SwfInfo si = ReadSwfInfo(swf);
			Thread thread = new Thread((ThreadStart)delegate
			{
				string text = Path.Combine(Path.GetTempPath(), "swf2gif_prev_" + Guid.NewGuid().ToString("N"));
				try
				{
					Directory.CreateDirectory(text);
					string exe = Path.Combine(Tools(), "exporter.exe");
					string text2 = FindFfmpeg();
					int num = ((o.Frames > 0) ? o.Frames : ((si != null) ? si.Frames : 6));
					int num2 = Math.Max(1, Math.Min(6, num));
					string text3 = Path.Combine(text, "s");
					int num3 = Run(exe, "\"" + swf + "\" \"" + text3 + "\" -f " + num2 + " -s --force-play" + ExporterSizeArgs(o), null, null);
					string[] array = (Directory.Exists(text3) ? Directory.GetFiles(text3, "*.png") : new string[0]);
					Array.Sort(array, StringComparer.OrdinalIgnoreCase);
					if (num3 != 0 || array.Length == 0)
					{
						throw new Exception("el exportador falló (código " + num3 + ")");
					}
					string text4 = array[0];
					string text5 = Path.Combine(text3, "%0" + Path.GetFileNameWithoutExtension(array[0]).Length + "d.png");
					Image val2 = Image.FromFile(text4);
					int w;
					int h;
					try
					{
						w = val2.Width;
						h = val2.Height;
					}
					finally
					{
						val2?.Dispose();
					}
					string text6 = Path.Combine(text, "q.png");
					string text7 = o.Lossless ? "[1:v][0:v]overlay=shortest=1:format=auto,format=rgb24" : "[1:v][0:v]overlay=shortest=1:format=auto,format=rgb24,split[a][b];[a]" + GifPaletteFilter(o).Replace(":new=1", "");
					StringBuilder stringBuilder = new StringBuilder();
					if (Run(text2, "-y -hide_banner -loglevel error -i \"" + text4 + "\" -f lavfi -i \"" + MatteBg(o, w, h, 1.0) + "\" -filter_complex \"" + text7 + "\" -frames:v 1 \"" + text6 + "\"", null, null, stringBuilder) != 0 || !File.Exists(text6))
					{
						throw new Exception("ffmpeg falló: " + stringBuilder.ToString().Trim());
					}
					double num4 = ((si != null && si.Fps > 0.0) ? si.Fps : 30.0);
					double num5 = ((o.Fps > 0.0) ? o.Fps : num4);
					bool flag = o.Interpolate && num5 > num4 * 1.05;
					double num6 = (flag ? num5 : num4);
					int num7 = (flag ? ((int)Math.Round((double)num * num5 / num4)) : num);
					double num8 = Math.Min(Math.Min(num6, GifCap(o)), num5);
					int num9 = (int)Math.Ceiling((double)num7 * num8 / num6);
					double num10 = -1.0;
					double num11 = -1.0;
					string text8 = "-y -hide_banner -loglevel error -framerate " + Inv(num4) + " -i \"" + text5 + "\" -f lavfi -i \"" + MatteBg(o, w, h, num4) + "\" ";
					string text9 = null;
					if (o.Gif && o.LimitGif)
					{
						Dictionary<int, double> cache = new Dictionary<int, double>();
						text9 = "";
						foreach (double target in o.Targets)
						{
							double num12 = target;
							GifPlan gifPlan = FitGif(text2, text5, array.Length, num7, num6, w, h, o, num12, num8, cache);
							if (gifPlan != null)
							{
								text9 += $"GIF {FmtSize(num12)}: ≈ {FmtSize(gifPlan.Est)}\r\n   {gifPlan.OutW}×{gifPlan.OutH} · {Inv(gifPlan.Fps)} fps\r\n";
							}
						}
						if (text9.Length == 0)
						{
							text9 = null;
						}
					}
					else if (o.Gif && o.Lossless)
					{
						try
						{
							num10 = SampleGifBytes(text2, text5, array.Length, num4, w, h, o, 1.0) * (double)num9;
						}
						catch
						{
						}
					}
					else if (o.Gif)
					{
						string text10 = Path.Combine(text, "s.gif");
						string text11 = "[1:v][0:v]overlay=shortest=1:format=auto,format=rgb24,split[a][b];[a]" + GifPaletteFilter(o);
						if (Run(text2, text8 + "-filter_complex \"" + text11 + "\" -loop 0 -frames:v " + array.Length + " \"" + text10 + "\"", null, null, stringBuilder) == 0 && File.Exists(text10))
						{
							num10 = (double)new FileInfo(text10).Length / (double)array.Length * (double)num9;
						}
					}
					string text12 = null;
					if (o.Apng && o.LimitPng)
					{
						Dictionary<int, double[]> cache2 = new Dictionary<int, double[]>();
						text12 = "";
						double fps = Math.Min(num6, num5);
						foreach (double target2 in o.Targets)
						{
							double num12 = target2;
							PngPlan pngPlan = FitPng(text2, text5, array.Length, num7, num6, w, h, o, num12, fps, cache2);
							if (pngPlan != null)
							{
								text12 += string.Format("PNG {0}: ≈ {1}\r\n   {2}×{3} · {4} fps · {5}\r\n", FmtSize(num12), FmtSize(pngPlan.Est), pngPlan.OutW, pngPlan.OutH, Inv(pngPlan.Fps), pngPlan.Pal ? "256 col." : "sin pérdida");
							}
						}
						if (text12.Length == 0)
						{
							text12 = null;
						}
					}
					else if (o.Apng)
					{
						string text13 = Path.Combine(text, "s.apng");
						if (Run(text2, text8 + "-filter_complex \"[1:v][0:v]overlay=shortest=1:format=auto,format=rgb24\" -plays 0 -f apng -pred mixed -frames:v " + array.Length + " \"" + text13 + "\"", null, null, stringBuilder) == 0 && File.Exists(text13))
						{
							num11 = (double)new FileInfo(text13).Length / (double)array.Length * (double)num7;
						}
					}
					string sizeTxt = "";
					if (text9 != null)
					{
						sizeTxt += text9;
					}
					else if (num10 > 0.0)
					{
						sizeTxt += $"GIF ≈ {FmtSize(num10)} ({num9} fotogr. a {Inv(num8)} fps)\r\n";
					}
					if (text12 != null)
					{
						sizeTxt += text12;
					}
					else if (num11 > 0.0)
					{
						sizeTxt += $"PNG animado ≈ {FmtSize(num11)} ({num7} fotogr. a {Inv(num6)} fps)\r\n";
					}
					byte[] buffer = File.ReadAllBytes(text6);
					Image img;
					using (MemoryStream memoryStream = new MemoryStream(buffer))
					{
						img = (Image)new Bitmap(Image.FromStream((Stream)memoryStream));
					}
					BeginInvoke((MethodInvoker)delegate
					{
						if (previewImage != null)
						{
							previewImage.Dispose();
						}
						previewImage = img;
						picPrev.Image = img;
						btnZoom.Enabled = true;
						lblPrevInfo.Text = string.Format("Tamaño: {0} × {1} px\r\n\r\nPeso estimado (±20 %):\r\n{2}\r\nClic en la imagen: ver al 100 %.", w, h, (sizeTxt.Length > 0) ? sizeTxt : "(no disponible)\r\n");
						lblSizeInfo.Text = $"Salida: {w} × {h} px (real)";
					});
				}
				catch (Exception ex2)
				{
					Exception ex = ex2;
					BeginInvoke((MethodInvoker)delegate
					{
						lblPrevInfo.Text = "No se pudo crear la vista previa: " + ex.Message;
					});
				}
				finally
				{
					try
					{
						Directory.Delete(text, recursive: true);
					}
					catch
					{
					}
					prevBusy = false;
					try
					{
						BeginInvoke((MethodInvoker)delegate
						{
							btnPrev.Enabled = true;
						});
					}
					catch
					{
					}
				}
			});
			thread.IsBackground = true;
			thread.Start();
		}

		private static string FmtSize(double bytes)
		{
			return (bytes >= 1048576.0) ? $"{bytes / 1048576.0:N1} MB" : $"{bytes / 1024.0:N0} KB";
		}

		private void ShowZoom()
		{
			if (previewImage == null)
			{
				return;
			}
			Image img = previewImage;
			Form f = new Form();
			f.StartPosition = (FormStartPosition)4;
			f.Size = new Size(Math.Min(img.Width + 40, Screen.PrimaryScreen.WorkingArea.Width - 60), Math.Min(img.Height + 60, Screen.PrimaryScreen.WorkingArea.Height - 60));
			f.Icon = FindForm() != null ? FindForm().Icon : null;
			f.KeyPreview = true;
			FocusPanel p = new FocusPanel();
			p.Dock = (DockStyle)5;
			p.AutoScroll = true;
			p.BackColor = Color.FromArgb(40, 40, 40);
			ZoomBox pb = new ZoomBox();
			pb.Image = img;
			pb.Location = new Point(0, 0);
			Action<double, Point> setZoom = delegate(double nz, Point pos)
			{
				nz = Math.Max(0.1, Math.Min(16.0, nz));
				double z = pb.Z;
				double num = (double)(pos.X - p.AutoScrollPosition.X) / z;
				double num2 = (double)(pos.Y - p.AutoScrollPosition.Y) / z;
				pb.Z = nz;
				pb.Size = new Size((int)Math.Round((double)img.Width * nz), (int)Math.Round((double)img.Height * nz));
				p.AutoScrollPosition = new Point((int)Math.Max(0.0, num * nz - (double)pos.X), (int)Math.Max(0.0, num2 * nz - (double)pos.Y));
				pb.Invalidate();
				f.Text = $"Vista previa - {nz * 100.0:0} % ({img.Width} × {img.Height})  ·  Ctrl + rueda: zoom  ·  Ctrl + 0: 100 %";
			};
			MouseEventHandler val = (MouseEventHandler)delegate(object sender, MouseEventArgs e)
			{
				if ((Control.ModifierKeys & Keys.Control) == Keys.Control)
				{
					HandledMouseEventArgs val2 = e as HandledMouseEventArgs;
					if (val2 != null)
					{
						val2.Handled = true;
					}
					setZoom(pb.Z * ((e.Delta > 0) ? 1.25 : 0.8), p.PointToClient(Control.MousePosition));
				}
			};
			p.MouseWheel += val;
			pb.MouseWheel += val;
			p.MouseEnter += delegate
			{
				p.Focus();
			};
			pb.MouseEnter += delegate
			{
				p.Focus();
			};
			f.KeyDown += (KeyEventHandler)delegate(object sender, KeyEventArgs e)
			{
				if (e.Control)
				{
					Point arg = new Point(p.ClientSize.Width / 2, p.ClientSize.Height / 2);
					if ((int)e.KeyCode == 48 || (int)e.KeyCode == 96)
					{
						setZoom(1.0, arg);
						e.Handled = true;
					}
					else if ((int)e.KeyCode == 187 || (int)e.KeyCode == 107)
					{
						setZoom(pb.Z * 1.25, arg);
						e.Handled = true;
					}
					else if ((int)e.KeyCode == 189 || (int)e.KeyCode == 109)
					{
						setZoom(pb.Z * 0.8, arg);
						e.Handled = true;
					}
				}
			};
			p.Controls.Add(pb);
			f.Controls.Add(p);
			setZoom(1.0, new Point(0, 0));
			f.Shown += delegate
			{
				p.Focus();
			};
			f.Show(FindForm());
		}

		private string RunFfmpeg(string exe, string args, string label, int totalFrames, double p0, double p1)
		{
			StringBuilder stringBuilder = new StringBuilder();
			int num = Run(exe, args, delegate(string line)
			{
				if (line.StartsWith("frame=") && int.TryParse(line.Substring(6).Trim(), out var result))
				{
					Status(label + " " + result + "/" + totalFrames, p0 + (p1 - p0) * Math.Min(1.0, (double)result / (double)totalFrames));
				}
			}, null, stringBuilder);
			if (num != 0 && !cancel)
			{
				return (stringBuilder.Length > 0) ? stringBuilder.ToString().Trim() : ("código " + num);
			}
			return null;
		}

		private int Run(string exe, string args, Action<string> onOut, Action tick)
		{
			return Run(exe, args, onOut, tick, null);
		}

		private int Run(string exe, string args, Action<string> onOut, Action tick, StringBuilder errSink)
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo(exe, args);
			processStartInfo.UseShellExecute = false;
			processStartInfo.CreateNoWindow = true;
			processStartInfo.RedirectStandardOutput = true;
			processStartInfo.RedirectStandardError = true;
			Process process = new Process();
			process.StartInfo = processStartInfo;
			process.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
			{
				if (e.Data != null && onOut != null)
				{
					onOut(e.Data);
				}
			};
			process.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
			{
				if (e.Data != null && errSink != null)
				{
					errSink.AppendLine(e.Data);
				}
			};
			process.Start();
			current = process;
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			while (!process.WaitForExit(200))
			{
				tick?.Invoke();
				if (cancel)
				{
					try
					{
						process.Kill();
					}
					catch
					{
					}
				}
			}
			process.WaitForExit();
			int exitCode = process.ExitCode;
			current = null;
			process.Dispose();
			return exitCode;
		}

		private static SwfInfo ReadSwfInfo(string file)
		{
			try
			{
				using FileStream fileStream = File.OpenRead(file);
				byte[] array = new byte[8];
				if (fileStream.Read(array, 0, 8) < 8)
				{
					return null;
				}
				string @string = Encoding.ASCII.GetString(array, 0, 3);
				byte[] array2 = new byte[64];
				if (@string == "FWS")
				{
					fileStream.Read(array2, 0, 64);
				}
				else
				{
					if (!(@string == "CWS"))
					{
						return null;
					}
					fileStream.ReadByte();
					fileStream.ReadByte();
					using DeflateStream deflateStream = new DeflateStream(fileStream, CompressionMode.Decompress);
					int num;
					for (int i = 0; i < 64; i += num)
					{
						num = deflateStream.Read(array2, i, 64 - i);
						if (num <= 0)
						{
							break;
						}
					}
				}
				int num2 = array2[0] >> 3;
				int[] array3 = new int[4];
				int num3 = 5;
				for (int j = 0; j < 4; j++)
				{
					int num4 = 0;
					int num5 = 0;
					while (num5 < num2)
					{
						num4 = (num4 << 1) | ((array2[num3 >> 3] >> 7 - (num3 & 7)) & 1);
						num5++;
						num3++;
					}
					array3[j] = num4;
				}
				int num6 = (5 + 4 * num2 + 7) / 8;
				SwfInfo swfInfo = new SwfInfo();
				swfInfo.Width = (array3[1] - array3[0]) / 20;
				swfInfo.Height = (array3[3] - array3[2]) / 20;
				swfInfo.Fps = (double)(int)array2[num6 + 1] + (double)(int)array2[num6] / 256.0;
				swfInfo.Frames = array2[num6 + 2] | (array2[num6 + 3] << 8);
				return swfInfo;
			}
			catch
			{
				return null;
			}
		}

		public void Shutdown()
		{
			cancel = true;
			try
			{
				if (current != null && !current.HasExited)
				{
					current.Kill();
				}
			}
			catch
			{
			}
		}
	}
}
