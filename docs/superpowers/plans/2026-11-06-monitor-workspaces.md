# Espacios por pantalla: plan de implementación

> Ejecución: `superpowers:executing-plans`, una parte verificable a la vez. No hacer commit ni publicar: Sack no lo ha pedido.

**Objetivo:** permitir elegir lista compartida o lista propia por pantalla, con selección independiente y restauración al reconectar.

**Diseño acordado:** selector en Ajustes › Espacios. Lista compartida mantiene los espacios existentes; lista propia guarda listas independientes por pantalla. Cada modalidad conserva su distribución y selección. Ambas usan una barra por pantalla. La identidad es la clave estable de monitor que SackSpace ya usa; los datos de pantallas ausentes se conservan y no se trasladan automáticamente a la principal.

**Decisiones de implementación:** conservar lista compartida como valor inicial, sin cambiar el escritorio actual. Inicializar la lista propia de una pantalla solo la primera vez, copiando sus paneles desde la lista compartida. Un traslado entre pantallas en modo propio cambia el panel al espacio activo del destino. Los atajos de selección actúan sobre la pantalla del puntero; la bandeja permite elegir pantalla. SackMix y los iconos del escritorio siguen el espacio de la principal. Mantener copia de ejecutable/configuración antes de actualizar la instalación.

**Arquitectura:** `AppConfig.Displays` conserva nombre, selección compartida, lista propia y selección propia por clave de monitor. `General.IndependentWorkspaces` elige modalidad. `ScreenWorkspaces` resuelve listas, selección y primera inicialización; `AllWorkspaces` permite a limpieza, guardado e iconos recorrer ambas modalidades. No hay dependencias nuevas.

**Stack:** .NET 10, WPF, xUnit, JSON atómico existente.

## 1. Estado persistente y compatibilidad

- [x] Escribir y observar fallar pruebas de inicialización antigua, selección independiente, primera copia sin compartir objetos, cambio de modalidad, guardado/recarga, pantalla ausente y reparación de perfiles dañados.
- [x] Añadir `DisplayState`, `AppConfig.Displays`, `AllWorkspaces`, `IndependentWorkspaces` y `ScreenWorkspaces` en Core.
- [x] Adaptar normalización y `DesktopIconLists` para ambas modalidades; ejecutar suite Core.

## 2. Ventanas, selección y traslados

- [x] Construir/reconstruir cada vista con su espacio recordado; impedir que paneles de pantallas ausentes se mezclen con la principal.
- [x] Poner barra en cada pantalla y vincular clic/rueda/atajos a su selección.
- [x] Conservar evento de SackMix solo para cambios en la principal; adaptar reglas automáticas por pantalla.
- [x] Adaptar traslado por menú/arrastre para cambiar de lista/espacio cuando sea necesario.
- [x] Probar con vistas ocultas y los tres monitores reales: aislamiento, reconstrucción/reconexión simulada, ausencia, reinicio, ambos modos, traslado y cancelación.

## 3. Ajustes e integración

- [x] Añadir selector de modalidad y pantalla a Ajustes › Espacios, conservando controles de crear, ordenar, renombrar y eliminar.
- [x] Adaptar bandeja, nombres de atajos, limpieza y recorridos de diagnóstico a las listas correctas.
- [x] Traducir textos nuevos a inglés/portugués y documentar memoria/reconexión en README y arquitectura.

## 4. Verificación e instalación

- [x] Ejecutar todos los tests Release, compilar y revisar el diff.
- [x] Publicar solo una compilación local autocontenida; guardar copias y actualizar la instalación.
- [x] Verificar inicio con tres pantallas, integridad de los paneles existentes y memoria persistida; actualizar memoria compartida.

## Límites y revisión

No desconectar pantallas reales, mover el ratón ni capturar la pantalla para probar. Simular eventos y usar datos separados. Comprobar la eliminación del último espacio por lista, listas dañadas, importación antigua, modos alternados y traslados hacia un espacio distinto. Reconectar en otro puerto puede cambiar la identidad que Windows proporciona; no fusionar automáticamente dispositivos ambiguos.

## Resultado (2026-11-06)

118 tests Release correctos y compilación sin advertencias/errores. Revisión independiente sin hallazgos importantes. `WorkspaceProbe` verificó aislamiento, tres barras, SackMix solo principal, reconexión simulada de secundaria/principal, alternancia de modos, nombres/notas propios, arrastre entre espacios distintos, recarga JSON y manejadores WPF reales de selección/añadir/ordenar. `MoveProbe -- --drag` pasó seis direcciones, vista previa, cancelación, huecos, vuelta al origen y cancelación del tamaño. Las sondas WPF se compilan secuencialmente: compilarlas juntas comparte recursos temporales de MSBuild.

Actualización local instalada con copias del ejecutable y configuración previos. Los 23 paneles y sus datos/posiciones se conservaron; cinco referencias «primary» se vincularon al monitor físico. Tres perfiles guardados y una única instancia ejecutando el binario nuevo, hash verificado. Lista compartida inicial. Sin commit, push, cambios de versión ni release. Respaldos y sondas en `E:\Dev\scratchpad\sack-live-20261106`.
