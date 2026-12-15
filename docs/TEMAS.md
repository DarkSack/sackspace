# Temas

SackSpace trae 16 temas. Oscuros: Cristal oscuro, Medianoche, Aurora, Grafito, Sólido (sin cristal, para leer sobre cualquier fondo), Atardecer, Bosque, Océano, Neón, Rubí, Café y Cristal transparente (para fondos animados). Claros: Cristal claro, Sakura, Arena y Menta. Todos pasan una prueba: el texto principal llega a 7:1 y el secundario a 4,5:1 sobre su propio tinte.

Un tema es un archivo `.json` en la carpeta de temas (`%LOCALAPPDATA%\SackSpace\themes`). Se abre desde Personalizar › Apariencia › «Abrir la carpeta de temas». Cópialo ahí y pulsa «Recargar».

```json
{
  // Letras, números, "-" o "_". No puede repetir el de otro tema.
  "id": "mi-tema",
  "name": "Mi tema",
  "isDark": true,
  "accent": "#FF8A5C",
  "glassTint": "#2A1620",
  "glassOpacity": 0.5,
  "blurRadius": 44,
  "cornerRadius": 24,
  "foreground": "#FFF4EE",
  "secondaryForeground": "#E0B9A8",
  "border": "#33FFFFFF",
  "scrim": "#73000000",
  "fontFamily": "Segoe UI Variable Display, Segoe UI"
}
```

| Campo | Qué es |
|---|---|
| `isDark` | Decide el modo de la ventana Personalizar y el brillo del cristal. |
| `accent` | Color de acento cuando en Apariencia se elige «El del tema». |
| `glassTint` / `glassOpacity` | Color que cubre el fondo difuminado dentro de cada panel, y cuánto lo cubre (0 a 1). |
| `blurRadius` | Desenfoque del fondo, de 0 a 120. |
| `cornerRadius` | Radio de las esquinas, de 0 a 48. |
| `foreground` / `secondaryForeground` | Texto principal y secundario. |
| `border` | Contorno de los paneles. Suele ser blanco o negro casi transparente. |
| `scrim` | Sombra sobre el fondo cuando los paneles se suben. |
| `fontFamily` | Fuentes de la interfaz, en orden de preferencia. |

- **Colores**: `#RRGGBB` o `#AARRGGBB` (el primer par es la opacidad).
- **Campos que faltan**: toman el valor de «Cristal oscuro».
- **Comentarios y comas finales**: se permiten.
- **Un tema con errores**: no se carga, y el motivo sale en rojo en Apariencia.
## Campos de la versión 2 (opcionales)

Un tema sin ellos sigue funcionando: cada uno tiene un valor por defecto.

```json
{
  "material": "glass",                       // glass, glass-night, clear o solid
  "rim": { "top": "#66FFFFFF", "bottom": "#26FFFFFF", "width": 1 },
  "highlight": 0.10,                         // brillo del tercio de arriba, 0 a 0,4
  "shadow": 0.22,                            // fuerza de la sombra, 0 a 0,6
  "dock": { "cornerRadius": 26, "tintBoost": 0.05 },
  "motion": "normal"                         // normal, reducido o ninguno
}
```

| Campo | Qué es | Si falta |
|---|---|---|
| `material` | `glass`: cristal sobre el fondo. `glass-night`: cristal más cubierto (opacidad mínima 0,6). `clear`: sin tinte ni sombra. `solid`: superficie opaca, sin brillo. | `glass`, o `clear` si el usuario activó «Cristal transparente». |
| `rim` | Borde iluminado: color arriba, color abajo y grosor (0 a 4). | Arriba, `border` con el doble de opacidad; abajo, `border`; grosor 1. |
| `highlight` | Brillo en la parte de arriba de cada panel. | 0,10 en temas oscuros y 0,27 en claros. |
| `shadow` | Sombra de los paneles. | 0,22. |
| `dock` | Esquinas del Dock y cuánto más cubierto va que los paneles. | Esquinas del tema + 4; 0,05 más (nunca menos de 0,80). |
| `motion` | `reducido` quita deslizamientos, crecimientos y la lupa del Dock, y deja los fundidos. `ninguno` quita toda animación. | `normal`. |

**Accesibilidad**: si Windows tiene apagados los efectos de transparencia, o el contraste alto encendido, SackSpace usa `solid` sea cual sea el tema. Con contraste alto usa además los colores del sistema. Cambia en cuanto cambias Windows, sin reiniciar.

El tema «Sólido» de serie es el punto de partida para quien prefiere leer antes que ver el fondo.

- **Ajustes del usuario**: en Apariencia, el usuario puede cambiar la opacidad, el desenfoque y las esquinas de cualquier tema sin editar el archivo.
