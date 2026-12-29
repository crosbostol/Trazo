# DT-01C · Exportador de Cosmos de solo lectura

[Plan y seguimiento](backup-recovery.md) · [Formato portátil v1](backup-format.md) · [Herramienta](../tools/Trazo.Backup.Export/) · [Pruebas sintéticas](../tests/BackupExportChecks/)

## Estado y límites de acceso

La herramienta se ejecuta localmente con .NET 10. No forma parte de la aplicación ni de su imagen. En C se validó con dobles. La [primera exportación real autorizada en E](backup-recovery.md) se comprobó con el verificador local. Los permisos temporales de aquella operación no autorizan futuras modificaciones en Azure.

- El [adaptador](../tools/Trazo.Backup.Export/CosmosReads.cs) usa las versiones de Microsoft.Azure.Cosmos y Azure.Identity del backend. Solo abre consultas de inventario y lecturas puntuales. No crea recursos, contenedores, documentos ni asignaciones.
- Para una futura ejecución autorizada se usará la identidad Entra activa de Azure CLI mediante `AzureCliCredential`. La herramienta no inicia sesión, no acepta cadenas de conexión ni usa las claves locales de Cosmos. Solo admite un endpoint HTTPS de cuenta en `documents.azure.com`, sin credenciales, puerto alternativo, ruta, consulta o fragmento. La validación del dominio no identifica el proyecto. En E comprobar expresamente la cuenta, el tenant y el usuario previstos.
- Base y contenedor fijos `trazo/records`. Evaluar el rol nativo Cosmos DB Built-in Data Reader con el menor alcance posible. Un rol de contenedor también podría leer la partición de claves. La herramienta fija `personal` tanto en la clave de partición del SDK como en el filtro del inventario. Rechaza cualquier propietario distinto, incluso en los fragmentos. No solicita `system:dataprotection`. El programa no concede ni restringe los permisos efectivos de la identidad fuera de esta herramienta.
- Verificar red y permisos en E. Si el acceso falla, detenerse y evaluar el bloqueo. No ampliar el firewall, habilitar claves ni elevar roles automáticamente. Los hallazgos de A son históricos.

## Secuencia y fidelidad

1. Validar destino nuevo en una carpeta existente y frase antes de leer. Recorrer la partición por páginas de hasta 128 documentos proyectando únicamente `id`, `ownerId`, `documentType` y `_etag`. Seguir la continuación aunque la página esté vacía. Rechazar ciclos, páginas incompletas, duplicados, tipos desconocidos e identidades ambiguas.
2. Construir el manifiesto v1 con la hora UTC de inicio y los recuentos de actividades y mediciones. Mantener el inventario en memoria y leer cada raíz por ID una sola vez. Comparar propietario, tipo, ID, ETag y esquema. No fabricar valores ausentes como fechas o identificadores de series.
3. Entregar las actividades y luego las mediciones al escritor portátil. Verificar la correspondencia de `body-<guid>` con `measurementId`. Conservar nulos históricos opcionales. Reutilizar [CosmosActivityCodec](../backend/Persistence/CosmosActivityCodec.cs) para JSON en línea o fragmentado, incluido el formato histórico sin generación. Verificar referencias, tamaños, numeración, SHA-256, descompresión y UTF-8. Los fragmentos sin referencia aparecen en el inventario y no se descargan ni eliminan. Si varias actividades históricas comparten fragmentos se pueden volver a leer por referencia.
4. Tras cerrar y verificar el contenido cifrado, recorrer de nuevo el inventario y compararlo con el inicial sin depender del orden. Exigir los mismos ID, tipos y ETags, incluidos los fragmentos. Solo entonces publicar sin sobrescribir. Si cambia el origen, falta contenido o hay cancelación, abortar y retirar el temporal cifrado. Repetir manualmente en un período sin escrituras después de revisar el motivo.
5. El SDK usa consistencia de sesión. Las comprobaciones detectan diferencias observables entre las lecturas. **No hay una instantánea transaccional**. Una escritura después de leer su fila en la pasada final o una modificación transitoria podrían no observarse. La consistencia del archivo no demuestra por sí sola que el origen estuviera completo. Una partición vacía estable es válida para v1. En E contrastar los recuentos esperados antes de aceptar la copia.

Límites de seguridad de la implementación · hasta 100.000 registros lógicos, 250.000 documentos físicos, 10.000 continuaciones por recorrido y 4 MiB por respuesta. El JSON original fragmentado admite hasta 16 MiB antes de serializar y la actividad serializada completa debe caber en los 16 MiB del formato. El inventario crece con el número de documentos. Los datos completos se procesan por actividad, sin guardar el historial en claro en disco.

## Control económico y operación

La ejecución es manual. Una operación de datos a la vez, sin consultas periódicas. Tras cada respuesta se espera al menos la duración correspondiente a su carga dividida por 40 RU/s, redondeada hacia arriba a milisegundos. Es un objetivo medio conservador. La primera petición o un documento grande pueden superar esa tasa en un intervalo corto.

El SDK tiene desactivados los reintentos automáticos por 429. El exportador reintenta la misma lectura o continuación hasta tres veces en 408, 429 y 503. Aplica esperas crecientes de 250, 500 y 1.000 ms, respetando la mayor entre la espera del servicio, la de consumo y la de reintento. Si el servicio pide más de 30 s, aborta. No repite toda la copia automáticamente. La cancelación es cooperativa mediante Ctrl+C durante la exportación.

La consola informa recuentos en caso de éxito, RU notificadas, páginas y lecturas puntuales recibidas, bytes de contenido leído de respuestas satisfactorias, intentos, 429, reintentos y tiempo total. Los cargos de una respuesta recibida se contabilizan aunque se rechace su contenido. Los bytes excluyen cabeceras y tráfico de autenticación. Los contadores solo abarcan operaciones observables por la herramienta, no todo el tráfico interno del SDK ni la factura. No se imprimen registros, identificadores, ETags, tokens, huellas ni detalles de excepciones del proveedor.

La interfaz acepta exclusivamente `--endpoint` y `--output` en ese orden. El destino debe tener extensión `.trazo-backup` en un directorio privado fuera del repositorio. La frase se confirma dos veces por consola interactiva sin eco. No se admite entrada redirigida ni frase por argumento. Escape cancela la captura. Salidas del proceso · 0 éxito o ayuda, 1 error, 2 uso o frase inválidos, 130 cancelación durante la exportación.

## Reproducir la validación de C sin Azure

Con .NET 10, runtime de ASP.NET Core para el codec enlazado y dependencias de NuGet disponibles, desde la raíz. La prueba utiliza respuestas sintéticas del SDK y no crea un cliente real. La ayuda se resuelve antes de leer credenciales.

```powershell
dotnet restore tests/BackupExportChecks
dotnet build tests/BackupExportChecks -c Release --no-restore -p:UseAppHost=false
dotnet tests/BackupExportChecks/bin/Release/net10.0/BackupExportChecks.dll
dotnet tools/Trazo.Backup.Export/bin/Release/net10.0/Trazo.Backup.Export.dll --help
```

Resultados locales en Windows · 66 comprobaciones correctas. La huella lógica de la exportación coincidió con la generada directamente a partir de los originales sintéticos usando el mismo manifiesto. Se probaron JSON de más de 2 MB, campos desconocidos dentro del original, precisión, Unicode, nulos, mediciones, fuerza, fragmentos actuales e históricos, cancelación, corrupción, cambios de inventario, errores y redacción de salidas.

En el escenario de 10.000 actividades sin fragmentos se observaron 10.000 lecturas puntuales y 160 páginas simuladas entre ambos inventarios, incluyendo una página vacía inicial por recorrido. Las cargas y esperas se simularon. No extrapolar RU, costo ni duración reales de esta prueba. El [informe de E](backup-recovery.md) registra mediciones reales para un historial que solo necesitó una página por inventario.
