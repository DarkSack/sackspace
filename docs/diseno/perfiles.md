# Perfiles: exportar e importar

En SackSpace, «perfil» es una **copia completa de la configuración** para llevarla a otro PC, guardarla como respaldo o compartirla. Para cambiar de distribución en el día a día ya están los espacios, y eso no cambia. Así no hay dos cosas que hagan lo mismo.

## Archivo `.sackspace`

Un ZIP con:

| Ruta | Contenido |
|---|---|
| `perfil.json` | Metadatos (ver abajo) |
| `config.json` | La configuración, con los secretos y datos de la máquina quitados |
| `themes/*.json` | Los temas propios en uso |
| `wallpaper.<ext>` | La imagen de `Appearance.CustomWallpaper`, si hay y pesa menos de 20 MB |

```json
{
  "format": 1,
  "name": "Casa",
  "createdAt": "2026-12-14T10:00:00-06:00",
  "app": "0.6.0",
  "schemaVersion": 2,
  "monitors": [
    { "key": "\\\\?\\DISPLAY#…", "name": "Principal", "primary": true, "x": 0, "y": 0, "width": 1920, "height": 1080, "scale": 1.25 }
  ],
  "plugins": ["autor.diashasta"]
}
```

### Qué nunca entra

- `twitch.dat` y cualquier token (cifrados con DPAPI, que solo sirven en esa cuenta y ese PC).
- `files.idx`, `logs/` y las copias `config.antes-*.json`.
- Los binarios de los plugins: solo sus id, para avisar al importar de los que faltan.
- `PlayTime`, que es el historial de juego de esa máquina. Se puede incluir con una casilla, apagada por defecto.
- Las rutas de las opciones de Uso de IA, porque apuntan a carpetas de credenciales.

## Exportar

Centro de personalización › Perfiles › Exportar: nombre, casilla de tiempo de juego y destino. Se escribe a un archivo temporal y luego se mueve, igual que `ConfigStore`.

## Importar

1. Se valida el ZIP: `format`, `schemaVersion` ≤ al actual y tamaño total por debajo de 50 MB. Solo se aceptan rutas internas conocidas, sin `..`.
2. **Copia de seguridad:** `config.antes-importar-<fecha>.json` en la carpeta de datos.
3. **Reparto de pantallas:**
   - La misma clave de monitor va a la misma pantalla.
   - Si no coincide, primero la principal con la principal y después las demás por posición relativa (izquierda, derecha, arriba) y luego por tamaño.
   - Una hoja muestra el reparto propuesto con los dibujos de las pantallas, como en Ajustes › Espacios, y se puede cambiar antes de aceptar.
   - Las pantallas del perfil que no se asignan conservan sus paneles guardados sin mostrarse, como hoy hace una pantalla desconectada.
4. Se reemplaza la configuración y se reconstruyen las vistas (el mismo camino que un cambio de monitores).
5. Aviso con «Deshacer», que restaura la copia del paso 2.

## Fuera de la 0.6

Perfiles en la nube, sincronización entre PCs y perfiles que cambian solos.
