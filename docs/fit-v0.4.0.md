# Trazo v0.4.0 · FIT de running

Desarrollo local en `codex/trazo-fit-v040`. Las fases 1 y 2 están terminadas. La fase 3 requiere autorización independiente. La versión publicada sigue siendo v0.3.0.

## Plan y seguimiento

| Fase | Alcance | Estado |
| --- | --- | --- |
| 1 · Importación y persistencia | Importar una carrera, adjuntar FIT a un registro, evitar duplicados, respaldar y recuperar | Completada en local |
| 2 · Gráficos y detalle móvil | Siete gráficos, vueltas, zonas, piques, cursor, zoom y ejes de tiempo y distancia | Completada en local |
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

## Cómo usar la fase 2

1. En el diario, abrir una carrera con FIT y desplegar **Gráficos de carrera**. Mover el cursor para comparar movimiento, pulso, ritmo, potencia, cadencia, altitud y condición de rendimiento en el mismo instante. Esta última es una interpretación provisional del campo 90.
2. Alternar **Tiempo** y **Distancia** cuando haya distancia válida. Tocar un pique para examinar el esfuerzo y la recuperación, o usar **2 min** para ampliar alrededor del cursor. Volver con **Todo**. Los huecos por pausas o muestras ausentes se mantienen.
3. Seleccionar una vuelta en **Vueltas** para explorar su tramo. **Zonas** muestra las distribuciones de pulso y potencia disponibles en el FIT.

Al abrir el panel por primera vez con Cosmos, el navegador solicita `GET /api/activities/fit/{id}` con la huella del resumen en `X-Fit-Hash`. La API exige autenticación, hace una lectura puntual por clave y partición y comprueba el vínculo con la actividad y la integridad del detalle. Reutiliza el gzip almacenado si el navegador lo acepta. La serie queda en memoria mientras la vista siga montada. Cambiar de carrera o recargar puede requerir otra lectura. SQL queda intacto y sin endpoint de gráficos.

## Verificación local de la fase 2

| Evidencia | Resultado |
| --- | --- |
| Tres FIT de referencia | Comprobados en memoria en el navegador local, con cinco piques en la sesión de intervalos. En el segundo 54 de la carrera corta coincidieron pulso, ritmo y cadencia con la referencia de Garmin. Sin incluir archivos personales en las capturas ni en Git. |
| Frontend | TypeScript, Vite y Oxlint correctos. Pasaron 14 pruebas de gráficos, FIT e importación JSON. Se verificaron pausas, distancias repetidas, zoom y conservación de extremos con 86.401 muestras. |
| Navegador con datos sintéticos | 320, 390, 768 y 1440 px, seis paletas y movimiento reducido. Una sola petición de detalle al abrir correctamente. Ninguna adicional al mover el cursor, cambiar de eje o pestaña, ampliar, cambiar la paleta o reabrir el panel. Se probaron también reintento explícito, métricas ausentes, registros sin FIT y regresión de importación. |
| API y emulador local de Cosmos | Autenticación, rechazo de vínculos incorrectos, respuestas con y sin gzip y detalle ausente tras borrar. Pasó el ciclo de respaldo y recuperación sintético. Base temporal eliminada y emulador detenido. |

Para repetir las comprobaciones, compilar el frontend y ejecutar las pruebas de la fase 1, incluido el emulador local. Añadir desde la raíz los dos comandos siguientes.

```powershell
node --test tests/fit-plot.test.mjs
node tests/fit-charts-ui.mjs
```

Las capturas sintéticas se regeneran en `artifacts/fit-phase2/`, fuera de Git. Revisar `graficos-390.png`, `pique-390.png`, `vueltas-390.png`, `zonas-390.png` y `graficos-1440.png`.

Commits de implementación · `e0b4d35` API y `3973fb7` gráficos e interfaz. Sin operaciones en Azure, push ni despliegue.

## Próxima fase

**Fase 3.** Calcular y versionar indicadores al importar. Usar resúmenes en Evolución para eficiencia, recuperación tras cada pique, deriva cardíaca, carrera continua, regularidad y zonas. Para archivos incorporados durante el desarrollo, prever cómo completar indicadores sin leer series en cada visita. Mantener mínimos centralizados y mostrar observaciones válidas y faltantes. Medir RU, transferencia, CPU, memoria e índices para 100, 1.000 y 10.000 carreras. Las mediciones locales no demuestran costo cero. La política de índices efectiva y el impacto económico en producción quedan pendientes de autorización.
