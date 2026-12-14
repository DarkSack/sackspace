# Fase 4: interfaz (en curso)

| Parte | Estado |
|---|---|
| Dock 1.0 | Hecho (ver abajo) |
| Superficies de widget (mini y desplegable) y `WidgetContext.Visible` | Hecho para el Dock |
| Centro de personalización (Ajustes en páginas) | Pendiente |
| Selector de temas y tokens del tema v2 | Pendiente |
| Release 0.6 | Pendiente: se publica solo cuando Sack lo pida |

## Dock 1.0

Programado según [dock.md](dock.md). Código en `src/SackSpace/Dock/` (espacio de nombres `SackSpace.Docking`, porque `SackSpace.Dock` choca con `Dock.Top` de WPF).

- `DockManager`: una `DockWindow` por pantalla elegida, la lista de ventanas compartida (`WindowTracker`), la barra de Windows, las vistas previas y los avisos con «Deshacer».
- `DockWindow`: apps fijadas y abiertas, mini-widgets a la izquierda y a la derecha, separadores y búsqueda; los cuatro bordes; efecto `grow`, `magnify` (máximo 30 actualizaciones por segundo) o `none`; clic, clic central, menú contextual, arrastrar para reordenar o quitar, soltar archivos sobre un icono y punto de atención; auto-ocultar con franja de 2 px, `intelliHide`, ocultar con pantalla completa, `reserveSpace` como AppBar y el teclado con Ctrl+Alt+Shift+D.
- `hideTaskbar` guarda el estado previo en `dock-taskbar.json` y lo devuelve al salir, al apagar el Dock o, tras un cierre forzado, en el siguiente arranque.
- Mini-widgets: Reloj, Monitor del sistema, Multimedia, Clima y Temporizador (`Widgets/DockMinis.cs`). El desplegable usa la vista de panel. El resto de widgets con superficie Dock en su descriptor siguen solo en panel: `WidgetRegistry.ForDock` solo ofrece los que tienen `IWidgetSurfaces`.
- Los widgets del Dock guardan sus opciones en la entrada (`DockEntry.Settings`); el temporizador del Dock también avisa al terminar.
- Ajustes › Dock tiene todas las opciones, la lista de elementos y el aviso de lo que Windows no deja hacer.
- Configuración: `schemaVersion` 2. Una configuración anterior lee el Dock apagado y con los elementos de inicio; en una instalación nueva se ofrece en el aviso del primer arranque.

### Probado

Con una instancia aparte (`--data`) y UI Automation, sin ratón:

- Abajo y a la izquierda, con iconos, nombres y puntos de ventanas abiertas.
- El desplegable del Reloj.
- Añadir Monitor del sistema y un separador desde Ajustes.
- Auto-ocultar: se esconde y deja la franja; Ctrl+Alt+Shift+D (WM_HOTKEY enviado a la ventana de atajos) lo devuelve; Esc lo esconde otra vez.

Sin probar: arrastrar, el menú contextual, la vista previa y soltar archivos (necesitan el ratón), `reserveSpace` y `hideTaskbar` en el equipo real, y los escalados de 125 % y 150 %.

### Memoria

Misma configuración, Dock abajo con 12 elementos y lupa, 20 s después de arrancar (`dotnet build -c Release`), dos tandas:

| | Privada | En uso |
|---|---|---|
| Dock apagado | 82–83 MB | 198–199 MB |
| Dock encendido | 86–87 MB | 203–205 MB |

El Dock suma unos 4 MB privados; el presupuesto era de 15 MB. En reposo no corre ningún temporizador propio: el de ocultar y el del punto de atención solo cuentan cuando hace falta. El mini-widget del sistema muestrea cada 2 s mientras el Dock está a la vista.

### Pendiente del Dock

- Windows Terminal sale como «Windows Terminal Host» y Steam como «Steam Client WebHelper»: su ventana no da AUMID y el nombre sale del exe.
- Cambiar de escritorio virtual no manda mensaje del shell: la lista se rehace cuando pasa al frente una ventana que no estaba (atajo anotado en `WindowTracker`).
