# Fase 5: widgets por tandas (en curso)

Cada tanda iba a ser una release. Sack decide cuándo se publica: hasta entonces todo queda en `main`.

## Tanda 1

| Widget | Qué hace | Cómo lo lee | Dock |
|---|---|---|---|
| Batería | Carga, enchufada o no, tiempo restante | `GetSystemPowerStatus`, cada minuto y al cambiar la alimentación | Sí |
| Volumen | Volumen, silencio y salida por defecto | Core Audio (`IAudioEndpointVolume`); cambiar de salida usa `IPolicyConfig`, no documentado, el mismo que usa Windows | Sí |
| IP y Wi-Fi | IP local, red Wi-Fi y señal o cable; IP pública opcional | `NetworkInterface`, `NetworkInformation` (WinRT) y `api.ipify.org` si se activa | Sí |
| Calculadora | + − × ÷ ^, paréntesis, % y vista previa; historial | `Core/Widgets/Calculator.cs`, sin `eval` | No |
| Recordatorios | Avisos a una hora, aunque el panel no se vea | `TimerService` los programa con los temporizadores | No |

- **Recordatorios:** entiende «15:30» (hoy o mañana si ya pasó), «en 20 min», «1 h 30 min», «mañana 9:00» y «24/12 18:00», también en inglés y portugués. Avisa una sola vez (queda tachado).
- **Volumen:** mientras el panel se ve, mira cada segundo (no se suscribe a los avisos de Core Audio para no añadir otro hilo COM). Si el usuario arrastra el control, gana su valor.
- **IP y Wi-Fi:** desde Windows 11 24H2 el nombre de la red solo se ve si la ubicación está permitida para apps de escritorio; si no, dice «Wi-Fi (Windows oculta el nombre)».

### Probado

- 193 pruebas (calculadora, horas de los recordatorios, disparo único, texto de la batería).
- Con `--snapshot` en la instancia de prueba: los cinco se dibujan con datos reales (sin batería, salidas de sonido del PC, IP por cable, historial y recordatorio tachado). Solo lectura: no se cambió el volumen ni la salida del PC de Sack.

### Sin probar

- Cambiar de salida y mover el volumen de verdad (cambiarían el sonido del PC de Sack).
- Batería en un portátil y Wi-Fi con nombre.

El aviso del recordatorio se prueba en `interfaz.yml`. Los globos del icono se perdían cuando Windows está en «hora tranquila», así que los avisos son ahora notificaciones modernas (`Shell/Toasts.cs`), que se quedan en el centro de notificaciones; el globo es solo la reserva.

## Tanda 2

| Widget | Qué hace | Cómo lo lee | Dock |
|---|---|---|---|
| Procesos | Los que más procesador o memoria gastan, agrupados por nombre | `Process.GetProcesses` cada 3 s mientras se ve; solo mira, no cierra nada | No |
| Tarjeta gráfica | Uso 3D y memoria de vídeo, de cualquier marca | Contadores PDH de Windows (`GPU Engine`, `GPU Adapter Memory`); nombre y memoria total del registro | Sí |
| Bluetooth | Emparejados y cuáles están conectados | `DeviceInformation` (clásico y LE), cada 30 s | No |
| Noticias | Titulares de fuentes RSS o Atom | `Core/Widgets/Feeds.cs`: sin DTD ni entidades externas, 2 MB como máximo, solo enlaces http(s); cada 30 min, compartido entre paneles | No |
| Fechas | Días que faltan para tus fechas | `Nombre=dd/mm` o `Nombre=dd/mm/aaaa`; con año cuenta los años (cumpleaños) o, si se apaga, es un día único | Sí |

### Probado

- 196 pruebas (RSS y Atom, rechazo de XXE y de enlaces `file:`, fechas anuales, únicas y 29/02).
- `--snapshot`: procesos reales, RX 6600 al 51 % con 4,0 de 8 GB, titulares del blog de .NET, fechas con «cumple 37». Este PC no tiene Bluetooth: dice «No hay dispositivos emparejados».

### Sin probar

- Bluetooth con dispositivos de verdad.
- Una gráfica NVIDIA o Intel.
