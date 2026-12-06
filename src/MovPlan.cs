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
        public int AChannels = 2;
        public int TotalKbps, VKbps, AKbps;   // bitrates que informa ffmpeg (0 = desconocido)
        public bool IsHdr { get { return Trc == "smpte2084" || Trc == "arib-std-b67"; } }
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
        public string CmpDecoder;   // decodificador para leer el resultado (libvpx-vp9 para ver la transparencia)
        public string Note = "";    // aviso para el usuario
        public string Describe;     // texto corto del método
        public bool TwoPass;        // VP9 con tope de bitrate: hay que codificar a dos pasadas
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
        static readonly string[] CopyVideoWebm = { "vp9", "vp8", "av1" };
        static readonly string[] CopyAudioWebm = { "opus", "vorbis" };
        static readonly string[] CopyAudio = { "aac", "mp3", "alac", "ac3", "eac3", "opus", "flac" };
        static readonly string[] X264Fmts = { "yuv420p", "yuvj420p", "yuv422p", "yuvj422p", "yuv444p", "yuvj444p", "nv12", "nv16", "nv21", "yuv420p10le", "yuv422p10le", "yuv444p10le", "nv20le", "gray", "gray10le" };
        static readonly string[] X265Fmts = { "yuv420p12le", "yuv422p12le", "yuv444p12le", "gbrp10le", "gbrp12le", "gray12le" };

        // ---------------------------------------------------------------- análisis

        public static VideoInfo Parse(string err, long size)
        {
            var info = new VideoInfo { Size = size };
            var m = Regex.Match(err, @"Duration: (\d+):(\d+):([\d.]+)");
            if (m.Success) info.Dur = int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, IC);
            m = Regex.Match(err, @"Duration:[^\n]*bitrate: (\d+) kb/s");
            if (m.Success) info.TotalKbps = int.Parse(m.Groups[1].Value);
            m = Regex.Match(err, @"Stream #[^\n]*Video:[^\n]*?, (\d+) kb/s");
            if (m.Success) info.VKbps = int.Parse(m.Groups[1].Value);
            m = Regex.Match(err, @"Stream #[^\n]*Audio:[^\n]*?, (\d+) kb/s");
            if (m.Success) info.AKbps = int.Parse(m.Groups[1].Value);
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
                string rest = m.Groups[2].Value;
                var ch = Regex.Match(rest, @", (mono|stereo|quad|5\.0|5\.1|6\.1|7\.1|(\d+) channels)");
                if (ch.Success)
                {
                    string c = ch.Groups[1].Value;
                    info.AChannels = c == "mono" ? 1 : c == "stereo" ? 2 : c == "quad" ? 4 : c == "5.0" ? 5 : c == "5.1" ? 6 : c == "6.1" ? 7 : c == "7.1" ? 8 : int.Parse(ch.Groups[2].Value);
                }
                var f = Regex.Match(rest, @", (u8p?|s16p?|s32p?|s64p?|fltp?|dblp?)(?: \((\d+) bit\))?");
                if (f.Success)
                {
                    info.ASampleFmt = f.Groups[1].Value;
                    if (f.Groups[2].Success) info.ABits = int.Parse(f.Groups[2].Value);
                }
            }
            return info;
        }

        public static bool CanCopyVideo(VideoInfo i, bool webm) { return Array.IndexOf(webm ? CopyVideoWebm : CopyVideo, i.VCodec) >= 0; }
        public static bool CanCopyAudio(VideoInfo i, bool webm) { return Array.IndexOf(webm ? CopyAudioWebm : CopyAudio, i.ACodec) >= 0; }

        public static bool IsRgb(string pf)
        {
            return pf.Contains("rgb") || pf.Contains("bgr") || pf.StartsWith("gbr") || pf.StartsWith("pal") || pf.StartsWith("mono") || pf.StartsWith("0rgb") || pf.StartsWith("0bgr");
        }

        public static bool HasAlpha(string pf)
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
            if (pf.Contains("440")) return "440";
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
        public static VideoPlan Identical(VideoInfo info, bool webm)
        {
            if (webm) return IdenticalWebm(info);
            if (CanCopyVideo(info, false))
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

        /// <summary>
        /// "Idéntico" en WebM: copia si ya es VP9/VP8/AV1; si no, VP9 sin pérdida en el mismo formato
        /// de píxel. A diferencia de MP4, WebM admite transparencia, así que el canal alfa también se conserva.
        /// </summary>
        static VideoPlan IdenticalWebm(VideoInfo info)
        {
            if (CanCopyVideo(info, true))
                return new VideoPlan
                {
                    Args = "-c:v copy",
                    Copy = true,
                    Exact = true,
                    Describe = "copia exacta del video " + info.VCodec.ToUpperInvariant() + " (instantáneo, mismo peso)"
                };

            string pf = info.PixFmt;
            bool alpha = HasAlpha(pf);
            int d = Depth(pf);
            var plan = new VideoPlan { Exact = true };
            string enc, cmp;
            if (IsRgb(pf))
            {
                string a = alpha ? "gbrap" : "gbrp";
                if (d <= 8) { enc = a; cmp = alpha ? "rgba" : "rgb24"; }
                else if (d <= 10) { enc = a + "10le"; cmp = enc; }
                else { enc = a + "12le"; cmp = enc; plan.Exact = d <= 12; }
            }
            else if (pf.StartsWith("gray"))
            {
                if (d <= 8) { enc = "yuv420p"; cmp = "gray"; }
                else if (d <= 10) { enc = "yuv420p10le"; cmp = "gray10le"; }
                else { enc = "yuv420p12le"; cmp = "gray12le"; plan.Exact = d <= 12; }
            }
            else
            {
                string c = Chroma(pf);
                string bits = d <= 8 ? "" : d <= 10 ? "10le" : "12le";
                if (d > 12) plan.Exact = false;
                if (alpha)
                {
                    // VP9 con alfa: 4:2:0 y 4:2:2 hasta 10 bits, 4:4:4 hasta 12
                    if (c == "440" || (bits == "12le" && c != "444")) c = "444";
                    enc = "yuva" + c + "p" + bits;
                }
                else enc = "yuv" + c + "p" + bits;
                cmp = pf.StartsWith("yuvj") ? "yuvj" + c + "p" : enc;
            }
            plan.Args = "-c:v libvpx-vp9 -lossless 1 -deadline good -cpu-used 0 -row-mt 1 -strict experimental -pix_fmt " + enc + ColorArgs(info);
            plan.CmpPixFmt = cmp;
            if (alpha) plan.CmpDecoder = "libvpx-vp9";
            plan.Describe = "compresión sin pérdida VP9 (" + enc + ")";
            if (alpha) plan.Note = "Se conserva la transparencia (VP9 con canal alfa).";
            if (!plan.Exact) plan.Note = "El video es de " + d + " bits; el máximo sin pérdida en WebM es 12 bits.";
            return plan;
        }

        // etiqueta los fotogramas convertidos de RGB como BT.709 (ffmpeg 9 toma el color de los fotogramas)
        const string Bt709Tags = "setparams=color_primaries=bt709:color_trc=bt709:colorspace=bt709:range=tv";

        /// <summary>Modo "visualmente idéntico": H.264/HEVC (MP4) o VP9 (WebM) con calidad fija, mucho más ligero.</summary>
        public static string Visual(VideoInfo info, int crf, bool webm)
        {
            if (webm) return VisualWebm(info, crf);
            // origen RGB (Animation, PNG, etc.): convertir a YUV con matriz BT.709 y etiquetarlo,
            // si no ffmpeg usa BT.601 y los reproductores lo muestran amarillento
            string pf = info.PixFmt;
            if (IsRgb(pf))
                return "-c:v libx264 -preset slow -crf " + crf +
                       " -vf scale=out_color_matrix=bt709:out_range=tv:flags=accurate_rnd+full_chroma_int,format=yuv420p," + Bt709Tags +
                       " -color_primaries bt709 -color_trc bt709 -colorspace bt709 -color_range tv -x264-params colorprim=bt709:transfer=bt709:colormatrix=bt709:range=tv";
            // mantiene la profundidad de color: 10 bits o más -> x265 10 bits, 8 bits -> x264
            bool tenBit = Depth(pf) > 8;
            string c = Chroma(pf);
            string pix = "yuv" + c + "p" + (tenBit ? "10le" : "");
            if (pf.StartsWith("yuvj")) pix = "yuvj" + c + "p";
            string enc = tenBit ? "-c:v libx265 -tag:v hvc1 -x265-params log-level=error" : "-c:v libx264";
            return enc + " -preset slow -crf " + crf + " -pix_fmt " + pix + ColorArgs(info);
        }

        /// <summary>VP9 con calidad fija; 4:2:0 (lo que reproducen todos los navegadores), con alfa si lo tiene.</summary>
        static string VisualWebm(VideoInfo info, int crf)
        {
            string pf = info.PixFmt;
            bool alpha = HasAlpha(pf);
            const string vp9 = "-c:v libvpx-vp9 -deadline good -cpu-used 1 -row-mt 1 -b:v 0 -crf ";
            if (IsRgb(pf))
                return vp9 + crf +
                       " -vf scale=out_color_matrix=bt709:out_range=tv:flags=accurate_rnd+full_chroma_int,format=" + (alpha ? "yuva420p" : "yuv420p") + "," + Bt709Tags +
                       " -color_primaries bt709 -color_trc bt709 -colorspace bt709 -color_range tv";
            string pix = alpha ? "yuva420p" : Depth(pf) > 8 ? "yuv420p10le" : "yuv420p";
            return vp9 + crf + " -pix_fmt " + pix + ColorArgs(info);
        }

        // ---------------------------------------------------------------- web

        // solo lo que reproduce cualquier navegador: HEVC y H.264 de 10 bits fallan en muchos
        static readonly string[] WebCopyMp4 = { "h264" };
        static readonly string[] WebCopyWebm = { "vp9", "vp8", "av1" };

        /// <summary>Bitrate total del original (o la suma de sus pistas).</summary>
        public static int SourceKbps(VideoInfo i)
        {
            if (i.TotalKbps > 0) return i.TotalKbps;
            if (i.VKbps > 0) return i.VKbps + i.AKbps;
            return i.Dur > 0 ? (int)(i.Size * 8 / 1000 / i.Dur) : 0;
        }

        /// <summary>
        /// Modo "Para web": si el original ya es un códec web, SDR y no pasa del límite de bitrate,
        /// se copia (idéntico). Si no, H.264 (MP4) o VP9 (WebM) de 8 bits 4:2:0 —lo que reproduce cualquier
        /// página o reproductor— con calidad CRF y un tope de bitrate.
        /// </summary>
        public static VideoPlan Web(VideoInfo info, bool webm, int crf, int capKbps, int audioKbps, bool forceEncode = false)
        {
            int src = SourceKbps(info);
            bool codecOk = Array.IndexOf(webm ? WebCopyWebm : WebCopyMp4, info.VCodec) >= 0
                           && (info.PixFmt == "yuv420p" || (webm && info.PixFmt == "yuva420p"));
            if (!forceEncode && codecOk && !info.IsHdr && src > 0 && src <= capKbps)
                return new VideoPlan
                {
                    Args = "-c:v copy",
                    Copy = true,
                    Exact = true,
                    Describe = "ya cumple (" + info.VCodec.ToUpperInvariant() + ", " + src + " kbps): se copia tal cual, idéntico"
                };
            // margen del 8 % para el contenedor y los picos del control de bitrate
            int vcap = Math.Max(300, (int)((capKbps - audioKbps) * 0.92));
            // VP9: calidad constante con tope (CQ). libvpx solo respeta el tope a dos pasadas.
            // H.264: CRF con VBV (búfer de medio segundo), que respeta el tope en una pasada.
            string rate = webm
                ? "-c:v libvpx-vp9 -deadline good -cpu-used 2 -row-mt 1 -tile-columns 2 -auto-alt-ref 1 -lag-in-frames 25 -crf " + crf + " -b:v " + vcap + "k"
                : "-c:v libx264 -preset slow -profile:v high -crf " + crf + " -maxrate " + vcap + "k -bufsize " + (vcap / 2) + "k";
            bool known = Array.IndexOf(webm ? WebCopyWebm : WebCopyMp4, info.VCodec) >= 0;
            string why = !codecOk ? (known ? info.VCodec.ToUpperInvariant() + " " + info.PixFmt + " no se ve bien en todos los navegadores" : info.VCodec.ToUpperInvariant() + " no es un formato web")
                         : info.IsHdr ? "es HDR" : src <= 0 ? "bitrate desconocido" : "tiene " + src + " kbps";
            return new VideoPlan
            {
                Args = rate + " " + WebPicture(info, webm),
                TwoPass = webm,
                Describe = "se recomprime (" + why + ") en " + (webm ? "VP9" : "H.264") + " 8 bits, calidad CRF " + crf + ", máx. " + capKbps + " kbps" + (info.IsHdr ? "; HDR → SDR para que no se vea lavado" : "")
            };
        }

        /// <summary>Filtros y formato de píxel para web: 8 bits 4:2:0 (con alfa en WebM), BT.709 bien etiquetado.</summary>
        public static string WebPicture(VideoInfo info, bool webm)
        {
            string pf = info.PixFmt;
            bool alpha = webm && HasAlpha(pf);
            string fmt = alpha ? "yuva420p" : "yuv420p";
            if (info.IsHdr)
            {
                // HDR (HLG/PQ de iPhone, cámaras...) a SDR BT.709: sin esto en la web se ve gris y lavado
                string tin = info.Trc == "smpte2084" ? "smpte2084" : "arib-std-b67";
                return "-vf zscale=tin=" + tin + ":pin=bt2020:min=bt2020nc:t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0," +
                       "zscale=t=bt709:m=bt709:r=tv,format=" + fmt + "," + Bt709Tags +
                       " -color_primaries bt709 -color_trc bt709 -colorspace bt709 -color_range tv";
            }
            if (IsRgb(pf))
                return "-vf scale=out_color_matrix=bt709:out_range=tv:flags=accurate_rnd+full_chroma_int,format=" + fmt + "," + Bt709Tags +
                       " -color_primaries bt709 -color_trc bt709 -colorspace bt709 -color_range tv";
            if (pf.StartsWith("yuvj") || info.Range == "pc")
                // rango completo (MJPEG, algunas cámaras) a rango TV, el que esperan los navegadores
                return "-vf scale=in_range=pc:out_range=tv:flags=accurate_rnd+full_chroma_int,format=" + fmt +
                       ",setparams=range=tv" + ColorArgs(info).Replace(" -color_range pc", "") + " -color_range tv";
            return "-pix_fmt " + fmt + ColorArgs(info);
        }

        /// <summary>Audio para web: AAC/MP3 (MP4) u Opus/Vorbis (WebM) se copian; el resto, AAC 320k u Opus.</summary>
        public static AudioPlan WebAudio(VideoInfo info, bool webm, out int kbps)
        {
            kbps = 0;
            if (!info.HasAudio) return new AudioPlan { Args = "-an", Copy = true, Exact = true, Describe = "sin audio" };
            bool copy = webm ? (info.ACodec == "opus" || info.ACodec == "vorbis") : (info.ACodec == "aac" || info.ACodec == "mp3");
            if (copy)
            {
                kbps = info.AKbps > 0 ? info.AKbps : 256;
                return new AudioPlan { Args = "-c:a copy", Copy = true, Exact = true, Describe = "audio " + info.ACodec + " copiado" };
            }
            if (webm)
            {
                kbps = OpusKbps(info);
                return new AudioPlan { Args = "-c:a libopus -b:a " + kbps + "k", Describe = "audio → Opus " + kbps + "k" };
            }
            kbps = info.AChannels > 2 ? 384 : 320;
            return new AudioPlan { Args = "-c:a aac -b:a " + kbps + "k", Describe = "audio → AAC " + kbps + "k" };
        }

        /// <summary>Comandos de ffmpeg del modo web (una o dos pasadas).</summary>
        public static string[] WebCommands(string inp, string outp, VideoPlan v, AudioPlan a, string passLog)
        {
            string pre = Prefix(inp), body = v.Args + (v.Copy ? "" : " -fps_mode passthrough");
            if (!v.TwoPass) return new[] { pre + body + " " + a.Args + Tail(outp) };
            string log = " -passlogfile \"" + passLog + "\"";
            return new[]
            {
                pre + body + " -pass 1" + log + " -an -f webm " + (System.IO.Path.DirectorySeparatorChar == '\\' ? "NUL" : "/dev/null"),
                pre + body + " -pass 2" + log + " " + a.Args + Tail(outp)
            };
        }

        /// <summary>
        /// Video del modo "peso exacto": bitrate fijo, pero con el MISMO color que el original —misma profundidad
        /// (8/10/12 bits), mismo submuestreo (4:2:0/4:2:2/4:4:4), mismo rango, HDR intacto y las etiquetas copiadas—.
        /// No se pasa por la imagen "para web" (8 bits 4:2:0, HDR → SDR), que es lo que cambiaba los colores.
        ///  - MP4: H.264 hasta 8 bits; HEVC para 10 y 12 bits. RGB → YUV 4:4:4 BT.709 (sin perder color por submuestreo).
        ///  - WebM: VP9 en el mismo formato de píxel; RGB se codifica en RGB (gbrp) y se conserva la transparencia.
        /// </summary>
        public static string SizeVideo(VideoInfo info, bool webm, int kbps)
        {
            string pf = info.PixFmt;
            int d = Math.Min(Depth(pf), 12);
            string bits = d <= 8 ? "" : d <= 10 ? "10le" : "12le";
            bool alpha = webm && HasAlpha(pf);
            string pix, vf = "", tags = ColorArgs(info);
            if (IsRgb(pf))
            {
                if (webm) pix = (alpha ? "gbrap" : "gbrp") + bits;
                else
                {
                    pix = "yuv444p" + bits;
                    vf = " -vf scale=out_color_matrix=bt709:out_range=tv:flags=accurate_rnd+full_chroma_int,format=" + pix + "," + Bt709Tags;
                    tags = " -color_primaries bt709 -color_trc bt709 -colorspace bt709 -color_range tv";
                }
            }
            else if (pf.StartsWith("gray") && !webm) pix = "gray" + bits;
            else
            {
                string c = pf.StartsWith("gray") ? "420" : Chroma(pf);
                if (c == "440") c = "444";
                if (alpha && bits == "12le" && c != "444") c = "444";   // VP9 con alfa: 12 bits solo en 4:4:4
                pix = (alpha ? "yuva" : "yuv") + c + "p" + bits;
                if (pf.StartsWith("yuvj") || info.Range == "pc")
                {
                    // rango completo (MJPEG...): se deja tal cual, sin pasarlo a rango TV
                    vf = " -vf scale=in_range=pc:out_range=pc:flags=accurate_rnd+full_chroma_int,format=" + pix + ",setparams=range=pc";
                    tags = tags.Replace(" -color_range pc", "") + " -color_range pc";
                }
            }
            if (vf == "") vf = " -pix_fmt " + pix;
            if (alpha && pix != "yuva420p") vf = " -strict experimental" + vf;   // libvpx: alfa fuera de 4:2:0 8 bits
            string rate = " -b:v " + kbps + "k";
            string vbv = " -maxrate " + (int)(kbps * 1.5) + "k -bufsize " + kbps + "k";
            string enc = webm ? "-c:v libvpx-vp9 -deadline good -cpu-used 2 -row-mt 1 -tile-columns 2 -lag-in-frames 25" + rate
                       : d > 8 ? "-c:v libx265 -preset slow -tag:v hvc1 -x265-params log-level=error" + rate + vbv
                       : "-c:v libx264 -preset slow" + rate + vbv;
            return enc + vf + tags + " -fps_mode passthrough";
        }

        /// <summary>Comandos del modo "peso exacto": dos pasadas para clavar el tamaño, conservando el color (ver SizeVideo).</summary>
        public static string[] SizeCommands(VideoInfo info, string inp, string outp, int videoKbps, string audioArgs, string passLog)
        {
            bool webm = IsWebm(outp);
            string v = SizeVideo(info, webm, videoKbps);
            string pre = Prefix(inp), log = " -passlogfile \"" + passLog + "\"";
            string nul = System.IO.Path.DirectorySeparatorChar == '\\' ? "NUL" : "/dev/null";
            return new[]
            {
                pre + v + " -pass 1" + log + " -an -f " + (webm ? "webm" : "mp4") + " " + nul,
                pre + v + " -pass 2" + log + " " + audioArgs + Tail(outp)
            };
        }

        // ---------------------------------------------------------------- audio

        /// <summary>Audio idéntico: copia si cabe en MP4; PCM entero hasta 24 bits → ALAC (sin pérdida).</summary>
        public static AudioPlan Audio(VideoInfo info, bool webm)
        {
            if (!info.HasAudio) return new AudioPlan { Args = "-an", Copy = true, Exact = true, Describe = "sin audio" };
            if (webm)
            {
                if (CanCopyAudio(info, true)) return new AudioPlan { Args = "-c:a copy", Copy = true, Exact = true, Describe = "audio " + info.ACodec + " copiado" };
                return new AudioPlan { Args = "-c:a libopus -b:a " + OpusKbps(info) + "k", Exact = false, Describe = "audio " + info.ACodec + " → Opus " + OpusKbps(info) + "k (WebM no admite audio sin pérdida; a esta calidad no se distingue)" };
            }
            if (CanCopyAudio(info, false)) return new AudioPlan { Args = "-c:a copy", Copy = true, Exact = true, Describe = "audio " + info.ACodec + " copiado" };
            string sf = info.ASampleFmt;
            bool intPcm = sf.StartsWith("s16") || sf.StartsWith("u8") || (sf.StartsWith("s32") && info.ABits > 0 && info.ABits <= 24);
            if (intPcm)
                return new AudioPlan { Args = "-c:a alac", Exact = true, Describe = "audio " + info.ACodec + " → ALAC sin pérdida" };
            return new AudioPlan { Args = "-c:a aac -b:a 320k", Exact = false, Describe = "audio " + info.ACodec + " → AAC 320k (este formato no cabe sin pérdida en MP4)" };
        }

        /// <summary>Opus de alta calidad (transparente) según los canales; libopus admite hasta 256k por canal.</summary>
        public static int OpusKbps(VideoInfo info)
        {
            int ch = Math.Max(1, info.AChannels);
            return ch == 1 ? 192 : ch == 2 ? 320 : 128 * ch;
        }

        // ---------------------------------------------------------------- comandos

        public static string Prefix(string input)
        {
            return "-hide_banner -y -i \"" + input + "\" -map 0:v:0 -map 0:a? -map_metadata 0 ";
        }

        public static bool IsWebm(string output)
        {
            return output.EndsWith(".webm", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Índice al principio en ambos formatos, para que empiece a reproducirse antes de bajar todo.</summary>
        public static string Tail(string output)
        {
            return (IsWebm(output) ? " -cues_to_front 1" : " -movflags +faststart") + " \"" + output + "\"";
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
        public static string HashArgs(string file, bool video, bool copy, string cmpPixFmt, string decoder)
        {
            string sel = video ? "-map 0:v:0" : "-map 0:a:0";
            string codec;
            if (copy) codec = video ? "-c:v copy" : "-c:a copy";
            else codec = video ? "-c:v rawvideo -pix_fmt " + cmpPixFmt : "-c:a pcm_s32le";
            string dec = decoder != null && video && !copy ? "-c:v " + decoder + " " : "";
            return "-hide_banner -nostdin " + dec + "-i \"" + file + "\" " + sel + " " + codec + " -f hash -hash md5 -";
        }
    }
}
