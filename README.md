# MediaFlip

<img src="assets/logo.png" width="96" align="right" alt="MediaFlip">

Programa portable para Windows con dos pestañas, pensado para **no perder calidad**:

| Pestaña | Qué hace |
|---|---|
| **Flash → GIF / WebP / APNG** | Convierte `.swf` (renderizados con [Ruffle](https://ruffle.rs)) a GIF con un codificador propio **sin pérdida**: colores exactos, sin bandas, sin grano y sin parpadeo. También genera PNG animado (sin pérdida) y WebP animado. |
| **MOV → MP4** | Convierte `.mov` a MP4 **idéntico** al original: copia el video si ya está en H.264/HEVC, o lo comprime sin pérdida si es ProRes, Animation, etc. Mantiene los colores y **comprueba fotograma a fotograma** que el resultado es idéntico. |

Arrastra archivos a la ventana: los `.swf` van a la primera pestaña y los videos a la segunda.

## Descargar y usar

1. Descarga y descomprime `mediaflip.zip`. Dentro están `mediaflip.exe` y la carpeta `tools`, que tienen que ir juntos.
2. Abre `mediaflip.exe`. No hace falta instalar nada: Windows 10/11 ya trae .NET Framework. Si aparece "Windows protegió tu PC", pulsa **Más información → Ejecutar de todas formas**, porque el programa no está firmado.
3. Arrastra el archivo y pulsa **Convertir**. Los valores por defecto ya dan la mejor calidad.

En Linux funciona con Wine: `sudo pacman -S wine wine-mono` y luego `wine mediaflip.exe`.

### Flash → GIF

Por defecto: método **Sin pérdida**, FPS = los del SWF, sin interpolar y solo GIF. El GIF se guarda junto al SWF, y el registro dice cuántos fotogramas salieron idénticos al render original.
Cómo funciona y resultados: [docs/GIF.md](docs/GIF.md).

### MOV → MP4

Por defecto: modo **Idéntico** con comprobación al terminar.
- MOV de iPhone, Mac o cámara (H.264/HEVC): copia exacta, instantánea, mismo peso y mismos colores.
- ProRes, Animation, PNG, sin comprimir: compresión sin pérdida. Píxeles idénticos y normalmente bastante menos peso, pero solo lo reproducen VLC, mpv, DaVinci o Premiere. Para compartir, usa **Visualmente idéntico**: a simple vista no se distingue, es mucho más ligero y se reproduce en todas partes.

Cómo funciona, limitaciones y resultados: [docs/MOV.md](docs/MOV.md).

## Línea de comandos

```
mediaflip.exe animacion.swf         abre la pestaña Flash con el archivo
mediaflip.exe video.mov             abre la pestaña MOV → MP4 con el video
mediaflip.exe --auto a.swf          convierte el SWF sin preguntar
  opciones SWF: --gifonly --webponly --pngonly --lossless --gifski --nointerp
                --nolimgif --nolimpng --gif60 --fps=N --limit=5,10
```

## Carpeta portable

```
mediaflip.exe
tools/
  ffmpeg.exe      https://www.gyan.dev/ffmpeg/builds/  (con libx264 y libx265)
  exporter.exe    exportador de Ruffle: https://github.com/ruffle-rs/ruffle/releases
  gifski.exe      https://gif.ski  (solo para el método "gifski")
```

Los `.exe` de `tools/` no se suben al repositorio porque ffmpeg pesa más de 200 MB. El zip ya los incluye.

## Código

```
src/
  Program.cs       ventana principal, pestañas y reparto de archivos arrastrados
  Theme.cs         estilo: colores, tarjetas, botones, cabecera con pestañas
  SwfTab.cs        pestaña Flash: render con Ruffle, interpolación, GIF/APNG/WebP, límites de peso, vista previa
  LosslessGif.cs   codificador GIF sin pérdida (paletas locales + subfotogramas + LZW)
  MovTab.cs        pestaña MOV → MP4: interfaz, estimación de peso, conversión y comprobación MD5
  MovPlan.cs       decisiones de la conversión idéntica (copia, códec sin pérdida, audio, color)
  Support.cs       opciones y utilidades
assets/            icono (SVG, ICO, PNG)
docs/              explicación técnica de GIF y MOV
tests/             pruebas que verifican con ffmpeg que los resultados son idénticos
```

## Compilar

Necesitas el [SDK de .NET](https://dotnet.microsoft.com/download). Compila para .NET Framework 4, así que el exe funciona en cualquier Windows 10/11 sin instalar nada.

```
build.bat        (Windows)
./build.sh       (Linux/macOS)
```

Para crear el zip portable, desde la carpeta del proyecto:

```
bsdtar -a -cf ../mediaflip.zip -s ',^,mediaflip/,' mediaflip.exe tools/*.exe
```
