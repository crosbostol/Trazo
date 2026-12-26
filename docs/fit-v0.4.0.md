# Trazo v0.4.0 · FIT de running

Desarrollo local en `codex/trazo-fit-v040`. La fase 1 está terminada. Las fases 2 y 3 requieren autorización por separado. La versión publicada sigue siendo v0.3.0.

## Plan y seguimiento

| Fase | Alcance | Estado |
| --- | --- | --- |
| 1 · Importación y persistencia | Importar una carrera, adjuntar FIT a un registro, evitar duplicados, respaldar y recuperar | Completada en local |
| 2 · Gráficos y detalle móvil | Siete gráficos, vueltas, zonas, piques, cursor, zoom y ejes de tiempo y distancia | Pendiente · razonamiento Alto |
| 3 · Evolución e integración | Seis análisis, regresiones, medición de costos y revisión previa a la publicación | Pendiente · razonamiento Muy alto |

Cada fase incluye pruebas, commits locales por funcionalidad y actualización de este documento. Un único despliegue requiere autorización independiente tras verificar la integración, la interfaz, la recuperación y el objetivo de USD 0 adicionales.

## Cómo usar la fase 1

1. En el PC, abrir **Importar → Elegir FIT** y seleccionar una sola carrera sin comprimir. También se puede abrir una carrera existente y pulsar **Adjuntar FIT**. Las caminatas dentro de la carrera son válidas. Para otros deportes se mantiene JSON.
2. Revisar fecha, cronómetro, distancia, pulso, vueltas y comuna opcional. La fecha usa la hora local del archivo cuando está disponible y en su defecto America/Santiago. Se puede corregir al crear la carrera.
3. Si ya hay carreras del mismo día, comparar las sugerencias ordenadas por duración y distancia. Elegir la existente o indicar que es otra carrera. Un FIT idéntico ofrece abrir su registro. Para evitar pérdidas, un registro ya vinculado no se sobrescribe.
4. Confirmar. Al adjuntar se conservan ID, fecha del registro, JSON original, notas y sensaciones. Tienen prioridad las métricas válidas del FIT. Los valores ausentes se conservan al combinar campos equivalentes. Si el resultado es incoherente, la API rechaza la operación.

El JSON independiente sigue disponible sin avisos ni carga retroactiva. La exportación JSON sirve para el resumen. Para recuperar las series se necesita la copia cifrada actualizada o volver a importar el archivo original.

## Contrato y continuidad

- El [lector](../frontend/src/fit/decode.ts) carga el SDK de Garmin al seleccionar el archivo. Verifica integridad y calcula la huella SHA-256 en el navegador. El FIT, la ubicación GPS y los identificadores del dispositivo no se envían. La comuna se ingresa manualmente. Los FIT y `garmin-data/` quedan excluidos de Git y Docker.
- La [API autenticada](../backend/Endpoints/FitEndpoints.cs) usa POST en `/api/activities/fit/matches` para buscar coincidencias y en `/api/activities/fit` para guardar. La vista previa consulta por fecha y huella. La API valida el contrato normalizado y no puede comprobar el binario original. La huella sirve para deduplicar.
- [FitSeries v1](../backend/Models/FitSeries.cs) conserva tiempo transcurrido relativo en segundos, cronómetro en ms, distancia en cm, velocidad en mm/s, altitud en dm, pulso, cadencia en pasos/min multiplicados por 128, potencia, campo 90, pausas por pares, tramos, vueltas y zonas. Los huecos no equivalen a cero. Si el cronómetro de un segmento excede su intervalo más la tolerancia de redondeo, se conservan sus extremos y se omite esa duración.
- Límites iniciales de protección local y del servidor. Se admiten archivos de hasta 8 MiB, carreras de hasta 24 horas y 2.000 vueltas. Se acota el JSON a 6.000.000 bytes, la serie comprimida en Base64 a 1.500.000 caracteres y el lote Cosmos a 1.900.000 bytes antes de enviarlo. Un exceso se rechaza sin truncar el registro.
- [Cosmos](../backend/Persistence/CosmosFit.cs) usa la partición personal existente. El resumen contiene `fitHash` y la comuna. El documento `fit-<hash>` contiene el ID de actividad y `data` en GZip y Base64 con verificación de integridad. El lote usa el ETag al vincular. El borrado incluye el detalle. El respaldo y la recuperación reconocen la extensión opcional y siguen leyendo archivos anteriores. Usar las herramientas actualizadas para respaldos nuevos.
- SQL de desarrollo incorpora la migración aditiva `AddRunningFit`, con detalle separado y borrado en cascada. No se aplicó a ninguna base.

## Verificación local de la fase 1

| Evidencia | Resultado |
| --- | --- |
| Tres FIT de referencia en memoria | Lectura, validación .NET y compresión correctas. Sin guardar las carreras reales ni transmitir los archivos. |
| Pruebas de navegador con datos sintéticos | Creación, adjunto, duplicados, privacidad, confirmación y regresión JSON en 320, 390 y 1440 px. Capturas locales en `artifacts/fit-phase1/`. |
| Frontend | TypeScript, Vite, Oxlint y 10 pruebas de lectura FIT e importación JSON superadas. |
| API y persistencia | ImportChecks, CosmosChecks y emulador de Windows. Reintentos simultáneos del mismo FIT dieron una creación y un conflicto. Se comprobó el rechazo de series inválidas, la preservación de notas, el borrado y la reimportación. |
| Respaldo | 59 comprobaciones de copia, 70 de exportación y 52 de recuperación. En el emulador se restauraron 257 actividades y una medición sintéticas, incluido el detalle FIT. Base temporal eliminada y emulador detenido. |
| SQL | Modelo EF sin cambios pendientes y script idempotente generado. Falta ejecutar contra SQL Server de pruebas. |

Para repetir la validación con Node 24 y .NET 10, instalar las dependencias del frontend con el archivo de bloqueo y compilarlo. Ejecutar desde la raíz con Playwright y Edge disponibles para las pruebas de interfaz.

```powershell
node --test tests/fit.test.mjs tests/import-export.test.mjs tests/import-issues.test.mjs
node tests/fit-ui.mjs
node tests/import-ui.mjs
foreach ($suite in 'ImportChecks','CosmosChecks','BackupChecks','BackupExportChecks','BackupRecoveryChecks') {
    dotnet run --project "tests/$suite" -c Release
    if ($LASTEXITCODE) { throw "Falló $suite" }
}
./scripts/Test-CosmosLocal.ps1
```

Commits de implementación · `c3b6991` almacenamiento y respaldo, `5a8d8da` API y `58c7039` lector e interfaz.

## Próximas fases

**Fase 2.** Leer el detalle por ID y partición solo al abrir los gráficos. Reutilizarlo en el cliente para pulso, ritmo, potencia, cadencia, altitud, movimiento y condición de rendimiento. Identificar el campo 90 como provisional. Añadir zonas de pulso y potencia, selección de piques, zoom de dos minutos y cursor táctil sincronizado. Respetar pausas, datos ausentes, temas y movimiento reducido. Verificar que interactuar no genere nuevas consultas.

**Fase 3.** Calcular y versionar indicadores al importar. Usar resúmenes en Evolución para eficiencia, recuperación tras cada pique, deriva cardíaca, carrera continua, regularidad y zonas. Para archivos incorporados durante el desarrollo, prever cómo completar indicadores sin leer series en cada visita. Mantener mínimos centralizados y mostrar observaciones válidas y faltantes. Medir RU, transferencia, CPU, memoria e índices para 100, 1.000 y 10.000 carreras. Las mediciones locales no demuestran costo cero. La política de índices efectiva y el impacto económico en producción quedan pendientes de autorización.
