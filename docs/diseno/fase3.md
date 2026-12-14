# Fase 3: núcleo

| Parte | Estado |
|---|---|
| Memoria del índice de archivos | Hecho |
| Contrato de widgets v2 en el núcleo | Hecho (metadatos; nadie los lee hasta la Fase 4) |
| Rastreador de ventanas y agrupación del Dock | Hecho |
| Visibilidad en las suscripciones | Ya cubierta, sin cambios (ver abajo) |
| Módulos en carpetas | Ya cubierto: `Services/`, `Widgets/`, `Shell/`, `Interop/` y `Theming/` existen; `Dock/` llega con el Dock |
| Perfiles para importar y exportar | Hecho (ver abajo) |
| PluginHost v1 | Hecho (ver abajo) |

## Índice de archivos

La Fase 0 vio que construir el índice dejaba unos 64 MB retenidos. Tenía dos causas:

- **Un texto de carpeta por cada archivo.** Se creaban 1,4 millones de textos desechables; ahora se crea uno por carpeta (165 000).
- **El GC guardaba las páginas.** Después de construir, o de soltar la lista tras 2 minutos sin búsquedas, ahora hay una recolección agresiva (`GCCollectionMode.Aggressive`, que compacta y devuelve las páginas a Windows).

Medido con `medir.ps1` en el mismo equipo y con la misma compilación (`dotnet build -c Release`), sin la instancia real de por medio:

| Prueba | Antes | Después |
|---|---|---|
| Configuración real, búsqueda apagada | 100 MB | 99 MB |
| Configuración real, tras construir el índice | **164 MB** | **81 MB** |

Construir sigue tardando lo mismo (31 a 40 s para 1,4 millones de archivos). La recolección agresiva para la app un momento, una vez cada 12 horas o al soltar la lista.

Con el índice construido queda por debajo de no tener índice porque la recolección agresiva compacta también el resto del montón. Hacer una al terminar de arrancar podría bajar la base unos 18 MB; queda anotado para la Fase 6.

La regla de Rust del plan (índice por encima de 60 MB tras arreglarlo en C#) **no se cumple**: el índice ya no retiene memoria mientras nadie busca.

Prueba nueva: `FileIndexTests`. Comprueba que cada archivo conserva su carpeta, que se saltan las carpetas excluidas y que la construcción no informa errores. Durante el trabajo detectó un fallo real del arreglo.

## Visibilidad en las suscripciones

No hizo falta cambiar nada:

- Ningún widget tiene temporizadores propios. Usan `ClockTicker` y `SystemSampler`, que se detienen con pantalla completa y con la sesión bloqueada. OBS y Almacenamiento escuchan además `ActivityGovernor.PausedChanged`.
- Al cambiar de espacio, las vistas de los paneles se desechan y sueltan sus suscripciones.

`WidgetContext.Visible` llegará en la Fase 4. Hará falta cuando exista una superficie (el desplegable del Dock) que se oculta sin desechar su vista.

## Rastreador de ventanas

- `Services/WindowTracker.cs` usa su propia ventana de solo mensajes. Con el prototipo (que ahora usa este mismo código) se vio que recibe los avisos de ventana creada, retitulada y cerrada.
- Las llamadas a Win32 nuevas están en `Native`. Las de COM (AppUserModelID y escritorios virtuales) están en `Interop/AppWindows.cs`.
- `SackSpace.Core/Dock/DockGrouping.cs` reparte las ventanas entre las apps fijadas por AppUserModelID, ruta del exe o carpeta del juego. `DockGroupingTests` lo prueba, también que `Juego2` no cuenta como `Juego`.

## Perfiles

- `SackSpace.Core/Profiles/ProfilePackage.cs` escribe y lee el `.sackspace` tal como lo define [perfiles.md](perfiles.md): quita los secretos y los datos de este PC, valida rutas, versión y tamaño, propone el reparto de pantallas y cambia las claves de monitor.
- La interfaz está en Ajustes › Datos y privacidad mientras no exista el Centro de personalización. «Importar perfil…» abre una tarjeta con una fila de botones por cada pantalla del perfil para elegir a qué pantalla de este PC va, o «No mostrar». Los dibujos de las pantallas quedan para el Centro de personalización.
- Las copias `.json` de antes de la 0.6 se siguen importando por el mismo camino, sin pantallas que repartir.
- Al importar, la lista de plugins permitidos y el inicio con Windows se quedan como estaban en este PC: un perfil ajeno no puede encender un plugin. Si el perfil no trae tiempo de juego, se conserva el de este PC.
- Un tema propio solo se escribe si no existe ya un archivo con ese nombre. El fondo se guarda en `wallpapers/` dentro de la carpeta de datos.

Pruebas nuevas: `ProfilePackageTests`. Con una copia de la configuración real: el ZIP pesa 6 KB, no lleva rutas de Uso de IA, mediciones de Almacenamiento ni `seenGames`, y vuelven los 23 paneles con las mismas pantallas. La tarjeta de importar, la de exportar y la importación de una copia `.json` de la 0.2.0 se probaron en una instancia aparte manejada por UI Automation: reparto automático y a mano, importar, deshacer y archivo roto.

## PluginHost v1

- **El proceso aislado es el mismo exe:** `SackSpace.exe --plugin-host --plugin <carpeta> --pipe <nombre>` en lugar de un `SackSpace.PluginHost.exe` aparte. SackSpace se publica autocontenido; un segundo exe tendría que llevar otra copia del runtime de .NET (unos 70 MB). `Program.Main` mira ese argumento antes de crear la app de WPF.
- **Núcleo** (`SackSpace.Core/Plugins`): `PluginManifest` (lee y valida `plugin.json`), `ViewNode` (la vista declarativa y sus límites), `RpcChannel` (JSON-RPC 2.0, un objeto por línea, 1 MB como máximo), `PluginHostLoop` (el lado del plugin) e `IIsolatedWidgetFactory`/`IsolatedContext`, que es lo que implementa un autor.
- **Lado de SackSpace:** `Interop/PluginSandbox.cs` crea la tubería con `CreateNamedPipe` y el SDDL del diseño (con `PipeSecurity` la etiqueta de integridad pide `SeSecurityPrivilege`) y arranca el proceso con un token de integridad baja, suspendido, dentro del Job Object y luego lo reanuda. Comprueba que quien se conecta es ese proceso. `Services/IsolatedPlugin.cs` espera `initialize` 5 s como máximo, valida los descriptores (tamaños, nombre, icono; los permisos salen de `plugin.json`, no del descriptor) y reinicia el proceso una vez. `Widgets/IsolatedWidget.cs` dibuja la vista con los bloques de `Ui.cs` y como mucho 10 veces por segundo.
- **Arranque:** los plugins aislados arrancan a la vez y SackSpace espera sus widgets antes de crear los paneles. Con el de ejemplo tarda unos 250 ms.
- **Plugins de 0.5:** sin `plugin.json` siguen cargando dentro del proceso, como antes. Con `"isolation": "inproc"` también, usando `entry`.

Medido con un plugin de sondeo y `--snapshot` (datos aparte, sin tocar la instancia real):

| Comprobación | Resultado |
|---|---|
| Escribir en Documentos y en HKCU | Denegado (`UnauthorizedAccessException`) |
| Leer Documentos | Permitido, como dice el diseño |
| Reservar 640 MB | `OutOfMemoryException` al llegar al tope de 256 MB |
| 4 hilos girando 1 s | 0,88 s de CPU en 1,25 s (sin tope serían unos 4 s) |
| El proceso se cierra dos veces | Se reinicia una vez y luego el panel dice «Se detuvo» |
| Al salir SackSpace | No queda ningún proceso del plugin |

Memoria con el plugin de ejemplo en un panel visible, 20 s después de arrancar (datos aparte, sin `--snapshot`):

| Compilación | SackSpace, privada | SackSpace, en uso | Plugin, privada | Plugin, en uso |
|---|---|---|---|---|
| `dotnet build -c Release` | 69 MB | 157 MB | 10 MB | 36 MB |
| Publicado en un solo archivo | 71 MB | 164 MB | 11 MB | 38 MB |

Cada plugin aislado suma unos 10 MB privados. La memoria en uso es casi toda compartida con SackSpace, porque es el mismo exe y el mismo runtime.

Pruebas nuevas: `PluginHostTests` (ida y vuelta de initialize, create, event y save por una tubería; mensajes demasiado grandes o rotos; límites de la vista; manifiestos). Ejemplo: `samples/DaysUntilIsolated`.

**Queda para la Fase 4:** los tokens del tema en `initialize`, `visible` y `settingsChanged` (hoy, al cambiar opciones, el panel se vuelve a crear), y que el usuario elija correr dentro del proceso un plugin aislado. Al redibujar se pierde el foco de un `input`, por eso solo avisa al pulsar Intro.
