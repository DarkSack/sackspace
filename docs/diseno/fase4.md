# Fase 4: interfaz

| Parte | Estado |
|---|---|
| Dock 1.0 | Hecho (ver abajo) |
| Superficies de widget (mini y desplegable) y `WidgetContext.Visible` | Hecho para el Dock |
| Centro de personalización (Ajustes en páginas) | Hecho (ver abajo) |
| Selector de temas y tokens del tema v2 | Hecho (ver abajo) |
| Galería con filtros y PluginHost completo | Hecho (ver abajo) |
| Release 0.6 | Publicada como beta (`v0.6.0-beta.1`, 14-12-2026) |
| Release 1.0 | Publicada (`v1.0.0`, 15-12-2026) |

## Dock 1.0

Programado según [dock.md](dock.md). Código en `src/SackSpace/Dock/` (espacio de nombres `SackSpace.Docking`, porque `SackSpace.Dock` choca con `Dock.Top` de WPF).

- `DockManager`: una `DockWindow` por pantalla elegida, la lista de ventanas compartida (`WindowTracker`), la barra de Windows, las vistas previas y los avisos con «Deshacer».
- `DockWindow`: apps fijadas y abiertas, mini-widgets a la izquierda y a la derecha, separadores y búsqueda; los cuatro bordes; efecto `grow`, `magnify` (máximo 30 actualizaciones por segundo) o `none`; clic, clic central, menú contextual, arrastrar para reordenar o quitar, soltar archivos sobre un icono y punto de atención; auto-ocultar con una franja en el borde, `intelliHide`, ocultar con pantalla completa, `reserveSpace` como AppBar y el teclado con Ctrl+Alt+Shift+D.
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

Lo que necesita ratón (arrastrar, menú contextual, vista previa, soltar archivos), `reserveSpace` y `hideTaskbar` lo cubre `tests/SackSpace.Interfaz`, que solo corre en GitHub Actions (`interfaz.yml`). Sin probar: los escalados de 125 % y 150 %.

### Memoria

Misma configuración, Dock abajo con 12 elementos y lupa, 20 s después de arrancar (`dotnet build -c Release`), dos tandas:

| | Privada | En uso |
|---|---|---|
| Dock apagado | 82–83 MB | 198–199 MB |
| Dock encendido | 86–87 MB | 203–205 MB |

El Dock suma unos 4 MB privados; el presupuesto era de 15 MB. En reposo no corre ningún temporizador propio: el de ocultar y el del punto de atención solo cuentan cuando hace falta. El mini-widget del sistema muestrea cada 2 s mientras el Dock está a la vista.

### Pendiente del Dock

- ~~Windows Terminal sale como «Windows Terminal Host» y Steam como «Steam Client WebHelper»~~ Arreglado: si la ventana no da AUMID se pide al proceso (`GetApplicationUserModelId`, apps empaquetadas como Terminal), y un proceso «…helper» dentro de la carpeta de su padre cuenta como el padre (`HelperProcess`, Steam, Electron, CEF). Comprobado con los procesos reales de este PC.
- Cambiar de escritorio virtual no manda mensaje del shell. Con cada ventana que pasa al frente (o ninguna, en un escritorio vacío) se mira si alguna de la lista ya está en otro escritorio (`IsWindowOnCurrentVirtualDesktop`, documentada) y entonces se rehace. Probado cambiando de escritorio en `interfaz.yml`.

## Centro de personalización

La ventana de Ajustes pasa a llamarse «Personalizar SackSpace» y se parte en un archivo por página (`src/SackSpace/Settings/Pages/`): General, Apariencia, Espacios, Dock, Widgets, Atajos de teclado, Perfiles, Datos y privacidad, Acerca de.

- **Perfiles** (nueva): exportar e importar `.sackspace` y las tarjetas del perfil pendiente, que antes estaban en Datos.
- **Widgets** (nueva): los widgets de terceros, que antes estaban en Datos, y cómo añadir uno en el escritorio.
- Los menús de la bandeja, la barra de espacios y el panel dicen «Personalizar».

## Tema v2

Lo que pedía `liquid-glass.md`, salvo lo marcado abajo:

- `ThemeDefinition` acepta `material`, `rim`, `highlight`, `shadow`, `dock` y `motion`, validados. `ResolvedTheme` decide el material efectivo y rellena los valores por defecto. Detalle para autores de temas en `docs/TEMAS.md`.
- El borde de los paneles, la barra de espacios y el Dock es un degradado vertical (`rim`). El brillo y la sombra siguen al tema.
- `clear` sustituye la comprobación de «Cristal transparente» en el escritorio, los paneles y la barra. `solid` deja opaco incluso un panel con opacidad propia.
- Accesibilidad: efectos de transparencia apagados o contraste alto fuerzan `solid` (con contraste alto, los colores del sistema). Se vuelve a leer con `UserPreferenceChanged`.
- `motion: reducido` quita deslizamientos, `Pop`, `ScaleTo`, la lupa del Dock y su deslizamiento al ocultarse. Los fundidos se quedan.
- Tema «Sólido» de serie. Los cinco temas de antes llevan `material` y `rim` explícitos.
- Selector: filtro Todos, Oscuros o Claros; cada tarjeta dice su material; aviso cuando Windows obliga al sólido.

### Probado

- 154 pruebas (5 nuevas en `ThemeV2Tests`).
- Por UIA en una instancia aparte: las nueve páginas abren, el filtro «Oscuros» deja cinco temas, elegir «Sólido» vuelve opaco el Dock.

### Pendiente del tema v2

- ~~Contraste automático~~ Hecho: en cristal esmerilado, cada panel mira el fondo difuminado bajo él (rejilla de 6×6, `HostView.ReadableOpacity`) y sube la opacidad de su tinte lo justo para que el texto secundario llegue a 4,5:1 (`Core/Themes/Contrast.cs`, máximo 0,95). Sobre un fondo oscuro no cambia nada. Probado con `--snapshot` y un fondo mitad negro y mitad claro. No se aplica al cristal transparente (enseña el escritorio en vivo, que no se puede medir) ni al sólido.
- Niveles 2 y 3 (menús y hojas): se quedan con la opacidad mínima de 0,94 (decisión del 14-12). Flotan sobre ventanas sin difuminar, y con «tema + 0,12» un tema de 0,45 daría 0,57, que no se lee sobre una ventana clara.
- Contraste alto y transparencia apagada: probados en `interfaz.yml` (el Dock sigue en pie y cambia en vivo).

## Galería y PluginHost

- **Galería («Añadir widget»):** búsqueda por nombre o descripción (sin distinguir mayúsculas ni tildes), filtro por categoría (solo las que tienen widgets) y, en cada tarjeta, etiquetas de Dock y permisos. Los widgets de un plugin dicen «Extensión: nombre · autor». Las filas miden lo que su tarjeta más alta, no la más alta de toda la galería.
- **`initialize` y `create` llevan los tokens del tema** (`PluginTheme.Tokens`). Al arrancar salen de la configuración; después, del tema aplicado.
- **`visible`:** el panel avisa al plugin cuando deja de verse o vuelve (`IsolatedContext.Visible` y `VisibleChanged`).
- **`settingsChanged`:** cambiar opciones ya no rehace el panel. Los widgets integrados que implementen `ISettingsListener` y los de plugin que implementen `IIsolatedSettingsAware` las aplican ellos mismos; el resto se crea otra vez como antes.
- **Plugin aislado dentro de SackSpace** (`general.inProcessPlugins`): el mismo bucle del plugin corre en un hilo del propio proceso, por la misma tubería con nombre, así que el reinicio único y «Se detuvo» funcionan igual. Un perfil importado no trae esta lista.

Probado: 158 pruebas (tema, visibilidad y opciones por la tubería, con y sin `IIsolatedSettingsAware`). En la instancia de prueba, `DaysUntilIsolated` arrancó dentro de SackSpace sin proceso hijo y su panel se dibujó («Navidad, 10 días»), visto con `--snapshot`.

