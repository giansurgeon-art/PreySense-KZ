# Informe de investigación de crujidos de audio y pausas de PreySense en el PHN16-73

**Equipo de referencia:** Acer Predator PHN16-73, placa `Macan_ARX`, BIOS V1.28, Windows. Investigación del 2 y 3 de diciembre de 2026.

**Resultado:** En los arranques de PreySense con la curva Custom activa en la configuración, la ráfaga de ventilación pasó de tres llamadas WMI a una. El último par de arranques registró una pausa por toma, de 16,74 y 16,50 ms. En régimen estable, la última toma de 60 s con vídeo pasó de dos pausas a cero. En reposo siguieron apareciendo dos, ambas asociadas a cambios solicitados por la curva. La prueba con vídeo no grabó la salida de audio, por lo que la mejora cuantificada corresponde a las pausas del sistema.

**Decisión de cierre:** Se conserva `SetGamingFanBehavior` para activar Custom y se mantienen las escrituras que necesita la curva durante el uso. La build validada quedó instalada en `C:\Tools\PreySense`, abierta, con la configuración del usuario y la traza desactivada. Se cerró la ronda de pruebas por indicación del usuario. [Comparación final de arranque](../dist/audio-stalls-fan-start/comparison.json) · [Comparación final en régimen estable](../dist/audio-stalls-steady-current/comparison.json)

## 1. Síntoma y método de medición

El usuario describió crujidos de audio y congelaciones breves de todo el equipo, especialmente al abrir PreySense y periódicamente con una curva Custom. Una comprobación exploratoria con umbral de 1 ms vio cero pausas en 60 s con PreySense cerrado y dos de unos 16,5 ms en 30 s con la aplicación abierta. En el tramo de curva lineal de 50 a 57 °C, cada grado mueve la solicitud unos tres puntos porcentuales. Antes del filtrado, variaciones pequeñas podían provocar una escritura WMI para cualquiera de los dos ventiladores. [Contexto inicial](handoff-audio-stalls.md)

Se añadió un registro optativo en `WmiController.Trace.cs`. Un archivo `wmi-trace.enabled` junto al ejecutable activa el registro al abrir el proceso. El CSV incluye hora UTC, método, payload, duración y marcas inicial y final de `Stopwatch`/QPC. También registra `Query`, `GetMethodParameters` y, en las últimas builds, `ReadOverdriveUefi`. Los totales de llamadas WMI al firmware de este informe excluyen esas tres operaciones. La escritura del CSV se hace en segundo plano.

`test_tools/StallProbe.ps1` midió huecos de reloj con seis hilos, con un umbral de adquisición de 0,3 ms. `correlate.cjs` agrupa intervalos que se solapan en al menos tres hilos y los cruza por QPC con las llamadas registradas. Los recuentos principales usan pausas de al menos 5 ms. Los eventos largos iniciales y finales de las tomas en régimen estable se observaron en los seis hilos. La duración de una llamada WMI y el tramo de pausa simultánea son métricas distintas. Una llamada a `GetBatteryHealthControlStatus` llegó a abarcar dos pausas separadas. [Correlador](../dist/audio-stalls/correlate.cjs) · [Primera correlación](../dist/audio-stalls/correlation.json)

El ASL del equipo aporta el mecanismo de firmware. El método `WMBH` del SSDT `ACRPRDCT` envía las operaciones de Acer Gaming al manejador `WSMI`, que copia los argumentos al búfer compartido y dispara una interrupción SMI. Las trazas situaron las pausas de ventilación, batería, teclado, perfiles y USB dentro de las llamadas correspondientes. Esto explica el bloqueo observado en todos los hilos y permite atribuir las pausas de estas tomas. La correlación por sí sola no identifica el punto exacto de la cadena de audio en que se produjo un crujido. [Investigación del EC y de ACPI](ec-phn16-73.md)

## 2. Cambios y validación por fase

### Filtrado de porcentajes de ventilador

`FanCurveFollower.SelectDutyForWrite` retiene cambios menores de cinco puntos porcentuales de forma independiente para CPU y GPU. Un cambio de cinco puntos o más, una llegada a 0/100 % o un cambio que sigue pendiente tras 30 s puede enviarse en la siguiente muestra. La interpolación, la histéresis y el retardo de bajada siguen calculando la solicitud de la curva. `MainViewModel.Fans` y `WmiController.Fans` conservan el último valor aplicado para evitar enviar el porcentaje del otro ventilador cuando permanece igual.

**Actualización posterior:** el filtro se amplió para el reposo. Una subida de 10 puntos o más, o una solicitud de 100 %, se envía al instante. Todo lo demás espera a que pasen 60 s desde la última escritura y entonces se envía si es de 10 puntos o más, llega a 0 % o lleva 60 s pendiente. Ambos ventiladores viajan en la misma llamada, así que el reposo queda en como mucho una escritura por minuto.

En el par de pruebas de esa fase se pasó de una escritura y una pausa en reposo y dos con vídeo a cero escrituras y cero pausas de al menos 5 ms en ambas tomas posteriores. Quedó un hueco de 0,72 ms con vídeo, observado en tres hilos y sin llamada WMI correlacionada. Las tomas posteriores confirmaron que las escrituras reaparecen cuando cambian las condiciones térmicas. [Comparación del filtrado](../dist/audio-stalls-step2/comparison.json)

### Telemetría de temperatura y RPM desde el EC

Se incorporó `Phn16_73EcTelemetry` y se conectó a `ProductionHardwareService`. Las temperaturas del EC y WMI coincidieron en las 114 parejas válidas de CPU y en las 114 de GPU. La diferencia máxima de RPM fue de 75 en CPU y 49 en GPU. La temperatura GPU del EC difirió como máximo en 1 °C de la leída por NVIDIA. Las muestras abarcaron reposo, vídeo y una fase de actividad de GPU. En las tomas de 60 s de esa fase, `GetGamingSysInfo` bajó de 116 llamadas en reposo y 114 con vídeo a cero en ambas.

| Lectura | Dirección física | Interpretación |
|---|---|---|
| Temperatura CPU | `0xFE800558` | `CTMP`, un byte en °C |
| Temperatura GPU | `0xFE800559` | `GTMP`, un byte en °C |
| RPM CPU | `0xFE80055C`–`0xFE80055D` | `CPUF`, 16 bits big-endian |
| RPM GPU | `0xFE80056A`–`0xFE80056B` | `GPUF`, 16 bits big-endian |

La ruta se limita al producto y la placa verificados y conserva las fuentes alternativas si una lectura del EC falla. El lector comprueba temperaturas y RPM plausibles y reintenta una vez si el byte alto del tacómetro cambia durante la lectura. El muestreo GPU conserva la comprobación de estado de energía y la fuente anterior como respaldo para la temperatura. Las lecturas y escrituras de **ajustes** descritas a continuación añaden la comprobación del BIOS V1.28. [Comparación de sensores EC/WMI/NVIDIA](../dist/audio-stalls-step3/ec-step3-reference.csv) · [Tomas de telemetría](../dist/audio-stalls-step3/comparison.json)

### Ráfaga de arranque

Se separaron la restauración inicial del perfil y la curva de las operaciones aplazables en `MainViewModel.Session`. La iluminación inicial se ejecuta una vez y el temporizador del teclado se reaplica después de la iluminación compartida. El coordinador de iluminación conserva el tratamiento normal del temporizador si una edición ordinaria coincide con el arranque. Se redujeron las comprobaciones repetidas de perfil y overdrive y se evitó escribir el ajuste USB si coincidía. La secuencia aplazada usa esperas de 6, 5 y 4 s para descubrimiento y overdrive, límite de batería y carga USB, respectivamente. Cada bloque usa la exclusión del cambio de modo y admite cancelación durante el cierre.

En dos arranques por build, se pasó de 16 llamadas al firmware y 16 pausas en los primeros ocho segundos a seis de cada una. En los primeros 30 s quedaron nueve llamadas y nueve pausas por toma. La escritura de batería, aplazada hasta aproximadamente el segundo 14, seguía causando la pausa mayor, de unos 116 ms. Las cuatro escrituras del temporizador de teclado se redujeron a una por arranque. [Comparación de la ráfaga de arranque](../dist/audio-stalls-step4/comparison.json)

### Límite de carga de la batería

1. Se verificó `BatteryControl.GetBatteryHealthControlStatus` y se usó para omitir `SetBatteryHealthControl` cuando el modo del firmware ya coincidía con el ajuste guardado. El getter tardó aproximadamente 42–48 ms en las consultas de comprobación. En el arranque reemplazó la escritura que causaba una pausa de aproximadamente 115 ms por una consulta que contenía **dos pausas**, de aproximadamente 15 ms cada una. Por ello, algunos arranques mostraron más pausas aunque bajaron la duración acumulada y el máximo. [Sondeo del getter](../dist/audio-stalls-battery/battery-readback-probe.txt) · [Comparación del cambio a lectura WMI](../dist/audio-stalls-battery/comparison.json)
2. Se verificó la lectura directa de `BHUS` y `BHCS`, bits 4 y 5 de `0xFE800574`. En 26 muestras, `0x00` correspondió a carga completa y `0x30` al modo limitado de Acer. Dos bits discordantes producen un estado desconocido. `SetBatteryMode` devuelve éxito sin WMI si el EC ya coincide. Ante un valor desconocido o distinto, usa el getter WMI validado y escribe solo si corresponde. Las dos pausas del getter desaparecieron en los arranques con el ajuste ya aplicado. Se trata del modo configurado de batería, independientemente del porcentaje instantáneo de carga. [Muestras BHUS/BHCS](../dist/audio-stalls-battery-ec/health-mode-readings.csv) · [Comparación del acceso por EC](../dist/audio-stalls-battery-ec/comparison.json)

### Temporizador de retroiluminación del teclado

Se verificó `0xFE8005F2` con 0, 13, 20 y 37 s, escribiendo por APGe/WMI y por EC HID y leyendo después por ambos transportes y por memoria. Las 49 filas del conjunto de comprobación coincidieron. Cuando el byte ya contiene el tiempo pedido, `ApplyHardwareTimeoutSeconds` omite `SetFunction` con selector `0x88402`. Se conserva el envío por EC HID para armar el contador, especialmente después de aplicar la iluminación ENE. Si la memoria está inaccesible o el valor difiere, se conserva la ruta de escritura anterior. Se eliminó la pausa de unos 31–32 ms del temporizador en las dos tomas posteriores. [Comparación WMI/HID/EC](../dist/audio-stalls-keyboard-ec/timeout-readback.csv) · [Comparación de arranque](../dist/audio-stalls-keyboard-ec/comparison.json)

### Modo Acer, carga USB y estado de ventiladores

| Ajuste | Validación | Uso en la build actual |
|---|---|---|
| Modo Acer | 30 muestras coincidentes en Eco, Quiet, Balanced, Performance y Turbo. `FANM` en `0xFE800554` se decodifica y se contrasta con `0xFE800AF4`. | `EnsurePowerMode` omite una escritura redundante al arrancar. Se mantiene la sincronización del modo de energía de Windows. Una escritura real conserva la confirmación WMI. |
| Carga USB con el equipo apagado | 51 muestras para desactivado, 10, 20 y 30 %. Bit 7 de `0xFE800564` y umbral en `0xFE8005D2`. | Se lee primero el EC al restaurar. WMI sigue disponible si no se valida el dato o hay que cambiar el ajuste. |
| Modo y porcentaje de ventilación | 33 muestras, incluidos modos mixtos. `0xFE800AF0` contiene dos bits por ventilador. Los porcentajes guardados en `0xFE800AF1`/`AF2` se contrastan con los valores aplicados `EFN1`/`EFN2` en `0xFE800549`/`54A`. | Se reutiliza el estado verificado para omitir escrituras que ya se aplicaron. La optimización separada de activación Custom se describe abajo. |

El par repetido válido confirmó que desaparecían la escritura y la lectura WMI del modo Acer y la consulta de carga USB al arrancar. Una repetición inicial se excluyó porque no llegó al punto de control de overdrive. Durante una instalación en segundo plano también falló un arranque de control de la build anterior. La comparación de esta fase usa las cuatro tomas completas obtenidas al repetir después. El MUX explícito de GPU quedó fuera de esta optimización. [Comparación EC/WMI](../dist/audio-stalls-ec-settings/ec-versus-wmi.csv) · [Cuatro arranques válidos](../dist/audio-stalls-ec-settings/comparison-repeat.json)

### Overdrive de la pantalla interna

El bit `ODST` del EC en `0xFE800563` discrepó con WMI en 18 de 39 observaciones. Otro candidato se comportó como contador. Un segundo `ODST` en ACPI NVS se mantuvo en cero, incluso con overdrive activo, y Windows no obtuvo capacidades DDC/CI del panel interno. La lectura de `GetGamingProfile` extrae el estado del CMOS extendido. El setter del BIOS también mantiene la variable UEFI `ODM_PANEL_OD_PIN_SETTING`.

En el panel Tianma `TMA2045`, con tipo e identificador EC `01`/`61`, la variable UEFI devolvió `00 61` desactivado y `01 61` activado, con atributos `07`. Coincidió en 18 de 18 observaciones, antes y después de WMI y con cambios repetidos. `LcdOverdriveUefi` usa un token temporal para la lectura en Windows. El arranque usa esta vía solo con el modelo, la placa, el BIOS y el identificador de panel validados. Una lectura inválida vuelve a WMI. Los cambios explícitos y la restauración en reanudación conservan WMI.

En las dos tomas posteriores, la ruta nueva duró 6,67–6,90 ms sin pausa simultánea detectable. Se eliminaron las pausas de 14,90 y 15,82 ms observadas dentro de `GetGamingProfile`. [Protocolo y código de firmware](lcd_overdrive.md) · [Contraste UEFI/WMI](../dist/audio-stalls-overdrive/overdrive-uefi.csv) · [Comparación de arranque](../dist/audio-stalls-overdrive/comparison.json)

### Activación de Custom con una llamada WMI

En V1.28, `SetGamingFanBehavior` carga las solicitudes guardadas al entrar en Custom. Cuando ambos ventiladores están en Auto, `TryApplyStartupFanSpeeds` puede preparar los dos porcentajes en los bytes inactivos del EC. Una llamada al firmware activa Custom y aplica ambos valores. El código confirma los dos modos y los porcentajes aplicados. Si falla la preparación o su verificación, se conserva la ruta WMI convencional. Una preparación incompleta se revierte en los bytes que siguen actuando como caché en Auto. La optimización se usa solo en la primera solicitud Custom del arranque y se conserva la vuelta a Auto al salir.

Se comprobaron los pares CPU/GPU **78/35, 35/78 y 50/44**. En cada caso se cambiaron ambos valores de caché mientras los ventiladores seguían en Auto. Tras la llamada única, coincidieron los porcentajes aplicados en EC y la lectura WMI posterior. Una actualización posterior a **71/62** también se aplicó correctamente. Se compararon RPM para verificar la respuesta de cada ventilador, con la inercia de giro esperada. Las dos escrituras de velocidad iniciales y las pausas correspondientes desaparecieron en las dos tomas posteriores. [Prueba cruzada de ventilación](../dist/audio-stalls-fan-start/fan-start-cross.csv) · [Comparación de arranque](../dist/audio-stalls-fan-start/comparison.json)

### Motivo para conservar la última llamada

Se probó escribir únicamente la copia del modo `0xAF0` con nuevos porcentajes preparados. En dos ensayos de siete segundos, WMI declaró Custom mientras los porcentajes efectivos seguían en **41/22** y **88/72**, respectivamente. Ambos ventiladores siguieron desacelerando en Auto. La activación OEM aplicó **88/72** y **72/88** de inmediato y ambos ventiladores respondieron.

La llamada ACPI directa equivalente pasa por el mismo SMI. Los métodos térmicos `_FSL` dependen de `H_EC.DPTF.FNSL`, que carece de implementación en las tablas cargadas. El manejador OEM envía varios comandos y datos por un canal del EC usado por otras operaciones ACPI. No se verificó una forma fiable de coordinar una reproducción directa de esa secuencia con esos otros usuarios del canal. El estado reportado por el espejo del modo es insuficiente como prueba de activación. [Experimento con el espejo del modo](../dist/audio-stalls-fan-custom/fan-custom-mirror.csv) · [Análisis ACPI y EC](ec-phn16-73.md#activation-alternatives-checked-on-bios-v128)

## 3. Comparación de arranque

Los pares muestran los dos arranques válidos de cada build. Se analizan los primeros 30 s desde el lanzamiento de PreySense por la tarea programada. Las fases son comparaciones locales entre builds consecutivas. Las condiciones térmicas y los porcentajes que pide la curva varían entre tomas, por lo que el total puede incluir escrituras legítimas cerca del final de los 30 s.

| Fase | Llamadas WMI antes → después | Pausas ≥5 ms antes → después | Tiempo acumulado en pausas antes → después, ms |
|---|---|---|---|
| Deduplicar y aplazar | 16 / 16 → 9 / 9 | 16 / 16 → 9 / 9 | 442,42 / 440,20 → 265,84 / 267,96 |
| Consultar batería antes de escribir | 9 / 9 → 10 / 9 | 9 / 9 → 11 / 10 | 264,26 / 265,23 → 193,97 / 180,01 |
| Leer batería desde el EC | 11 / 12 → 9 / 8 | 12 / 13 → 9 / 8 | 212,49 / 220,12 → 169,28 / 149,73 |
| Leer temporizador desde el EC | 9 / 9 → 9 / 7 | 9 / 9 → 9 / 7 | 163,03 / 162,36 → 151,43 / 116,48 |
| Modo Acer y USB desde el EC | 7 / 8 → 4 / 4 | 7 / 8 → 4 / 4 | 117,72 / 134,03 → 61,48 / 62,79 |
| Leer overdrive desde UEFI | 5 / 4 → 3 / 3 | 5 / 4 → 3 / 3 | 77,45 / 64,58 → 46,99 / 49,00 |
| Activar Custom con una llamada | 3 / 3 → 1 / 1 | 3 / 3 → 1 / 1 | 47,18 / 44,85 → 16,74 / 16,50 |

En el último par, la reducción media al pasar de tres llamadas de ventilación a una fue de aproximadamente **64 % del tiempo acumulado en pausas**. El máximo inicial de unos 116 ms pertenecía a la escritura de batería. El evento residual final de unos 16,5 ms pertenece a la activación Custom. [Serie inicial de arranque](../dist/audio-stalls-step4/comparison.json) · [Serie final](../dist/audio-stalls-fan-start/comparison.json)

## 4. Comparación final de 60 s en reposo y con vídeo

Se usó la build instalada, PreySense visible, alimentación AC y Balanced con la curva Custom lineal del caso original. La curva usa histéresis de 3 °C y retardo de bajada de 0 s. Los puntos CPU son `50→19`, `57→41`, `64→60`, `71→73`, `77→83` y `85→100`. La curva GPU usa `78→85` en el penúltimo punto y coincide con la CPU en el resto. El vídeo fue `BigBuckBunny_320x180.mp4`, iniciado en el segundo 45 en VLC 3.0.24, con audio `mmdevice`/`faad` y vídeo `avcodec`. La configuración de la última comparación coincide con la curva de la repetición inicial controlada. [Condiciones de la última toma](../dist/audio-stalls-steady-current/current/conditions.json)

| Toma | Primera medición | Repetición inicial | Build actual |
|---|---|---|---|
| Reposo, pausas ≥5 ms | 2, 30,66 ms acumulados | 1, 15,17 ms acumulados | 2, 31,11 ms acumulados |
| Vídeo, pausas ≥5 ms | 2, 30,91 ms acumulados | 2, 31,37 ms acumulados | 0 |

Las dos pausas actuales de reposo fueron de **15,51 ms** al segundo **10,13** y **15,60 ms** al segundo **39,45**. Coincidieron con `SetGamingFanSpeed` para CPU al 44 % y GPU al 22 %, respectivamente. En la toma actual con vídeo no hubo escrituras WMI ni pausas simultáneas detectadas desde 0,3 ms. VLC no registró incidencias de sincronización de audio durante esa ventana. En los registros completos aparece un aviso común al salto inicial al segundo 45, separado del tramo actual medido. La tasa de crujidos audibles queda sin cuantificar y el cero de la toma con vídeo se refiere a ese minuto de reproducción. [Trazas y registro comparativo](../dist/audio-stalls-steady-current/comparison.json)

## 5. Mapa de código para revisión

| Área | Archivos y puntos de entrada |
|---|---|
| Instrumentación | `PreySense.Core/Hardware/WmiController.Trace.cs`, `WmiController.cs`, `test_tools/StallProbe.ps1`. El marcador se comprueba al iniciar el proceso y el CSV conserva los ticks QPC. |
| Curva y escrituras | `PreySense.Core/Mode/FanCurveFollower.cs`, `PreySense.Core/Hardware/WmiController.Fans.cs`, `PreySense.Frontend/ViewModels/MainViewModel.Fans.cs`. Revisar `SelectDutyForWrite`, `SetStartupFanSpeeds`, `SetFanControlWmi` y `ReleaseCustomFans`. |
| EC y telemetría | `PreySense.Core/Hardware/Phn16_73EcTelemetry.cs`, `PreySense.Core/Mode/FanRpmCalibration.cs`, `PreySense.Frontend/Services/ProductionHardwareService.cs`, `PreySense.Core/Gpu/NvidiaGpuControl.cs`. Revisar las comprobaciones por modelo, placa y versión y los respaldos de sensores. |
| Restauración de sesión e iluminación | `MainViewModel.Session.cs`, `MainViewModel.Lighting.cs`, `MainViewModel.LightingApply.cs`, `MainViewModel.LightingDevicesApply.cs`, `MainViewModel.Services.cs`, `MainViewModel.TuningApply.cs`, `MainViewModel.UsbCharging.cs` en `PreySense.Frontend/ViewModels`. La restauración aplazada y las operaciones del usuario comparten la exclusión de cambio de modo. |
| Ajustes de firmware y overdrive | `PreySense.Core/Hardware/WmiController.cs`, `LcdOverdriveUefi.cs`, `PreySense.Core/Services/IHardwareService.cs`, `PreySense.Frontend/ViewModels/MainViewModel.LcdOverdrive.cs`. Revisar `EnsurePowerMode`, `SetBatteryMode`, `ApplyHardwareTimeoutSeconds`, `GetUsbChargingLevelForRestore` y `TryGetLcdOverdriveForRestore`. |
| Pruebas dirigidas | `FanCurveFollowerTests`, `FanModeRuntimeTests`, `Phn16_73EcTelemetryTests`, `BatteryHealthControlTests`, `LcdOverdriveTests`, `LcdOverdriveSettingsTests`, `ExtendedLightingEditorTests` y `LatestBackgroundWorkerTests`. Pasaron 212 pruebas dirigidas en la fase de ajustes EC, 58 en overdrive y 85 en la fase final de activación de ventiladores. Son ejecuciones distintas con posibles solapamientos. |

## 6. Estado de entrega y evidencias

- Build local `3.2.2`, sobre el árbol de trabajo con base Git `2e6ff8d`. SHA-256 del ejecutable instalado y de `dist/audio-stalls-fan-start/bin/PreySense.exe` igual a `D820DF9C0BBF64B4A50C1DADE082A4591DC5D76DEAFE932A6935DB664D88A719`. Los cambios están en el árbol de trabajo. La investigación no se publicó ni se hizo push.
- Los límites de compatibilidad y las comprobaciones de respaldo forman parte del resultado. Las lecturas de ajustes y la preparación de arranque se validaron en el PHN16-73 `Macan_ARX` con BIOS V1.28. El overdrive UEFI se verificó además en el panel concreto indicado arriba.
- La comparación de audio utiliza pausas sincronizadas y el registro del reproductor. No hay una grabación de referencia y otra final para medir crujidos audibles, ni una serie marcada de arranque en frío, suspensión y reanudación. Estas limitaciones acotan los resultados entregados.
- Las trazas están bajo `dist/`, una ruta ignorada por Git. El paquete de evidencias conserva el informe, los CSV, sus ventanas QPC, los resultados derivados y el correlador. Para volver a calcular una toma histórica desde el paquete, se puede ejecutar el ejemplo siguiente con Node que admita `Object.groupBy`. Es un análisis de datos guardados y no toca el hardware.

```powershell
node dist/audio-stalls/correlate.cjs `
  dist/audio-stalls-steady-current/current/wmi.csv `
  dist/audio-stalls-steady-current/current/idle.csv `
  dist/audio-stalls-steady-current/current/video.csv
```
