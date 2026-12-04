# MediaFlip

<img src="assets/logo.png" width="96" align="right" alt="MediaFlip">

Un solo programa portable para Windows con dos pestañas:

| Pestaña | Qué hace |
|---|---|
| **Flash → GIF / WebP / APNG** | Convierte archivos `.swf` (renderizados con [Ruffle](https://ruffle.rs)) a GIF, WebP animado y PNG animado sin pérdida. Interpolación a 60 fps, paleta/tramado ajustables, GIF con [gifski](https://gif.ski), límite de peso (5/10/15 MB u otro) y vista previa con zoom. |
| **MOV → MP4** | Convierte `.mov` (y otros videos) a MP4 con *copia exacta* sin re-codificar, calidad fija (CRF) o peso objetivo en 2 pasadas. Conserva el color (BT.709, 10 bits). |

Arrastra archivos a la ventana: los `.swf` van a la primera pestaña y los videos a la segunda.

## Uso

```
mediaflip.exe                       abre la app
mediaflip.exe animacion.swf         abre la pestaña Flash con el archivo
mediaflip.exe video.mov             abre la pestaña MOV → MP4 con el video
mediaflip.exe --auto --gifonly a.swf   convierte sin preguntar (opciones: --auto --gifonly --webponly
                                       --pngonly --nointerp --nolimgif --nolimpng --gif60 --fps=N --limit=5,10)
```

## Carpeta portable

```
mediaflip.exe
tools/
  ffmpeg.exe      (https://www.gyan.dev/ffmpeg/builds/)
  exporter.exe    (exportador de Ruffle: https://github.com/ruffle-rs/ruffle/releases)
  gifski.exe      (https://gif.ski)
```

Los `.exe` de `tools/` no se suben al repositorio por su tamaño: descárgalos y déjalos en esa carpeta.

## Compilar

Necesitas el [SDK de .NET](https://dotnet.microsoft.com/download). Compila para .NET Framework 4 (incluido en Windows 10/11, no hace falta instalar nada para ejecutarlo).

```
build.bat        (Windows)
./build.sh       (Linux/macOS)
```

El código está en `src/`, el icono (SVG + ICO) en `assets/`.
