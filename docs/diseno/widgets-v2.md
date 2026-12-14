# Contrato de widgets v2

El contrato v1 (`WidgetDescriptor` + `IWidgetFactory` + `WidgetContext`) sigue igual. La v2 **añade** cosas sin romper los plugins ya compilados.

## Descriptor

Se añaden propiedades `init` al registro. El constructor posicional no cambia, así que un plugin compilado contra 0.5 sigue cargando.

```csharp
[Flags] public enum WidgetSurface { Panel = 1, Dock = 2, Popover = 4 }

public enum WidgetCategory { System, Productivity, Media, Network, Personalization, Entertainment, Integrations }

[Flags]
public enum WidgetPermission
{
    None = 0,
    Internet = 1,        // sale a internet (clima, Twitch, IA)
    LocalNetwork = 2,    // habla con servicios del PC o de la red local (OBS, SSApp, SackClips)
    Files = 4,           // lee archivos o carpetas del usuario (almacenamiento, accesos)
    Processes = 8,       // lee procesos o ventanas de otras apps (monitor, tiempo de juego)
    Clipboard = 16,      // lee el portapapeles
    Audio = 32,          // cambia el volumen o la salida de audio
    Accounts = 64,       // usa tokens o cuentas guardadas (Twitch, uso de IA)
}

public sealed record WidgetDescriptor(/* los 9 campos de hoy */)
{
    public WidgetCategory Category { get; init; } = WidgetCategory.Productivity;
    public WidgetSurface Surfaces { get; init; } = WidgetSurface.Panel;
    public WidgetPermission Permissions { get; init; }
    /// <summary>Ancho en el Dock, en iconos (1 a 4).</summary>
    public int DockSlots { get; init; } = 1;
}
```

> **Hecho en la Fase 3:** las enumeraciones, las cuatro propiedades y la tabla de abajo ya están en `SackSpace.Core/Widgets/WidgetDescriptor.cs`. Todavía nadie las lee: la galería y el Dock las usarán en la Fase 4. Las categorías de la tabla van en español; en el código, en inglés.

### Los 18 widgets actuales

| Widget | Categoría | Superficies | Permisos |
|---|---|---|---|
| Reloj | Productividad | Panel, Dock, Popover | — |
| Calendario | Productividad | Panel, Popover | — |
| Notas | Productividad | Panel, Popover | — |
| Tareas | Productividad | Panel, Popover | — |
| Monitor del sistema | Sistema | Panel, Dock, Popover | Processes |
| Multimedia | Multimedia | Panel, Dock, Popover | — |
| Accesos | Productividad | Panel | Files |
| Discos | Sistema | Panel, Dock | — |
| Red | Red | Panel, Dock | — |
| Clima | Entretenimiento | Panel, Dock, Popover | Internet |
| Temporizador | Productividad | Panel, Dock, Popover | — |
| Horario | Productividad | Panel | — |
| Uso de IA | Integraciones | Panel, Dock, Popover | Internet, Files, Accounts |
| Almacenamiento | Sistema | Panel | Files |
| OBS | Integraciones | Panel, Dock, Popover | LocalNetwork |
| Tiempo de juego | Entretenimiento | Panel | Processes |
| Twitch | Integraciones | Panel, Dock | Internet, Accounts |
| Portapapeles | Productividad | Panel, Popover | Clipboard |

## Fábrica

`IWidgetFactory.Create(WidgetContext)` sigue creando la vista de panel. Las demás superficies son opcionales:

```csharp
public interface IWidgetSurfaces
{
    /// <summary>Vista de alto = tamaño de icono del Dock y ancho = DockSlots × icono.</summary>
    FrameworkElement CreateMini(WidgetContext context);
    /// <summary>Vista del desplegable; null = se usa la de panel a su tamaño por defecto.</summary>
    FrameworkElement? CreatePopover(WidgetContext context);
}
```

Una fábrica sin `IWidgetSurfaces` solo ofrece `Panel`, aunque su descriptor diga otra cosa. Lo comprueba el registro al cargar y lo avisa en el registro de errores.

## Contexto

```csharp
public sealed class WidgetContext
{
    // … lo de hoy: Panel, Settings, Services, Host, Scale, Save(), Toast(), Resize() …
    public WidgetSurface Surface { get; }
    /// <summary>Se ve de verdad: su espacio está activo, su pantalla no está en reposo, el Dock no está oculto y no hay pantalla completa.</summary>
    public bool Visible { get; }
    public event Action<bool>? VisibleChanged;

    /// <summary>Llama a start al hacerse visible y a stop al dejar de serlo (y al desecharse).</summary>
    public void WhileVisible(Action start, Action stop);
}
```

- `Settings` sigue siendo el JSON del panel. En el Dock es el `settings` del elemento `widget`. El desplegable comparte el `Settings` de su mini-widget.
- **Regla de actualización:** un widget no consulta nada mientras `Visible` es falso. Los servicios compartidos lo hacen cumplir: `SystemSampler.Subscribe(owner, …)` ya funciona por dueño, y `WhileVisible` suscribe y desuscribe. Los eventos que existen (SMTC, ganchos del Shell, `NetworkChange`) se prefieren a los intervalos.
- **Panel compatible:** `PanelState` no cambia. Un widget de panel tiene `Surface = Panel`.

## Galería y Administrador de widgets

- Filtro por categoría y superficie, y búsqueda por nombre.
- Cada tarjeta muestra superficies y permisos como etiquetas. Los de un plugin llevan además «Extensión» y su autor.
- Añadir al Dock solo se ofrece si `Surfaces` incluye `Dock`.

## Plugins (D3)

### Manifiesto

Cada plugin trae un `plugin.json` junto a su DLL o exe:

```json
{
  "id": "autor.diashasta",
  "name": "Días hasta",
  "version": "1.0.0",
  "author": "Autor",
  "contract": 2,
  "isolation": "process",
  "entry": "DaysUntil.dll",
  "permissions": ["Internet"]
}
```

Sin `plugin.json` (plugins de 0.5) se trata como `"isolation": "inproc"`, `"contract": 1`, y el usuario tiene que activarlo a mano, como hoy.

### Dos modos

| | `inproc` (de confianza) | `process` (aislado, por defecto) |
|---|---|---|
| Dónde corre | Dentro de SackSpace (como hoy) | `SackSpace.PluginHost.exe`, un proceso por plugin |
| Vista | `FrameworkElement` propio de WPF | Vista declarativa que dibuja SackSpace |
| Si falla | Puede tumbar SackSpace | El panel dice «Se detuvo». Se reinicia una vez; si vuelve a fallar, queda parado hasta el siguiente arranque. |
| Activarlo | Interruptor + aviso: «Corre con todos tus permisos dentro de SackSpace» | Interruptor + lista de permisos declarados |

### Límites del proceso aislado

- **Job Object** con `JOB_OBJECT_LIMIT_PROCESS_MEMORY` (256 MB por defecto), `JOB_OBJECT_CPU_RATE_CONTROL` (5 % de la CPU) y `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` (muere con SackSpace).
- **Nivel de integridad bajo:** no puede escribir en las carpetas del usuario ni en el registro normal. Sí puede leer, igual que cualquier proceso del usuario.
- **Lo que no se promete:** los permisos declarados se muestran y se usan para decidir, pero en la v1 no se imponen. Un proceso aislado aún puede leer archivos y salir a internet. AppContainer, que sí los impondría, queda para después. Ajustes lo dice tal cual.

### Protocolo (JSON-RPC 2.0 por tubería con nombre)

`SackSpace.exe --plugin-host --plugin <carpeta> --pipe SackSpace.Plugin.<pid>.<id>.<aleatorio>` (el mismo exe en otro modo; ver fase3.md). SackSpace crea la tubería con una DACL que solo admite al usuario actual y una etiqueta de integridad baja (SDDL `S:(ML;;NW;;;LW)`). Sin esa etiqueta, el proceso de integridad baja no podría conectarse.

| Dirección | Método | Datos |
|---|---|---|
| SackSpace → plugin | `initialize` | `contract`, `locale`, tokens del tema (colores y tamaños) |
| plugin → SackSpace | respuesta | `widgets`: lista de descriptores |
| SackSpace → plugin | `create` | `instance`, `widget`, `surface`, `settings` |
| plugin → SackSpace | `render` | `instance`, `view` (árbol declarativo) |
| SackSpace → plugin | `event` | `instance`, `target` (id del control), `kind` (`click`, `toggle`, `input`), `value` |
| plugin → SackSpace | `save` | `instance`, `settings` |
| SackSpace → plugin | `visible` | `instance`, `visible` |
| SackSpace → plugin | `settingsChanged`, `dispose` | `instance` |
| plugin → SackSpace | `log`, `toast` | texto |

**Vista declarativa:** `column`, `row`, `text` (`style`: título, cuerpo, pie), `glyph`, `bar` (0 a 1), `pill` (botón), `toggle`, `input`, `image` (PNG en base64, 256 KB como máximo), `list`, `spacer`. Son los mismos bloques que `Ui.cs`, así que el aspecto es igual al de los integrados.

**Límites del protocolo:** 10 `render` por segundo y por instancia (el resto se agrupa), 1 MB por mensaje. Un plugin que no responde a `initialize` en 5 s se da por fallido.

## Fuera de la v2

Permisos impuestos con AppContainer, tienda de plugins y plugins que dibujan con su propio motor.
