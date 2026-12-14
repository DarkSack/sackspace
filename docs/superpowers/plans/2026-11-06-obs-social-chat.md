# OBS con chat multistream de solo lectura

**Petición:** extender el widget OBS existente con lectura del chat de Social Stream Ninja. Sack confirmó que NO quiere responder desde el panel.

**Diseño:** conservar los controles actuales (directo, grabación, escenas, repetición y Clip). Chat nativo WPF debajo, con plataforma, autor y texto; últimos 100 mensajes solo en memoria. No WebView ni dependencias nuevas. Opción para ocultarlo. Configurar y ampliar el panel OBS ya existente en Streaming.

**Conexión:** API local oficial de SSApp en `127.0.0.1:17777`, instalada 0.4.40/API 1.6.0. Únicamente `getRecentSourceEvents` y `waitForSourceEvents` (lectura). Un cliente compartido por app; reconexión, cursores por instancia y memoria acotada. No cambiar fuentes, sesiones ni activar el API remoto público. Documentación: https://github.com/steveseguin/ssn_app/blob/main/docs/AUTOMATION.md . La prueba real confirmó observación/captura disponibles, Twitch/Kick activos, YouTube/TikTok inactivos.

- [x] Prueba roja de conservación/interpretación segura de mensajes; parser Core acotado que ignora eventos de estado y convierte HTML a texto sin ejecutar ni descargar contenido.
- [x] Cliente local con espera larga, reconexión y cancelación; panel de chat de solo lectura y visor con scroll que respeta la lectura anterior.
- [x] Integración con OBS, descriptores, traducciones, privacidad y cierre de app.
- [x] Pruebas de núcleo y sonda propia de HTTP/WPF, incluidos duplicados, reinicio del servidor, mensajes inválidos y cancelación. No emitir, grabar ni publicar mensajes de prueba reales.
- [x] Revisión independiente, compilación Release, copia de seguridad e instalación local. Configurar chat y tamaño del panel existente, conservando sus demás opciones.
- [x] Verificar API real sin publicar mensajes, actualizar memoria. Sin commit, push ni release.

**Resultado (2026-11-06):** 127/127 tests Release. La sonda HTTP/WPF pasó paginación, límite de historial, reconexión, reinicio de instancia, duplicados, respuesta malformada, cancelación, reconstrucción de vista y conservación del mensaje visible al retirar filas antiguas. Se corrigieron dos fallos detectados: `InvalidDataException` no deriva de `IOException`, y la retirada de filas necesitaba compensar el desplazamiento. Revisión independiente final sin hallazgos importantes.

El widget de producción conectó con el OBS y SSApp reales en una sonda sin ventana ni captura. Tras instalar, UI Automation verificó «Sin directo», «Chat multistream» y «Conectado · esperando mensajes…» en el panel real de Streaming y restauró Gaming. Cero mensajes reales recibidos durante la prueba; no se emitió, grabó ni envió chat. Se activó persistentemente `controlApi.enabled` con SSApp cerrado de forma ordenada y se comprobó el arranque sin el flag que la habilita. Sesiones y fuentes conservadas; API pública sin cambios.

Instalación local: `obs-chat-build/SackSpace.exe`, SHA-256 `12C098F5342F761A74270B10A144DA6DF250D7EE107A0D399475FE2CB5BD7E22`. Copias previas: `SackSpace-before-obs-chat.exe`, `config-before-obs-chat.json` y `ssn-config-before-local-api.json` en `E:/Dev/scratchpad/sack-live-20261106` (la última es privada). El panel OBS de Streaming mantiene x/y/ancho/opciones y pasa a 560 de alto con chat activo; el panel compacto de Desarrollo conserva sus controles sin chat. Verificación posterior: hash correcto, una instancia, espacios/perfiles intactos y selección anterior restaurada. El primer verificador reaccionó demasiado pronto a dos procesos transitorios de arranque y su intento de rollback encontró un exe ocupado; el nuevo build quedó instalado y fue verificado explícitamente. Script corregido sin volver a ejecutarlo ni pisar respaldos.
