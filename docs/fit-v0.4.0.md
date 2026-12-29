# Trazo v0.4.0 · FIT de running

Desarrollo local en `codex/trazo-fit-v040`. Las tres fases están terminadas en local. La publicación requiere autorización independiente. La versión publicada sigue siendo v0.3.0.

## Plan y seguimiento

| Fase | Alcance | Estado |
| --- | --- | --- |
| 1 · Importación y persistencia | Importar una carrera, adjuntar FIT a un registro, evitar duplicados, respaldar y recuperar | Completada en local |
| 2 · Gráficos y detalle móvil | Siete gráficos, vueltas, zonas, piques, cursor, zoom y ejes de tiempo y distancia | Completada en local |
| 3 · Evolución e integración | Seis análisis, regresiones, medición de costos y revisión previa a la publicación | Completada en local |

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

## Fase 3 · Evolución

En **Evolución → Análisis de carrera**, elegir una métrica. El panel aparece cuando hay alguna carrera FIT en el período. La fecha abre el registro de origen. Los cambios entre tarjetas usan el mismo informe. Para aislar una sesión anterior se puede acotar el período a su fecha.

| Análisis | Interpretación en la versión 1 |
| --- | --- |
| Eficiencia | Último valor válido de metros por latido. Se conserva `run.heartRate` para comparar pulso a ritmo similar y `run.efficiency` para la tendencia. Los pares pueden incluir carreras JSON. |
| Recuperación | Pulso al terminar el pique menos pulso 60 s después. Se muestra cada pique de la última serie y la mediana por carrera. Se excluyen interrupciones, huecos, falta de pulso o un nuevo esfuerzo antes del minuto. Un valor negativo indica que subió el pulso. |
| Deriva cardíaca | Diferencia en ppm entre la segunda mitad y la primera del tramo estable más largo que cumple los criterios. Se requieren al menos 10 min, en pares de minutos completos, sin piques, pausas ni huecos. Entre los minutos se toleran como máximo 10 s/km de diferencia de ritmo y 1 punto porcentual de pendiente estimada. Es un criterio conservador. |
| Carrera continua | Mayor tramo observado de carrera sin caminata, parada, pausa ni pérdida de continuidad entre muestras consecutivas. Los minutos totales no acreditan continuidad. |
| Regularidad | Grupo más numeroso de al menos dos piques con diferencia máxima de 1 s o 2 % de distancia respecto de la menor. En empate se elige igual tiempo. Se compara distancia o duración respectivamente. Dispersión = 100 × rango / mediana. |
| Zonas cardíacas | Tiempo y porcentaje sobre el cronómetro acumulado de carreras con los mismos límites que la última con zonas. Se separan los tiempos bajo Z1 y sin clasificar. Se informa cuántas sesiones usaban límites diferentes. |

Los criterios están en [AnalyticsOptions](../backend/Analytics/AnalyticsOptions.cs). Los piques siguen la misma definición que los gráficos. Cada sesión aporta como máximo un valor por tendencia. [Trends](../backend/Analytics/Trends.cs) exige por defecto 6 sesiones en al menos 3 semanas completas para la tendencia semanal. El pulso a ritmo similar exige 6 pares y al menos 2 días por ventana. El panel indica cuántos faltan y conserva resultados descriptivos aunque la semana no esté completa. Una medición ausente se excluye.

### Persistencia y recuperación

- [FitMetrics](../backend/Analytics/FitMetrics.cs) se calcula en el servidor al importar o adjuntar. `fitMetrics` v1 conserva cobertura, mediciones y resúmenes de esfuerzos en la misma escritura atómica. Si cambian las reglas de importación se debe versionar el cálculo y conservar la verificación de la versión anterior.
- [FitReport](../backend/Analytics/FitReport.cs) reutiliza la consulta de actividades de la partición personal. No lee el detalle ni el JSON original. Los FIT de desarrollo sin indicadores siguen aportando al historial y se cuentan como pendientes. No hay relleno automático al visitar el panel.
- Para regenerar esos indicadores en desarrollo, exportar y verificar con la herramienta actualizada y recuperar en un destino local vacío con `CreateActivityAsync`. Comprobar los ID, las mediciones y el contador de pendientes antes de considerar cualquier sustitución. La exportación verifica que los indicadores se puedan reproducir exactamente. El respaldo conserva la serie. La recuperación de Cosmos vuelve a calcular el resumen. Se probó con datos sintéticos. No se migraron registros personales.

### Medición económica local

[Prueba reproducible](../tests/CosmosLocal/FitScale.cs) en el emulador de Windows. Se compara la proyección de fase 2 con la de fase 3. Se concentran todas las carreras sintéticas en 12 semanas, con cinco piques por carrera. Es una prueba de estrés. Cada conjunto incluye un detalle sintético completo y réplicas solo del resumen para medir el filtro. Ambas proyecciones usan la misma partición y páginas de hasta 256 filas.

| Carreras | Páginas | RU por filtro antes → después | Bytes de Cosmos antes → después | CPU ms antes → después | Asignación MB antes → después |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 100 | 1 | 9,64 → 11,21 | 37.250 → 99.350 | 3,12 → 3,12 | 0,54 → 0,74 |
| 1.000 | 4 | 77,49 → 93,23 | 372.200 → 993.200 | 34,38 → 31,25 | 3,11 → 4,45 |
| 10.000 | 40 | 771,39 → 928,81 | 3.721.999 → 9.931.999 | 106,25 → 96,88 | 29,41 → 42,70 |

- Mediciones de cuerpos de respuesta antes del transporte HTTP al navegador. El informe JSON final de fase 3 midió 67.149, 67.783 y 68.000 bytes respectivamente. CPU del proceso y bytes asignados en el hilo de cálculo y serialización, media de cinco repeticiones tras calentamiento. No incluyen lectura ni deserialización del proveedor. No se midió el pico de memoria. Las variaciones de CPU no demuestran una mejora.
- Escritura de ejemplo en cada conjunto, con un detalle de 49.386 bytes. El lote pasó de 43,76 a 60,19 RU. Su lectura puntual mantuvo 4,76 RU. El resumen pasó de 1.217 a 1.824 bytes. A igual composición se estiman 6,07 MB adicionales por 10.000 resúmenes, antes de índices. Varía según el número de esfuerzos.
- Se comprobó la exclusión de `/data/?` y `/rawPayloadJson/?` en ambos contenedores locales. Los indicadores quedan bajo la política general de indexación. No se midió el tamaño físico del índice. No se ha cambiado la infraestructura. Evitar ampliar la ventana por defecto o leer series al cambiar de métrica.
- El objetivo de USD 0 adicionales sigue **sin confirmar**. Antes de publicar se necesita autorización independiente para contrastar en solo lectura la política efectiva de producción, sus límites, RU disponibles y máximas, almacenamiento incluido y utilizado, frecuencia de importaciones y filtros y consumo de la aplicación. El emulador no reproduce la facturación.

### Validación y entrega

Se ejecutaron TypeScript, Vite, Oxlint, 36 pruebas de Node y 169 verificaciones de análisis sin SQL. Pasaron las pruebas de importación y Cosmos, 59 de respaldo, 72 de exportación y 52 de recuperación. El emulador validó adjunto sin duplicados, alta, autenticación, otros deportes, exportación y recuperación de 257 actividades y una medición, incluidos los indicadores regenerados. Se verificó el borrado de la base temporal y la detención del emulador.

Los tres FIT de referencia se procesaron en memoria. Se detectaron los cinco esfuerzos comparables y cinco mediciones de recuperación. Las pruebas de navegador cubrieron seis paletas, fondo personalizado, anchos de 320 a 1920 px, muestras escasas y cambios de límites cardíacos. Consultar las seis tarjetas no generó peticiones adicionales. Pasaron las regresiones de las 36 combinaciones predeterminadas de paleta y fondo, el motor procedural y el editor en 320, 390 y 1440 px. Capturas sintéticas locales en `artifacts/fit-phase3/`, incluidas `recuperacion-390.png`, `regularidad-390.png`, `deriva-320.png`, `inicio-320.png` y `zonas-1440.png`.

Tras compilar el frontend y con los requisitos de la fase 1, repetir las suites locales anteriores y ejecutar desde la raíz lo siguiente. Usar `-FitScale` en lugar de repetir el emulador sin parámetros.

```powershell
dotnet run --project tests/AnalyticsChecks -c Release -- --no-sql
node --test tests/*.test.mjs
node tests/evolution-ui.mjs
node tests/themes-ui.mjs
node tests/procedural-ui.mjs
node tests/studio-ui.mjs
./scripts/Test-CosmosLocal.ps1 -FitScale
```

Commits locales · `1771703` indicadores y respaldo, `96a361c` mediciones y `4d3d468` interfaz y navegador.

**Publicación pendiente.** El workflow `container.yml` puede construir y publicar en GHCR al enviar estos cambios a `main` o por ejecución manual. Mantiene una verificación que usa SQL Server. No se ejecutó ni se modificó. No hubo operaciones en Azure, push ni despliegue. Mantener la publicación detenida hasta verificar el costo, la imagen de retorno y el respaldo y recibir las autorizaciones independientes.
