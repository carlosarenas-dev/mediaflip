// Prueba del codificador GIF sin pérdida (src/LosslessGif.cs) con animaciones sintéticas.
// Uso: dotnet run -c Release -- salida.gif <fotogramas> <fps> 0 <escena: 0 = degradado, 1 = colores planos tipo Flash>
// Después: python3 verify.py salida.gif  (decodifica con ffmpeg y compara píxel a píxel)
using System; using System.IO; using System.Collections.Generic;
class T {
  static void Main(string[] a) {
    int W = 320, H = 200, N = int.Parse(a[1]); int fps = int.Parse(a[2]);
    var outp = a[0];
    var frames = new List<int[]>();
    var rnd = new Random(1);
    for (int f = 0; f < N; f++) {
      var px = new int[W*H];
      for (int y=0;y<H;y++) for (int x=0;x<W;x++) {
        // degradado diagonal suave (miles de colores)
        int scene = int.Parse(a[4]);
        int r = (int)(40 + 180.0*x/W), g = (int)(60 + 150.0*y/H), b = (int)(200 - 120.0*(x+y)/(W+H));
        if (scene == 1) { r = 250; g = 236; b = 210; if (y > 150) { r = 90; g = 170; b = 70; } }
        // circulo con antialiasing que se mueve
        double cx = 40 + f*6, cy = 100 + 40*Math.Sin(f*0.3), d = Math.Sqrt((x-cx)*(x-cx)+(y-cy)*(y-cy));
        double al = Math.Max(0, Math.Min(1, 30.5 - d));
        // circulo con degradado radial interno
        int cr = scene == 1 ? 220 : (int)(255 - d*4), cg = scene == 1 ? 40 : 120, cb = scene == 1 ? 60 : (int)(40 + d*5);
        cr = Math.Max(0, Math.Min(255, cr)); cb = Math.Max(0, Math.Min(255, cb));
        r = (int)Math.Round(r*(1-al) + cr*al); g = (int)Math.Round(g*(1-al)+cg*al); b = (int)Math.Round(b*(1-al)+cb*al);
        // rectangulo plano que parpadea
        if (f % 10 < 5 && x > 250 && x < 300 && y > 20 && y < 60) { r=255; g=255; b=255; }
        px[y*W+x] = (r<<16)|(g<<8)|b;
      }
      frames.Add(px);
    }
    var ends = new List<int>();
    using (var fs = File.Create(outp)) {
      var enc = new MediaFlip.LosslessGif(fs, W, H, 0, 2);
      for (int f=0; f<N; f++) {
        int d = (int)Math.Round((f+1)*100.0/fps) - (int)Math.Round(f*100.0/fps);
        enc.AddFrame(frames[f], d);
        ends.Add(enc.SubFrames - 1);
      }
      enc.Finish();
      Console.WriteLine($"frames {enc.TotalFrames} exactos {enc.ExactFrames} subframes {enc.SubFrames} bytes {fs.Length}");
    }
    File.WriteAllLines(outp + ".ends", ends.ConvertAll(x => x.ToString()));
    using (var raw = File.Create(outp + ".src")) foreach (var px in frames) foreach (int c in px) { raw.WriteByte((byte)(c>>16)); raw.WriteByte((byte)(c>>8)); raw.WriteByte((byte)c); }
  }
}
