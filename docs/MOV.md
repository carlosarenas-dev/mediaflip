# MOV → MP4 idéntico

## La idea

"Idéntico" y "pesar menos" solo van juntos hasta cierto punto:

- Si el video del MOV ya está en un códec que admite MP4 (**H.264, HEVC, AV1, VP9, MPEG-4**), lo mejor posible es **copiarlo tal cual**: los mismos bytes, cero pérdida, los mismos colores, en segundos. Cualquier forma de hacerlo más pequeño implicaría volver a comprimir y perder calidad. Es el caso de los MOV de iPhone, Mac (grabación de pantalla, QuickTime) y la mayoría de cámaras.
- Si el MOV usa un códec que no cabe en MP4 (**ProRes, Animation/QTRLE, PNG, sin comprimir, DNxHD...**), MediaFlip lo comprime **sin pérdida** con el **mismo formato de píxel**: cada píxel sale idéntico y, en general, ocupa bastante menos que el original.

## Modo "Idéntico" (por defecto)

| Origen | Qué hace | Resultado |
|---|---|---|
| H.264 / HEVC / AV1 / VP9 / MPEG-4 | Copia el flujo (`-c:v copy`, HEVC con etiqueta `hvc1` para Apple) | Bit a bit idéntico, mismo peso |
| YUV hasta 10 bits (ProRes 422, sin comprimir, v210, MJPEG...) | H.264 sin pérdida (`libx264 -qp 0`, mismo formato de píxel) | Píxeles idénticos |
| YUV de 12 bits (ProRes 4444 / XQ) | HEVC sin pérdida (`libx265 lossless=1`, 12 bits) | Píxeles idénticos |
| RGB de 8 bits (Animation, PNG) | H.264 RGB sin pérdida (`libx264rgb -qp 0`): sin convertir a YUV | Píxeles idénticos, sin cambio de color |
| Audio AAC, MP3, ALAC, AC-3, Opus, FLAC | Se copia | Idéntico |
| Audio PCM (16/24 bits, típico en MOV) | ALAC (sin pérdida, compatible con Apple) | Muestras idénticas |

**Color:** las etiquetas de color (primarios, transferencia, matriz y rango; también HDR: HLG/PQ con BT.2020) se copian del original, y el MP4 lleva su átomo `colr`. Nunca se convierte entre espacios de color en este modo.

**Comprobación:** al terminar (casilla activada por defecto), MediaFlip calcula la huella MD5 de todos los fotogramas del original y del MP4 y las compara. Lo mismo con el audio. Si coinciden, el resultado es idéntico fotograma a fotograma, y lo dice.

**Limitaciones:**
- El MP4 **sin pérdida** (cuando el origen es ProRes, Animation...) usa el perfil "High 4:4:4 Predictive" de H.264 o HEVC sin pérdida. Lo reproducen VLC, mpv, MPC-HC, DaVinci Resolve y Premiere, pero **no navegadores, QuickTime ni móviles**. Para compartir conviene usar "Visualmente idéntico".
- MP4 no admite **transparencia**: si el MOV tiene canal alfa (Animation ARGB, ProRes 4444), se conservan los colores sin la transparencia.
- Más de 12 bits por canal o audio PCM en coma flotante no caben sin pérdida en MP4. La app avisa y usa lo más cercano (12 bits / AAC 320k).

## Otros modos

- **Visualmente idéntico (CRF 16 por defecto):** H.264 (o HEVC 10 bits si el origen es de 10 bits) con calidad fija. A simple vista no se distingue, es mucho más ligero y se reproduce en todas partes. Los orígenes RGB se pasan a YUV con matriz BT.709 bien etiquetada para que no se vean amarillentos.
- **Peso exacto:** dos pasadas para clavar los MB pedidos.

En todos los modos se mantienen los tiempos de los fotogramas (`-fps_mode passthrough`), los metadatos y la rotación.

## Resultados (`tests/mov`)

| MOV de prueba | Método | Peso | Comprobación |
|---|---|---|---|
| H.264 + PCM 24 bits | copia + ALAC | 86 % | video y audio idénticos |
| HEVC 10 bits + AAC | copia | 100 % | video y audio idénticos |
| ProRes 422 HQ + PCM 16 bits | H.264 sin pérdida 4:2:2 10 bits + ALAC | 59 % | video y audio idénticos |
| ProRes 4444 (12 bits, alfa) | HEVC sin pérdida 4:4:4 12 bits | 86 % | video idéntico (sin alfa) |
| Animation ARGB / RGB | H.264 RGB sin pérdida | 33 % / 43 % | video idéntico |
| PNG | H.264 RGB sin pérdida | 94 % | video idéntico |
| Sin comprimir (2vuy) | H.264 sin pérdida 4:2:2 | 4 % | video idéntico |

Son videos sintéticos: con metraje de cámara real (con ruido), la compresión sin pérdida ahorra menos. El botón "Calcular peso" lo estima probando unos tramos del video.
