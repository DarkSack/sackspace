# SackSpace

Tu escritorio de Windows, ordenado por espacios. Paneles de cristal (fondo difuminado, bordes redondeados, animaciones suaves, al estilo Android) que viven sobre el fondo de pantalla, con un espacio para cada momento: **Personal, Trabajo, Gaming y Desarrollo**, o los que quieras.

- **Espacios**: cada uno con sus propios paneles, accesos, notas, colores y distribución. Se cambia con las pestañas de arriba, la rueda del ratón sobre ellas, los atajos o el icono de la bandeja.
- **Widgets**: reloj, calendario, notas, tareas, monitor de CPU, RAM y gráfica, red (bajada y subida), discos, almacenamiento (en qué se va el espacio de cada disco: juegos de Steam, Epic y Xbox, sistema, programas, datos de apps, desarrollo, fotos y videos, archivos, papelera y carpetas tuyas; al tocar una categoría lista sus carpetas más grandes y las abre en el Explorador; cuánto creció cada disco desde la medición anterior, aviso de poco espacio, vaciar la papelera y Sensor de almacenamiento; recorre todo el disco en tu PC, en pausa mientras juegas a pantalla completa; juegos de Steam sin abrir hace meses con su botón de desinstalar y limpieza de temporales y cachés), OBS (si estás en directo o grabando, subida y cuadros perdidos, y botones para el directo, la grabación, la repetición y las escenas; usa el servidor WebSocket de OBS en tu PC), clima, temporizador (cuenta atrás, Pomodoro y cronómetro, con aviso de Windows aunque estés en otro espacio), horario de trabajo (tu turno de cada día con hoy resaltado, cuánto falta para entrar, comer o salir, y actividades de un día o semanales, con hora de fin opcional que se mueven arrastrándolas y se alargan o acortan desde su borde de abajo; extendido es una cuadrícula semanal con un color por día, filas por hora, turnos y actividades como bloques y hoy resaltado; retraído, solo hoy), reproductor (lo que suene en Spotify, el navegador o cualquier app) y grupos de accesos (apps del menú Inicio, archivos y carpetas; se arrastran desde el Explorador; lo que desinstalas o borras se quita solo, o a mano con + › «Quitar los que ya no están»; los juegos que instalas en Steam o Epic se pueden añadir solos, y + › «Un juego instalado» lista los que faltan).
- **Buscar y abrir** (`Ctrl+Alt+Shift+F` o el icono de la bandeja): escribe y abre cualquier acceso de tus espacios, una app del menú Inicio, un juego instalado o **cualquier archivo tuyo**, por su nombre exacto o parecido (letras cambiadas o que faltan). Entiende filtros: `ext:pdf,docx`, `*.psd`, `tipo:imagen` (video, audio, documento, código, comprimido, programa), `en:Descargas`, `tam:>100mb`, `fecha:semana` (hoy, ayer, mes, año o `2025`) y `"frase exacta"`. La lista de nombres se guarda en tu PC y se rehace cada 12 h; no lee el contenido de los archivos. Mayús + clic abre la carpeta. Se apaga en Ajustes › General.
- **Más widgets**: tiempo de juego (horas por juego hoy, en la semana, el mes y en total, y el más jugado del mes; cuenta solo mientras el juego está delante), Twitch (si estás en directo, espectadores, seguidores nuevos, y título y categoría editables; se conecta con un código en twitch.tv/activate), historial del portapapeles (solo en memoria, sin lo que los gestores de contraseñas marcan como privado) y botón «Clip» en el de OBS, que guarda un clip con SackClips o, sin él, la repetición de OBS.
- **Dock** (apagado hasta que lo actives; Ajustes › Dock): una barra de cristal con tus apps fijadas, las que están abiertas y mini-widgets (reloj, medidores, clima, multimedia, temporizador, volumen y más). Nombre al instante, tarjetas con la miniatura de cada ventana, menú con el clic derecho, arrastrar para ordenar, soltar archivos sobre una app y manejo con el teclado (`Ctrl+Alt+Shift+D`). En cualquier borde y en las pantallas que quieras; puede esconderse solo, reservar su espacio u ocultar la barra de Windows. En Windows 11 desenfoca en vivo lo que tiene detrás.
- **También**: batería (carga y tiempo restante), volumen y salidas de sonido (cambiar altavoces o auriculares con un clic), IP y Wi-Fi (IP local, red y señal; la IP pública es opcional), calculadora (con % y el historial de cuentas) y recordatorios («15:30», «en 20 min», «mañana 9:00»; avisan aunque el panel no se vea). También procesos (los que más gastan), tarjeta gráfica (uso y memoria de vídeo, AMD, NVIDIA o Intel), Bluetooth (emparejados y conectados), noticias (tus fuentes RSS o Atom) y fechas (días que faltan para cumpleaños o un viaje). La galería busca por nombre y filtra por categoría.
- **SackMix**: al cambiar de espacio, [SackMix](https://github.com/DarkSack/sackmix) pone la mezcla de audio que guardaste para ese espacio (desde su menú de la bandeja).
- **Idiomas**: español, inglés y portugués (Brasil). Sigue al de Windows o se elige en Ajustes › General.
- **Widgets de terceros**: plugins en `%LOCALAPPDATA%\SackSpace\plugins`, apagados hasta que los actives en Personalizar › Widgets ([docs/PLUGINS.md](docs/PLUGINS.md)).
- **Espacios automáticos** (Ajustes › Espacios): cada espacio puede abrirse solo en un horario (p. ej. Trabajo de 09:00 a 18:00, de lunes a viernes) o al usar ciertos programas (Gaming con `steam`) o cualquier cosa dentro de una carpeta (`D:\SteamLibrary`); `!` deja algo fuera (`!wallpaper64`). Un programa puede estar en varios espacios: si ya estás en uno de ellos no cambia. Solo cambia al empezar el horario o al pasar a esa app, así que si cambias a mano se respeta.
- **Cada panel a tu gusto**: su propio color de cristal, opacidad y, si quieres, sin título (engranaje del panel en modo edición o clic derecho › Opciones).
- **Diseño libre**: mantén pulsado un panel (o el lápiz de la barra) para moverlo, cambiarle el tamaño, ocultarlo o quitarlo; se alinea solo a los bordes y a una rejilla. «Ordenar» los coloca sin encimarse.
- **Varios monitores**: en modo edición, arrastra un panel hasta otra pantalla y suéltalo donde aparezca el contorno. Conserva su contenido y adapta la posición al escalado de cada pantalla. También puedes enviarlo a otra pantalla con el clic derecho.
- **Espacios por pantalla**: en Ajustes › Espacios elige una lista compartida o una lista propia por pantalla. Cada pantalla tiene su barra y recuerda su selección; los atajos cambian la pantalla del puntero. Cada modalidad conserva su distribución. Al desconectar una pantalla sus datos se quedan guardados y vuelven al reconectarla; sus widgets no se mezclan con la principal. En lista propia, un widget trasladado llega al espacio activo del destino. SackMix sigue el espacio de la pantalla principal.
- **Temas**: dieciséis incluidos (doce oscuros y cuatro claros, uno sólido sin cristal y uno transparente para fondos animados) y los tuyos en JSON ([docs/TEMAS.md](docs/TEMAS.md)). Acento por espacio, tomado del fondo de pantalla, del tema o a tu gusto; opacidad, desenfoque y esquinas ajustables.
- **Iconos del escritorio por espacio** (Ajustes › General): cada espacio muestra solo los iconos que elijas, con el clic derecho sobre un icono o con el lápiz › Iconos. SackSpace oculta los de Windows mientras está abierto y los dibuja él; al salir vuelven. No mueve ni cambia ningún archivo.
- **Fondos animados**: con Wallpaper Engine o Lively, el cristal toma el fondo de cada pantalla (su vista previa). También puede usar una imagen propia, o ser transparente y dejar ver el fondo en movimiento.
- **Se guarda solo**: cada cambio se escribe al momento (con copia del anterior). Exportar e importar una copia desde Ajustes.
- **Privado**: sin cuentas ni estadísticas. Solo salen a internet el widget de Clima (a Open-Meteo, con la ciudad que escribas) el de IP y Wi-Fi si activas la IP pública (a api.ipify.org), el de Noticias (a las fuentes que escribas), el de Twitch (a Twitch) y el de Uso de IA (a Anthropic, con tu sesión de Claude Code, para leer tu uso de Claude; el de ChatGPT se lee de las sesiones de Codex en tu PC), y una vez al día la pregunta a GitHub de si hay versión nueva (se apaga en Ajustes › General). Todo queda en `%LOCALAPPDATA%\SackSpace`.
- **Se actualiza**: una vez al día pregunta a GitHub si hay versión nueva y te avisa; «Instalar» descarga el asistente, comprueba su huella SHA-256 y lo abre. Se apaga en Ajustes › General.
- **Ligero**: 0 % de CPU en reposo y entre 70 y 95 MB de memoria, según lo que uses; relojes y medidores se pausan con juegos o vídeos a pantalla completa y con la sesión bloqueada, y una pantalla tapada por una ventana maximizada deja de dibujarse. «Bloquear el diseño» (Ajustes › General) evita mover paneles sin querer.

## Instalar

SackSpace es **gratis** y no necesita tener .NET instalado. Está hecho para Windows 11. En Windows 10 2004 o posterior también arranca, pero sin garantías y sin el desenfoque en vivo del Dock.

Con winget (cuando el paquete esté publicado): `winget install DarkSack.SackSpace`. O bien:

**[Descarga el instalador](https://github.com/DarkSack/sackspace/releases/latest)** (`SackSpace-Setup-<versión>.exe`, en *Assets*) y ábrelo. No está firmado: si Windows muestra «Windows protegió su PC», pulsa **Más información › Ejecutar de todas formas**. El asistente muestra las condiciones de uso y privacidad, que hay que aceptar, y permite elegir la carpeta y marcar el acceso en el escritorio y el inicio con Windows. No pide permisos de administrador. Para actualizar, se instala la versión nueva encima: tu configuración se conserva. Para desinstalar, ve a Configuración › Aplicaciones.

## Uso

| Acción | Cómo |
|---|---|
| Ver los paneles encima de las ventanas | `Ctrl+Alt+W` o clic en el icono de la bandeja. `Esc` o un clic fuera los baja. |
| Editar el diseño | Mantén pulsado un panel, el lápiz de la barra o `Ctrl+Alt+Shift+E` |
| Cambiar de espacio | Pestañas, rueda del ratón sobre ellas, `Ctrl+Alt+←/→` o `Ctrl+Alt+Shift+1…9` |
| Usar el Dock con el teclado | `Ctrl+Alt+Shift+D`; flechas para moverte, `Intro` para abrir y `Esc` para salir |
| Ajustes | Engranaje de la barra, menú de la bandeja o `Ctrl+Alt+Shift+S` |

Los atajos se cambian en Ajustes › Atajos de teclado. Ninguno usa `Ctrl+Alt` con números, `E` o `Q`: en teclados en español eso es AltGr y robaría la `@`, el `#` o el `€`.

El widget OBS también muestra el chat multistream de **Social Stream Ninja** en modo de solo lectura. Abre SSApp y activa **File › Local AI / Automation › Enable Local Control API** (puerto local predeterminado `17777`). El panel muestra plataforma, autor y texto; conserva los últimos 100 mensajes solo en memoria y respeta el desplazamiento cuando lees mensajes anteriores. No necesita la URL de tu sesión ni la API pública. Puedes ocultarlo en las opciones del widget. OBS se controla con su servidor WebSocket habitual; el chat funciona aunque OBS esté cerrado.

## Compilar

Requiere el SDK de .NET 10 en Windows 10 2004 o posterior.

```powershell
dotnet test SackSpace.slnx          # pruebas del núcleo
dotnet run --project src/SackSpace  # arranca la app
.\publish.ps1                       # dist\exe\SackSpace.exe (un solo archivo autocontenido) y dist\SackSpace-Setup-<versión>.exe
```

El instalador se genera con [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`); su script es [installer/SackSpace.iss](installer/SackSpace.iss). Sin Inno Setup, `publish.ps1` solo genera el exe.

El flujo [interfaz.yml](.github/workflows/interfaz.yml) instala SackSpace en equipos limpios de GitHub y lo usa con un ratón de verdad ([tests/SackSpace.Interfaz](tests/SackSpace.Interfaz)). Fuera de GitHub Actions esa herramienta no arranca: movería tu puntero.

Argumentos útiles para probar sin tocar tu configuración:

- `--data <carpeta>`: usa otra carpeta de datos (y otra instancia).
- `--snapshot <carpeta>`: dibuja cada espacio, el modo edición y la galería en PNG por pantalla, sin mostrar ventanas, y sale.

La arquitectura está en [docs/ARQUITECTURA.md](docs/ARQUITECTURA.md).

## Licencia

SackSpace es gratis y de código abierto, con [licencia MIT](LICENSE). Si publicas una versión modificada, ponle otro nombre. Las condiciones de uso y la privacidad están en [installer/LICENCIA.txt](installer/LICENCIA.txt), el mismo texto que muestra el instalador.

## Code signing policy

Las versiones publicadas hasta ahora no llevan una firma que Windows reconozca. Cada Release trae el SHA-256 de su instalador para comprobar la descarga. La idea es firmarlas con SignPath Foundation, si acepta el proyecto; esta sección dirá cuándo.

- Los instaladores oficiales se compilan en GitHub Actions ([.github/workflows/build.yml](.github/workflows/build.yml)) a partir del código de este repositorio; con firma, primero se firma `SackSpace.exe` y luego el instalador que lo contiene. Solo se firmará lo que salga de ese workflow.
- Autores y revisores (committers and reviewers): [DarkSack](https://github.com/DarkSack).
- Aprobación de cada firma (approvers): [DarkSack](https://github.com/DarkSack).
- Todos usan verificación en dos pasos en GitHub y en SignPath.

**Privacidad.** SackSpace no envía nada a otros sistemas salvo lo que pides tú: el widget de Clima (la ciudad que escribas, a Open-Meteo), el de Uso de IA (tu sesión de Claude Code, a Anthropic), el de Twitch (a Twitch, tras iniciar sesión), el de Noticias (a las fuentes que escribas), la IP pública si la activas (a api.ipify.org), los plugins de terceros que actives y la búsqueda diaria de actualizaciones (pregunta a api.github.com por la última versión; se apaga en Personalizar › General). Detalles en [installer/LICENCIA.txt](installer/LICENCIA.txt).
