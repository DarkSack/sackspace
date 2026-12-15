# Diseño de SackSpace 0.6+

Especificación con la que se construyeron las fases 3 a 6 del plan de evolución, ya programadas. Cada documento dice qué se hace, con qué API de Windows y qué queda fuera.

| Documento | Qué define |
|---|---|
| [dock.md](dock.md) | El Dock: ventana, apps fijadas y abiertas, mini-widgets, auto-ocultar, varios monitores y la configuración |
| [widgets-v2.md](widgets-v2.md) | El contrato de widgets v2 (superficies, categoría, permisos, visibilidad) y el protocolo de los plugins aislados |
| [liquid-glass.md](liquid-glass.md) | Materiales, tokens del tema v2, movimiento y accesibilidad |
| [perfiles.md](perfiles.md) | Exportar e importar la configuración y cómo se reparten las pantallas |
| [adr-0001-dock.md](adr-0001-dock.md) | Fase 2: medición del prototipo del Dock y la decisión técnica |
| [fase3.md](fase3.md) | Fase 3: qué está hecho del núcleo, con la medición del índice |
| [fase4.md](fase4.md) | Fase 4: el Dock, el Centro de personalización, el tema v2 y la galería |
| [fase5.md](fase5.md) | Fase 5: los widgets nuevos |
| [fase6.md](fase6.md) | Fase 6: memoria, arranque y wizard |

## Decisiones tomadas (13-dic-2026)

| # | Decisión | Consecuencia |
|---|---|---|
| D1 | El Dock **acompaña** a la barra de tareas de Windows. Ocultarla es una opción que viene apagada. | Al salir de SackSpace la barra vuelve siempre, también tras un cierre forzado (ver dock.md, «Barra de Windows»). |
| D2 | La temperatura de la CPU se lee de **LibreHardwareMonitor** si está abierto. SackSpace no instala controladores. | Sin LHM, la tarjeta de CPU no muestra temperatura. La de la GPU va por ADLX o NVML. |
| D3 | Los plugins de terceros corren **aislados por defecto**, un proceso por plugin. | Los de confianza pueden seguir dentro del proceso si el usuario lo elige (ver widgets-v2.md). |
| D4 | Windows 10 2004+ queda **sin garantías**: arranca y usa el cristal propio, pero solo se prueba en Windows 11. | Mica solo en Windows 11 22H2+. No se hacen arreglos específicos para Windows 10. |
| D5 | **Sin Rust.** La base de .NET con WPF pesa 68 MB privados (Fase 0). | El índice de archivos ya se optimizó en C# (Fase 3: de 164 a 81 MB), así que Rust queda descartado. |

## Qué cambia respecto a hoy

- **Nuevo:** `Dock/` (ventana, rastreador de ventanas, elementos), superficies de widget (mini y desplegable), `PluginHost.exe`, tema v2 y perfiles.
- **Se reordena:** `SettingsWindow.cs` se parte en páginas del Centro de personalización. `SystemSampler` y compañía aprenden visibilidad.
- **Igual:** el escritorio por monitor, los espacios, el cristal sobre el fondo difuminado, la configuración atómica y los 18 widgets.

## Compatibilidad

- `config.json` pasa de `schemaVersion` 1 a 2 añadiendo la sección `dock`. Una configuración v1 se lee sin cambios. Al guardar, el archivo pasa a v2 y la copia `.bak` conserva la anterior.
- Los temas JSON v1 siguen valiendo. Los campos nuevos se derivan de los viejos (liquid-glass.md).
- Los plugins compilados contra 0.5 siguen cargando dentro del proceso: el descriptor solo gana propiedades `init` y el constructor posicional no cambia.

## Prototipo en WPF

El prototipo del Dock está en `prototipos/Dock`. Sirvió para ver el diseño y para medirlo en la Fase 2 ([ADR 0001](adr-0001-dock.md)). No entra en la solución ni en la CI. Para compilarlo y medirlo:

```
dotnet build prototipos/Dock -c Release -o <carpeta>
<carpeta>/DockPrototipo.exe --bench resultados.txt
```

Las demás opciones (`--gpu`, `--dwm`, `--simple`, `--lowq`, `--mica`) están descritas en `prototipos/Dock/App.cs`.
