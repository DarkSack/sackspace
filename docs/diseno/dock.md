# Dock

Una barra flotante con las apps fijadas, las abiertas y mini-widgets. Acompaña a la barra de tareas de Windows (D1): no la sustituye salvo que el usuario lo pida.

## Ventana

- **Una ventana por monitor con Dock.** Es pequeña: mide lo que el contenido más el margen del aumento (`iconSize × magnification`), no la pantalla entera. Con render por software cada cuadro de animación copia solo ese rectángulo. Esa es la diferencia con las ventanas del escritorio, que ocupan la pantalla.
- **Estilos:** `WS_EX_TOOLWINDOW` (fuera de Alt+Tab y de la barra), `WS_EX_NOACTIVATE` (no roba el foco al hacer clic), `WS_EX_TOPMOST`, transparencia por píxel. Sin dueño `Progman`: el Dock va encima, no al fondo.
- **DPI:** PerMonitorV2, como el resto. Se rehace con el mismo aviso de cambio de monitores de `HostManager` (900 ms).
- **Posición:** borde `bottom`, `left`, `right` o `top`, centrado en el área de trabajo, a 8 px del borde. Si la barra de Windows está en el mismo borde, el Dock queda encima de ella, porque usa el área de trabajo y no los límites del monitor.
- **Reservar espacio (opcional, apagado):** se registra como AppBar con `SHAppBarMessage` (`ABM_NEW`, `ABM_QUERYPOS`, `ABM_SETPOS`). Las ventanas maximizadas ya no lo tapan. Se da de baja con `ABM_REMOVE` al salir.

> **Verificar en la Fase 2:**
> - Que con `WS_EX_NOACTIVATE` el clic del usuario da a SackSpace permiso para pasar el foco (`SetForegroundWindow`) a la app elegida. Si no lo da, se quita `NOACTIVATE` y se devuelve el foco tras la acción.
> - Que `ABM_SETSTATE` con `ABS_AUTOHIDE` sigue funcionando con la barra de Windows 11 26H2 (ver «Barra de Windows»).
> - Que `DWMWA_SYSTEMBACKDROP_TYPE` aplica Mica a una ventana WPF con `WindowChrome` y fondo transparente.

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

## Rastreador de ventanas (`IWindowTracker`)

Servicio nuevo en `Services/`, compartido por todos los Docks.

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
| Clic derecho | Menú: Fijar o quitar, Abrir la ubicación, Quitar del Dock | + Cerrar la ventana | + Cerrar todas |
| Pasar el puntero | Nombre tras 400 ms | Nombre + vista previa (`DwmRegisterThumbnail`, la compone el DWM sin copiar píxeles) | Tira de vistas previas |
| Arrastrar un icono | Reordenar. Soltarlo fuera lo quita, con «Deshacer» en el aviso. | | |
| Soltar archivos sobre un icono | Abrir esos archivos con esa app | | |

- **Atención:** `HSHELL_FLASH` pone un punto pulsante de acento bajo el icono hasta que la app pasa delante.
- **Mini-widgets:** clic abre su superficie `Popover` anclada sobre el elemento. Se cierra al hacer clic fuera, con Esc o al abrir otra.
- **Teclado:** `Ctrl+Alt+Shift+D` lleva el foco al Dock (como el buscador, `Ctrl+Alt+Shift+F`, para no robar AltGr). Flechas para moverse, Intro para activar, Menú contextual con la tecla de aplicación y Esc para salir. Cada elemento tiene nombre en UI Automation.

### Lo que no se puede con API pública

Se dice en Ajustes › Dock:

- Insignias y superposiciones de otras apps (el número de no leídos de la barra de Windows): las apps las mandan a `ITaskbarList3` del Explorador y nadie más puede leerlas.
- Iconos de la bandeja de otras apps.
- Listas de salto completas. Solo se pueden leer los recientes de algunas apps, así que queda fuera de la 0.6.

## Aumento

- Escala del icono bajo el puntero: `magnification` (1,0 a 1,8; por defecto 1,45). Los vecinos bajan con un coseno en un radio de 2 iconos.
- Solo `RenderTransform` (escala y desplazamiento). No se recalcula el diseño ni hay efectos en vivo.
- Mientras el puntero se mueve sobre el Dock: tope de 60 fps solo en esta ventana. Al salir vuelve el tope general de 30 fps. Con «Animaciones» apagado en SackSpace o en Windows, no hay aumento.

## Auto-ocultar

Estados: `Visible → Ocultando → Oculto → Apareciendo → Visible`.

- **Ocultar:** 800 ms después de que salga el puntero, si no hay un desplegable ni un menú abierto. Desliza hacia el borde en 180 ms.
- **Aparecer:** una franja transparente de 2 px y siempre encima en el borde recibe la entrada del puntero. Se espera 150 ms para no saltar al rozar el borde. No hay sondeo del ratón.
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
| Aumento y animaciones | < 5 % de un núcleo a 60 fps (se mide en la Fase 2) |
| Memoria extra por Dock | < 15 MB privados |
| Oculto | Ventana oculta (`Visibility.Hidden`): no se dibuja |

Si la Fase 2 no llega a esos números con render por software, se prueba la GPU **solo para la ventana del Dock** (`HwndTarget.RenderMode`) y se vuelve a medir.

## Fuera de la 0.6

Pilas de carpetas, fijadas por espacio, listas de salto, varias filas e iconos animados.
