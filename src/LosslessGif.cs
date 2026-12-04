using System;
using System.Collections.Generic;
using System.IO;

namespace MediaFlip
{
    /// <summary>
    /// Codificador de GIF animado "sin pérdida".
    ///
    /// Un GIF solo admite 256 colores por imagen, pero cada imagen (fotograma) puede llevar su propia
    /// paleta local y un color transparente que deja ver lo que ya había debajo. Aprovechando eso:
    ///   1. En cada fotograma solo se escriben los píxeles que cambian respecto a lo que ya se ve
    ///      (el resto queda transparente), así que el fondo estático conserva sus colores exactos.
    ///   2. Si lo que cambia tiene 255 colores o menos, se escribe exacto, sin tramado ni cuantización.
    ///   3. Si tiene más, el fotograma se parte en varios subfotogramas, cada uno con su paleta:
    ///      primero una aproximación (sin tramado: nada de grano) y luego correcciones con los colores
    ///      exactos, hasta que el fotograma queda idéntico al original.
    /// Los navegadores convierten los retardos de 0-1 centésimas en 10, así que cada subfotograma dura
    /// al menos 2 cs: los que caben en la duración del fotograma marcan cuánto se puede corregir.
    /// Lo que no da tiempo a corregir se corrige en los fotogramas siguientes.
    /// </summary>
    internal sealed class LosslessGif
    {
        private sealed class SubFrame
        {
            public int X, Y, W, H, Colors, Delay;
            public int[] Palette;
            public byte[] Indices;
        }

        private readonly Stream s;
        private readonly int width, height;
        private readonly int minDelay;
        private readonly int[] canvas;       // lo que se ve en pantalla (-1 = desconocido)
        private SubFrame pending;            // el último subfotograma aún no escrito (para sumarle retardo)

        public int TotalFrames, ExactFrames, SubFrames;
        private const long ErrCap = 3000;

        /// <param name="loops">0 = repetir siempre; N = número de repeticiones (como ffmpeg -loop).</param>
        /// <param name="minDelay">retardo mínimo por subfotograma en centésimas (2 para navegadores).</param>
        public LosslessGif(Stream output, int w, int h, int loops, int minDelay)
        {
            s = output;
            width = w;
            height = h;
            this.minDelay = Math.Max(1, minDelay);
            canvas = new int[w * h];
            for (int i = 0; i < canvas.Length; i++) canvas[i] = -1;

            WriteAscii("GIF89a");
            WriteU16(w);
            WriteU16(h);
            s.WriteByte(0x70);   // sin paleta global, 8 bits por canal
            s.WriteByte(0);      // fondo
            s.WriteByte(0);      // proporción
            if (loops >= 0)
            {
                s.WriteByte(0x21); s.WriteByte(0xFF); s.WriteByte(11);
                WriteAscii("NETSCAPE2.0");
                s.WriteByte(3); s.WriteByte(1);
                WriteU16(loops);
                s.WriteByte(0);
            }
        }

        /// <summary>Añade un fotograma (píxeles RGB 0xRRGGBB, ancho*alto) que dura delayCs centésimas.</summary>
        public void AddFrame(int[] target, int delayCs)
        {
            TotalFrames++;
            delayCs = Math.Max(minDelay, delayCs);
            int budget = Math.Max(1, delayCs / minDelay);
            int remaining = delayCs;

            var diff = new List<int>();
            for (int i = 0; i < target.Length; i++)
                if (canvas[i] != target[i]) diff.Add(i);

            if (diff.Count == 0)
            {
                // nada cambia: se alarga lo que ya está en pantalla
                if (pending != null) pending.Delay += delayCs;
                else Emit(new List<int> { 0 }, target, null, delayCs, true);
                ExactFrames++;
                return;
            }

            for (int used = 0; diff.Count > 0 && used < budget; used++)
            {
                var hist = Histogram(target, diff);
                int delay = minDelay;
                remaining -= delay;

                if (hist.Count <= 255)
                {
                    // exacto
                    Emit(diff, target, null, delay, false);
                    diff.Clear();
                }
                else
                {
                    // pasada de refinamiento: paleta de 255 colores para lo que falta (sin tramado);
                    // solo se escriben los píxeles que quedan más cerca de su color real que antes.
                    var weights = new Dictionary<int, long>();
                    foreach (int i in diff)
                    {
                        int c = target[i], cur = canvas[i];
                        long w = cur < 0 ? 1 + ErrCap : 1 + Math.Min(ErrCap, Dist(cur, c));
                        long old;
                        weights.TryGetValue(c, out old);
                        weights[c] = old + w;
                    }
                    int[] pal = MedianCut(weights, 255);
                    var map = new Dictionary<int, int>();
                    var write = new List<int>();
                    foreach (int i in diff)
                    {
                        int c = target[i], k;
                        if (!map.TryGetValue(c, out k)) { k = pal[Nearest(pal, c)]; map[c] = k; }
                        int cur = canvas[i];
                        if (cur < 0 || Dist(k, c) < Dist(cur, c)) write.Add(i);
                    }
                    if (write.Count == 0) break;
                    Emit(write, target, delegate (int c) { return map[c]; }, delay, false);
                    diff = Residual(diff, target);
                }
            }
            if (pending != null) pending.Delay += remaining;
            if (diff.Count == 0) ExactFrames++;
        }

        public void Finish()
        {
            Flush();
            s.WriteByte(0x3B);
            s.Flush();
        }

        // ---------------------------------------------------------------- subfotogramas

        private List<int> Residual(List<int> diff, int[] target)
        {
            var r = new List<int>();
            foreach (int i in diff) if (canvas[i] != target[i]) r.Add(i);
            return r;
        }

        private static Dictionary<int, int> Histogram(int[] target, List<int> pixels)
        {
            var h = new Dictionary<int, int>();
            foreach (int i in pixels)
            {
                int c = target[i], n;
                h.TryGetValue(c, out n);
                h[c] = n + 1;
            }
            return h;
        }

        /// <summary>Escribe los píxeles indicados (con su color, o el que diga map) y deja transparente el resto del rectángulo.</summary>
        private void Emit(List<int> pixels, int[] target, Func<int, int> map, int delay, bool empty)
        {
            int x0 = width, y0 = height, x1 = -1, y1 = -1;
            foreach (int i in pixels)
            {
                int x = i % width, y = i / width;
                if (x < x0) x0 = x;
                if (x > x1) x1 = x;
                if (y < y0) y0 = y;
                if (y > y1) y1 = y;
            }
            var f = new SubFrame { X = x0, Y = y0, W = x1 - x0 + 1, H = y1 - y0 + 1, Delay = delay };
            var index = new Dictionary<int, int>();
            var pal = new List<int>();
            if (!empty)
            {
                foreach (int i in pixels)
                {
                    int c = map != null ? map(target[i]) : target[i];
                    if (!index.ContainsKey(c)) { index[c] = pal.Count; pal.Add(c); }
                }
            }
            f.Colors = pal.Count;
            f.Palette = pal.ToArray();
            byte trans = (byte)pal.Count;
            f.Indices = new byte[f.W * f.H];
            for (int k = 0; k < f.Indices.Length; k++) f.Indices[k] = trans;
            if (!empty)
            {
                foreach (int i in pixels)
                {
                    int c = map != null ? map(target[i]) : target[i];
                    f.Indices[(i / width - y0) * f.W + (i % width - x0)] = (byte)index[c];
                    canvas[i] = c;
                }
            }
            Flush();
            pending = f;
            SubFrames++;
        }

        private void Flush()
        {
            if (pending == null) return;
            SubFrame f = pending;
            pending = null;

            int bits = 1;
            while ((1 << bits) < f.Colors + 1) bits++;
            int trans = f.Colors;

            // extensión de control: no desechar (1), con transparencia
            s.WriteByte(0x21); s.WriteByte(0xF9); s.WriteByte(4);
            s.WriteByte((1 << 2) | 1);
            int d = f.Delay;
            while (d > 65535) d = 65535;
            WriteU16(d);
            s.WriteByte((byte)trans);
            s.WriteByte(0);

            // descriptor de imagen con paleta local
            s.WriteByte(0x2C);
            WriteU16(f.X); WriteU16(f.Y); WriteU16(f.W); WriteU16(f.H);
            s.WriteByte((byte)(0x80 | (bits - 1)));
            for (int k = 0; k < (1 << bits); k++)
            {
                int c = k < f.Palette.Length ? f.Palette[k] : 0;
                s.WriteByte((byte)(c >> 16)); s.WriteByte((byte)(c >> 8)); s.WriteByte((byte)c);
            }
            WriteLzw(f.Indices, Math.Max(2, bits));
        }

        // ---------------------------------------------------------------- paleta aproximada

        private static int Dist(int a, int b)
        {
            int dr = ((a >> 16) & 255) - ((b >> 16) & 255);
            int dg = ((a >> 8) & 255) - ((b >> 8) & 255);
            int db = (a & 255) - (b & 255);
            return 2 * dr * dr + 4 * dg * dg + 3 * db * db;
        }

        private static int Nearest(int[] pal, int c)
        {
            int best = 0, bd = int.MaxValue;
            for (int k = 0; k < pal.Length; k++)
            {
                int d = Dist(pal[k], c);
                if (d < bd) { bd = d; best = k; if (d == 0) break; }
            }
            return best;
        }

        private sealed class Box
        {
            public int Start, End;   // [Start, End)
            public double Err;
            public int Axis;
        }

        /// <summary>Corte por la mediana ponderado: divide siempre la caja con más error.</summary>
        private static int[] MedianCut(Dictionary<int, long> hist, int max)
        {
            int n = hist.Count;
            var cols = new int[n];
            var cnt = new long[n];
            int p = 0;
            foreach (var kv in hist) { cols[p] = kv.Key; cnt[p] = kv.Value; p++; }

            var boxes = new List<Box>();
            var first = new Box { Start = 0, End = n };
            Measure(first, cols, cnt);
            boxes.Add(first);

            while (boxes.Count < max)
            {
                Box b = null;
                foreach (var x in boxes) if (x.End - x.Start > 1 && x.Err > 0 && (b == null || x.Err > b.Err)) b = x;
                if (b == null) break;

                int shift = b.Axis == 0 ? 16 : b.Axis == 1 ? 8 : 0;
                int len = b.End - b.Start;
                var keys = new int[len];
                for (int k = 0; k < len; k++) keys[k] = (cols[b.Start + k] >> shift) & 255;
                var cs = new int[len];
                var ns = new long[len];
                Array.Copy(cols, b.Start, cs, 0, len);
                Array.Copy(cnt, b.Start, ns, 0, len);
                var order = new int[len];
                for (int k = 0; k < len; k++) order[k] = k;
                Array.Sort(keys, order);
                long total = 0;
                for (int k = 0; k < len; k++) { cols[b.Start + k] = cs[order[k]]; cnt[b.Start + k] = ns[order[k]]; total += ns[order[k]]; }

                long acc = 0;
                int cut = b.Start + 1;
                for (int k = b.Start; k < b.End - 1; k++)
                {
                    acc += cnt[k];
                    cut = k + 1;
                    if (acc * 2 >= total) break;
                }
                var nb = new Box { Start = cut, End = b.End };
                b.End = cut;
                Measure(b, cols, cnt);
                Measure(nb, cols, cnt);
                boxes.Add(nb);
            }

            var pal = new int[boxes.Count];
            for (int k = 0; k < boxes.Count; k++) pal[k] = Representative(boxes[k], cols, cnt);
            return pal;
        }

        private static void Measure(Box b, int[] cols, long[] cnt)
        {
            double w = 0, sr = 0, sg = 0, sb = 0, qr = 0, qg = 0, qb = 0;
            for (int k = b.Start; k < b.End; k++)
            {
                int c = cols[k];
                double n = cnt[k], r = (c >> 16) & 255, g = (c >> 8) & 255, bl = c & 255;
                w += n; sr += n * r; sg += n * g; sb += n * bl; qr += n * r * r; qg += n * g * g; qb += n * bl * bl;
            }
            double vr = 2 * (qr - sr * sr / w), vg = 4 * (qg - sg * sg / w), vb = 3 * (qb - sb * sb / w);
            b.Err = vr + vg + vb;
            b.Axis = vg >= vr && vg >= vb ? 1 : vr >= vb ? 0 : 2;
        }

        /// <summary>El color dominante si es mayoría (así las zonas planas quedan exactas); si no, la media.</summary>
        private static int Representative(Box b, int[] cols, long[] cnt)
        {
            long w = 0, top = 0;
            double sr = 0, sg = 0, sb = 0;
            int topColor = cols[b.Start];
            for (int k = b.Start; k < b.End; k++)
            {
                int c = cols[k];
                long n = cnt[k];
                w += n;
                sr += (double)n * ((c >> 16) & 255); sg += (double)n * ((c >> 8) & 255); sb += (double)n * (c & 255);
                if (n > top) { top = n; topColor = c; }
            }
            if (top * 2 >= w) return topColor;
            int r = (int)Math.Round(sr / w), g = (int)Math.Round(sg / w), bl = (int)Math.Round(sb / w);
            int mean = (r << 16) | (g << 8) | bl;
            // usa el color real más cercano a la media
            int best = topColor, bd = int.MaxValue;
            for (int k = b.Start; k < b.End; k++)
            {
                int d = Dist(cols[k], mean);
                if (d < bd) { bd = d; best = cols[k]; }
            }
            return best;
        }

        // ---------------------------------------------------------------- LZW

        private void WriteLzw(byte[] data, int minCode)
        {
            s.WriteByte((byte)minCode);
            var blocks = new BlockWriter(s);
            int clear = 1 << minCode, eoi = clear + 1;
            int codeSize = minCode + 1, next = eoi + 1;
            var dict = new Dictionary<int, int>(4096);

            blocks.Write(clear, codeSize);
            int prefix = data[0];
            for (int i = 1; i < data.Length; i++)
            {
                int k = data[i];
                int key = (prefix << 8) | k;
                int code;
                if (dict.TryGetValue(key, out code))
                {
                    prefix = code;
                    continue;
                }
                blocks.Write(prefix, codeSize);
                if (next < 4096)
                {
                    dict[key] = next++;
                    if (next > (1 << codeSize) && codeSize < 12) codeSize++;
                }
                else
                {
                    blocks.Write(clear, codeSize);
                    dict.Clear();
                    codeSize = minCode + 1;
                    next = eoi + 1;
                }
                prefix = k;
            }
            blocks.Write(prefix, codeSize);
            blocks.Write(eoi, codeSize);
            blocks.Finish();
        }

        private sealed class BlockWriter
        {
            private readonly Stream s;
            private readonly byte[] buf = new byte[255];
            private int len, bitBuf, bitCount;

            public BlockWriter(Stream s) { this.s = s; }

            public void Write(int code, int size)
            {
                bitBuf |= code << bitCount;
                bitCount += size;
                while (bitCount >= 8)
                {
                    Put((byte)bitBuf);
                    bitBuf >>= 8;
                    bitCount -= 8;
                }
            }

            private void Put(byte b)
            {
                buf[len++] = b;
                if (len == 255) FlushBlock();
            }

            private void FlushBlock()
            {
                if (len == 0) return;
                s.WriteByte((byte)len);
                s.Write(buf, 0, len);
                len = 0;
            }

            public void Finish()
            {
                if (bitCount > 0) { Put((byte)bitBuf); bitBuf = 0; bitCount = 0; }
                FlushBlock();
                s.WriteByte(0);
            }
        }

        private void WriteU16(int v)
        {
            s.WriteByte((byte)v);
            s.WriteByte((byte)(v >> 8));
        }

        private void WriteAscii(string t)
        {
            foreach (char c in t) s.WriteByte((byte)c);
        }
    }
}
