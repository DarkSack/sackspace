# ADR 0001: el Dock se hace en WPF, con render por software y efecto de puntero sencillo

- **Estado:** propuesto (Fase 2, 14-dic-2026)
- **Prototipo:** `prototipos/Dock` (no entra en `SackSpace.slnx` ni en la CI)
- **Equipo de medida:** Windows 11 Pro 10.0.28000, pantalla 1920×1080 al 100 %, Radeon RX 6600, 9 ventanas de apps abiertas

## Contexto

La Fase 1 dejó el diseño del Dock (dock.md) con tres preguntas abiertas y un presupuesto: menos del 5 % de un núcleo con el aumento en marcha y menos de 15 MB de memoria extra. SackSpace dibuja todo por software (`RenderMode.SoftwareOnly`), así que había que comprobar si un Dock con aumento al estilo macOS cabe en ese presupuesto sin pasar a la GPU ni cambiar de tecnología.

## Qué se midió

El prototipo es una ventana de herramienta, siempre encima y sin activar (`WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`), con:

- tres apps fijadas;
- las ventanas abiertas agrupadas por AppUserModelID o por ruta del exe;
- un rastreador de ventanas por `RegisterShellHookWindow`;
- los iconos de `ShellIcons` y la sombra de `BakedShadow`, ambos enlazados desde la app.

La medida (`--bench`) son 5 s de arranque, 20 s quieto y dos barridos de 20 s del aumento. Los barridos simulan un puntero que cruza el Dock de ida y vuelta cada 2 s, sin mover el ratón real. El temporizador pedía 60 y 30 Hz; en la práctica se dibujaron unos 36 y 21 cuadros por segundo.

| Variante | CPU quieto (ms en 20 s) | Aumento ~36 cuadros/s | Aumento ~21 cuadros/s | Memoria privada |
|---|---|---|---|---|
| **Software, ventana en capas** (base) | 16 | 18,7 % | 8,0 % | 29 MB → 40 MB |
| Software, iconos escalados en bilineal | 0 | 14,1 % | 8,9 % | 29 → 39 MB |
| Software, ventana normal con transparencia del DWM | 297 | 15,7 % | 8,9 % | 30 → 41 MB |
| GPU (render por defecto de WPF) | 0 | 7,9 % | 3,2 % | **121 → 185 MB** |
| **Software, solo crece el icono bajo el puntero** | 62 | **4,0 %** | **0,9 %** | 29 → 38 MB |

Los porcentajes son de un núcleo. La memoria es la del proceso del prototipo entero, con el runtime de .NET y WPF. La memoria extra dentro de SackSpace se mide en la Fase 3.

El rastreador encontró las 9 ventanas en 17,8 ms con `EnumWindows`. Atendió 3 mensajes del Shell en 1,0 ms en total y no gasta nada mientras no pasa nada.

## Preguntas abiertas de la Fase 1

| Pregunta | Resultado |
|---|---|
| ¿Un clic en una ventana `WS_EX_NOACTIVATE` deja pasar el foco con `SetForegroundWindow`? | **Sí.** Probado con clics reales: activar el Explorador, minimizarlo con el segundo clic y restaurarlo con el tercero. Justo después de la llamada `GetForegroundWindow` aún puede devolver la ventana anterior, pero 400 ms después ya es la correcta. |
| ¿Mica funciona en una ventana WPF con `WindowChrome` y render por software? | **Sí.** `DWMWA_SYSTEMBACKDROP_TYPE = DWMSBT_MAINWINDOW` devuelve S_OK y la captura muestra Mica oscuro, igual que con GPU. El Centro de personalización puede usarlo sin cambiar el modo de render. |
| ¿`ABM_SETSTATE` con `ABS_AUTOHIDE` sirve en Windows 11 26H2? | **Sí** (probado con permiso del usuario en la build 28000). El estado pasa de 0 a 1 y la barra baja a 1078–1138, así que solo asoma una franja de 2 px. El área de trabajo pasa de 1020 a 1080 px de alto. Al volver a poner el estado guardado (0), la barra y el área de trabajo quedan como estaban. |

## Decisión

1. **Se queda WPF con render por software.** La GPU baja el coste del aumento a la mitad, pero suma unos 90 MB de memoria privada a todo el proceso, porque el modo de render es por proceso. Eso echa por tierra lo ganado en la Fase 0. Tampoco hay motivo para Rust: el coste está en rasterizar cada cuadro, no en el lenguaje.
2. **Ventana en capas (`AllowsTransparency`), como el escritorio.** La ventana normal con transparencia del DWM no mejora el coste de forma clara. Además pierde algo importante: los píxeles transparentes de una ventana en capas dejan pasar los clics, y los de una ventana normal no.
3. **El efecto por defecto es «crecer».** Solo el icono bajo el puntero crece a 1,2, con una animación de 120 ms. Cumple el presupuesto: 0,9 % a 21 cuadros/s y 4 % a 36.
4. **El aumento al estilo macOS es opcional y viene apagado.** Cuesta un 8 % de un núcleo a 30 cuadros/s, solo mientras el puntero se mueve sobre el Dock. Ajustes lo dice al encenderlo. Con él encendido, el tope de cuadros del Dock es de 30 y no de 60.
5. **El cristal del Dock no usa el fondo difuminado.** El Dock queda encima de las ventanas de las apps, y el fondo de pantalla difuminado mentiría sobre lo que hay detrás. Usa el tinte del tema con la opacidad del nivel 1 subida a 0,80. Un fondo acrílico del DWM con esquinas propias queda por probar en la Fase 4. **Hecho el 15-dic-2026** con `Windows.UI.Composition` en una ventana aparte (dock.md, «Material»); el tinte opaco queda de reserva.

## Consecuencias

- `dock.md` cambia `magnification` por `hoverEffect` (`grow`, `magnify` o `none`; por defecto `grow`) y el presupuesto de rendimiento queda con estos números.
- **El nombre de cada app sale de `FileVersionInfo.FileDescription`, no del título de la ventana.** En el prototipo, Windows Terminal salía como «claude» porque ese era el título de la pestaña.
- **Trampa de WPF:** con `SizeToContent`, la ventana del Dock lanza `Loaded` **antes** que `SourceInitialized`. Todo lo que necesita el HWND (rastreador, estilos) va en `SourceInitialized`.
- **Antes de dar el Dock por terminado** quedan tres cosas:
  - probar en pantallas con escala de 125 % y 150 %;
  - medir la memoria extra dentro de SackSpace.
