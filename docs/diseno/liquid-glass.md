# Liquid Glass

La identidad visual de SackSpace sigue siendo el cristal sobre el fondo difuminado de antemano (`WallpaperService`). Liquid Glass le añade materiales con nombre, borde con luz, profundidad por niveles y movimiento medido. No hay desenfoque en vivo ni sombreadores: con render por software costarían CPU en cada cuadro.

## Materiales

| Material | Qué pinta | Para qué |
|---|---|---|
| `glass` | Fondo difuminado + tinte + borde con luz + reflejo superior + sombra horneada | El aspecto por defecto, el de hoy |
| `glass-night` | Igual que `glass` con tinte oscuro más denso (opacidad ≥ 0,6) | Fondos claros o mucho brillo |
| `clear` | Solo el tinte, muy leve, sobre el escritorio en vivo (el «Cristal transparente» de hoy) | Fondos animados (Wallpaper Engine, Lively) |
| `solid` | Color plano sin transparencia, con borde y sombra | Accesibilidad, «Efectos de transparencia» apagado en Windows o contraste alto |

El Centro de personalización (en Windows 11 22H2+) usa Mica de verdad (`DwmSetWindowAttribute(DWMWA_SYSTEMBACKDROP_TYPE, DWMSBT_MAINWINDOW)`) porque es una ventana normal y opaca. Funciona con el render por software de SackSpace, comprobado en la Fase 2 (ADR 0001). En Windows 10 usa `glass` (D4).

## Niveles de profundidad

| Nivel | Superficie | Sombra (horneada) | Opacidad del tinte |
|---|---|---|---|
| 0 | Paneles del escritorio | radio 24, desplazamiento 6, 22 % | la del tema |
| 1 | Dock | radio 28, desplazamiento 8, 28 % | tema + 0,05; con cristal en vivo, la mínima que se lee (dock.md, «Material») |
| 2 | Desplegables y menús | radio 32, desplazamiento 12, 32 % | tema + 0,12 |
| 3 | Hojas y Centro de personalización | radio 40, desplazamiento 16, 36 % | tema + 0,18 |

La sombra se sigue horneando en un mapa de bits (`BakedShadow`), nunca `DropShadowEffect`.

Al construirlo (Fase 4) los niveles 2 y 3 se quedaron con un mínimo de 0,94 en vez de «tema + 0,12/0,18»: flotan sobre ventanas sin difuminar. Los paneles (nivel 0) suben su opacidad solos si el texto no llega a 4,5:1 sobre el fondo (fase4.md).

## Tema v2 (JSON)

Los campos de hoy (docs/TEMAS.md) no cambian. Se añaden estos, todos opcionales:

```json
{
  "material": "glass",
  "rim": { "top": "#66FFFFFF", "bottom": "#14FFFFFF", "width": 1 },
  "highlight": 0.18,
  "shadow": 0.22,
  "dock": { "cornerRadius": 26, "tintBoost": 0.05 },
  "motion": "normal"
}
```

| Campo | Qué es | Si falta |
|---|---|---|
| `material` | Material por defecto | `glass` (o `clear` si `Appearance.ClearGlass` está encendido) |
| `rim` | Borde en degradado vertical: luz arriba y apagado abajo | `top` = `border` con el doble de alfa, `bottom` = `border` |
| `highlight` | Reflejo en el tercio superior (degradado blanco a transparente), 0 a 0,4 | 0,18 en temas oscuros, 0,10 en claros |
| `shadow` | Intensidad de la sombra del nivel 0, 0 a 0,6 | 0,22 |
| `dock` | Esquinas y refuerzo del tinte del Dock | `cornerRadius` + 4, refuerzo 0,05 |
| `motion` | `normal`, `reducido` o `ninguno` | `normal` |

## Legibilidad automática

El texto debe tener un contraste de al menos **4,5:1** con su cristal.

1. `WallpaperService` ya saca el color dominante de cada monitor. Ahora también saca la luminancia media del recorte de cada panel.
2. El color efectivo del cristal es el tinte mezclado con esa media según la opacidad.
3. Si el contraste con `foreground` baja de 4,5:1, la opacidad del tinte sube en pasos de 0,05 (hasta 0,9) solo en ese panel. Un panel con tinte propio no se toca, pero Ajustes avisa.

Es lo que hace que un tema oscuro siga leyéndose sobre un fondo de nieve sin que el usuario lo arregle a mano.

## Movimiento

| Token | Duración | Curva | Uso |
|---|---|---|---|
| `fast` | 120 ms | salida cúbica | Pasar el puntero, pulsar |
| `normal` | 180 ms | salida cúbica | Abrir desplegables, ocultar el Dock |
| `slow` | 260 ms | entrada y salida cúbica | Hojas, cambio de material |

- Se anima solo la opacidad y las transformaciones (`RenderTransform`). Nunca el tamaño de diseño, el desenfoque ni los colores, que con software se rasterizan enteros.
- `motion: reducido` deja los fundidos y quita los desplazamientos y el aumento. `ninguno` lo quita todo.
- Se respeta la opción de Windows «Efectos de animación» (`SystemParameters.ClientAreaAnimation`) además de la de SackSpace.

## Accesibilidad

- «Efectos de transparencia» de Windows apagado (`HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\EnableTransparency` = 0): material `solid` en todo.
- Contraste alto (`SystemParameters.HighContrast`): `solid` con los colores del sistema (`SystemColors`), sin reflejo ni sombra.
- Foco visible de 2 px en el color de acento en todo lo que se puede usar con teclado.
- Tamaños mínimos de 32×32 DIP para lo que se pulsa en el Dock y en los desplegables.

## Temas integrados

Los cinco de hoy (Cristal oscuro, Cristal claro, Medianoche, Aurora y Grafito) reciben `material` y `rim` explícitos. Se añade **Sólido** (`solid`, alto contraste) para quien quiera legibilidad máxima sin depender del fondo.
