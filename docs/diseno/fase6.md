# Fase 6: rendimiento

Medido el 14-12-2026 en el PC de Sack (Ryzen, RX 6600, 3 pantallas) con `SackSpace.exe --data <carpeta nueva> --memory informe.json`: arranca con los espacios por defecto, a los 20 s escribe la memoria y el tiempo de arranque y se cierra. La primera vez que se abre cada exe nuevo Norton lo retiene (29–49 s): esa ronda no cuenta.

| Variante | Privada | Conjunto de trabajo | Arranque | Exe |
|---|---|---|---|---|
| Sin recolección tras el arranque | 86 MB | 200–213 MB | 2,9–3,7 s | 190 MB |
| **Con recolección agresiva a los 20 s (la elegida)** | **71–74 MB** | 185–202 MB | 3,1–3,9 s | 190 MB |
| + GC no concurrente | 74–75 MB | 200–204 MB | 3,6 s | 190 MB |
| + ReadyToRun | 84–85 MB | 207–209 MB | 3,1 s | 250 MB |

- **Recolección agresiva:** a los 20 s, `GC.Collect(2, Aggressive, compacting)` con compactación del montón de objetos grandes, una sola vez. Devuelve a Windows la basura del arranque. Ahorra unos 14 MB.
- **GC no concurrente:** no cambia nada medible. Se queda el de serie.
- **ReadyToRun:** arranca un poco antes, pero gasta 11 MB más y pesa 59 MB más. Queda apagado: SackSpace arranca una vez con Windows y se queda abierto.
- **CI:** el paso «Banco de memoria» de `build.yml` hace la misma medida y falla por encima de 110 MB privados. Si el runner no puede mostrar ventanas, solo avisa.

## Memoria con el uso (24-12-2026)

La medida de los 20 s solo ve el primer espacio. En el PC de Sack la 1.0.1 pasaba de 96 a 168 MB en un día. Medido con una copia de su configuración (3 pantallas, 4 espacios, sin Dock ni índice), preguntando a Windows lo ocupado en cada montón (`HeapSummary`):

| | Privada tras recorrer los espacios | Sombras guardadas |
|---|---|---|
| 1.0.1 | 115 MB | 16 imágenes, 14,4 MB |
| 1.0.2 | 95 MB | 14 imágenes, 2,9 MB |

- **No era una fuga:** tras 112 cambios de espacio se queda entre 110 y 125 MB. Tampoco basura: dos recolecciones completas en el proceso real bajaron 3 MB.
- **Sombras (19 MB):** `BakedShadow` guardaba una imagen por cada tamaño de panel y de Dock. Ahora hay una pequeña y se dibuja en nueve trozos, con el centro estirado. Comparada píxel a píxel con la anterior a 100, 125 y 150 %: igual, salvo menos de un píxel de desplazamiento en el contorno que tapa el panel.
- **Buscador (hasta 14 MB):** recordaba 50.000 rutas borradas. Ahora mira si existen los pocos resultados que va a enseñar.
- **Espacios visitados (4 MB):** se quedan montados para volver a ellos al instante.

Además, cuando Windows descarta avisos de cambios («Vigilancia desbordada»), el índice se rehace a la hora y no a las 12.

## Wizard 0.6.0

- `publish.ps1` deja el exe en `dist\exe\SackSpace.exe`: el Norton del PC de Sack bloquea escribir justo `dist\SackSpace.exe`, y el wizard no se podía compilar allí.
- Idiomas: español, inglés y portugués (Brasil), también las tareas.
- Al desinstalar quita siempre el inicio con Windows (aunque lo encendiera la app y no el wizard) y pregunta si borrar `%LOCALAPPDATA%\SackSpace` (por defecto «No»; en silencio no borra nada).
- Condiciones y privacidad al día: Twitch, Noticias, IP pública, plugins de terceros, índice de archivos, portapapeles y Dock.
- Probado con una copia del `.iss` con otro AppId, carpeta, valor de inicio y carpeta de datos: instalar y desinstalar en silencio, y desinstalar con ventanas pulsando «Sí» por UIA (borró solo la carpeta de prueba).

## Sin hacer

- Probar en un Windows 10 y en un Windows 11 limpio de verdad. `interfaz.yml` usa Windows Server 2022 y 2025, lo más parecido que hay: instalar, actualizar desde la 0.5.0 (también desde su propio aviso), usar el Dock y desinstalar.
