import sys, subprocess, math
gif = sys.argv[1]; W, H = 320, 200
ends = [int(x) for x in open(gif + '.ends').read().split()]
src = open(gif + '.src', 'rb').read()
dec = subprocess.run(['ffmpeg', '-v', 'error', '-i', gif, '-fps_mode', 'passthrough', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-'], capture_output=True).stdout
fs = W * H * 3
nd = len(dec) // fs
exact = 0; psnrs = []; maxe = 0; badpx = []
for i, e in enumerate(ends):
    a = src[i*fs:(i+1)*fs]; b = dec[e*fs:(e+1)*fs]
    if a == b: exact += 1; psnrs.append(99); badpx.append(0); continue
    se = 0; bad = 0; m = 0
    for k in range(0, fs, 3):
        d = max(abs(a[k]-b[k]), abs(a[k+1]-b[k+1]), abs(a[k+2]-b[k+2]))
        if d: bad += 1; m = max(m, d)
        se += (a[k]-b[k])**2 + (a[k+1]-b[k+1])**2 + (a[k+2]-b[k+2])**2
    maxe = max(maxe, m); badpx.append(bad)
    psnrs.append(10*math.log10(255*255/(se/fs)) if se else 99)
print(f"{gif}: decodificados {nd} subframes, exactos {exact}/{len(ends)}, PSNR min {min(psnrs):.1f} media {sum(psnrs)/len(psnrs):.1f} dB, error max {maxe}, px distintos medio {sum(badpx)/len(badpx)/(W*H)*100:.2f}%")
