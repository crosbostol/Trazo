# DT-01F · Ensayo de recuperación aislada

**F1–F3 completadas. F4 y F5 diferidas.** Consultar el [procedimiento de emergencia](backup-emergency.md) ante un incidente. El [seguimiento de DT-01](backup-recovery.md) conserva las mediciones de la exportación, los objetivos de pérdida tolerable (RPO) y tiempo de recuperación (RTO), y la decisión de diferir la segunda copia.

## Alcance y secuencia

| Etapa | Razonamiento | Entrega y estado |
| --- | --- | --- |
| F1 | Muy alto | Entorno local de consulta, pruebas de integridad, acceso y navegación con un archivo sintético generado íntegramente en memoria. Validado en `349f329` y `0e9633f`. |
| F2 | Muy alto | Completada con la copia real de E. Entrada privada y prueba automática en `cd3895f`, primer intento en `f2bb056` y corrección de fidelidad en `13a8548`. |
| F3 | Alto | [Procedimiento de emergencia](backup-emergency.md) en `c3ec859`. Documentados resultados, objetivos, límites de la validación y riesgos pendientes. |
| F4 | Muy alto | Diferida, opcional con DT-02. Evaluar el emulador local para comprobar el SDK de Cosmos, particiones, consultas y reconstrucción de documentos. |
| F5 | Muy alto | Diferida. Una restauración a un instante anterior (PITR) en una cuenta temporal aislada exige cotización y autorización independiente para creación, ensayo y limpieza. Nunca restaurar sobre producción. |

## Qué demuestra F1

[RecoveryHost](../tests/RecoveryHost/Program.cs) es un ejecutable de pruebas independiente. Los modos de F1, `--check` y `--synthetic`, solo emplean datos generados en memoria. Ningún modo admite rutas de entrada, selección de cuenta ni destino de restauración. No se distribuye con la API.

1. Genera un archivo portátil v1 cifrado en memoria con una clave aleatoria. Incluye carrera con vuelta, caminata, fuerza con serie y una medición corporal. El JSON de prueba contiene Unicode, claves repetidas, escapes y un entero superior a la precisión exacta habitual de JavaScript.
2. El [almacén](../tests/RecoveryHost/RehearsalStore.cs) exige memoria vacía y usa las dos pasadas autenticadas de `ReplayVerified`. Conserva el texto original del JSON. Otro contexto de EF vuelve a leer los registros y sus relaciones sin seguimiento y compara por ID el SHA-256 de la representación v1 con el de cada registro de entrada. Cualquier diferencia, ausencia, duplicado o cancelación impide publicar el resultado.
3. El [arranque local](../tests/IntegrationHost/LocalApplication.cs) reutiliza la API y `frontend/dist`. El selector `SqlServer` elige las rutas EF existentes. Se sustituye la configuración del proveedor por EF InMemory antes de usar el contexto y se comprueban el proveedor y los recuentos antes de anunciar la URL. Inicialización y datos demo están desactivados. `/api/database-info` devuelve metadatos locales simulados tras autenticar al usuario.
4. La [barrera HTTP](../tests/RecoveryHost/RecoveryBoundary.cs) restringe el acceso a `127.0.0.1` con puerto dinámico, comprueba host y origen, aplica una política de contenido local y evita el almacenamiento en caché. Se usan el inicio de sesión de Trazo, protección CSRF, claves efímeras y cookies por ejecución. Solo se admiten lecturas y los POST de inicio y cierre de sesión. La API se inicia en modo de lectura y el contexto de consulta rechaza también `SaveChanges` síncrono y asíncrono.
5. El [aviso permanente](../tests/RecoveryHost/RecoveryShell.cs) distingue el ensayo y oculta las acciones de escritura. La seguridad de las operaciones se prueba directamente por HTTP, independientemente de la interfaz.

## Cómo reproducir F1

Desde la raíz del repositorio, en PowerShell, usar el SDK .NET 10, los paquetes ya presentes en la caché local y el frontend compilado. Para las pruebas del navegador se usaron Node 24, Playwright y Edge. Si `dotnet` está en el PATH también se puede usar `(Get-Command dotnet).Source` como valor de `$sdk`.

```powershell
$sdk = (Resolve-Path artifacts/tooling/dotnet/dotnet.exe).Path
$env:DOTNET_HOST_PATH = $sdk
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = '1'
& $sdk restore tests/RecoveryHost --source "$HOME/.nuget/packages" -p:NuGetAudit=false
& $sdk build tests/RecoveryHost -c Release --no-restore -p:UseAppHost=false
$hostDll = 'tests/RecoveryHost/bin/Release/net10.0/RecoveryHost.dll'
& $sdk $hostDll --check
node tests/recovery-host.mjs
node tests/recovery-ui.mjs
```

Si Playwright está fuera de la resolución normal de Node, indicar en `PLAYWRIGHT_MODULE` la ruta absoluta a su `index.mjs` local. El script de navegador guarda únicamente capturas sintéticas en `artifacts/recovery-f1/`, fuera de Git. Detenerse ante cualquier fallo de los comandos. La restauración de paquetes usa la caché sin auditoría remota y no accede a ninguna copia de datos.

Para revisar manualmente, ejecutar `& $sdk $hostDll --synthetic` en una consola interactiva sin redirecciones. Abrir la URL de `READY` en una ventana privada. Usar únicamente la contraseña temporal que muestra esa consola. No guardar la contraseña ni compartir la consola. Comprobar el aviso, las tres actividades, Cuerpo, Fuerza y Evolución. Cerrar sesión y la ventana privada. Pulsar Intro o Ctrl+C en la consola para detener el servidor. El proceso caduca a los 30 minutos. Una nueva ejecución requiere un inicio de sesión nuevo.

## Validación local de F1

| Prueba | Resultado |
| --- | --- |
| Compilación Release, .NET 10 | Sin advertencias ni errores. |
| `--check` | Pasaron integridad, detección de alteración, cancelación, rechazo de acceso prematuro y segunda carga, recuentos, JSON exacto y bloqueo de escrituras. |
| [Pruebas HTTP](../tests/recovery-host.mjs) | Tres grupos aprobados. Rechazo de argumentos ajenos, host y origen externos, acceso anónimo y credenciales incorrectas. Siete intentos de modificación devolvieron 405. Listas intactas, cierre de sesión, cierre de puerto y rechazo de cookies antiguas comprobados. |
| [Navegación](../tests/recovery-ui.mjs) | Pasaron inicio y cierre de sesión, resumen, tres detalles, medición de 70,5 kg, volumen de fuerza de 200 kg y Evolución con filtros. Anchos de 320, 390, 768 y 1440 px. Cinco capturas revisadas. Sin solicitudes externas de la página. |
| Regresión de la aplicación | `node tests/integration-ui.mjs` pasó incluida la edición ordinaria. En el primer intento expiró la espera de una captura de fuerza. Se repitió la suite sin cambios. |
| Regresión de respaldo | BackupChecks 59, BackupExportChecks 66 y BackupRecoveryChecks 51 aprobadas. |
| Otras regresiones | CosmosChecks pasó cinco grupos locales. ImportChecks pasó, incluidos seis recorridos HTTP. AnalyticsChecks pasó 169 en Debug y 169 en Release tras un bloqueo inicial de Windows al ejecutar Release. No se modificó la política de Windows. Node pasó 30 de 30. Prettier aprobó los dos scripts nuevos. |

**Costo y límites.** F1 no usa servicios de Azure, solicita 0 RU y no añade infraestructura ni cargos de nube. No se consultó facturación. Consume CPU y memoria del equipo durante la sesión. EF InMemory verifica la lectura lógica con la aplicación, sin reproducir el comportamiento transaccional, las particiones, los índices ni la recuperación física de Cosmos. El aislamiento es de aplicación y proceso. No protege ante un equipo comprometido ni garantiza borrado seguro de memoria, paginación o volcados.

## Controles de DT-01F2

El [ensayo privado](../tests/RecoveryHost/PrivateRehearsal.cs) añade dos modos separados. Con el entorno de F1, `& $sdk $hostDll --check-session` prueba la consulta automática exclusivamente con el archivo sintético. El modo `--dt01e` requiere permiso para leer la copia real y una consola interactiva sin redirecciones. La autorización de esta fase se limita a este ensayo.

- Solo admite el único archivo portátil de la carpeta local de respaldos que coincida con la referencia de E. Rechaza ambigüedad, enlaces de archivo y tamaños inesperados. Mantiene abierto el archivo con permiso de lectura y sin compartir escritura ni eliminación. Compara el SHA-256 del cifrado al entrar y al salir, incluso si falla la carga.
- La frase se introduce sin eco y se limpia su búfer al terminar la carga. Una primera verificación independiente valida el archivo completo y el manifiesto. La carga incluye las dos pasadas autenticadas habituales, la comparación con la primera verificación y la comprobación de cada registro tras releerlo desde EF. El servidor comienza después de comprobar la fidelidad.
- El [recorrido de acceso](../tests/recovery-access.mjs) utiliza una contraseña efímera distinta, transmitida por una tubería privada. Edge se inicia sin interfaz y con un contexto nuevo. Solo se admiten peticiones de la página al origen local. Se comprueban los detalles por API, una selección por fecha, un detalle visual, Cuerpo y Evolución con filtros a 390 y 1440 px. Al finalizar se exige un 401 tras cerrar sesión y se comprueba el cierre del puerto.
- No se generan imágenes, trazas de navegación ni exportaciones de registros. El resultado local en `artifacts/recovery-f2/` se limita a estados, recuentos y tiempos. Nunca adjuntar datos, huellas, rutas personales ni secretos a los informes. El ensayo caduca a los diez minutos, incluidos los de espera de la frase.

### Primer intento de F2 · 25 de diciembre de 2026

La compilación Release de RecoveryHost terminó sin advertencias ni errores. Pasaron `--check`, `--check-session`, los tres grupos HTTP (incluido el rechazo de entrada redirigida en modo privado), BackupChecks (59), BackupRecoveryChecks (51), BackupExportChecks (66), Node (30) y Prettier para ambos scripts. El recorrido completo con datos **sintéticos** duró 10,315 s, con el resumen visible a los 4,787 s. No usar estos tiempos para estimar el RTO real.

En la sesión privada se identificó una sola copia portátil de 38.034 bytes. La espera de entrada privada caducó a los diez minutos sin recibir una frase confirmada. El proceso terminó con código 2 antes del descifrado, sin iniciar el servidor ni el navegador de recuperación. Coincidieron el SHA-256 del archivo antes y después, tanto en el proceso como en la comprobación externa, y la fecha de última modificación. No se consultó Azure ni se consumieron RU.

### Verificación del archivo real y corrección del lector · 25 de diciembre de 2026

En el segundo intento el usuario introdujo la frase en la consola privada. La verificación completa del cifrado, del manifiesto, del inventario (31 actividades y una medición) y de la huella lógica pasó en **150 ms**. La antigüedad del respaldo era de 1.271 minutos (21 h 11 min). La etapa posterior de carga y comprobación de fidelidad falló antes de habilitar el servidor. El archivo original mantuvo su SHA-256 y fecha de modificación. El primer resultado demuestra la integridad del archivo y deja pendiente la comprobación de acceso.

La prueba sintética de regresión reprodujo una discrepancia de huella con colecciones en un orden distinto al deportivo y fechas sin zona. El lector aplicaba ordenación durante la relectura y heredaba la conversión de fechas de SQL a UTC. La corrección `13a8548` limita esos cambios al entorno de prueba. La comparación usa el orden de almacenamiento y conserva el tipo original de cada marca temporal en memoria. No se altera el contrato v1, el modelo de producción ni las huellas esperadas. Una diferencia en cualquier registro sigue impidiendo el acceso.

Tras la corrección pasaron compilación Release, `--check` con la nueva regresión, `--check-session` sintético, los tres grupos HTTP, 176 comprobaciones de respaldo y 30 pruebas de Node.

### Resultado de F2 con la copia real · 25 de diciembre de 2026

El tercer intento terminó con código 0. El archivo contenía colecciones en orden diferente al deportivo. Se preservó el orden original y coincidieron las huellas individuales de las 31 actividades y la medición tras releerlas desde otro contexto. La comparación abarca identificadores, fechas, metadatos, texto original del JSON y todas las relaciones presentes en v1. La prueba de fechas sin zona es sintética. No se detectaron fechas de ese tipo en esta copia.

| Medición del intento satisfactorio | Resultado |
| --- | ---: |
| Antigüedad de la copia según el manifiesto | 21 h 21 min |
| Descifrado y verificación inicial | 149 ms |
| Carga con dos pasadas y relectura exacta | 1.072 ms |
| Arranque del servidor local | 388 ms |
| Solicitud de inicio de sesión | 135 ms |
| Primera consulta del resumen | 239 ms |
| Tiempo acumulado hasta ver el resumen | **3,254 s** |
| Tiempo acumulado hasta el cierre del puerto | **8,968 s** |

Los acumulados se miden desde la recepción de la frase en el intento satisfactorio e incluyen el arranque del navegador. Excluyen preparación del equipo, espera del usuario, intentos anteriores y corrección del lector. Las duraciones HTTP son individuales y no se suman a los acumulados.

Se contrastaron por API los 31 detalles con su listado, el recuento de mediciones y el filtro de un día. El navegador comprobó un detalle, Cuerpo y Evolución con el filtro de 24 semanas y detalle de fuerza en ventanas de 390 y 1440 px. Después de salir, la consulta de actividades devolvió 401 y el puerto local rechazó la conexión. El archivo original mantuvo el SHA-256 tanto en la verificación interna como en la externa, además de su fecha de modificación. Sin capturas privadas, consultas a Azure, consumo de RU ni infraestructura adicional.

La antigüedad observada fue inferior a siete días y se obtuvo acceso local en menos de 24 horas en este equipo preparado. La medición no garantiza una frecuencia semanal ni la recuperación tras perder el equipo. Sigue pendiente la copia independiente. No se probó una restauración física de Cosmos ni el tiempo de recuperación de producción.

### Criterios de aceptación de F2

- Implementar una entrada específica de solo lectura y conservar el original intacto. Recibir la frase sin eco, sin argumentos, variables de entorno ni registros. Mantenerla separada de la contraseña efímera de la aplicación. No reutilizar la automatización de capturas con información real.
- Comparar el manifiesto de E (31 actividades y una medición) con los datos recuperados. Verificar IDs, fechas, metadatos, vueltas, ejercicios, series, mediciones, texto JSON y huellas. Detenerse ante discrepancias, incluso si proceden del orden de colecciones o de la interpretación de fechas sin zona. Evitar normalizaciones silenciosas.
- Comprobar acceso, detalle, filtros y Evolución en vistas móvil y de escritorio. Registrar solo resultados agregados y duraciones de verificación y descifrado, carga, arranque, inicio de sesión y primera consulta. Comprobar cierre y conservación del archivo.
- Contrastar la antigüedad de la última copia sana y el tiempo hasta poder consultar los datos con los objetivos de siete días y 24 horas respectivamente. Los 14,58 s medidos en E corresponden a exportación y verificación.

## DT-01F3 · Validación documental del 25 de diciembre de 2026

Se contrastó la guía con los comandos de la herramienta sin conexión y del ensayo privado, y con los resultados registrados en F2. Se validó la sintaxis de los cinco bloques de PowerShell. Solo se ejecutaron los bloques de ayuda y comprobación sintética. Pasaron `--help`, `--check`, `--check-session` y las 51 comprobaciones de BackupRecoveryChecks. El ensayo sintético verificó acceso, detalles, medición, filtros, Evolución y cierre. Se mantuvieron separadas las mediciones del ensayo real de F2.

En F3 no se abrió el respaldo real, no se pidió la frase y no se contactó con Azure. No se ha probado el procedimiento completo desde un equipo nuevo. DT-01 permanece parcial. F4 y F5 requieren decisiones independientes.
