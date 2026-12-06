# Video → MP4 / WebM

La pestaña acepta MOV (y también MP4, MKV, AVI, WebM) y exporta a **MP4** o a **WebM**. Elige el formato en "Guardar como".

Hay dos objetivos distintos, y cada uno tiene su modo:

| Quiero... | Modo | Resultado |
|---|---|---|
| **Subirlo a una página web** (por defecto) | Para subir a la web | Ligero, bitrate máximo configurable (16 000 kbps por defecto), se ve bien en cualquier navegador |
| Guardarlo o editarlo sin perder nada | Idéntico | Píxeles idénticos al original, pero puede pesar mucho y tener un bitrate enorme |

## Modo "Para subir a la web" (por defecto)

Un video **sin pérdida** puede llegar a cientos de miles de kbps. Las páginas web tienen un límite: si lo pasas, lo rechazan o lo **recomprimen ellas a bajo bitrate**, y entonces se ve feo (bloques, manchas). También se ve mal si el video usa algo que el navegador no reproduce bien: 4:4:4, 10 bits, RGB, HDR...

Este modo genera lo que cualquier página acepta tal cual:

| | MP4 | WebM |
|---|---|---|
| Video | H.264 High, 8 bits, 4:2:0 | VP9 perfil 0, 8 bits, 4:2:0 (con transparencia `yuva420p` si la hay) |
| Calidad | CRF 16 (no se distingue del original) | CRF 18 (no se distingue del original) |
| Tope de bitrate | `-maxrate` + `-bufsize` de medio segundo | Calidad constante con tope, **a dos pasadas** (libvpx no respeta el tope a una) |
| Audio | AAC/MP3 se copian; el resto, AAC 320k | Opus/Vorbis se copian; el resto, Opus 192–320k |

- **Bitrate máximo** (16 000 kbps por defecto, video + audio): se reserva lo del audio y un 8 % de margen para el contenedor. Si el video es sencillo, sale bastante por debajo del tope, porque manda la calidad CRF; el tope solo actúa cuando el video lo necesita.
- **Si el original ya cumple** (H.264 8 bits 4:2:0 en MP4, o VP9/VP8/AV1 4:2:0 en WebM, SDR y por debajo del tope), **se copia tal cual**: idéntico e instantáneo.
- **HDR** (los videos de iPhone en HLG, o PQ): se convierte a SDR BT.709 con *tone mapping* (`zscale` + `tonemap=hable`). Sin esto, en la mayoría de páginas el video se ve gris y lavado.
- **Color:** RGB y rango completo (MJPEG) se pasan a YUV BT.709 de rango TV y se etiquetan completos (primarios, transferencia, matriz y rango).

## La idea

"Idéntico" y "pesar menos" solo van juntos hasta cierto punto:

- Si el video del MOV ya está en un códec que admite MP4 (**H.264, HEVC, AV1, VP9, MPEG-4**), lo mejor posible es **copiarlo tal cual**: los mismos bytes, cero pérdida, los mismos colores, en segundos. Cualquier forma de hacerlo más pequeño implicaría volver a comprimir y perder calidad. Es el caso de los MOV de iPhone, Mac (grabación de pantalla, QuickTime) y la mayoría de cámaras.
- Si el MOV usa un códec que no cabe en MP4 (**ProRes, Animation/QTRLE, PNG, sin comprimir, DNxHD...**), MediaFlip lo comprime **sin pérdida** con el **mismo formato de píxel**: cada píxel sale idéntico y, en general, ocupa bastante menos que el original.

## Modo "Idéntico" (por defecto) en MP4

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
- El MP4 **sin pérdida** (cuando el origen es ProRes, Animation...) usa el perfil "High 4:4:4 Predictive" de H.264 o HEVC sin pérdida. Lo reproducen VLC, mpv, MPC-HC, DaVinci Resolve y Premiere, pero **no navegadores, QuickTime ni móviles**. Para compartir conviene usar "Para subir a la web".
- MP4 no admite **transparencia**: si el MOV tiene canal alfa (Animation ARGB, ProRes 4444), se conservan los colores sin la transparencia.
- Más de 12 bits por canal o audio PCM en coma flotante no caben sin pérdida en MP4. La app avisa y usa lo más cercano (12 bits / AAC 320k).

## Modo "Idéntico" en WebM

WebM solo admite video **VP8, VP9 o AV1** y audio **Opus o Vorbis**:

| Origen | Qué hace | Resultado |
|---|---|---|
| VP9 / VP8 / AV1 | Copia el flujo | Bit a bit idéntico, mismo peso |
| Cualquier otro (H.264, HEVC, ProRes, Animation, PNG...) | VP9 sin pérdida (`libvpx-vp9 -lossless 1`), mismo formato de píxel: YUV 4:2:0/4:2:2/4:4:4 de 8, 10 y 12 bits, o RGB (`gbrp`) sin convertir a YUV | Píxeles idénticos |
| Video con transparencia (Animation ARGB, ProRes 4444) | VP9 sin pérdida **con canal alfa** (`gbrap`, `yuva444p12le`...) | Colores **y transparencia** idénticos |
| Audio Opus / Vorbis | Se copia | Idéntico |
| Cualquier otro audio | Opus de alta calidad (192k mono, 320k estéreo, 128k por canal en multicanal) | No es bit a bit idéntico (WebM no admite audio sin pérdida), pero a esa calidad no se distingue |

**Ojo con el peso:** los MOV de iPhone, Mac o cámara vienen en H.264/HEVC, que **no se puede copiar a WebM**. Para que sea idéntico hay que recomprimir sin pérdida, y eso pesa **varias veces más** que el original (en las pruebas, de 3.5 a 11 veces) y llega a cientos de miles de kbps. **No sirve para subir a una web**: para eso está el modo "Para subir a la web". La app lo avisa al cargar el video.

La comprobación MD5 funciona igual que en MP4. Si hay transparencia, el resultado se lee con el decodificador `libvpx-vp9` para comparar también el canal alfa.

## Otros modos

- **Peso exacto:** dos pasadas para clavar los MB pedidos **conservando los colores del original**. No usa la imagen del modo web (8 bits 4:2:0, HDR → SDR): mantiene la profundidad (8/10/12 bits), el submuestreo (4:2:0/4:2:2/4:4:4), el rango (TV o completo), el HDR y las etiquetas de color. Si el peso es pequeño se pierde nitidez, pero no cambia el color.

  | Origen | MP4 | WebM |
  |---|---|---|
  | YUV 8 bits | H.264, mismo submuestreo | VP9, mismo submuestreo |
  | YUV 10/12 bits, HDR (iPhone, cámaras) | HEVC, misma profundidad, HDR intacto | VP9 perfil 2/3, misma profundidad, HDR intacto |
  | RGB (Animation, PNG) | H.264 4:4:4 BT.709 (sin submuestreo) | VP9 en RGB (`gbrp`), sin conversión |
  | Con transparencia | sin transparencia (MP4 no la admite) | VP9 con canal alfa |

  Al ser fiel al original puede no reproducirse en todos los navegadores (4:4:4, 10 bits, HDR). Para la web, "Para subir a la web".

En todos los modos se mantienen los tiempos de los fotogramas (`-fps_mode passthrough`), los metadatos y la rotación.

## Resultados (`tests/mov`)

### Idéntico → MP4

| MOV de prueba | Método | Peso | Comprobación |
|---|---|---|---|
| H.264 + PCM 24 bits | copia + ALAC | 86 % | video y audio idénticos |
| HEVC 10 bits + AAC | copia | 100 % | video y audio idénticos |
| ProRes 422 HQ + PCM 16 bits | H.264 sin pérdida 4:2:2 10 bits + ALAC | 59 % | video y audio idénticos |
| ProRes 4444 (12 bits, alfa) | HEVC sin pérdida 4:4:4 12 bits | 86 % | video idéntico (sin alfa) |
| Animation ARGB / RGB | H.264 RGB sin pérdida | 33 % / 43 % | video idéntico |
| PNG | H.264 RGB sin pérdida | 94 % | video idéntico |
| Sin comprimir (2vuy) | H.264 sin pérdida 4:2:2 | 4 % | video idéntico |

### Idéntico → WebM

| MOV de prueba | Método | Peso | Comprobación |
|---|---|---|---|
| ProRes 422 HQ | VP9 sin pérdida 4:2:2 10 bits | 58 % | video idéntico (audio → Opus) |
| ProRes 4444 (12 bits, alfa) | VP9 sin pérdida `yuva444p12le` | 80 % | video **y transparencia** idénticos |
| Animation ARGB | VP9 sin pérdida RGB + alfa | 34 % | video **y transparencia** idénticos |
| Animation RGB / PNG | VP9 sin pérdida RGB | 45 % / 85 % | video idéntico |
| MJPEG | VP9 sin pérdida 4:2:2 (rango completo) | 98 % | video idéntico |
| Sin comprimir (2vuy) | VP9 sin pérdida 4:2:2 | 4 % | video idéntico |
| H.264 + PCM | VP9 sin pérdida | **349 %** | video idéntico (audio → Opus) |
| HEVC 10 bits | VP9 sin pérdida 10 bits | **1147 %** | video idéntico (audio → Opus) |

### Para subir a la web (máximo 16 000 kbps)

PSNR calculado sobre YUV crudo. Por encima de unos 45–50 dB la diferencia no se ve.

| MOV de prueba | Original | MP4 (H.264 CRF 16) | WebM (VP9 CRF 18) |
|---|---|---|---|
| H.264 1080p con ruido, CRF 8 | **402 349 kbps** | 14 442 kbps | 14 756 kbps |
| H.264 720p, 4 Mbps | 4 378 kbps | se copia (idéntico) | 6 523 kbps, 54.4 dB |
| ProRes 4444 | 72 918 kbps | 5 210 kbps, 51.2 dB | 6 091 kbps, 54.0 dB |
| ProRes 422 HQ | 37 271 kbps | 4 845 kbps, 52.0 dB | 5 196 kbps, 54.1 dB |
| Sin comprimir | 110 595 kbps | 1 327 kbps, 50.9 dB | 1 489 kbps, 54.1 dB |
| Animation ARGB / PNG | 14 173 / 6 305 kbps | ~1 400 kbps, 50.3–50.7 dB | ~1 500 kbps, 53.6–54.1 dB |
| MJPEG (rango completo) | 6 830 kbps | 1 354 kbps, 49.9 dB | 1 600 kbps, 52.4 dB |
| HEVC 10 bits | 2 209 kbps | 4 727 kbps, 50.3 dB | 6 043 kbps, 53.1 dB |
| HEVC HDR HLG (iPhone) | 4 947 kbps | 7 996 kbps, SDR | 10 770 kbps, SDR |

Ninguno pasa del tope. Los que tenían poco bitrate pero un formato que la web no reproduce bien (HEVC, 10 bits, HDR) suben algo de bitrate al pasar a H.264/VP9 de 8 bits, que es lo esperable.

El color medio de cada canal coincide con el original (±1 sobre 255) en los dos formatos.

Son videos sintéticos: con metraje de cámara real (con ruido), la compresión sin pérdida ahorra menos. El botón "Calcular peso" lo estima probando unos tramos del video.
