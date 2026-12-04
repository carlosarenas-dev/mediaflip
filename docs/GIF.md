# GIF sin pérdida

## Por qué un GIF normal pierde calidad

| Defecto | Causa |
|---|---|
| **Bandas** en degradados | Cada imagen de un GIF admite como mucho 256 colores, y los degradados necesitan miles. |
| **Grano / puntitos** | Para disimular las bandas se usa tramado (*dithering*), que mezcla píxeles de colores parecidos. |
| **Parpadeo / "hervor"** | Si la paleta o el tramado cambian entre fotogramas, la misma zona cambia de color aunque no se mueva. |
| **Marcas** | La interpolación de movimiento inventa fotogramas intermedios con colores mezclados y deformaciones. |

Lo que se recomienda en foros (ffmpeg `palettegen`/`paletteuse` con `stats_mode=diff`, gifski con `--quality 100`) mejora el resultado, pero sigue reduciendo cada imagen a 256 colores.

## El truco: un GIF puede tener miles de colores

El formato permite que **cada imagen de la animación lleve su propia paleta de 256 colores** y un color **transparente** que deja ver la imagen anterior. Superponiendo imágenes se pueden mostrar todos los colores que haga falta. Se conoce como "GIF de color verdadero" ([Wikipedia](https://en.wikipedia.org/wiki/GIF#True_color), [GIF24](https://aminet.net/package/docs/misc/GIF24)).

La limitación es que los navegadores tratan los retardos de 0 o 1 centésima como 10 centésimas ([Mozilla bug 125137](https://bugzilla.mozilla.org/show_bug.cgi?id=125137), [IE](https://learn.microsoft.com/en-us/archive/blogs/ieinternals/trivia-animated-gif-timing)). Para no ralentizar la animación, cada imagen extra tiene que durar al menos 2 centésimas.

## Cómo lo hace MediaFlip (`src/LosslessGif.cs`)

Para cada fotograma:

1. Calcula qué píxeles **cambian** respecto a lo que ya se ve. El resto queda transparente, así que las zonas quietas conservan sus colores exactos y nunca parpadean.
2. Si lo que cambia tiene **255 colores o menos**, lo escribe exacto con una paleta local, sin tramado.
3. Si tiene más, divide el fotograma en **subimágenes** de 2 centésimas que caben en su duración (un fotograma de 1/24 s ≈ 4 cs admite 2):
   - primero una aproximación con una paleta optimizada (corte por la mediana ponderado por el error), **sin tramado**;
   - después pasadas de refinamiento, cada una con su propia paleta, que solo reescriben los píxeles que acercan a su color real.
4. Lo que no da tiempo a corregir se sigue afinando en los fotogramas siguientes.
5. Los retardos se reparten para que la duración total sea exacta (40 fotogramas a 24 fps = 1.67 s).

La compresión LZW, las paletas locales y la transparencia son GIF89a estándar: se ve igual en navegadores, Telegram, Discord, etc.

## Resultados (`tests/gif`)

| Escena | ffmpeg paleta global + tramado | MediaFlip sin pérdida |
|---|---|---|
| Colores planos con bordes suavizados (típico de Flash) | error en los 40 fotogramas | **40/40 fotogramas idénticos** |
| Degradado a pantalla completa + objeto en movimiento (peor caso), 24 fps | error máx. 57, PSNR 35.8 dB, con grano | error máx. 17, PSNR 49.7 dB, sin grano, peso similar |

**Límite físico:** cada subimagen solo puede añadir 255 colores nuevos cada 2 centésimas. Un degradado grande que además se mueve no siempre cabe entero en el tiempo de un fotograma. Queda muy cerca, sin grano, y se afina en los siguientes. Con menos FPS cada fotograma tiene más tiempo para quedar exacto.

## Valores por defecto

- **Método: Sin pérdida.**
- **FPS de salida: 0** (los del SWF) y **sin interpolación**: interpolar crea fotogramas con colores mezclados, justo lo que más le cuesta a un GIF.
- **Formato: Solo GIF.** El PNG animado y el WebP se pueden activar en "Formato".

El registro de la conversión dice cuántos fotogramas salieron idénticos al render original.
