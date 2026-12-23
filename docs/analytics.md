# Evolución · Motor de análisis personal

Contrato de backend de la [fase 4](evolution-progress.md). SQL Server se conserva para desarrollo y pruebas, Cosmos DB para producción. Los dos proveedores entregan los mismos escalares al [motor](../backend/Analytics/AnalysisReport.cs). Todos los resultados se calculan al consultar. No hay escritura de estadísticas, procesos periódicos, servicios externos ni caché persistente.

## Consulta autenticada

- `GET /api/analytics` selecciona los últimos 84 días, incluido hoy en `America/Santiago`. Usa la zona de Resumen (`Dashboard:TimeZone`) y el reloj inyectado.
- `GET /api/analytics?from=2025-10-13&to=2026-01-04` selecciona fechas inclusivas. Para 24 semanas usar 168 días. Enviar ambas fechas ISO o ninguna. Máximo inicial de 364 días. Si el fin permitido supera hoy, se recorta a hoy. Nunca se leen entrenamientos futuros.
- `includeStrength=true` pide también el detalle de fuerza. La frecuencia semanal se incluye siempre. No se requiere una consulta adicional por tarjeta, sesión ni ejercicio.
- Sin sesión válida se obtiene 401. Fechas inválidas, invertidas, inicio futuro, intervalo excesivo o parámetros mal formados devuelven 400. Si la selección supera los límites de filas se devuelve 422 con `code=analytics_limit`. Reducir el período o quitar el detalle. No se calculan conclusiones con una lectura truncada.

El [endpoint](../backend/Endpoints/AnalyticsEndpoints.cs) utiliza la autenticación y el `Cache-Control: no-store` de la API. El cliente debe solicitar solo la vista activa al aplicar filtros, cancelar solicitudes obsoletas y usar la misma respuesta para gráficos y explicaciones. No precargar desde Resumen.

### Lectura de la respuesta

| Campo | Contenido |
|---|---|
| `period` | `asOf` es el día local. `selected.to` es el corte efectivo. `previous` y `recent` son dos mitades de igual duración, por defecto 42 días cada una. En intervalos impares el día central queda fuera de esa comparación. Para un día ambas ventanas son nulas. |
| `totals` y `sports` | Sesiones, días activos, minutos, km, carga percibida y Garmin con sus conteos. Los km y cargas sin datos son nulos. |
| `weeks` | Lunes a domingo, con fechas recortadas y semanas sin registros. Volumen por deporte, mediana de ritmo y FC, distancia máxima y frecuencia de fuerza. Las semanas parciales cuentan en los totales del filtro. |
| `training` | `loadBlocks` desde el más reciente, `all` y `running` con rachas, días desde el último registro, semanas y huecos entre fechas observadas. |
| `endurance` | Mayor distancia, fechas y repeticiones de objetivos, tiempos, porcentajes, caminatas y últimas referencias de carrera. |
| `strength` | Frecuencia. Con detalle se añaden ejercicios, récords del período y comparaciones por ejercicio. `exerciseCount` es nulo si no se pidió el detalle. |
| `coverage` | Por campo, `valid` sobre `total` de actividades pertinentes, o de sets si es `knownWeightSets`. Por ejemplo, la falta de FC en fuerza no reduce la cobertura de carrera. |
| `insights` y `highlights` | Catálogo ordenado de análisis y hasta cuatro códigos destacados de temas diferentes. Se prioriza disponer de evidencia suficiente, después tema, cobertura, consistencia, magnitud y actualidad. `limitations` contiene cautelas generales. |

Para una selección vacía, usar `totals.sessions == 0` y ofrecer registrar o importar. El contexto anterior al filtro no genera destacados por sí solo. Desde la primera sesión hay volumen, cobertura y evidencia individual. Un resultado `Insufficient` puede tener datos descriptivos válidos.

Cada [análisis](../backend/Analytics/Insight.cs) incluye `code`, `topic`, `title`, `unit`, `status`, `interpretation`, `criteria`, `method`, `limitations`, `samples` y `evidence`. Según la métrica se añaden valores, referencia, diferencia, porcentaje, dispersión, sensibilidad y `weeklyValues`. En cada muestra mostrar la unidad, válidas, mínimo y faltantes. `excluded = available − valid`. Este ejemplo representa dos pares utilizables entre cinco posibles.

```json
{"unit":"pares","available":5,"valid":2,"minimum":6,"missing":4,"excluded":3}
```

Atender a **todas** las muestras. Un análisis puede exigir simultáneamente sesiones y semanas o un mínimo en cada grupo. `timeCoverage` indica días y semanas distintos, por grupo, con `minimumDays` y `missingDays`. Mostrar `blocker` si existe, incluso cuando `missing` sea cero. Se puede alcanzar el conteo con una variable constante o con todos los pares concentrados en dos fechas.

Cada referencia identifica la actividad por `id`. En pares, `value` es el valor reciente y `comparedWith`, `comparedDate` y `comparedValue` identifican el anterior. En correlaciones, `comparedValue` representa X y `value` representa Y. En `relation.strength`, 1 indica fuerza previa y 0 ausencia de registro de fuerza previa. Los enlaces son una selección acotada, el tamaño de muestra se obtiene de `samples`. Los códigos de comparaciones de fuerza son locales a cada ejercicio.

## Métodos y umbrales

Los valores predeterminados y su validación están en [AnalyticsOptions](../backend/Analytics/AnalyticsOptions.cs). Se pueden ajustar mediante la sección `Analytics` de configuración, por ejemplo `Analytics__Pairs`. Las opciones inválidas impiden el arranque. Son criterios de producto para no sobreinterpretar el historial personal. No son niveles de significación ni límites médicos.

| Parámetros | Inicial | Justificación |
|---|---|---|
| `Individual`, `Descriptive` | 1, 3 | Un registro basta para un máximo. Para resumir la distribución de un período se requieren tres valores. Conservar los valores individuales, las sumas y los conteos desde el inicio. |
| `TrendSessions`, `TrendWeeks` | 6, 3 | Una tendencia requiere repetición y separación temporal en semanas completas. |
| `PerPeriod`, `Pairs` | 6 por período, 6 pares | Limitar el peso de una sola sesión. Un par consume dos sesiones distintas y no se reutilizan en la misma comparación. |
| `Correlation`, `PerGroup` | 20, 8 por grupo | Exigir más observaciones al explorar asociaciones y evitar que un grupo pequeño quede oculto por el otro. |
| `ComparisonDays` | 2 por ventana o grupo | Evitar interpretar varias sesiones de una misma fecha como evolución a lo largo del tiempo. También se aplica al conjunto de una correlación. |
| `Episodes`, `GapDays`, `FollowUpDays` | 3, 7, 7 | Describir repetición de huecos con semana previa y seguimiento suficiente. Se exige que las ventanas sean independientes. |
| `DefaultWeeks`, `MaxWeeks`, `LoadBlocks` | 12, 52, 4 | Dos períodos iniciales de seis semanas, lectura anual acotada y una referencia de cuatro bloques para la carga. |
| `HeartTolerance`, `PaceTolerance` | 5 ppm, 10 s/km | Comparar a esfuerzo o ritmo próximo sin exigir igualdad exacta. |
| `DistanceTolerance`, `DurationTolerance`, `LongRunKm` | 20 %, 25 %, 10 km | Acotar diferencias relativas al menor valor y separar distancias largas. |
| `ClimbTolerance`, `RunFractionTolerance`, `RpeTolerance` | 5 m/km, 10 puntos porcentuales, 2 | Reducir diferencias de relieve, alternancia de caminata y esfuerzo si hay datos en ambas sesiones. |
| `IntervalTolerance`, `PriorStrengthDays` | 2 %, 2 días | Admitir redondeo de ritmo y distancia. Explorar fuerza reciente excluyendo el mismo día, pues no hay hora de entrenamiento. |
| `OutlierFactor`, `DirectionAgreement` | 1,5 y 2/3 | Señalar extremos sin borrarlos y pedir una mayoría consistente de diferencias o pendientes. |

La [estadística común](../backend/Analytics/Statistics.cs) interpola cuantiles en `(n−1)p`. Devuelve mediana, Q1, Q3, rango intercuartílico, desviación absoluta mediana y cantidad de extremos más allá de los cuartiles ±1,5 rangos. En pares se marcan en la evidencia. Las tendencias usan la mediana de pendientes de Theil-Sen entre puntos semanales. Se mantiene la distancia real entre semanas con datos y se contrasta el signo al omitir cada semana. En pares se contrastan los dos extremos posibles de la mediana al quitar una observación. En grupos y períodos se comparan los intervalos resultantes.

- `Favorable` y `Review` se reservan para ritmo y FC emparejados con dirección consistente. `Observed` describe un valor o patrón. `Unclear` no demuestra estancamiento. `Insufficient` impide presentar una conclusión.
- `volume.duration` describe minutos por sesión. `load.rpe` suma minutos por RPE solo con RPE válido. `load.garmin` suma cargas de carrera y caminata. Se compara el bloque de 7 días terminado en el corte con la mediana de cuatro anteriores. Los bloques ausentes no son ceros. Solo se calcula porcentaje sobre base positiva.
- `gap.all` y `gap.running` describen la carga anterior a los huecos. Cada episodio conserva racha, RPE, volumen, referencias y, si procede, motivo de exclusión. `gap.return` compara ritmo antes y después solo con una carrera por fecha, FC próxima y condiciones comparables. Los días sin registro no prueban descanso ni explican una interrupción.
- `run.pace` controla la FC. `run.heartRate`, `run.cadence`, `run.stride` y `run.power` controlan el ritmo. Se buscan candidatos por proximidad en un índice ordenado, con un máximo de 64 por lado y aviso si se limita la búsqueda. El emparejamiento es determinista y puede no ser óptimo. `difference` es la mediana de diferencias individuales, que puede diferir de restar las medianas. Los datos de clima, intención y sensores no están garantizados.
- `run.distance` compara períodos. `run.longest` y `run.long` describen distancia máxima y tendencia de máximos semanales largos. Se cuentan los hitos de 10, 15, 21,0975 y 42,195 km en el filtro. Una caminata desconocida se distingue de cero. El porcentaje corriendo sobre tiempo total incluye solo sesiones con tiempo corriendo válido. El porcentaje clasificado usa correr más caminar cuando se conocen ambos. Tiempo sin clasificar y tiempo detenido pueden solaparse.
- `run.efficiency` estima metros por latido mediante `60 000 / (ritmo × FC)` con medias positivas, distancia y duración concordantes. Es una aproximación de sesión. Se evita mezclar ritmo en movimiento con FC total, deducir VO₂ máx. o interpretar la FC de recuperación sin protocolo.
- `strength.frequency` cuenta sesiones por semana activa. El [cálculo compartido](../backend/Services/StrengthCalculator.cs) conserva los [cuatro récords de fuerza y sus desempates](strength-progress.md). El Progreso existente mantiene el historial completo. Evolución agrupa las entradas de una actividad y compara el mejor peso a iguales repeticiones, repeticiones a igual peso y segundos en sets por tiempo sin repeticiones. Usa el lado y la condición más frecuente por sesiones. Un peso desconocido no confirma peso corporal. El volumen suma kg por repeticiones positivas con peso conocido, incluido cero. Sin sets elegibles devuelve nulo.
- `relation.*` explora energía, ánimo, RPE, FC, duración, ascenso por km, días sin registro y frecuencia previa frente al cambio semanal. Spearman usa rangos medios en empates y contrasta el signo al retirar el primer o último punto. Con variable constante devuelve un bloqueo. Fuerza previa usa dos medianas. Los sesgos de registro, el contexto de esfuerzo y la dependencia temporal limitan la interpretación.

## Lecturas y límites económicos

El período se consulta una vez por páginas de hasta 256 filas con `contextFrom`. Se añaden siete días anteriores o los necesarios para completar los bloques de carga si son más. [SQL](../backend/Analytics/SqlAnalyticsSource.cs) usa EF sin seguimiento y cursor por fecha e ID. [Cosmos](../backend/Analytics/CosmosAnalyticsSource.cs) usa la partición personal, `documentType=activity`, fechas parametrizadas y el iterador del SDK. La proyección excluye notas, payload, fragmentos, vueltas y colecciones de sets. Solo si se pide detalle y hay fuerza se proyectan sets en otro lote paginado dentro del filtro. Se permiten 12.000 actividades incluido el contexto y 24.000 sets. Se devuelven hasta doce referencias por análisis y doce ejercicios recientes con sets, indicando el total de ejercicios.

### Mediciones locales con datos sintéticos

Las cifras siguientes corresponden a la fase 4. El [informe de la fase 6](integration.md) incluye la nueva medición tras optimizar el análisis de sensibilidad y una prueba HTTP con almacenamiento efímero.

`.NET 10`, Release, [ensayo reproducible](../tests/AnalyticsChecks/Measurements.cs). Mediana de nueve ejecuciones tras tres de calentamiento por escenario. Incluye cálculo y serialización UTF-8 de la respuesta sin detalle de fuerza. Excluye generación del historial, consulta de datos, red, middleware y navegador. Asignación acumulada del hilo por petición, distinta de memoria residente o pico. Los tiempos son de pared en este equipo.

| Distribución | Historial | Filas con contexto | En filtro | Mediana (ms) | Asignados (bytes) | JSON (bytes) |
|---|---:|---:|---:|---:|---:|---:|
| 5 por semana | 100 | 65 | 60 | 4,46 | 714.048 | 97.964 |
| 5 por semana | 1.000 | 65 | 60 | 3,99 | 714.048 | 97.964 |
| 5 por semana | 10.000 | 65 | 60 | 4,10 | 714.048 | 97.964 |
| Todas en 12 semanas | 100 | 100 | 100 | 5,96 | 898.712 | 89.030 |
| Todas en 12 semanas | 1.000 | 1.000 | 1.000 | 93,91 | 4.787.152 | 80.070 |
| Todas en 12 semanas | 10.000 | 10.000 | 10.000 | 195,10 | 44.472.144 | 80.590 |

Con densidad ordinaria el filtro entrega el mismo número de filas al motor. El estrés concentra todas las actividades y aumenta trabajo y asignaciones. El tamaño del JSON también depende del número de huecos y evidencias. En integración conviene revisar el costo de respuestas con muchos huecos y fuerza detallada en móvil.

Sin nueva infraestructura ni escrituras para análisis. **No se midieron RU, CPU de Container Apps ni costos reales.** [ReadMetrics](../backend/Analytics/IAnalyticsSource.cs) acumula los cargos de las páginas recibidas, incluidas las vacías, en el servicio de la petición. Los cargos sintéticos de pruebas solo verifican la suma. Para valorar impacto real faltan mediciones autorizadas de cargos de ambas consultas, páginas efectivas, 429, frecuencia de filtros, tamaños, latencia y recursos. No extrapolar RU desde tiempos locales ni desde el listado de actividades.

## Verificación y relevo

Desde la raíz, con SDK .NET 10 y paquetes restaurados, ejecutar estos comandos.

```powershell
dotnet build tests/AnalyticsChecks -c Release --no-restore -p:UseAppHost=false
dotnet tests/AnalyticsChecks/bin/Release/net10.0/AnalyticsChecks.dll --measure
```

[Comprobaciones locales](../tests/AnalyticsChecks/Program.cs) con datos sintéticos. [Proyecciones](../tests/AnalyticsChecks/ProjectionChecks.cs) comprueba SQL generado por EF, proyecciones sobre colecciones y un doble paginado del SDK con resultados sintéticos. [HTTP](../tests/AnalyticsChecks/HttpChecks.cs) usa Kestrel en loopback, cookie efímera y fuente en memoria para probar el endpoint real. La paridad observada se limita a esas pruebas.

**Pendientes de integración con proveedores reales.** Los escenarios compartidos de [Resumen](../tests/dashboard-checks.mjs) y [Fuerza](../tests/strength-progress-checks.mjs) incluyen la nueva API. Queda ejecutar `tests/api-smoke.mjs` y `ReviewChecks` con SQL Server desechable y, solo con autorización independiente para Azure, `tests/cosmos-api-smoke.mjs` en su entorno aislado. Verificar traducción efectiva, filtros y nulos históricos, autenticación completa, alta y baja, paridad de récords, paginación densa con empates y cancelación en el proveedor. Medir RU con datos sintéticos antes de tomar decisiones de capacidad. Las comprobaciones locales ya ejecutadas no usaron credenciales reales.

## Interfaz de Evolución · Fase 5

El enlace **Ver evolución** en Resumen abre [Evolución](../frontend/src/pages/EvolutionPage.tsx) en `/progress/evolution`. La navegación de Progreso conserva Fuerza en `/progress?exercise=…`. Cada ruta monta su propia vista. Resumen no descarga estadísticas de Evolución. El detalle de actividad distingue un peso sin registrar de cero.

1. Elegir 12 semanas, 24 semanas o fechas personalizadas. Activar **Detalle de fuerza** solo si hacen falta ejercicios, series y récords del período. Pulsar **Aplicar** para confirmar. Las fechas aplicadas y el detalle opcional quedan en la URL. Conservar la referencia del período visible si se edita el borrador.
2. Abrir los destacados para leer método, muestra, dispersión y limitaciones. En los cambios de ritmo, un valor negativo en s/km indica menos segundos por kilómetro. Revisar los pares de actividades enlazadas. **En observación** conserva los valores descriptivos sin concluir antes de tiempo.
3. Cambiar de métrica y elegir semanas por toque, teclado o flechas. Las barras representan la magnitud de la métrica y el texto indica el valor de la semana seleccionada. En ritmo una barra mayor significa más segundos por kilómetro. La carga de siete días puede incluir días anteriores al filtro corto.
4. Explorar hitos de carrera, pausas globales o de carrera, fuerza, cobertura y los análisis restantes. Los detalles se muestran a partir del mismo informe, sin recargar al cambiar de tema ni al expandir. Al pedir otro intervalo se cancela la solicitud anterior. El historial de Fuerza y los detalles individuales se consultan por separado al navegar.

### Pruebas del frontend

Tras compilar `frontend` y `tests/AnalyticsChecks` en Release, ejecutar desde la raíz con Node 24, SDK .NET 10, Playwright y Edge locales:

```powershell
node --test tests/evolution.test.mjs
node tests/evolution-ui.mjs
```

Si las herramientas no están en las rutas predeterminadas, configurar `DOTNET_HOST_PATH` con el ejecutable dotnet y `PLAYWRIGHT_MODULE` con el archivo index.mjs de Playwright en la terminal de pruebas. El [recorrido](../tests/evolution-ui.mjs) invoca `AnalyticsChecks.dll --ui-fixtures` para generar en memoria [informes sintéticos](../tests/AnalyticsChecks/UiFixtures.cs) con el motor real. Fuerza histórica, actividad, sesión y respuestas de red se simulan localmente. La fecha de prueba se fija en Santiago. La galería de capturas queda en `artifacts/evolution-5/index.html` fuera de Git.

La verificación del navegador no cubre persistencia real ni teclado y desplazamiento de un teléfono físico. Mantener los pendientes de integración con proveedores reales y sus autorizaciones independientes.
