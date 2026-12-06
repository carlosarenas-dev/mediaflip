# Pruebas

Comprueban que los resultados son idénticos de verdad, decodificándolos con ffmpeg. Necesitan el SDK de .NET y `ffmpeg` en el PATH; funcionan en Linux, macOS y Windows.

## GIF sin pérdida (`gif/`)

```
cd gif
dotnet run -c Release -- plana.gif 40 24 0 1     # escena tipo Flash: colores planos con bordes suavizados
dotnet run -c Release -- degradado.gif 40 24 0 0 # peor caso: degradado a pantalla completa + objeto en movimiento
python3 verify.py plana.gif
```

`verify.py` decodifica el GIF con ffmpeg, toma la imagen que se ve al final de cada fotograma y la compara con el original. Mide cuántos fotogramas salen idénticos, el PSNR y el error máximo.

## Video → MP4 / WebM idéntico (`mov/`)

```
cd mov
./make_samples.sh                       # H.264+PCM, ProRes 422 HQ, ProRes 4444, Animation, PNG, sin comprimir, HEVC 10 bits
dotnet run -c Release -- samples/*.mov            # modo Idéntico, a MP4 y a WebM
dotnet run -c Release -- --web samples/*.mov      # modo Para web: bitrate (máx. 16000 kbps), peso y PSNR
dotnet run -c Release -- --size samples/*.mov     # modo Peso exacto: tamaño, mismo formato y etiquetas de color, PSNR
```

Por cada MOV usa la misma lógica que la app (`src/MovPlan.cs`): convierte a MP4 y a WebM, compara la huella MD5 del video (con transparencia, si la hay) y del audio decodificados, y muestra el peso y las etiquetas de color antes y después.
