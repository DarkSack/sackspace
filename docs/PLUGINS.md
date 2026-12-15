# Widgets de terceros (plugins)

Un plugin añade widgets a la galería de SackSpace. Hay dos clases:

- **Aislado** (recomendado, desde la 0.6): trae un `plugin.json` y corre en un proceso aparte, de integridad baja (no puede escribir en las carpetas del usuario ni en el registro), con 256 MB y el 5 % del procesador como máximo. No dibuja con WPF: manda una vista declarativa y SackSpace la pinta con sus propios controles. Ver «Plugins aislados» al final.
- **Dentro del proceso** (los de la 0.5): una DLL que corre **dentro de SackSpace con los permisos del usuario**.

Todos vienen apagados y el usuario los activa a mano en Ajustes › Datos y privacidad › Widgets de terceros. Los cambios se aplican al reiniciar.

## Dónde va

```
%LOCALAPPDATA%\SackSpace\plugins\<Nombre>\<Nombre>.dll
```

La carpeta y la DLL se llaman igual. Solo se copia la DLL del plugin (y sus dependencias propias); nunca `SackSpace.dll` ni `SackSpace.Core.dll`.

## El contrato

Cualquier clase pública que implemente `SackSpace.Widgets.IWidgetFactory` y tenga constructor sin parámetros:

```csharp
public sealed class MiFactory : IWidgetFactory
{
    public WidgetDescriptor Descriptor { get; } = new(
        "autor.miwidget", "Mi widget", "Qué hace.", Glyphs.Calendar,
        DefaultWidth: 260, DefaultHeight: 150, MinWidth: 200, MinHeight: 120,
        Settings: [new WidgetSetting("ciudad", "Ciudad", WidgetSettingKind.Text, "Madrid")]);

    public FrameworkElement Create(WidgetContext c) => new MiVista(c);
}
```

- **Id**: único y con prefijo del autor (`autor.nombre`). Si choca con un widget integrado o de otro plugin, se ignora.
- **Opciones**: se leen de `c.Settings` (JSON). La hoja de opciones se dibuja sola a partir de `Settings`; al cambiarlas el panel se vuelve a crear.
- **Guardar datos propios**: escríbelos en `c.Settings` y llama a `c.Save()`.
- **Limpieza**: si la vista se suscribe a eventos o timers, implementa `IDisposable`; se llama cuando el panel sale de la pantalla.
- **Aspecto**: usa `Ui.Header`, `Ui.Text`, `Ui.Pill`… para que se vea como el resto y siga el tema.
- **Errores**: si `Create` lanza una excepción, el panel muestra «Este widget no se pudo cargar» y el error queda en el registro.

## El proyecto

Mira `samples/DaysUntil`: referencia `SackSpace` y `SackSpace.Core` con `Private="false" ExcludeAssets="runtime"` y `EnableDynamicLoading`. Compílalo con

```
dotnet build samples/DaysUntil -c Release
```

y copia `DaysUntil.dll` a `plugins\DaysUntil\`.

El contrato sigue a la versión de SackSpace: un plugin compilado contra una versión puede dejar de cargar en otra si cambian estas clases. En ese caso Ajustes dice «No es compatible con esta versión de SackSpace».

## Plugins aislados

La carpeta lleva `plugin.json` y la DLL:

```json
{
  "id": "autor.diashasta",
  "name": "Días hasta",
  "version": "1.0.0",
  "author": "Autor",
  "contract": 2,
  "isolation": "process",
  "entry": "DiasHasta.dll",
  "permissions": ["Internet"]
}
```

`permissions` admite `Internet`, `LocalNetwork`, `Files`, `Processes`, `Clipboard`, `Audio` y `Accounts`. La galería y Personalizar los muestran, pero en esta versión no se imponen.

La DLL referencia solo `SackSpace.Core` (con `Private="false" ExcludeAssets="runtime"`) y tiene clases públicas que implementan `IIsolatedWidgetFactory`:

```csharp
public sealed class MiFactory : IIsolatedWidgetFactory
{
    public WidgetDescriptor Descriptor { get; } = new("autor.miwidget", "Mi widget", "Qué hace.", Glyphs.Calendar, 260, 150, 200, 120, []);
    public IIsolatedWidget Create(IsolatedContext c) => new MiWidget(c);
}

public sealed class MiWidget : IIsolatedWidget
{
    private readonly IsolatedContext _c;
    public MiWidget(IsolatedContext c) { _c = c; Draw(); }
    private void Draw() => _c.Render(ViewNode.Column(ViewNode.Label("Hola", "title"), ViewNode.Pill("ok", "Pulsa")));
    public void OnEvent(string target, string kind, string? value) { if (target == "ok") _c.Toast("Pulsado"); }
    public void Dispose() { }
}
```

- **Vista:** `column`, `row`, `list`, `text` (`title`, `body`, `caption`), `glyph`, `bar` (0 a 1), `pill`, `toggle`, `input`, `image` (PNG de 256 KB como máximo) y `spacer`. Como mucho 1000 nodos y 32 niveles. SackSpace dibuja 10 vistas por segundo como mucho; vale la última.
- **Eventos:** `click` (pill), `toggle` (`"true"`/`"false"`) e `input` (al pulsar Intro, con el texto).
- **Datos:** en `c.Settings`, y `c.Save()` para guardarlos (256 KB como máximo).
- **Tema:** `c.Theme` trae los colores y tamaños del tema (`isDark`, `material`, `accent`, `foreground`, `secondaryForeground`, `glassTint`, `cornerRadius`, `motion`), como texto `#RRGGBB` o número.
- **Visibilidad:** `c.Visible` es falso mientras el panel no se ve (otro espacio, pantalla en reposo, pantalla completa). Escucha `c.VisibleChanged` y para tus temporizadores mientras tanto.
- **Opciones:** al cambiarlas en la hoja de opciones, `c.Settings` ya trae las nuevas. Si tu widget implementa `IIsolatedSettingsAware`, se llama a `OnSettingsChanged()` y conserva su estado. Si no, se desecha y se crea otra vez.
- **Dentro de SackSpace:** en Personalizar › Widgets, un plugin aislado ya activado ofrece «Correr dentro de SackSpace». Gasta menos memoria (no hay proceso aparte), pero corre con todos los permisos del usuario y un fallo grave puede cerrar SackSpace. Usa el mismo protocolo, así que el plugin no cambia.
- **Si falla:** si el proceso se cae, SackSpace lo arranca otra vez una sola vez. Si vuelve a caerse, el panel dice «Se detuvo» hasta reiniciar SackSpace. Un plugin que no contesta en 5 s al arrancar se da por fallido.

Ejemplo completo: `samples/DaysUntilIsolated`. Compílalo con `dotnet build samples/DaysUntilIsolated -c Release` y copia `plugin.json` y `DaysUntilIsolated.dll` (no `SackSpace.Core.dll`) a `plugins\DaysUntilIsolated\`.
