# Trazo · Procedimiento de emergencia de datos

**DT-01F3 · 25 de diciembre de 2026.** El titular de Trazo toma las decisiones y custodia la frase. Los pasos locales abren el respaldo en modo de lectura. Cualquier acceso a datos reales por un tercero, operación en Azure, restauración, gasto o cambio en producción requiere autorización explícita para ese incidente.

## Primeros minutos

1. **Detener las importaciones, ediciones y eliminaciones propias.** Si hay una migración en curso, suspender los siguientes pasos. No reintentar una escritura de resultado incierto. Conservar la aplicación y los archivos tal como están.
2. **Registrar en UTC** la detección, el primer cambio sospechoso y el último estado sano conocido. Si hay dudas, anotar un intervalo. Diferenciar una caída del servicio de una pérdida de datos. Anotar la operación afectada y los recuentos esperados, sin incluir contenido personal.
3. **Proteger la evidencia.** Conservar originales cifrados, generaciones anteriores y registros operativos privados. No sobrescribir, purgar, renombrar ni mover archivos para eludir controles. Si se sospecha una intrusión, usar otro equipo de confianza antes de introducir secretos.
4. Elegir la ruta de la tabla. Ante una posible corrupción reciente, escalar de inmediato para comprobar la ventana disponible. La espera de un ensayo local puede consumir la ventana de recuperación.

## Elegir la ruta y el objetivo

El **RPO** indica cuántos datos recientes se tolera perder, expresados en tiempo. El **RTO** indica el tiempo máximo objetivo desde la interrupción hasta obtener el resultado señalado. Registrar también el tiempo hasta la detección cuando se descubra el problema tarde.

| Incidente | RPO objetivo | RTO objetivo | Decisión |
| --- | --- | --- | --- |
| Regresión de aplicación con datos intactos | Cero pérdida | Menos de 30 min hasta volver a la imagen anterior | Verificar la última imagen sana por digest y su compatibilidad con los datos actuales. Solicitar autorización y seguir la [guía de operaciones](near-zero-deployment.md). Revertir una imagen conserva las escrituras ya realizadas. Si hay dudas sobre los datos, tratar como corrupción. |
| Borrado o corrupción reciente | Hasta 5 min | 4 h hasta recuperación validada | Priorizar recuperación a un instante anterior (PITR). Identificar el último instante sano **anterior** al cambio. Solicitar comprobación de ventana, alcance, costo, destino aislado y limpieza. Si el punto ya no está disponible, pasar a copias históricas y comunicar la pérdida potencial. |
| Pérdida de acceso a Azure o del equipo | Hasta 7 días con copia semanal independiente | Datos legibles localmente en 24 h | Ubicar una copia sana y la frase por vías independientes. Seguir el control local. Si falta el equipo, contar también el tiempo de conseguir otro, recuperar las herramientas y preparar las dependencias. |
| Corrupción detectada tarde | Última copia sana disponible | Identificarla en 24 h desde la detección | Revisar copias anteriores al primer cambio sospechoso, de más nueva a más antigua. Contrastar fechas, recuentos y referencias fiables. Una copia auténtica puede incluir datos ya corruptos. Si no se puede acreditar el último estado sano, registrar la incertidumbre y detenerse. |

La [auditoría de DT-01A](backup-recovery.md) observó siete días de PITR y un desfase puntual de 25 s. Es una observación histórica. El punto disponible, sus permisos y el costo deben comprobarse de nuevo con autorización. Nunca restaurar sobre producción ni usar el SQL histórico como réplica actual. La vuelta al servicio, la reconciliación de escrituras posteriores y la limpieza requieren decisiones separadas.

## Control local sin conexión

### 1. Preparar un equipo de confianza

Usar una consola PowerShell interactiva sin transcripción, sin compartir pantalla y sin redirecciones. Trabajar desde la raíz de una copia de confianza del repositorio que incluya la corrección `13a8548`. Los cambios de recuperación son locales. No asumir que la etiqueta de la aplicación o un clon remoto contienen estas herramientas.

Para inspeccionar una copia basta el ejecutable local de recuperación y su entorno .NET 10. Para el ensayo de acceso hacen falta además RecoveryHost, `frontend/dist`, Node 24, Playwright y Edge. Si faltan compilaciones y se dispone de SDK y paquetes locales, seguir [preparación sin conexión](backup-offline.md) y [preparación del ensayo](backup-rehearsal.md). Sin herramientas verificables, detenerse y registrar el bloqueo. No arrancar la API ordinaria como sustituto.

Comprobar primero la herramienta, sin abrir datos. Si el SDK está en el PATH, también se puede asignar `(Get-Command dotnet).Source` a `$sdk`.

```powershell
$sdk = (Resolve-Path 'artifacts/tooling/dotnet/dotnet.exe').Path
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = '1'
$tool = 'tools/Trazo.Backup.Recovery/bin/Release/net10.0/Trazo.Backup.Recovery.dll'
& $sdk $tool --help
if ($LASTEXITCODE -ne 0) { throw 'Revisar la herramienta antes de continuar.' }
```

### 2. Verificar la copia elegida

Seleccionar un archivo completo `.trazo-backup` en un medio local de confianza, fuera de Git. Evitar carpetas sincronizadas, rutas de red, enlaces, archivos parciales y copias históricas `.dpapi` incompatibles. Si existe un duplicado independiente, comprobarlo por separado. No guardar la frase junto al archivo ni introducirla en el chat, argumentos, variables o registros. La consola la pide sin eco y Esc cancela.

Ejecutar este bloque **solo con una copia autorizada**. Introducir la ruta local sin comillas cuando se solicite. El cálculo externo de la huella se mantiene en la sesión privada.

```powershell
$copia = Read-Host 'Ruta local de la copia autorizada'
$antes = (Get-FileHash -LiteralPath $copia -Algorithm SHA256 -ErrorAction Stop).Hash
$fecha = (Get-Item -LiteralPath $copia -ErrorAction Stop).LastWriteTimeUtc
function Confirm-TrazoOriginal {
    $despues = (Get-FileHash -LiteralPath $copia -Algorithm SHA256 -ErrorAction Stop).Hash
    $actual = (Get-Item -LiteralPath $copia -ErrorAction Stop).LastWriteTimeUtc
    if ($antes -ne $despues -or $fecha -ne $actual) { throw 'Detenerse. El original ha cambiado.' }
}
try {
    & $sdk $tool inspect --file $copia
    if ($LASTEXITCODE -ne 0) { throw 'La inspección no terminó correctamente.' }
} finally { Confirm-TrazoOriginal }
```

`inspect` autentica el archivo completo. Antes de avanzar, contrastar la fecha UTC del manifiesto, antigüedad, versión y recuentos con la referencia esperada. Una fecha futura, un archivo vacío o una diferencia inesperada requieren aclaración. Si se excede el RPO, comunicar el intervalo de pérdida potencial y buscar una copia más reciente que siga siendo sana. Conservar también las antiguas.

Con la misma sesión, simular en memoria. Se volverá a pedir la frase.

```powershell
try {
    & $sdk $tool dry-run --file $copia --target empty-memory
    if ($LASTEXITCODE -ne 0) { throw 'Simulación incompleta. No continuar.' }
} finally { Confirm-TrazoOriginal }
```

Revisar recuentos, documentos reconstruidos y fragmentos. El código 0 en esta simulación acredita el recorrido lógico en un doble vacío. Para comparar generaciones, usar la [comparación de inventarios](backup-offline.md). El código 3 indica referencia ocupada, incluso si coincide. Nunca fusionar automáticamente ni vaciar un destino.

### 3. Comprobar el acceso de DT-01E

**Solo para la copia de referencia de DT-01E.** El ensayo abre automáticamente el único `.trazo-backup` en `%LOCALAPPDATA%\Trazo\backups`. Exige 38.034 bytes, manifiesto del 24 de diciembre de 2026 UTC, 31 actividades y una medición. No acepta una ruta alternativa. Si hay varios archivos, falta la copia o se trata de otra generación, detener esta ruta. Conservar el resultado del paso 2 y registrar acceso sin comprobar. No relajar las validaciones.

En la misma sesión, comprobar el entorno con datos sintéticos. Si Node no resuelve Playwright, asignar antes a `PLAYWRIGHT_MODULE` la ruta absoluta a su `index.mjs` local de confianza.

```powershell
$hostDll = 'tests/RecoveryHost/bin/Release/net10.0/RecoveryHost.dll'
& $sdk $hostDll --check
if ($LASTEXITCODE -ne 0) { throw 'Falló la prueba de fidelidad.' }
& $sdk $hostDll --check-session
if ($LASTEXITCODE -ne 0) { throw 'Falló el acceso sintético.' }
```

Solo después, con autorización para la copia real y el titular presente, verificar que se está usando el mismo archivo del paso 2 y ejecutar el ensayo privado.

```powershell
$carpeta = Join-Path $env:LOCALAPPDATA 'Trazo\backups'
$archivos = @(Get-ChildItem -LiteralPath $carpeta -File -Force -Filter '*.trazo-backup' -ErrorAction Stop)
if ($archivos.Count -ne 1 -or $archivos[0].FullName -ne (Get-Item -LiteralPath $copia -ErrorAction Stop).FullName) {
    throw 'La selección difiere de la copia de referencia.'
}
Confirm-TrazoOriginal
try {
    & $sdk $hostDll --dt01e
    if ($LASTEXITCODE -ne 0) { throw 'Ensayo incompleto. Revisar la etapa indicada.' }
} finally { Confirm-TrazoOriginal }
```

El titular introduce la frase en la consola y pulsa Intro. La sesión caduca a los diez minutos incluida la espera. El navegador automatizado usa otra contraseña efímera. Exigir `PASS`, código 0, coincidencia de registros, cierre de sesión, puerto cerrado y original intacto. El resumen agregado queda en `artifacts/recovery-f2/`.

El ensayo termina automáticamente. **No deja una instancia disponible para navegar**, no restaura cuentas ni habilita escrituras. Si se necesita consulta humana continuada, acceso con otra copia o restitución del servicio, registrar esa necesidad y solicitar un plan específico antes de intervenir. El modo `--synthetic` solo muestra datos ficticios.

## Si algo falla

| Señal | Acción |
| --- | --- |
| Frase ausente, cancelación o espera agotada | Cerrar la consola. Buscar la frase con su custodio por un canal separado. Repetir solo con el titular disponible. Sin la frase, buscar otra vía de recuperación. |
| Fallo de autenticación del archivo, formato o lectura | Revisar que la copia esté completa y corresponda a la frase y herramienta correctas. Probar otra generación autorizada. Conservar el original. |
| Diferencias de huellas, orden, fechas o recuentos | Bloquear el acceso. Reproducir con datos sintéticos y repetir desde la verificación tras corregir la causa. Nunca normalizar registros para hacer coincidir resultados. |
| Fallo de aplicación, navegador o aislamiento | Detener el ensayo, comprobar cierre del proceso y del puerto y repetir primero el control sintético. Si el proceso se interrumpió de forma abrupta, verificar por separado la conservación del archivo. |
| Datos legibles pero autenticación de producción perdida | Recuperar la identidad y las credenciales por separado. La copia no incluye contraseñas, cookies ni claves de Data Protection. Tampoco incluye infraestructura ni preferencias locales del navegador. |

## Evidencia y cierre del incidente

En el [ensayo real de F2](backup-rehearsal.md) se verificaron los **32 registros** y la conservación del original. El intento satisfactorio midió 149 ms de verificación, 1.072 ms de carga y relectura, 388 ms de arranque, 135 ms de inicio de sesión y 239 ms de primera consulta. El resumen se mostró a los **3,254 s** y el puerto se cerró a los **8,968 s** desde la recepción de la frase. No sumar las mediciones parciales a esos acumulados. El ensayo local consumió 0 RU y no generó cargos adicionales en Azure.

- **Evidencia para el RPO.** La copia tenía 21 h 21 min, menos de siete días. Se comprobó una generación. No se midieron escrituras posteriores ni se demostró la frecuencia semanal.
- **Evidencia para el RTO.** El navegador automatizado pudo consultar los datos en el equipo preparado dentro de 24 h. Los tiempos excluyen conseguir el equipo, instalar herramientas, localizar la frase y corregir intentos fallidos. No se midió el restablecimiento integral del servicio, un rollback ni PITR.

Para cada incidente, dejar una ficha privada con hora UTC de detección, inicio de la interrupción, último punto sano, generación elegida, alcance, recuentos esperados y obtenidos, hora de primera consulta y de recuperación del servicio si procede. Registrar las esperas, intentos fallidos, integridad antes y después, costo y RU observados, decisiones y riesgos restantes. Calcular la pérdida potencial entre el último punto sano y el incidente, y el tiempo real transcurrido hasta cada objetivo. Marcar lo desconocido como pendiente. Compartir solo agregados sin rutas privadas, datos, secretos, huellas ni capturas.

No declarar el servicio recuperado por una simulación exitosa. Antes de reanudar escrituras, el titular debe validar el destino, el acceso, los datos y cualquier pérdida aceptada, resolver posibles cambios posteriores y autorizar la vuelta al servicio.

## Riesgos pendientes por prioridad

1. **Pérdida simultánea del equipo y la única copia verificada.** Sigue diferida la segunda copia en un medio independiente. Priorizar su verificación y la custodia separada de la frase y las herramientas. La [política de conservación](backup-recovery.md) propone 3-2-1 y copias semanales. No hay automatización ni cumplimiento sostenido demostrado.
2. **Dependencia del entorno local.** Falta ensayar en otro equipo, con otra generación y con acceso interactivo privado. El aislamiento en memoria no garantiza borrado de paginación o volcados. Usar exclusivamente un equipo de confianza.
3. **Diferencias con Cosmos.** Las pruebas sintéticas cubren fragmentación lógica. Queda por validar el comportamiento del proveedor, particiones y fragmentos en un entorno representativo. DT-01F4 está diferida junto a DT-02.
4. **Recuperación física y costo.** No se han medido PITR, el retorno a producción ni sus costos reales. DT-01F5 sigue diferida y exige autorización y presupuesto independientes.
