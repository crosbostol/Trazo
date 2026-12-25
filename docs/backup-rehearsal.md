# DT-01F · Ensayo de recuperación aislada

**F1 completada con datos sintéticos. F2 requiere autorización independiente.** El [seguimiento de DT-01](backup-recovery.md) conserva las mediciones de la exportación, los objetivos de pérdida tolerable (RPO) y tiempo de recuperación (RTO), y la decisión de diferir la segunda copia.

## Alcance y secuencia

| Etapa | Razonamiento | Entrega y estado |
| --- | --- | --- |
| F1 | Muy alto | Entorno local de consulta, pruebas de integridad, acceso y navegación con un archivo sintético generado íntegramente en memoria. Validado en `349f329` y `0e9633f`. |
| F2 | Muy alto | Pendiente. Habilitar y ensayar la lectura local de la copia cifrada de E únicamente con autorización y frase introducida en privado. Medir acceso y fidelidad. |
| F3 | Alto | Pendiente de F2. Documentar el procedimiento de emergencia, tiempos, incidencias, límites y objetivos alcanzados. Mantener abiertos los riesgos sin comprobar. |
| F4 | Muy alto | Diferida, opcional con DT-02. Evaluar el emulador local para comprobar el SDK de Cosmos, particiones, consultas y reconstrucción de documentos. |
| F5 | Muy alto | Diferida. Una restauración a un instante anterior (PITR) en una cuenta temporal aislada exige cotización y autorización independiente para creación, ensayo y limpieza. Nunca restaurar sobre producción. |

## Qué demuestra F1

[RecoveryHost](../tests/RecoveryHost/Program.cs) es un ejecutable de pruebas independiente. Acepta exclusivamente `--check` o `--synthetic`. No admite rutas, archivos externos, selección de cuenta ni destino de restauración. No se distribuye con la API.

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

## Criterios para F2 cuando se autorice

- Implementar una entrada específica de solo lectura y conservar el original intacto. Recibir la frase sin eco, sin argumentos, variables de entorno ni registros. Mantenerla separada de la contraseña efímera de la aplicación. No reutilizar la automatización de capturas con información real.
- Comparar el manifiesto de E (31 actividades y una medición) con los datos recuperados. Verificar IDs, fechas, metadatos, vueltas, ejercicios, series, mediciones, texto JSON y huellas. Detenerse ante discrepancias, incluso si proceden del orden de colecciones o de la interpretación de fechas sin zona. Evitar normalizaciones silenciosas.
- Comprobar acceso, detalle, filtros y Evolución en vistas móvil y de escritorio. Registrar solo resultados agregados y duraciones de verificación y descifrado, carga, arranque, inicio de sesión y primera consulta. Comprobar cierre y conservación del archivo.
- Contrastar la antigüedad de la última copia sana y el tiempo hasta poder consultar los datos con los objetivos de siete días y 24 horas respectivamente. Los 14,58 s medidos en E corresponden a exportación y verificación. El RTO real y la continuidad del servicio en producción siguen sin medirse.
