# MediaFlip

<img src="assets/logo.png" width="96" align="right" alt="MediaFlip">

Programa portable para Windows con dos pestañas, pensado para **no perder calidad**:

| Pestaña | Qué hace |
|---|---|
| **Flash → GIF / WebP / APNG** | Convierte `.swf` (renderizados con [Ruffle](https://ruffle.rs)) a GIF con un codificador propio **sin pérdida**: colores exactos, sin bandas, sin grano y sin parpadeo. También genera PNG animado (sin pérdida) y WebP animado. |
| **Video → MP4 / WebM** | Convierte `.mov` (y otros videos) a MP4 o WebM. Por defecto, **para subir a la web**: ligero, con bitrate máximo (16 000 kbps) y compatible con cualquier navegador. También tiene un modo **idéntico** sin pérdida, que **comprueba fotograma a fotograma** el resultado. |

Arrastra archivos a la ventana: los `.swf` van a la primera pestaña y los videos a la segunda.

## Descargar y usar

1. Descarga y descomprime `mediaflip.zip`. Dentro están `mediaflip.exe` y la carpeta `tools`, que tienen que ir juntos.
2. Abre `mediaflip.exe`. No hace falta instalar nada: Windows 10/11 ya trae .NET Framework. Si aparece "Windows protegió tu PC", pulsa **Más información → Ejecutar de todas formas**, porque el programa no está firmado.
3. Arrastra el archivo y pulsa **Convertir**. Los valores por defecto ya dan la mejor calidad.

En Linux funciona con Wine: `sudo pacman -S wine wine-mono` y luego `wine mediaflip.exe`.

### Flash → GIF

Por defecto: método **Sin pérdida**, FPS = los del SWF, sin interpolar y solo GIF. El GIF se guarda junto al SWF, y el registro dice cuántos fotogramas salieron idénticos al render original.
Cómo funciona y resultados: [docs/GIF.md](docs/GIF.md).

### Video → MP4 / WebM

Elige **MP4** o **WebM** en "Guardar como".
- **Para subir a la web** (por defecto): H.264 (MP4) o VP9 (WebM) de 8 bits, calidad CRF 16/18 (no se distingue del original) y **bitrate máximo** de 16 000 kbps, que puedes cambiar. Si el video ya cumple, se copia tal cual. Los videos HDR de iPhone pasan a SDR para que no se vean lavados.
- **Idéntico:** sin ninguna pérdida, con comprobación al terminar. Copia el video si el formato lo admite y, si no, lo comprime sin pérdida (en WebM conserva la transparencia). Puede pesar mucho y tener un bitrate enorme, así que es para guardar o editar, **no para subir a una web**.

Cómo funciona, limitaciones y resultados: [docs/VIDEO.md](docs/VIDEO.md).

## Línea de comandos

```
mediaflip.exe animacion.swf         abre la pestaña Flash con el archivo
mediaflip.exe video.mov             abre la pestaña de video con el archivo
mediaflip.exe --auto a.swf          convierte el SWF sin preguntar
  opciones SWF: --gifonly --webponly --pngonly --lossless --gifski --nointerp
                --nolimgif --nolimpng --gif60 --fps=N --limit=5,10
```

## Carpeta portable

```
mediaflip.exe
tools/
  ffmpeg.exe      https://www.gyan.dev/ffmpeg/builds/  (con libx264, libx265, libvpx y libopus)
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
  MovTab.cs        pestaña Video → MP4 / WebM: interfaz, estimación de peso, conversión y comprobación MD5
  MovPlan.cs       decisiones de la conversión (copia, códec sin pérdida, audio, color, transparencia)
  Support.cs       opciones y utilidades
assets/            icono (SVG, ICO, PNG)
docs/              explicación técnica de GIF y de video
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
