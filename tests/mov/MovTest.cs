// Prueba de la conversión "Idéntico" a MP4 y WebM (src/MovPlan.cs) con ffmpeg real.
// Uso: ./make_samples.sh && dotnet run -c Release -- samples/*.mov
//      dotnet run -c Release -- --web samples/*.mov      (modo "Para web": bitrate máximo 16000 kbps, peso y PSNR)
// Convierte cada MOV a los dos formatos, compara huellas MD5 de video (con transparencia si la hay)
// y audio decodificados, y muestra peso y etiquetas de color.
using System; using System.Diagnostics; using System.IO; using MediaFlip;

class MovTest
{
    static string Run(string args, out string stdout)
    {
        var p = Process.Start(new ProcessStartInfo("ffmpeg", args) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true });
        var o = p.StandardOutput.ReadToEndAsync();
        string e = p.StandardError.ReadToEnd();
        p.WaitForExit();
        stdout = o.Result.Trim();
        return p.ExitCode == 0 ? e : "ERROR " + e;
    }

    static void Main(string[] a)
    {
        if (a.Length > 0 && a[0] == "--web") { Web(a); return; }
        if (a.Length > 0 && a[0] == "--size") { Size(a); return; }
        int fails = 0;
        foreach (var f in a)
        foreach (bool webm in new[] { false, true })
        {
            string so;
            var info = MovPlan.Parse(Run("-hide_banner -i \"" + f + "\"", out so), new FileInfo(f).Length);
            var v = MovPlan.Identical(info, webm);
            var au = MovPlan.Audio(info, webm);
            string outp = Path.ChangeExtension(f, webm ? ".out.webm" : ".out.mp4");
            var sw = Stopwatch.StartNew();
            string r = Run(MovPlan.IdenticalCommand(info, f, outp, v, au), out so);
            if (r.StartsWith("ERROR")) { fails++; Console.WriteLine(Path.GetFileName(f) + " -> " + (webm ? "WebM" : "MP4") + ": FALLO\n" + r.Substring(Math.Max(0, r.Length - 600))); continue; }
            double secs = sw.Elapsed.TotalSeconds;

            string h1, h2;
            Run(MovPlan.HashArgs(f, true, v.Copy, v.CmpPixFmt, null), out h1);
            Run(MovPlan.HashArgs(outp, true, v.Copy, v.CmpPixFmt, v.CmpDecoder), out h2);
            bool vOk = h1 == h2 && h1.Length > 0;
            string res = vOk ? "VIDEO IDÉNTICO" : "VIDEO DISTINTO";
            if (!vOk && v.Exact) fails++;
            if (info.HasAudio)
            {
                if (au.Exact)
                {
                    string a1, a2;
                    Run(MovPlan.HashArgs(f, false, au.Copy, null, null), out a1);
                    Run(MovPlan.HashArgs(outp, false, au.Copy, null, null), out a2);
                    bool aOk = a1 == a2 && a1.Length > 0;
                    if (!aOk) fails++;
                    res += aOk ? ", AUDIO IDÉNTICO" : ", AUDIO DISTINTO";
                }
                else res += ", audio con pérdida (" + au.Describe + ")";
            }
            string so2;
            var o = MovPlan.Parse(Run("-hide_banner -i \"" + outp + "\"", out so2), new FileInfo(outp).Length);
            Console.WriteLine($"{Path.GetFileName(f),-22} -> {(webm ? "WebM" : "MP4 "),-4} {info.VCodec}/{info.PixFmt}: {v.Describe}");
            Console.WriteLine($"   {info.Size / 1024} KB -> {o.Size / 1024} KB ({100.0 * o.Size / info.Size:0}%), {secs:0.0}s | {res} | color [{info.Prim}/{info.Trc}/{info.Space}/{info.Range}] -> [{o.Prim}/{o.Trc}/{o.Space}/{o.Range}] {v.Note}");
        }
        Console.WriteLine(fails == 0 ? "\nTODO CORRECTO" : "\nFALLOS: " + fails);
        Environment.Exit(fails == 0 ? 0 : 1);
    }

    static void Web(string[] a)
    {
        const int cap = 16000;
        for (int k = 1; k < a.Length; k++)
        foreach (bool webm in new[] { false, true })
        {
            string f = a[k], so;
            var info = MovPlan.Parse(Run("-hide_banner -i \"" + f + "\"", out so), new FileInfo(f).Length);
            string outp = Path.ChangeExtension(f, webm ? ".web.webm" : ".web.mp4");
            int akbps;
            var au = MovPlan.WebAudio(info, webm, out akbps);
            var v = MovPlan.Web(info, webm, webm ? 18 : 16, cap, akbps);
            string r = "", cmd = "";
            foreach (var c in MovPlan.WebCommands(f, outp, v, au, Path.Combine(Path.GetTempPath(), "mft_pass"))) { cmd = c; r = Run(c, out so); if (r.StartsWith("ERROR")) break; }
            if (r.StartsWith("ERROR")) { Console.WriteLine(Path.GetFileName(f) + ": FALLO\n" + cmd + "\n" + r.Substring(Math.Max(0, r.Length - 700))); continue; }
            string pf = info.PixFmt;
            bool isRgb = pf.Contains("rgb") || pf.Contains("bgr") || pf.StartsWith("gbr") || pf.Contains("argb");
            string ps = info.IsHdr ? "" : Psnr(f, outp, isRgb, pf.StartsWith("yuvj") || info.Range == "pc");
            var m = System.Text.RegularExpressions.Regex.Match(ps, @"average:([\d.]+|inf)");
            var o = MovPlan.Parse(Run("-hide_banner -i \"" + outp + "\"", out so), new FileInfo(outp).Length);
            string prof = System.Text.RegularExpressions.Regex.Match(Run("-hide_banner -i \"" + outp + "\"", out so), @"Video: (\w+ \([^)]*\))").Groups[1].Value;
            Console.WriteLine($"{Path.GetFileName(f),-22} -> {(webm ? "WebM" : "MP4 ")} {MovPlan.SourceKbps(info),6} kbps -> {MovPlan.SourceKbps(o),6} kbps {(MovPlan.SourceKbps(o) <= cap ? "OK " : "PASA")} | {info.Size / 1024} KB -> {o.Size / 1024} KB | PSNR {(info.IsHdr ? "n/a (HDR→SDR)" : m.Success ? m.Groups[1].Value : "?")} | {prof} {o.PixFmt} [{o.Prim}/{o.Trc}/{o.Space}/{o.Range}]\n   {v.Describe}; {au.Describe}");
        }
    }

    // Modo "peso exacto": 2 pasadas a 1/4 del peso original. Comprueba el tamaño, que el formato de color sea el del
    // original (profundidad, submuestreo, etiquetas, HDR) y el PSNR por canal comparando en el formato del original.
    static void Size(string[] a)
    {
        int fails = 0;
        for (int k = 1; k < a.Length; k++)
        foreach (bool webm in new[] { false, true })
        {
            string f = a[k], so;
            var info = MovPlan.Parse(Run("-hide_banner -i \"" + f + "\"", out so), new FileInfo(f).Length);
            string outp = Path.ChangeExtension(f, webm ? ".size.webm" : ".size.mp4");
            double mb = Math.Max(0.3, info.Size / 1048576.0 / 4);
            int vk = (int)(mb * 8 * 1024 * 0.985 / info.Dur - (info.HasAudio ? 192 : 0));
            string aud = !info.HasAudio ? "-an" : webm ? "-c:a libopus -b:a 192k" : "-c:a aac -b:a 192k";
            string r = "", cmd = "";
            foreach (var c in MovPlan.SizeCommands(info, f, outp, vk, aud, Path.Combine(Path.GetTempPath(), "mft_pass"))) { cmd = c; r = Run(c, out so); if (r.StartsWith("ERROR")) break; }
            if (r.StartsWith("ERROR")) { fails++; Console.WriteLine(Path.GetFileName(f) + ": FALLO\n" + cmd + "\n" + r.Substring(Math.Max(0, r.Length - 700))); continue; }
            var o = MovPlan.Parse(Run("-hide_banner -i \"" + outp + "\"", out so), new FileInfo(outp).Length);
            bool rgb = MovPlan.IsRgb(info.PixFmt);
            string cmp = rgb ? (o.PixFmt.Contains("10") || o.PixFmt.Contains("12") ? "gbrp16le" : "gbrp") : o.PixFmt.Replace("yuva", "yuv");
            string ps = Run("-hide_banner -i \"" + f + "\" -i \"" + outp + "\" -lavfi \"[0:v]settb=AVTB,setpts=N,format=" + cmp + "[a];[1:v]settb=AVTB,setpts=N,format=" + cmp + "[b];[a][b]psnr\" -f null -", out so);
            var m = System.Text.RegularExpressions.Regex.Match(ps, @"PSNR (\w):([\d.]+|inf) (\w):([\d.]+|inf) (\w):([\d.]+|inf)");
            string tin = $"{info.Prim}/{info.Trc}/{info.Space}/{(info.Range == "" && o.Range == "tv" ? "tv" : info.Range)}", tout = $"{o.Prim}/{o.Trc}/{o.Space}/{o.Range}";
            bool tagsOk = rgb || tin == tout;
            if (!tagsOk) fails++;
            Console.WriteLine($"{Path.GetFileName(f),-22} -> {(webm ? "WebM" : "MP4 ")} {mb,5:0.00} MB pedido -> {o.Size / 1048576.0,5:0.00} MB | {info.PixFmt} -> {o.PixFmt} | color [{tin}] -> [{tout}] {(tagsOk ? "OK" : "DISTINTO")} | PSNR {(m.Success ? m.Groups[1].Value + " " + m.Groups[2].Value + " " + m.Groups[3].Value + " " + m.Groups[4].Value + " " + m.Groups[5].Value + " " + m.Groups[6].Value : "?")}");
        }
        Console.WriteLine(fails == 0 ? "\nTODO CORRECTO" : "\nFALLOS: " + fails);
    }

    // PSNR de los píxeles. Los dos videos se vuelcan a YUV 4:2:0 de 8 bits crudo (el original, convertido como hace la
    // app: BT.709 rango TV) y se comparan sin etiquetas, para que ffmpeg no aplique conversiones automáticas a ninguno.
    static string Psnr(string src, string outp, bool rgb, bool fullRange)
    {
        string so, tmp = Path.GetTempPath();
        string a = Path.Combine(tmp, "mft_a.yuv"), b = Path.Combine(tmp, "mft_b.yuv");
        var wh = System.Text.RegularExpressions.Regex.Match(Run("-hide_banner -i \"" + outp + "\"", out so), @"Video:.*?, (\d{2,5})x(\d{2,5})");
        string size = wh.Groups[1].Value + "x" + wh.Groups[2].Value;
        // RGB → YUV BT.709 (como la app); YUV solo cambia profundidad, submuestreo y rango, nunca la matriz
        string refVf = rgb ? "scale=out_color_matrix=bt709:out_range=tv:flags=accurate_rnd+full_chroma_int,format=yuv420p"
                           : "scale=in_range=" + (fullRange ? "pc" : "tv") + ":out_range=tv:flags=accurate_rnd+full_chroma_int,format=yuv420p";
        Run("-hide_banner -y -i \"" + outp + "\" -map 0:v:0 -pix_fmt yuv420p -f rawvideo \"" + a + "\"", out so);
        Run("-hide_banner -y -i \"" + src + "\" -map 0:v:0 -vf " + refVf + " -f rawvideo \"" + b + "\"", out so);
        string r = Run("-hide_banner -f rawvideo -pix_fmt yuv420p -s " + size + " -i \"" + a + "\" -f rawvideo -pix_fmt yuv420p -s " + size + " -i \"" + b + "\" -lavfi psnr -f null -", out so);
        File.Delete(a); File.Delete(b);
        return r;
    }
}
