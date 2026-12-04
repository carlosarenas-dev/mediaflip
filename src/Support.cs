using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace MediaFlip
{
    /// <summary>Rutas a las herramientas externas (carpeta "tools" junto al exe).</summary>
    internal static class AppTools
    {
        public static string Dir
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools"); }
        }

        public static string FindFfmpeg()
        {
            string p = Path.Combine(Dir, "ffmpeg.exe");
            if (File.Exists(p)) return p;
            foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try
                {
                    string c = Path.Combine(d.Trim(), "ffmpeg.exe");
                    if (File.Exists(c)) return c;
                }
                catch { }
            }
            throw new FileNotFoundException("No se encuentra ffmpeg.exe (debe estar en la carpeta tools).");
        }
    }

    internal class Options
    {
        public string OutputDir;
        public bool Gif = true;
        public bool Apng = true;
        public int Colors = 256;
        public bool LocalPalette = true;
        public bool Webp = true;
        public bool LimitWebp;
        public bool Gifski = true;
        public bool Lossless = true;
        public string Dither = "sierra2_4a";
        public Color Matte = Color.White;
        public int Loops = 0;
        public double Scale = 1.0;
        public int Width = 0;
        public int Height = 0;
        public int Frames = 0;
        public double Fps = 0.0;
        public bool Interpolate = true;
        public bool LimitGif;
        public bool LimitPng;
        public bool Gif60;
        public List<double> Targets = new List<double>();
    }

    internal class SwfInfo
    {
        public int Width;
        public int Height;
        public int Frames;
        public double Fps;
    }

    internal class ZoomBox : PictureBox
    {
        public double Z = 1.0;

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Image == null) { base.OnPaint(e); return; }
            e.Graphics.InterpolationMode = Z >= 1.0 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            e.Graphics.DrawImage(Image, ClientRectangle);
        }
    }

    internal class FocusPanel : Panel
    {
        public FocusPanel()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
        }
    }
}
