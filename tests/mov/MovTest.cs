// Prueba de la conversión MOV -> MP4 "Idéntico" (src/MovPlan.cs) con ffmpeg real.
// Uso: ./make_samples.sh && dotnet run -c Release -- samples/*.mov
// Convierte cada MOV, compara huellas MD5 de video y audio decodificados y muestra peso y etiquetas de color.
using System; using System.Diagnostics; using System.IO; using MediaFlip;
class H {
  static string Run(string args, out string stdout) {
    var p = Process.Start(new ProcessStartInfo("ffmpeg", args){UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true});
    var o = p.StandardOutput.ReadToEndAsync(); string e = p.StandardError.ReadToEnd(); p.WaitForExit(); stdout = o.Result.Trim(); return p.ExitCode==0 ? e : "ERROR " + e;
  }
  static void Main(string[] a) {
    foreach (var f in a) {
      string so; var info = MovPlan.Parse(Run("-hide_banner -i \"" + f + "\"", out so), new FileInfo(f).Length);
      var v = MovPlan.Identical(info); var au = MovPlan.Audio(info);
      string outp = Path.ChangeExtension(f, ".out.mp4");
      var sw = Stopwatch.StartNew();
      string r = Run(MovPlan.IdenticalCommand(info, f, outp, v, au), out so);
      if (r.StartsWith("ERROR")) { Console.WriteLine(Path.GetFileName(f) + ": FALLO\n" + r.Substring(Math.Max(0, r.Length-600))); continue; }
      string h1, h2; Run(MovPlan.HashArgs(f, true, v.Copy, v.CmpPixFmt), out h1); Run(MovPlan.HashArgs(outp, true, v.Copy, v.CmpPixFmt), out h2);
      string vres = h1 == h2 && h1.Length > 0 ? "VIDEO IDÉNTICO" : "video distinto (" + h1 + " vs " + h2 + ")";
      string ares = "";
      if (info.HasAudio) { string a1, a2; Run(MovPlan.HashArgs(f, false, au.Copy, null), out a1); Run(MovPlan.HashArgs(outp, false, au.Copy, null), out a2); ares = a1 == a2 && a1.Length>0 ? ", AUDIO IDÉNTICO" : ", audio distinto"; }
      string so2; var oinfo = MovPlan.Parse(Run("-hide_banner -i \"" + outp + "\"", out so2), new FileInfo(outp).Length);
      Console.WriteLine($"{Path.GetFileName(f),-24} {info.VCodec}/{info.PixFmt} -> {v.Describe}; {au.Describe}\n   {info.Size/1024} KB -> {oinfo.Size/1024} KB ({100.0*oinfo.Size/info.Size:0}%), {sw.Elapsed.TotalSeconds:0.0}s | {vres}{ares} | color in [{info.Prim}/{info.Trc}/{info.Space}/{info.Range}] out [{oinfo.Prim}/{oinfo.Trc}/{oinfo.Space}/{oinfo.Range}] {v.Note}");
    }
  }
}
