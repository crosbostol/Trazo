# Evolución de Trazo · Plan aprobado

Este documento conserva el alcance y las decisiones aprobadas sobre la base local `bdac815`. Consultar el [seguimiento por fases](evolution-progress.md) para saber qué está implementado, qué falta y qué ejecución está autorizada. Los nombres de módulos, ejemplos y umbrales iniciales orientan la implementación. Las métricas descritas aquí no son resultados personales.

## 1. Resultado buscado

Trazo debe ayudar a comprender la evolución propia y mantener una rutina sostenible. Priorizar la relación entre aumentos de carga, consistencia, períodos sin registro y rendimiento al retomar. Seguir la progresión de resistencia desde 10 y 15 km hasta 21,0975 y 42,195 km sin exigir un tiempo competitivo. Mantener útil el seguimiento de fuerza, calistenia, caminatas y otros deportes.

Las cuatro funcionalidades forman una versión conjunta. La entrada habitual es un JSON generado desde capturas de Garmin Connect y sensaciones, pegado desde el teléfono. La guía pública ayuda a generarlo, los errores facilitan corregirlo, los temas personalizan la interfaz y Evolución explica lo observado. Priorizar móvil, accesibilidad, privacidad y costo incremental mínimo. Quedan fuera comparaciones sociales, gamificación, diagnósticos y servicios externos de pago.

## 2. Arquitectura de referencia

- [Frontend](../frontend/src/App.tsx) con React 19, TypeScript, Vite, React Router, Recharts, Lucide, DM Sans y Manrope. Conservar Ritmo, los cinco destinos móviles y las rutas de detalle.
- [ASP.NET Core 10](../backend/Program.cs) con Minimal APIs, contraseña personal, cookies, CSRF y rate limit. Mantener autorización, claves de sesión, validación y protección de las API. Solo la nueva guía será pública.
- [SQL Server local](../backend/Endpoints/ApiEndpoints.cs) con EF Core y [Cosmos DB](../backend/Endpoints/CosmosApiEndpoints.cs) como proveedor de producción documentado. Compartir cálculos y reglas de dominio. Preservar ambos proveedores, JSON válidos, registros antiguos, precisión, funcionalidad y contratos de lectura.
- Conservar un backend, una aplicación y el despliegue actual de contenedor. Sin migraciones obligatorias, modificaciones del historial, nuevas dependencias injustificadas, telemetría externa, IA de pago, procesos permanentes ni infraestructura adicional.

## 3. Inventario y límites de los datos

Fuentes de verdad para el contrato de creación y validación: [DTO](../backend/DTOs/CreateRequests.cs), [actividad](../backend/Models/Activity.cs), [caminata](../backend/Models/WalkingDetails.cs) y [reglas](../backend/Services/RequestValidation.cs). La existencia de un campo no garantiza cobertura histórica. No se consultaron registros personales.

| Datos | Disponibilidad |
|---|---|
| Comunes | Fecha sin hora, tipo, duración total en segundos, notas, ánimo y energía de 1 a 5, RPE de 1 a 10, notas subjetivas, payload opcional. ID y marcas de auditoría de servidor. |
| Running | 26 escalares opcionales. Distancia en km, segundos totales, en movimiento, corriendo y caminando, ritmo medio, en movimiento y mejor en s/km, FC media, máxima y recuperación, potencia media y máxima, cadencia media y máxima, zancada, ascenso, descenso, altitudes mínima y máxima, efectos aeróbico y anaeróbico, carga, calorías activas y totales y pérdida estimada de líquido. |
| Vueltas | Número, distancia, duración y ritmo medio. Pueden ser parciales. No contienen muestras de FC ni segmentos correr/caminar. |
| Walking | 22 escalares. Comparte las métricas de carrera salvo potencia, zancada y tiempos separados de carrera y caminata. Añade pasos. Sin vueltas. Admitir lecturas históricas sin detalles. |
| Strength | Ejercicios con nombre y orden. Sets con número, repeticiones, peso opcional, duración opcional y lado. |
| Cycling, Hiking, Other | Datos comunes. Solo Other admite subtipo opcional. Evitar inventar métricas específicas. |
| Cuerpo | Fecha, kg, porcentaje de grasa opcional y notas en un registro independiente. Evitar asignar una medición distante a una sesión. |

`createdAt` indica cuándo se registró una actividad. No permite ordenar entrenamientos del mismo día. Un día sin registro no acredita descanso. Los datos futuros quedan fuera de Evolución.

[CosmosActivityCodec](../backend/Persistence/CosmosActivityCodec.cs) conserva `rawPayload` arbitrario como texto exacto o fragmentos gzip verificados. SQL conserva el texto JSON. Preservar decimales largos, exponentes, claves duplicadas y discrepancias originales. No hay un esquema Garmin temporal garantizado. No analizar texto libre para deducir sueño, alimentación, sustancias o lesiones.

## 4. Evolución y navegación

Mantener Resumen en `/` con enlace sin precargar estadísticas. En Progreso, mostrar Evolución en `/progress/evolution` y Fuerza en `/progress` conservando `?exercise=...`. Montar solo la vista activa para evitar consultas de fuerza innecesarias. Mantener `/import` y enlaces a actividades.

La pantalla ofrecerá 12 semanas por defecto, 24 semanas y período personalizado. Mostrar primero pocas conclusiones útiles ordenadas por relevancia, cobertura, consistencia, magnitud y actualidad, eliminando redundancias. Priorizar carga e interrupciones, evolución aeróbica, fuerza, patrones y calidad de datos. Usar gráficos breves con interpretación y navegación a las sesiones. Evitar puntuaciones globales.

**Desde la primera actividad**, presentar descripciones útiles incluso por debajo de los mínimos. Mostrar para cada análisis observaciones válidas, mínimo requerido y faltantes `max(0, mínimo − válidas)`. Distinguir sesiones, pares, semanas, grupos y episodios. Por ejemplo, con dos pares válidos de seis faltan cuatro pares. Explicar si falta distribución temporal, una variable o comparabilidad aunque se alcance el conteo. Con historial vacío, ofrecer registrar o importar. Mostrar cobertura por campo con el denominador de sesiones pertinentes.

Cada conclusión desplegable incluirá resultado y unidad, ventanas, cambio, cantidad disponible y utilizada, dispersión, método, criterios de inclusión, descartes, limitaciones y enlaces a evidencia. Estados previstos: evolución favorable, cambio que revisar, sin cambio claro, patrón observado e información insuficiente.

## 5. Catálogo estadístico

| Pregunta | Método y límites |
|---|---|
| Volumen y constancia | Sumar minutos y km registrados por deporte, contar sesiones, días distintos, rachas, huecos y semanas con actividad sobre semanas observadas. Distribución por minutos y sesiones. Separar huecos globales y de running. |
| Carga percibida | Sumar `durationSeconds / 60 × rpe` en sesiones con RPE, junto a cobertura. No imputar ceros. Mantener aparte la carga compatible de Garmin. [Fundamento de session-RPE](https://pmc.ncbi.nlm.nih.gov/articles/PMC5673663/). |
| Cambios de carga | Últimos 7 días frente a mediana y dispersión de los cuatro bloques previos de 7 días. Mostrar diferencia absoluta y `100 × (actual − referencia) / referencia` solo con base positiva. Evitar límites universales de riesgo. |
| Carga e interrupciones | Examinar episodios independientes con seguimiento suficiente, carga, esfuerzo y rachas previas, y sesiones equivalentes al regreso. Permitir explorar un hueco concreto. No atribuir causas. |
| Ritmo y FC | Conservar ritmo del Resumen ponderado por km y FC media simple por carrera. Para Evolución, mediana de diferencias de pares sin reutilizar sesiones. Comparar ritmo con FC próxima (±5 ppm iniciales) y FC con ritmo próximo (±10 s/km iniciales). |
| Comparabilidad | Considerar distancia, ascenso por km, fracción corriendo, duración, RPE, condiciones, estación y sensores cuando estén disponibles. Diferenciar esfuerzos y tiradas largas cuando haya evidencia. Explicar controles ausentes. |
| Eficiencia aproximada | `60 000 / (ritmo en s/km × FC en ppm)` en metros por latido si ambas medias cubren el mismo intervalo y son positivas. Evitar conclusiones directas de VO₂ max o salud. |
| Carrera y resistencia | Tiempo corriendo acumulado, porcentaje del total y, si procede, porcentaje de tiempo clasificado. Explicitar pausas. Máximos de distancia, tendencia de sesiones largas, repeticiones y última fecha de cada objetivo. Distinguir sesiones con caminata. |
| Técnica | Medianas comparables de cadencia, zancada y potencia. La dirección favorable depende del contexto. Conservar FC de recuperación sin reinterpretarla mientras se desconozca el protocolo. |
| Fuerza | Mantener cuatro récords, frecuencia, peso a iguales repeticiones, repeticiones al mismo peso y lado, y segundos de isométricos. Volumen `Σ(kg × reps)` con peso conocido y reps positivas. Sin valores elegibles, devolver nulo. |
| Relaciones | Energía o ánimo con rendimiento, RPE con FC, duración con RPE, ascenso/km con ritmo, días sin registro con rendimiento, frecuencia con evolución y fuerza en días anteriores con carreras posteriores. Usar medianas por grupo o Spearman con rangos medios para empates. Variables constantes dan resultado indeterminado. |

Reutilizar [Progreso de fuerza](strength-progress.md). Extraer un calculador común de los servicios SQL y Cosmos. Mantener `Trim` y `OrdinalIgnoreCase`, acentos, desempates y sesión por actividad, incluso con varias entradas. Preservar los récords de peso, repeticiones, volumen de set y de sesión. Distinguir peso cero, desconocido y corporal confirmado. Corregir la etiqueta de peso nulo en el detalle. No duplicar pesos por lado ni estimar masa corporal levantada. Respetar el historial completo del Progreso existente.

## 6. Rigor, muestras y datos futuros

Centralizar en `AnalyticsOptions` los mínimos, tolerancias, ventanas y reglas configurables. Documentarlos y probar sensibilidad y límites. Los siguientes valores son criterios iniciales de producto, sin garantía de significación estadística.

| Análisis | Mínimo inicial |
|---|---|
| Valor individual o récord | 1 observación |
| Resumen descriptivo de período | 3 observaciones para el agregado, conservando datos individuales por debajo |
| Tendencia sencilla | 6 sesiones en al menos 3 semanas |
| Comparación de períodos | 6 observaciones por período |
| Comparación emparejada | 6 pares independientes |
| Correlación exploratoria | 20 observaciones válidas |
| Comparación de grupos | 8 observaciones por grupo |
| Patrón de interrupciones | 3 episodios independientes como mínimo descriptivo |

Comparar seis semanas recientes con seis anteriores por defecto. Usar `America/Santiago`, semanas lunes a domingo y cortes equivalentes para períodos incompletos. Permitir hasta 52 semanas inicialmente para análisis extenso. Reservar el historial completo para solicitudes explícitas con consultas específicas.

Usar medianas, cuartiles, rango intercuartílico, desviación absoluta mediana y pendiente de Theil-Sen sobre series semanales suficientemente pobladas. Señalar extremos fuera de los cuartiles ±1,5 rangos intercuartílicos sin alterar los originales. Contrastar sensibilidad al retirar observaciones, dirección de diferencias y dispersión temporal. Considerar dependencia entre sesiones, sesgos, condiciones ambientales y muestra efectiva. Predefinir relaciones exploratorias. La ausencia de cambio claro no prueba estancamiento. [Referencia sobre dispersión](https://www.itl.nist.gov/div898/handbook/eda/section3/boxplot.htm).

Requieren datos adicionales los tramos continuos y primera caminata, zonas y deriva cardíaca, descanso confirmado, cronología intradía, temperatura y recuperación con protocolo conocido. Priorizar en el futuro intención de entrenamiento, temperatura y segmentos correr/caminar. Evaluar después hora, descanso, recuperación percibida, molestias, sueño, FC en reposo, HRV, ayuno y otros datos sensibles solo voluntarios. Reutilizar mediciones corporales. No añadir estos campos automáticamente. Evitar diagnósticos, causalidad, puntuaciones de riesgo y garantías de completar distancias.

## 7. Motor, API y persistencia

En `backend/Analytics/` separar servicio, modelos, opciones, estadística pura, métricas, interpretación y priorización. Implementar `IAnalyticsSource` con fuentes SQL y Cosmos. Exponer `GET /api/analytics?from=AAAA-MM-DD&to=AAAA-MM-DD` protegido en `AnalyticsEndpoints.cs`. Validar período y devolver fecha de corte, períodos, series, cobertura y conclusiones con código de métrica, estado, unidad, valores, diferencias, método, muestras, mínimos, limitaciones y referencias de actividades. Mantener el cálculo en backend y textos deterministas.

Usar una proyección paginada de escalares para ambas ventanas y contexto por período aplicado. Filtrar `documentType=activity`, fechas parametrizadas y partición personal `/ownerId`. No cargar notas, payload, fragmentos, vueltas o sets completos. Obtener fuerza detallada en lote acotado solo al solicitarla. Evitar consultas por tarjeta, ejercicio o sesión. No descargar el listado general sin paginación. Aplicar al confirmar filtros, cancelar peticiones obsoletas y reutilizar la respuesta activa para explicaciones y gráficos.

El [store](../backend/Persistence/CosmosRecordStore.cs) materializa páginas de hasta 1.000 elementos y descarta RequestCharge. Acotar memoria, sumar cargos por página en mediciones controladas y evitar comparaciones cuadráticas sobre todo el historial. La [plantilla](../infrastructure/near-zero/cosmos-free.json) excluye texto del payload, datos de fragmentos, XML y ETag del índice e incluye compuesto descendente por fecha, creación e ID. Medir antes de cambiar índices. Proyectar reduce transferencia, sin garantizar una cifra de RU.

Calcular bajo demanda para reflejar altas y bajas y admitir futuras ediciones. Hoy no existe edición. Evaluar caché temporal o agregados persistentes solo si mediciones justifican invalidación, escrituras y mantenimiento. Sin caché distribuida ni tareas periódicas.

## 8. Personalización visual

Conservar identidad oscura, fuentes y semántica de éxito, advertencia, error e información. Centralizar tokens para superficies, fondo, controles, foco, bordes, texto, estados, gráficos, tooltips y luz en `frontend/src/themes/`. Integrar `ThemeProvider` y `ThemeSelector` con App, componentes Recharts, index.css, App.css, rhythm.css y fondos SVG. Evitar filtros globales.

| Tema | Fondo y acento iniciales | Movimiento |
|---|---|---|
| Verde · Ritmo | #0C1111 y #C4D9AC | Curvas de pista y respiración original predeterminada |
| Azul · Marea | #09121D y #91C9FC | Ondas horizontales lentas |
| Morado · Órbita | #130F20 y #C8A6FF | Espirales, arcos y profundidad |
| Rojo · Pulso | #1B0E11 y #FFA0A0 | Pulsos suaves sin destellos rápidos |
| Naranjo · Impulso | #1B120D y #FFB179 | Flujos diagonales ascendentes |
| Amarillo · Alba | #19170D y #EAD77D | Halos y expansiones cálidas |

Selector en cabecera con panel inferior móvil, previsualizar, cancelar, aplicar y pausar. Persistir solo la preferencia en localStorage por navegador antes del primer render, con recuperación verde. Transiciones suaves, un fondo activo, CSS transform y opacidad, pausa en pestañas ocultas y movimiento reducido también en gráficos. Sin peticiones periódicas. Comprobar contraste AA de texto normal 4,5 a 1 y grande 3 a 1, iconos, teclado y consumo móvil. [WCAG 2.2](https://www.w3.org/TR/WCAG22/).

### Ampliación aprobada de personalización · 3A–3C

**3A · Paletas y fondos independientes.** Conservar los seis temas como accesos de un toque. En Personalizar, combinar cualquier paleta con cualquiera de los seis fondos. Las miniaturas de fondo heredan la paleta activa. Mantener previsualización compacta, cancelar, aplicar y pausa. Leer la preferencia anterior como su combinación original, conservar la pausa y guardar la selección versionada en `trazo.appearance.v2` al aplicar. Probar las 36 combinaciones en móvil y escritorio.

**3B · Catálogo extensible y composición.** Cada generador declara identificador estable, nombre, descripción, función, controles con valores iniciales y rangos, restricciones, normalización, compatibilidad con animación y composición y ejemplos recomendados. El editor deriva los controles de esos metadatos. Mínimo de ondas sinusoidales, espiral de Arquímedes, Lissajous y rosas polares. Evaluar también espiral logarítmica, cardioides, lemniscatas, epicicloides, hipocicloides, hipotrocoides, epitrocoides, mariposa de Fay y superfórmula de Gielis. Ampliar según diversidad, estabilidad, facilidad de ajuste y rendimiento. Documentar exclusiones.

- Permitir dos funciones. Superponer hasta dos capas con geometría, escala, rotación, opacidad y movimiento independientes en una misma paleta. Incluir además composición matemática con intensidad ajustable. Evaluar primero modulación sinusoidal del radio o desplazamiento, aplicable a diferentes curvas con un coste acotado. Comparar con mezcla ponderada de puntos, que exige compatibilizar dominio, orientación, correspondencia, periodicidad y cierre. Restringir los pares a resultados coherentes. Sin composición recursiva.
- Contrato reproducible para diseños simples y compuestos con `schemaVersion` y `generatorVersion` independientes, parámetros finales, transformaciones y movimiento. Mantener la paleta fuera del diseño. Validar familias, propiedades, valores finitos, dominios, singularidades y coste total antes de generar. Rechazar código, expresiones, HTML y SVG externos. Usar exclusivamente generadores internos.
- Partir de 24 líneas, 256 puntos por curva y 4096 puntos totales compartidos, con un límite de evaluaciones que contemple ambas funciones. Calibrar en móvil, incluida la opacidad acumulada y la legibilidad. Referencias iniciales de 30 % de opacidad y ciclos de al menos 6 s. Generar SVG al cambiar parámetros, animar con CSS y liberar recursos al cambiar de diseño. Mantener una sola previsualización activa, miniaturas estáticas, pausa y movimiento reducido.

**3C · Crea tu Trazo.** Cargar el editor bajo demanda. Modo simple con familia, controles principales, presets, Sorpréndeme y vista previa. Modo avanzado con controles por capa, tipo de composición, influencia, movimiento y apariencia. Poder ocultar controles a pantalla completa y ver el resultado en el diario. Permitir bloquear parámetros individuales, familia, paleta, velocidad o geometría principal, aleatorizar solo los controles libres y deshacer la última generación.

Biblioteca local en `trazo.designs.v1` con nombre, guardar, editar, duplicar, eliminar, aplicar, restaurar presets e importar y exportar JSON validado. Conservar parámetros reproducibles, sin imágenes ni listas de coordenadas. Límites iniciales de 50 diseños, nombres de 60 caracteres y JSON de 32 KiB por diseño. Escribir en localStorage al confirmar. Toda la ampliación se ejecuta en frontend, sin sincronización, peticiones periódicas, procesamiento gráfico en servidor, RU, infraestructura ni servicios externos adicionales.

## 9. Guía pública para IA

Servir `frontend/public/ai-import.txt` como texto UTF-8 estático con estructura Markdown en `/ai-import.txt`. Vite y [Dockerfile](../Dockerfile) lo llevarán a wwwroot. Probar acceso anónimo directo sin JS, cookies, fallback SPA ni lecturas de datos. Mantener el resto protegido. En Importar añadir Guía para IA con abrir, copiar enlace absoluto del origen y copiar instrucciones mediante `clipboard.ts`.

El prompt pedirá leer la URL como contrato, conservar originales, preguntar por datos obligatorios ausentes y entregar JSON completo sin inventar métricas ni identificadores. Documentar raíz única, seis tipos, propiedades, obligatoriedad, nulos, tipos, enums, unidades, formatos, redondeo, validaciones cruzadas, ejercicios, pesos, sets, vueltas, errores comunes, discrepancias en rawPayload y diferencias lectura/creación. Omitir IDs incluidos los de vueltas, auditoría y rawPayloadJson. Evitar información personal, infraestructura y secretos.

Running y Walking requieren su objeto aunque sea vacío. Strength necesita ejercicios con sets. Admitir reps cero con duración positiva, lado Left, Right, Both o nulo. Vueltas opcionales parciales, número único positivo y distancia o duración positiva. Tolerancias superiores de suma de tiempos `floor((n+1)/2)` segundos y distancias `0,005 × (n+1)` km, contando para distancia las vueltas con km. Verificar catálogo de propiedades y enums y extraer seis ejemplos ficticios completos para validación local, POST aislado y lectura.

## 10. Importación y errores

Mantener validación y vista previa locales, sensaciones editables, confirmación explícita, texto exacto, protección de doble envío y POST existente. Compartir el tratamiento entre proveedores. Corregir fallos previos al validador, sobrescritura de errores por clave y aplanamiento del cliente. Ampliar HTTP 400 Problem Details conservando `errors` y añadiendo `issues[]` con `path`, `code`, `message` y, cuando proceda, `expected`, `received` seguro, `line`, `column` y `relatedPaths`.

Ejemplo conceptual: `running.laps[2].durationSeconds`, código `integer_required`, mensaje «Se esperaba un número entero de segundos». Acumular errores independientes de tipos, campos ausentes, enums y dominio en documentos analizables. En sintaxis irrecuperable señalar el primer fallo localizable. No relajar reglas ni convertir valores silenciosamente. Usar rutas canónicas con índices y relaciones entre campos. Convertir posiciones UTF-8 a selección UTF-16 con pruebas de Unicode y CRLF.

En móvil listar errores, ir al campo o línea cuando sea fiable y ofrecer «Copiar errores para ChatGPT» solo con rutas y mensajes controlados. Sin valores privados, payload, notas, IDs ni excepciones. Mantener borrador en memoria durante reautenticación, limpiar al guardar o cerrar sesión. Diferenciar 401/403, CSRF 400, tamaño 413, límite 429, mantenimiento 503, persistencia, 5xx y red incierta. Evitar reenvío automático de guardados inciertos. Proyectar explícitamente el JSON de exportación sin IDs anidados ni alteración del payload.

Puntos de cambio previstos: Program, DTO, RequestValidation, ambos archivos de endpoints, api.ts, importActivity.ts, exportActivity.ts, Auth.tsx, ImportPage y types.ts. Para Evolución añadir `frontend/src/analytics/` y EvolutionPage, enlazar desde DashboardPage y ProgressPage y preservar ActivityDetailPage y gráficos compartidos.

## 11. Evaluación económica

El crédito mensual aproximado de 50 USD es el techo de diseño. Objetivo de costo fijo incremental cero. No cambiar capacidad, escala, facturación ni límites, ni crear servicios o recursos. La [última evidencia del 12-11-2026](near-zero-deployment.md) registra ACA Consumption 0,25 vCPU y 0,5 GiB con escala 1–1 elegida para evitar arranque frío, GHCR, SQL conservado y Cosmos Free Tier en una región a 400 RU/s manuales con límite de cuenta 1.000 RU/s. Conservar la escala efectiva y compatibilidad con cero. No asumir que sigue vigente.

Estimación histórica del 08-11-2026 para 730 h de reposo de ACA: 4,29 USD con cuotas disponibles o 5,91 USD sin ellas. Excluye el impacto del tiempo activo y otros cargos. [Experimento histórico](cosmos-feasibility-20261108.md) con 1.200 actividades sintéticas en Serverless: dashboard acotado 11,80 RU y cinco años 172,26 RU, fuerza 61,49 RU, 50 resúmenes 12,20 RU y alta de unos 20 KB 17,475 RU. No extrapolar como tarifa ni medición de Evolución.

| Actividades | Payload lógico a 20 KB por actividad | Filas en 12 semanas a 5 sesiones semanales | Filas en 24 semanas |
|---|---|---|---|
| 100 | 2 MB | 60 | Hasta 100 |
| 1.000 | 20 MB | 60 | 120 |
| 10.000 | 200 MB | 60 | 120 |

Supuestos ilustrativos con cobertura suficiente, sin contar índices, compresión, metadatos o fragmentos. Vigilar el límite lógico de partición y almacenamiento total. Referencias: [Free Tier](https://learn.microsoft.com/azure/cosmos-db/free-tier), [límites](https://learn.microsoft.com/azure/cosmos-db/concepts-limits) y [facturación ACA](https://learn.microsoft.com/azure/container-apps/billing).

Temas y validación local sin RU. Guía sin consultas de datos propias, con tráfico HTTP y posible arranque del contenedor. Validación del servidor con CPU y memoria temporales según tamaño. Sin escrituras estadísticas. Evolución añade lecturas según período y CPU y memoria según observaciones. Medir consultas, suma mensual de RequestCharge por página efectiva, 429, bytes, latencia y memoria. Sin estimación exacta del endpoint hasta medir. Para estimar gasto vigente faltan factura, cuotas compartidas, escala y tiempos reales, throughput, tamaño de datos e índices, transferencia y otros recursos. Toda comprobación cloud requiere autorización aparte.

## 12. Calidad, aceptación y entrega

El [seguimiento](evolution-progress.md) especifica orden, pruebas y criterios de salida por fase. Usar datos sintéticos y entornos locales desechables. Mantener [pruebas SQL](../tests/api-smoke.mjs), [codecs](../tests/CosmosChecks/Program.cs), ReviewChecks y Playwright. El [smoke Cosmos](../tests/cosmos-api-smoke.mjs) exige Azure y queda fuera de las pruebas locales. Usar dobles paginados y evaluar un adaptador de emulador exclusivo de pruebas sin debilitar la protección real. No afirmar equivalencia de RU sin medir.

Commits separados, verificables, en inglés imperativo y con sus pruebas. Revisar diffs y evitar secretos, datos personales, temporales o cambios ajenos. No hacer push. Revisar nuevamente los workflows antes de cualquier futura publicación autorizada. [container.yml](../.github/workflows/container.yml) en la base revisada verifica y publica imagen GHCR por SHA ante determinados cambios en main o ejecución manual. El cambio de imagen en producción es independiente.

Un único despliegue conjunto tras completar las funcionalidades, pruebas, integración, revisión visual, funcional y económica, y recibir autorización explícita independiente. Verificar digest, revisión de origen y digest anterior para rollback conservando Cosmos. No volver a SQL histórico sin reconciliar las escrituras posteriores. No ejecutar scripts Azure durante el trabajo local.
