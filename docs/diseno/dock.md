# Dock

Una barra flotante con las apps fijadas, las abiertas y mini-widgets. Acompaña a la barra de tareas de Windows (D1): no la sustituye salvo que el usuario lo pida.

## Ventana

- **Una ventana por monitor con Dock.** Es pequeña: mide lo que el contenido más el margen del efecto de puntero, no la pantalla entera. Con render por software cada cuadro de animación copia solo ese rectángulo. Esa es la diferencia con las ventanas del escritorio, que ocupan la pantalla.
- **Estilos:** `WS_EX_TOOLWINDOW` (fuera de Alt+Tab y de la barra), `WS_EX_NOACTIVATE` (no roba el foco al hacer clic), `WS_EX_TOPMOST`, transparencia por píxel. Sin dueño `Progman`: el Dock va encima, no al fondo.
- **DPI:** PerMonitorV2, como el resto. Se rehace con el mismo aviso de cambio de monitores de `HostManager` (900 ms).
- **Posición:** borde `bottom`, `left`, `right` o `top`, centrado en el área de trabajo, a 8 px del borde. Si la barra de Windows está en el mismo borde, el Dock queda encima de ella, porque usa el área de trabajo y no los límites del monitor.
- **Reservar espacio (opcional, apagado):** se registra como AppBar con `SHAppBarMessage` (`ABM_NEW`, `ABM_QUERYPOS`, `ABM_SETPOS`). Las ventanas maximizadas ya no lo tapan. Se da de baja con `ABM_REMOVE` al salir.

> **Comprobado en la Fase 2** ([ADR 0001](adr-0001-dock.md)):
> - Con `WS_EX_NOACTIVATE`, el clic del usuario sí deja pasar el foco con `SetForegroundWindow`.
> - Mica funciona en una ventana WPF con render por software.
> - `ABM_SETSTATE` con `ABS_AUTOHIDE` oculta la barra en Windows 11 (build 28000) y, al volver a poner el estado guardado, la deja como estaba.

## Contenido

```
[ mini-widgets izq. ] | [ fijadas … abiertas sin fijar ] | [ mini-widgets der. ] | [ buscador ]
```

| Elemento | Qué es | Origen |
|---|---|---|
| `app` | App fijada: icono, nombre, destino | Igual que `ShortcutItem` (accesos), con los mismos iconos de `ShellIcons` |
| `running` | Ventana abierta de una app sin fijar. No se guarda. | Rastreador de ventanas |
| `widget` | Mini-widget (superficie `Dock`) con zona `left` o `right` y sus propios `settings` | Registro de widgets (widgets-v2.md) |
| `separator` | Separador manual entre fijadas | Usuario |
| `search` | Abre el buscador actual (`SearchSheet`) | Integrado, se puede quitar |

Las mismas apps fijadas en todos los espacios. Fijadas por espacio queda para después de la 0.6.

### Identidad de una app

Para saber que una ventana abierta corresponde a una fijada, se compara en este orden:

1. **AppUserModelID** de la ventana (`SHGetPropertyStoreForWindow` → `PKEY_AppUserModel_ID`) con el de la fijada (apps de la Store `shell:AppsFolder\<AUMID>` y accesos con AUMID propio).
2. **Ruta del exe** (`QueryFullProcessImageName`, ya en uso), comparada sin mayúsculas y con la ruta normalizada.
3. **Juegos de Steam o Epic:** carpeta de instalación del juego (`GameLibraries`) que contiene el exe.

Sin coincidencia, la ventana es un elemento `running` agrupado por su AUMID o, si no tiene, por la ruta del exe.

## Rastreador de ventanas (`WindowTracker`)

Servicio en `Services/WindowTracker.cs`, compartido por todos los Docks. Está hecho desde la Fase 3. Usa su propia ventana de solo mensajes, y se comprobó con el prototipo que así recibe los avisos de ventana creada, retitulada y cerrada. La agrupación y la identidad de cada app están en `SackSpace.Core/Dock/DockGrouping.cs`, con pruebas.

- **Arranque:** `EnumWindows`.
- **Cambios:** `RegisterShellHookWindow` en la ventana de solo mensajes de los atajos. Mensajes: `HSHELL_WINDOWCREATED`, `HSHELL_WINDOWDESTROYED`, `HSHELL_WINDOWACTIVATED` / `HSHELL_RUDEAPPACTIVATED`, `HSHELL_FLASH`, `HSHELL_REDRAW` (título o icono). No hay sondeo.
- **Filtro de lo que cuenta como app:** visible, con título, sin dueño (o con dueño invisible), sin `WS_EX_TOOLWINDOW` salvo que tenga `WS_EX_APPWINDOW`, y no ocultada por el DWM (`DWMWA_CLOAKED` = 0). Este último filtro deja fuera las apps UWP suspendidas y las de otros escritorios virtuales.
- **Escritorios virtuales:** `IVirtualDesktopManager.IsWindowOnCurrentVirtualDesktop` (API pública). Opción `runningOnThisDesktop`, encendida.
- **Por pantalla:** `MonitorFromWindow`. Opción `runningOnThisMonitor`, apagada: cada Dock muestra todas las apps.
- **Eventos:** `Added`, `Removed`, `Changed` (título, icono), `Activated`, `Flashing`.

## Interacción

| Gesto | Sin ventanas | Una ventana | Varias |
|---|---|---|---|
| Clic | Abrir | Si está delante, minimizar; si no, restaurar y activar | Activar la siguiente de ese grupo; con el puntero encima, tira de vistas previas |
| Clic central | Abrir otra | Abrir otra | Abrir otra |
| Clic derecho | Menú: Fijar o quitar, Abrir la ubicación, Quitar del Dock | + Abrir otra ventana, Cerrar la ventana | + Abrir otra ventana, Cerrar todas |
| Pasar el puntero | Nombre al instante | Nombre y, a los 400 ms, una tarjeta con título, miniatura (`DwmRegisterThumbnail`, la compone el DWM sin copiar píxeles) y botón de cerrar. Minimizada: su icono | Una tarjeta por ventana |
| Arrastrar un icono | Reordenar: los que el puntero va pasando se apartan un hueco. Soltarlo fuera lo quita, con «Deshacer» en el aviso. | | |
| Soltar archivos sobre un icono | Abrir esos archivos con esa app | | |

- **Marcas bajo el icono:** un punto si la app tiene una ventana y dos si tiene varias; una barrita de acento, y la placa iluminada, si la ventana de delante es suya (`HSHELL_WINDOWACTIVATED`); un punto pulsante de acento con `HSHELL_FLASH`, hasta que la app pasa delante. En UI Automation, «N ventanas abiertas» como estado del elemento.
- **App de delante:** si el foco lo tiene una ventana de SackSpace que no es una app (el escritorio, el Dock), sigue marcada la app anterior, como en la barra de Windows.
- **Abrir:** al lanzar una app el icono da dos saltitos (nada con «menos movimiento»), para que se note el clic mientras la app tarda en salir.
- **Mini-widgets:** clic abre su superficie `Popover` anclada sobre el elemento. Se cierra al hacer clic fuera, con Esc o al abrir otra.
- **Teclado:** `Ctrl+Alt+Shift+D` lleva el foco al Dock (como el buscador, `Ctrl+Alt+Shift+F`, para no robar AltGr). Flechas para moverse, Intro para activar, Menú contextual con la tecla de aplicación y Esc para salir. Cada elemento tiene nombre en UI Automation.

### Lo que no se puede con API pública

Se dice en Ajustes › Dock:

- Insignias y superposiciones de otras apps (el número de no leídos de la barra de Windows): las apps las mandan a `ITaskbarList3` del Explorador y nadie más puede leerlas.
- Iconos de la bandeja de otras apps.
- Listas de salto completas. Solo se pueden leer los recientes de algunas apps, así que queda fuera de la 0.6.

## Efecto del puntero (`hoverEffect`)

| Valor | Qué hace | Coste medido (ADR 0001) |
|---|---|---|
| `grow` (por defecto) | El icono bajo el puntero crece a 1,12 con una placa iluminada detrás; al pulsar se hunde a 0,88 | 0,9 % de un núcleo a 21 cuadros/s |
| `magnify` | Aumento al estilo macOS: el icono crece hasta `magnification` (1,0 a 1,8; por defecto 1,45) y los vecinos bajan con un coseno en un radio de 2 iconos y se apartan; el cristal se ensancha con ellos y, al salir el puntero, todo vuelve en 160 ms | 8 % de un núcleo a 30 cuadros/s, solo mientras el puntero se mueve. Ajustes lo dice al encenderlo |
| `none` | Sin efecto | 0 |

- Solo `RenderTransform` (escala y desplazamiento). No se recalcula el diseño ni hay efectos en vivo.
- Tope de 30 cuadros/s, como el resto de SackSpace.
- Con «Animaciones» apagado en SackSpace o en Windows, el efecto es `none`.

## Auto-ocultar

Estados: `Visible → Ocultando → Oculto → Apareciendo → Visible`.

- **Ocultar:** 800 ms después de que salga el puntero. Si lo retiene un desplegable, un menú, las tarjetas o un arrastre, se vuelve a mirar cada 800 ms hasta que lo suelten. Reordenar o quitar un icono no lo esconde con el puntero encima. Desliza hacia el borde en 180 ms.
- **Aparecer:** una franja transparente y siempre encima en el borde recibe la entrada del puntero. Mide 2 px en el borde de la pantalla, que frena el puntero, y 8 px si entre medias está la barra de Windows, donde nada lo frena. Se espera 150 ms para no saltar al rozar el borde. No hay sondeo del ratón.
- **Ocultar si lo tapan (`intelliHide`, apagado):** se oculta cuando una ventana cubre su rectángulo. Usa los mismos avisos de `ActivityGovernor` que hoy dejan en reposo las vistas tapadas.
- **Pantalla completa:** con un juego o vídeo a pantalla completa el Dock se oculta y no aparece en el borde (`SHQueryUserNotificationState`, ya en uso).

## Barra de Windows (D1)

- `hideTaskbar` (apagado): pone la barra en auto-ocultar con `SHAppBarMessage(ABM_SETSTATE, ABS_AUTOHIDE)`. No toca el Explorador ni el registro.
- Antes de cambiarla se guarda el estado previo en `dock-taskbar.json` (carpeta de datos). Al salir de SackSpace se restaura. Al arrancar, si ese archivo existe (cierre forzado), se restaura antes de nada.
- Windows 11 26H2 permite mover la barra a cualquier borde. Si coincide con el del Dock, no se hace nada especial porque el Dock usa el área de trabajo. Se prueba en cada versión de Windows.

## Varios monitores

- `monitors`: `"primary"` (por defecto), `"all"` o una lista de claves de monitor (las mismas de `PanelState.Monitor`).
- Las apps fijadas y los mini-widgets son los mismos en todas las pantallas. El estado de auto-ocultar es por pantalla.
- Al desconectar una pantalla su Dock desaparece. Al volver, reaparece con la misma clave.

## Configuración (`config.json`, `schemaVersion` 2)

```json
"dock": {
  "enabled": false,
  "edge": "bottom",
  "monitors": "primary",
  "iconSize": 48,
  "spacing": 8,
  "hoverEffect": "grow",
  "magnification": 1.45,
  "autoHide": false,
  "intelliHide": false,
  "reserveSpace": false,
  "hideTaskbar": false,
  "showRunning": true,
  "runningOnThisMonitor": false,
  "runningOnThisDesktop": true,
  "material": null,
  "items": [
    { "id": "a1", "kind": "widget", "zone": "left", "widget": "clock", "settings": {} },
    { "id": "b2", "kind": "app", "name": "Explorador", "target": "explorer.exe", "aumid": "Microsoft.Windows.Explorer" },
    { "id": "c3", "kind": "separator" },
    { "id": "d4", "kind": "widget", "zone": "right", "widget": "media", "settings": {} },
    { "id": "e5", "kind": "search" }
  ]
}
```

- `enabled` viene **apagado** en las configuraciones que se actualizan desde la v1: nadie se encuentra un Dock que no pidió. En una instalación nueva se pregunta en el primer arranque.
- `material: null` usa el del tema (liquid-glass.md).
- `iconSize` de 32 a 72 DIP, `spacing` de 0 a 24 y `magnification` de 1,0 a 1,8. Los valores fuera de rango se recortan al cargar, como hoy hace `ConfigStore`.

## Presupuesto de rendimiento

| Situación | Objetivo |
|---|---|
| Dock quieto | 0 temporizadores propios; solo eventos del rastreador |
| Efecto `grow` | < 5 % de un núcleo (medido: 0,9 % a 21 cuadros/s) |
| Efecto `magnify` | Opcional; medido 8 % de un núcleo a 30 cuadros/s mientras el puntero se mueve |
| Memoria extra por Dock | < 15 MB privados (se mide dentro de SackSpace en la Fase 3) |
| Oculto | Ventana oculta (`Visibility.Hidden`): no se dibuja |

La GPU queda descartada. Bajaba el coste del aumento a la mitad, pero sumaba unos 90 MB a todo el proceso, porque el modo de render de WPF es por proceso y no por ventana (ADR 0001).

## Material

El Dock va encima de las ventanas de las apps, así que no usa el fondo de pantalla difuminado: mentiría sobre lo que hay detrás. En Windows 11 lleva **cristal en vivo**: lo que de verdad hay detrás, desenfocado por el DWM.

- **Cómo (`DockGlass`):** WPF no puede desenfocar lo que hay detrás de una ventana. Debajo de la del Dock va otra que solo contiene un `HostBackdropBrush` de `Windows.UI.Composition`, recortado con las esquinas del tema y con su tinte encima. Es transparente a los clics y la dibuja el DWM, así que no toca el render por software. Memoria medida con y sin cristal: la misma (111–115 MB en la instancia de prueba).
- **Tinte (`DockGlassOpacity`):** el más fino con el que el texto llega a 4,5:1 sobre la peor ventana posible detrás (blanca con un tema oscuro, negra con uno claro).
- **Cuerpo (`DockPlate`):** sombra solo por fuera, borde con luz por dentro, una línea oscura de 1 px por fuera para que el canto se lea sobre ventanas claras, y el reflejo del tema. La sombra se hornea una vez con el hueco ya cortado y se estira en tres trozos cuando la barra crece: recortarla en cada cuadro subía el aumento del 10 % al 17 % de un núcleo.
- **Sin cristal en vivo** (Windows 10, material `solid`, transparencia apagada o contraste alto): el tinte del tema con opacidad de 0,80 o más, como antes. Las capturas de `--snapshot` también salen así, porque el cristal solo existe en pantalla.

## Composición

- **Iconos al mismo tamaño visual (`IconFit`):** los del Shell llenan su cuadro de formas muy distintas. Cada uno se escala para que ocupe la misma área (un cuadrado macizo, 0,82 de la casilla; un círculo, 0,92) y se centra por lo que dibuja, con tope de 0,94. Se piden a 256 px y se reducen una vez a su tamaño.
- **Zonas:** una línea fina separa los mini-widgets, las apps fijadas, las abiertas sin fijar y el grupo de la derecha. No cuenta como elemento ni se repite junto a un separador del usuario.
- **Sin casillas de fondo:** reloj, medidores y buscador van directamente sobre el cristal. La placa iluminada queda para el puntero y, más tenue, para la app de delante.
- **Movimiento al cambiar:** lo que sigue en el Dock se desliza desde donde estaba (240 ms), lo nuevo crece y la barra cambia de largo a la vez.

## Nombre de cada app

Sale de la app fijada o, si no está fijada, del nombre que le da el menú Inicio a su AppUserModelID, del que declara la propia ventana (`System.AppUserModel.RelaunchDisplayNameResource`) o de `FileVersionInfo.FileDescription` del exe, en ese orden. El icono y el exe que se abre siguen la misma idea (`RelaunchIconResource`, `RelaunchCommand`): dos copias del mismo exe con cuentas distintas solo se distinguen ahí. Nunca del título de la ventana: en el prototipo, Windows Terminal salía como «claude» porque ese era el título de la pestaña.

## Fuera de la 0.6

Pilas de carpetas, fijadas por espacio, listas de salto, varias filas e iconos animados.
