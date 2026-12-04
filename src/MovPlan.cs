using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MediaFlip
{
    /// <summary>Lo que ffmpeg cuenta del video de entrada.</summary>
    internal class VideoInfo
    {
        public double Dur;          // segundos
        public string VCodec = "", ACodec = "", PixFmt = "";
        public string Prim = "", Trc = "", Space = "", Range = "";
        public string ASampleFmt = "";
        public int ABits;           // bits reales del audio PCM (0 = los del formato)
        public long Size;
        public bool HasAudio { get { return ACodec != ""; } }
    }

    /// <summary>Cómo se va a codificar el video para que el resultado sea idéntico.</summary>
    internal class VideoPlan
    {
        public string Args;         // argumentos de ffmpeg para el video
        public bool Copy;           // se copia el flujo tal cual (sin decodificar)
        public bool Exact;          // los píxeles serán idénticos
        public string CmpPixFmt;    // formato para comparar fotogramas al verificar
        public string Note = "";    // aviso para el usuario
        public string Describe;     // texto corto del método
    }

    internal class AudioPlan
    {
        public string Args;
        public bool Copy;
        public bool Exact;
        public string Describe;
    }

    /// <summary>
    /// Decisiones de la conversión MOV → MP4, sin interfaz (para poder probarlas aparte).
    ///
    /// Modo "Idéntico":
    ///  - Si el códec de video cabe en MP4 (H.264, HEVC, AV1...), se copia el flujo: cero pérdida,
    ///    mismos colores, instantáneo y del mismo peso. No existe nada más pequeño que sea idéntico.
    ///  - Si no cabe (ProRes, Animation, PNG, sin comprimir...), se comprime SIN PÉRDIDA con el mismo
    ///    formato de píxel (H.264 lossless; HEVC lossless para 12 bits): cada píxel sale igual.
    ///  - El audio se copia si cabe en MP4; el PCM pasa a ALAC (sin pérdida).
    /// Las etiquetas de color (primarios, transferencia, matriz, rango) se copian siempre.
    /// </summary>
    internal static class MovPlan
    {
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;

        static readonly string[] CopyVideo = { "h264", "hevc", "av1", "mpeg4", "vp9" };
        static readonly string[] CopyAudio = { "aac", "mp3", "alac", "ac3", "eac3", "opus", "flac" };
        static readonly string[] X264Fmts = { "yuv420p", "yuvj420p", "yuv422p", "yuvj422p", "yuv444p", "yuvj444p", "nv12", "nv16", "nv21", "yuv420p10le", "yuv422p10le", "yuv444p10le", "nv20le", "gray", "gray10le" };
        static readonly string[] X265Fmts = { "yuv420p12le", "yuv422p12le", "yuv444p12le", "gbrp10le", "gbrp12le", "gray12le" };

        // ---------------------------------------------------------------- análisis

        public static VideoInfo Parse(string err, long size)
        {
            var info = new VideoInfo { Size = size };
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
                if (info.Space == "gbr") info.Space = "";   // RGB: el códec ya lo indica
            }
            m = Regex.Match(err, @"Stream #[^\n]*Audio: (\w+)([^\n]*)");
            if (m.Success)
            {
                info.ACodec = m.Groups[1].Value;
                var f = Regex.Match(m.Groups[2].Value, @", (u8p?|s16p?|s32p?|s64p?|fltp?|dblp?)(?: \((\d+) bit\))?");
                if (f.Success)
                {
                    info.ASampleFmt = f.Groups[1].Value;
                    if (f.Groups[2].Success) info.ABits = int.Parse(f.Groups[2].Value);
                }
            }
            return info;
        }

        public static bool CanCopyVideo(VideoInfo i) { return Array.IndexOf(CopyVideo, i.VCodec) >= 0; }
        public static bool CanCopyAudio(VideoInfo i) { return Array.IndexOf(CopyAudio, i.ACodec) >= 0; }

        public static bool IsRgb(string pf)
        {
            return pf.Contains("rgb") || pf.Contains("bgr") || pf.StartsWith("gbr") || pf.StartsWith("pal") || pf.StartsWith("mono") || pf.StartsWith("0rgb") || pf.StartsWith("0bgr");
        }

        static bool HasAlpha(string pf)
        {
            return pf.StartsWith("yuva") || pf.StartsWith("gbrap") || pf.Contains("argb") || pf.Contains("rgba") || pf.Contains("abgr") || pf.Contains("bgra") || pf.Contains("ya8") || pf.Contains("ya16");
        }

        static int Depth(string pf)
        {
            if (pf.StartsWith("rgb48") || pf.StartsWith("bgr48") || pf.StartsWith("rgba64") || pf.StartsWith("bgra64")) return 16;
            if (pf.StartsWith("p010") || pf.StartsWith("p210") || pf.StartsWith("p410") || pf == "v210" || pf.StartsWith("y210") || pf.StartsWith("nv20") || pf.StartsWith("x2rgb10") || pf.StartsWith("x2bgr10")) return 10;
            if (pf.StartsWith("p012") || pf.StartsWith("p212") || pf.StartsWith("p412") || pf.StartsWith("y212")) return 12;
            if (pf.StartsWith("p016") || pf.StartsWith("p216") || pf.StartsWith("p416")) return 16;
            var m = Regex.Match(pf, @"(?:p|gray|ya)(\d+)(le|be)$");
            if (m.Success) return int.Parse(m.Groups[1].Value);
            return 8;
        }

        static string Chroma(string pf)
        {
            if (pf.Contains("444") || pf.StartsWith("p41")) return "444";
            if (pf.Contains("422") || pf.StartsWith("p21") || pf.StartsWith("nv16") || pf.StartsWith("nv20") || pf.StartsWith("uyvy") || pf.StartsWith("yuyv") || pf.StartsWith("yvyu") || pf.StartsWith("y210") || pf == "v210") return "422";
            return "420";
        }

        // ---------------------------------------------------------------- video

        public static string ColorArgs(VideoInfo info)
        {
            var sb = new StringBuilder();
            if (info.Prim != "") sb.Append(" -color_primaries " + info.Prim);
            if (info.Trc != "") sb.Append(" -color_trc " + info.Trc);
            if (info.Space != "") sb.Append(" -colorspace " + info.Space);
            if (info.Range != "") sb.Append(" -color_range " + info.Range);
            return sb.ToString();
        }

        /// <summary>Plan "Idéntico": copia o compresión sin pérdida en el mismo formato de píxel.</summary>
        public static VideoPlan Identical(VideoInfo info)
        {
            if (CanCopyVideo(info))
                return new VideoPlan
                {
                    Args = "-c:v copy" + (info.VCodec == "hevc" ? " -tag:v hvc1" : ""),
                    Copy = true,
                    Exact = true,
                    Describe = "copia exacta del video " + info.VCodec.ToUpperInvariant() + " (instantáneo, mismo peso)"
                };

            string pf = info.PixFmt;
            var plan = new VideoPlan { Exact = true };
            if (HasAlpha(pf)) plan.Note = "El video tiene canal de transparencia y MP4 no lo admite: se conservan los colores, sin la transparencia.";

            const string x264 = "-c:v libx264 -preset veryslow -qp 0 -pix_fmt ";
            const string x264rgb = "-c:v libx264rgb -preset veryslow -qp 0 -pix_fmt rgb24";
            const string x265 = "-c:v libx265 -preset slow -tag:v hvc1 -x265-params lossless=1:log-level=error -pix_fmt ";

            if (Array.IndexOf(X264Fmts, pf) >= 0)
            {
                plan.Args = x264 + pf; plan.CmpPixFmt = pf;
            }
            else if (IsRgb(pf))
            {
                int d = Depth(pf);
                if (d <= 8)
                {
                    plan.Args = x264rgb; plan.CmpPixFmt = "rgb24";
                }
                else
                {
                    plan.Args = x265 + "gbrp12le"; plan.CmpPixFmt = "gbrp12le";
                    if (d > 12) { plan.Exact = false; plan.Note = "El video es RGB de " + d + " bits; el máximo sin pérdida en MP4 es 12 bits por canal."; }
                }
            }
            else if (pf.StartsWith("gray"))
            {
                int d = Depth(pf);
                if (d <= 8) { plan.Args = x264 + "gray"; plan.CmpPixFmt = "gray"; }
                else if (d <= 10) { plan.Args = x264 + "gray10le"; plan.CmpPixFmt = "gray10le"; }
                else { plan.Args = x265 + "gray12le"; plan.CmpPixFmt = "gray12le"; plan.Exact = d <= 12; }
            }
            else
            {
                // YUV en otro empaquetado (uyvy422, v210, p010, yuva...): mismo muestreo y profundidad
                int d = Depth(pf);
                string c = Chroma(pf);
                if (d <= 8) { string f = "yuv" + c + "p"; plan.Args = x264 + f; plan.CmpPixFmt = f; }
                else if (d <= 10) { string f = "yuv" + c + "p10le"; plan.Args = x264 + f; plan.CmpPixFmt = f; }
                else
                {
                    string f = "yuv" + c + "p12le";
                    plan.Args = x265 + f; plan.CmpPixFmt = f;
                    if (d > 12) { plan.Exact = false; plan.Note = "El video es de " + d + " bits; el máximo sin pérdida en MP4 es 12 bits."; }
                }
            }
            plan.Args += ColorArgs(info);
            bool h265 = plan.Args.Contains("libx265");
            plan.Describe = "compresión sin pérdida " + (h265 ? "HEVC" : "H.264") + " (" + plan.CmpPixFmt + ")";
            return plan;
        }

        /// <summary>Modo "visualmente idéntico": H.264/HEVC con calidad fija, mucho más ligero.</summary>
        public static string Visual(VideoInfo info, int crf)
        {
            // origen RGB (Animation, PNG, etc.): convertir a YUV con matriz BT.709 y etiquetarlo,
            // si no ffmpeg usa BT.601 y los reproductores lo muestran amarillento
            string pf = info.PixFmt;
            if (IsRgb(pf))
                return "-c:v libx264 -preset slow -crf " + crf +
                       " -vf scale=out_color_matrix=bt709:out_range=tv:flags=accurate_rnd+full_chroma_int,format=yuv420p" +
                       " -color_primaries bt709 -color_trc bt709 -colorspace bt709 -color_range tv -x264-params colorprim=bt709:transfer=bt709:colormatrix=bt709:range=tv";
            // mantiene la profundidad de color: 10 bits o más -> x265 10 bits, 8 bits -> x264
            bool tenBit = Depth(pf) > 8;
            string c = Chroma(pf);
            string pix = "yuv" + c + "p" + (tenBit ? "10le" : "");
            if (pf.StartsWith("yuvj")) pix = "yuvj" + c + "p";
            string enc = tenBit ? "-c:v libx265 -tag:v hvc1 -x265-params log-level=error" : "-c:v libx264";
            return enc + " -preset slow -crf " + crf + " -pix_fmt " + pix + ColorArgs(info);
        }

        // ---------------------------------------------------------------- audio

        /// <summary>Audio idéntico: copia si cabe en MP4; PCM entero hasta 24 bits → ALAC (sin pérdida).</summary>
        public static AudioPlan Audio(VideoInfo info)
        {
            if (!info.HasAudio) return new AudioPlan { Args = "-an", Copy = true, Exact = true, Describe = "sin audio" };
            if (CanCopyAudio(info)) return new AudioPlan { Args = "-c:a copy", Copy = true, Exact = true, Describe = "audio " + info.ACodec + " copiado" };
            string sf = info.ASampleFmt;
            bool intPcm = sf.StartsWith("s16") || sf.StartsWith("u8") || (sf.StartsWith("s32") && info.ABits > 0 && info.ABits <= 24);
            if (intPcm)
                return new AudioPlan { Args = "-c:a alac", Exact = true, Describe = "audio " + info.ACodec + " → ALAC sin pérdida" };
            return new AudioPlan { Args = "-c:a aac -b:a 320k", Exact = false, Describe = "audio " + info.ACodec + " → AAC 320k (este formato no cabe sin pérdida en MP4)" };
        }

        // ---------------------------------------------------------------- comandos

        public static string Prefix(string input)
        {
            return "-hide_banner -y -i \"" + input + "\" -map 0:v:0 -map 0:a? -map_metadata 0 ";
        }

        public static string Tail(string output)
        {
            return " -movflags +faststart \"" + output + "\"";
        }

        /// <summary>Comando completo del modo Idéntico.</summary>
        public static string IdenticalCommand(VideoInfo info, string input, string output, VideoPlan v, AudioPlan a)
        {
            return Prefix(input) + v.Args + (v.Copy ? "" : " -fps_mode passthrough") + " " + a.Args + Tail(output);
        }

        /// <summary>
        /// Argumentos para obtener una huella (MD5) del video o del audio de un archivo.
        /// Si se copió, se compara el flujo comprimido; si no, los fotogramas/muestras decodificados.
        /// </summary>
        public static string HashArgs(string file, bool video, bool copy, string cmpPixFmt)
        {
            string sel = video ? "-map 0:v:0" : "-map 0:a:0";
            string codec;
            if (copy) codec = video ? "-c:v copy" : "-c:a copy";
            else codec = video ? "-c:v rawvideo -pix_fmt " + cmpPixFmt : "-c:a pcm_s32le";
            return "-hide_banner -nostdin -i \"" + file + "\" " + sel + " " + codec + " -f hash -hash md5 -";
        }
    }
}
