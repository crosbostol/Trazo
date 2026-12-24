# Evolución de Trazo · Seguimiento por fases

Leer primero el [plan aprobado](evolution-plan.md). Base de revisión `bdac815`, rama local `codex/trazo-evolution`. Esta hoja es el punto de reanudación entre sesiones.

**Última fase completada:** 7. [Despliegue conjunto verificado el 23-12-2026](near-zero-deployment.md). La [revisión económica](release-readiness.md) refleja el estado previo a las autorizaciones independientes.

| Fase | Trabajo | Razonamiento recomendado | Estado | Depende de |
|---|---|---|---|---|
| 0 | Preparación y documentación del plan | Medio | Completada | Plan aprobado |
| 1 | Errores detallados de importación | Alto | Completada | 0 |
| 2 | Documentación pública para IA | Medio | Completada | 1 |
| 3 | Paletas de colores y fondos animados | Alto | Completada | 2 en la secuencia acordada |
| 3A | Independencia entre paletas y fondos | Alto | Completada | 3 |
| 3B | Motor matemático extensible y composición | Alto | Completada | 3A |
| 3C | Editor visual y biblioteca de diseños | Alto | Completada | 3B |
| 4 | Motor estadístico de inteligencia deportiva | Muy alto | Completada | 3C en la secuencia acordada |
| 5 | Frontend de Evolución | Alto | Completada | 3 y 4 |
| 6 | Integración, regresiones y optimización | Alto | Completada en local, pendientes con proveedores | 1 a 5 |
| 7 | Revisión económica y despliegue | Alto | Completada. Producción verificada | 6 y permisos independientes |

La numeración de esta tabla sustituye la del desglose inicial. La fase 1 reúne backend y móvil para comprobar el flujo completo. La 3 reúne tokens y animaciones. La 4 incluye persistencia y API para que la 5 reciba un contrato probado. Se conserva el orden técnico original. La revisión económica es transversal y se consolida en la fase 7.

## Deuda técnica futura, fuera de esta actualización

Esta sección conserva el alcance original. El [registro de deuda técnica](technical-debt.md) centraliza el estado vigente.

Registrada por solicitud del propietario durante la fase 4. Sin investigación ni implementación en estas fases.

1. Evaluar la retirada definitiva del proveedor SQL Server y el uso exclusivo de Cosmos DB, incluidos desarrollo local y CI/CD.
2. Evaluar alternativas para ejecutar pruebas de integración representativas de Cosmos DB en local.
3. Revisar la estrategia de respaldo y recuperación de Cosmos DB.
4. Evaluar si se necesitan los recursos históricos de Azure SQL, sus costos efectivos y las condiciones para retirarlos de forma segura.

Pendiente añadido tras la auditoría económica de diciembre de 2026, fuera del alcance de esta actualización. Investigar el incremento de CPU de Container Apps en `trazo-mvp` entre el 9 y el 14 de diciembre de 2026. Sin iniciar.

## Protocolo de trabajo

1. Confirmar la fase autorizada, revisar `git status --short --branch`, el historial y el último registro. Respetar el trabajo preexistente, incluido `.vite/` sin seguimiento al comenzar la fase 0. No repetir la planificación general.
2. Ejecutar solo esa fase. Actualizar esta hoja al alcanzar hitos o antes de una interrupción con trabajo realizado, pruebas y resultados, pendientes, riesgos de costo y próximo paso. Identificar pruebas omitidas y motivo.
3. Usar solo entornos locales desechables y datos sintéticos. Sin push, operaciones sobre Azure o producción, publicación de imágenes, despliegues intermedios ni cambios de capacidad o facturación. Evitar secretos, datos personales y artefactos temporales.
4. Hacer commits locales separados por funcionalidad con pruebas y títulos imperativos en inglés. Verificar el diff preparado y el estado posterior. Registrar hashes de los commits previos y el título del de cierre si incluye esta hoja, recuperable con `git log --oneline -- docs/evolution-progress.md`.
5. Al cerrar, actualizar tabla, punto de reanudación y registro. Informar con el formato siguiente y detenerse. El usuario debe seleccionar el razonamiento y autorizar la siguiente fase por separado.

```text
FASE COMPLETADA:
COMMITS:
PRUEBAS:
PENDIENTES:
SIGUIENTE FASE:
RAZONAMIENTO RECOMENDADO:
INSTRUCCIÓN PARA CONTINUAR:
```

## Criterios de salida y pruebas previstas

### 0. Preparación y documentación del plan

- [x] Conservar el plan, decisiones, restricciones y referencias en Markdown.
- [x] Crear seguimiento e incorporarlo junto al plan en el [índice](README.md).
- [x] Verificar enlaces, formato, cobertura de fases, niveles y alcance del commit.

### 1. Errores detallados de importación

- [x] Ampliar Problem Details de ambos proveedores con rutas precisas, códigos y errores múltiples. Mantener el contrato y validación actuales.
- [x] Conservar JSON y vista previa local hasta confirmar. Añadir navegación a errores y copia saneada para ChatGPT. Cubrir sesión vencida, CSRF, fallos de red, tamaño, mantenimiento y doble envío.
- [x] Corregir IDs anidados exportados. Probar ida y vuelta con vueltas, sets, números extremos, claves duplicadas, Unicode y CRLF.
- [x] Ampliar [import-checks](../tests/import-checks.mjs) y automatizar el [flujo móvil](../tests/import-ui.md). Comprobar errores independientes y que el resumen no filtre valores privados.

### 2. Documentación pública para IA

- [x] Servir `/ai-import.txt` en el build y añadir abrir, copiar URL y copiar prompt en Importar.
- [x] Validar seis ejemplos ficticios contra frontend, POST y lectura de respuesta local. Comprobar campos y enums, HTTP anónimo, MIME, ausencia de datos privados y API protegida. Probar portapapeles denegado.

### 3. Paletas de colores y fondos animados

- [x] Implementar tokens, seis paletas y fondos, verde inicial, previsualización, cancelación y persistencia por navegador.
- [x] Probar teclado, contraste, recarga, preferencia inválida, movimiento reducido y pausa al ocultar pestaña. Revisar gráficos, semántica, batería y ausencia de tráfico periódico. Guardar evidencia visual local.

### 3A. Independencia entre paletas y fondos

- [x] Mantener los seis presets, separar preferencias, migrar la selección anterior y comprobar recuperación.
- [x] Probar las 36 combinaciones, miniaturas, pausa, vista previa, cancelar, aplicar y recargar en móvil y escritorio. Revisar contraste, gráficos y solicitudes.

### 3B. Motor matemático extensible y composición

- [x] Implementar el catálogo definido en la sección 8 del plan y justificar exclusiones. Validar contrato versionado y reproducción.
- [x] Probar dos capas y al menos una composición matemática real con control de influencia, compatibilidad, finitud, continuidad y presupuesto compartido. Medir rendimiento móvil.
- [x] Empezar con razonamiento Alto. Si un punto concreto requiere Muy alto, avisar antes de abordarlo para permitir la selección manual.

### 3C. Editor visual y biblioteca de diseños

- [x] Generar controles desde el catálogo en modos simple y avanzado. Probar capas, composición, bloqueos, aleatorización, deshacer y previsualización completa.
- [x] Verificar biblioteca local, restauración, validación y reproducción de JSON simple y compuesto, carga bajo demanda y limpieza de recursos.

### 4. Motor estadístico de inteligencia deportiva

- [x] Compartir fuerza y crear métricas de carrera, carga, consistencia, interrupciones y relaciones. Centralizar umbrales configurables y documentar justificación.
- [x] Devolver descripción útil, cobertura, válidas, mínimo y faltantes incluso con muestras insuficientes. Probar extremos justo por debajo, en y por encima del mínimo.
- [x] Implementar endpoint autenticado y proyecciones SQL y Cosmos acotadas. Probar paginación, cancelación, paridad, ausencia de payload y N+1, alta y borrado.
- [x] Probar nulos, ceros, atípicos, empates, correlación indefinida, series incompletas, fechas futuras, Santiago, año nuevo, históricos y sesiones no comparables. Medir localmente con 100, 1.000 y 10.000 actividades.

### 5. Frontend de Evolución

- [x] Integrar Evolución y Fuerza dentro de Progreso y acceso desde Resumen sin precarga. Mantener enlaces existentes.
- [x] Mostrar conclusiones, explicación, cobertura, evidencia y sesiones. Verificar utilidad desde la primera actividad y mostrar cuántas observaciones válidas hay, cuántas se requieren y cuántas faltan.
- [x] Probar historial vacío y parcial, filtros, cancelación, navegación, seis temas y vistas móvil y escritorio. Verificar que expandir resultados no repita consultas.

### 6. Integración, regresiones y optimización

- [x] Ejecutar build y lint, pruebas de backend, códecs, autenticación, importación, dashboard, caminatas, fuerza, cuerpo, Evolución y flujo completo con Playwright. Documentar límites de los dobles de Cosmos.
- [x] Ejecutar api-smoke y ReviewChecks con SQL Server desechable. Completado posteriormente en CI durante la fase 7.
- [ ] Ejecutar dashboard-ui sobre SQL desechable. Ver [DT-09](technical-debt.md).
- [x] Revisar visualmente 320, 390, 430, 768, 1440 y 1920 px. Conservar rutas de evidencia local sin incluir temporales en Git. Distinguir emulación de dispositivos físicos.
- [x] Verificar asignaciones, transferencia y latencia locales con historiales sintéticos. Actualizar guías y entregar informe integrado de cambios, pruebas, evidencia, commits y deuda.

### 7. Revisión económica y despliegue

- [x] Comparar escenarios y mediciones con el plan. Separar costos históricos, supuestos y datos faltantes. Revisar workflows, versión conjunta, digest previsto y estrategia de rollback.
- [x] Presentar revisión y detenerse antes de publicar u operar externamente. La autorización de la fase no permite push, Azure ni producción.
- [x] Bajo autorización explícita independiente, realizar el único despliegue conjunto, verificar y registrar resultados.

## Registro de avance

### Fase 0 · Documentación

- Completado: rama local, plan aprobado, seguimiento, vínculos del índice y criterios verificables por fase. Sin cambios de aplicación o infraestructura.
- Validación documental superada en los tres Markdown preparados. Se comprobaron 50 enlaces locales, UTF-8, bloques de código, ocho fases con sus niveles, referencias cruzadas y `git diff --cached --check`. Sin pruebas de aplicación por tratarse de documentación.
- Commit de cierre: `Document approved Trazo evolution plan and phase tracking`.
- Pendiente: toda la implementación. La cobertura de actividades reales, el estado vigente de Azure y el costo efectivo siguen sin verificarse. No consultar producción.
- La autorización de la fase 1 se recibió después de este cierre.

### Fase 1 · Importación

- Hito de backend. Lector compartido por los dos POST, diagnósticos por campo y validación cruzada. Build de backend y pruebas HTTP locales de `tests/ImportChecks` superadas. El cliente, la exportación y la revisión visual se completaron en los hitos siguientes.
- Sin Docker ni SQL Server local disponibles. Las pruebas HTTP del lector usan Kestrel en loopback, sin bases de datos ni accesos externos.
- `f0482ea` incorpora el lector y las reglas compartidas. `a330151` elimina identificadores internos al exportar vueltas y detalles. `09cc98d` integra la lista de errores, selección del campo, copia saneada, recuperación del borrador y pruebas móviles. Commit de cierre: `Record phase one import checks and handoff`.
- Verificación local superada. Build backend, HTTP de [ImportChecks](../tests/ImportChecks/Program.cs), cinco grupos de CosmosChecks sin servicios, ocho pruebas Node de importación/exportación, build TypeScript/Vite, lint sin advertencias y [Playwright](../tests/import-ui.mjs) a 320, 390 y 1440 px. [Comandos y alcance](../tests/import-ui.md). El SDK y npm se ejecutaron desde las herramientas locales de `artifacts/tooling`.
- El ensayo de expiración detectó dos redirecciones concurrentes al iniciar sesión. Se unificó el retorno en AuthGate y se comprobó la recuperación del JSON sin reenvío y su limpieza al salir o guardar. También pasaron doble pulsación, denegación de portapapeles, CSRF, permisos, tamaño, limitación, red, almacenamiento y mantenimiento con API simulada.
- Capturas locales revisadas en `artifacts/import-phase1/errors-320.png`, `errors-390.png` y `errors-1440.png`, fuera de Git. Se ajustó el corte de rutas largas en móvil. Las pruebas emulan tamaños de navegador y no sustituyen un teléfono físico.
- Pendiente de integración en fase 6: ejecutar `node tests/api-smoke.mjs` con SQL Server desechable y comprobar persistencia real, autenticación y CSRF integrados. El lector agrupa errores por etapa y limita la respuesta a 50. La validación completa de dominio requiere corregir primero la deserialización.
- Costo: sin infraestructura ni lecturas adicionales de actividades para validar. El análisis del documento usa memoria temporal y el diagnóstico de tipos se amplía al fallar la deserialización. Medir con cargas grandes en fase 6. Sin push, Azure ni producción.
- La fase 2 fue autorizada tras el cierre de esta fase.

### Fase 2 · Guía pública para IA

- Hito de contrato. Guía estática con seis ejemplos sintéticos. Superadas las pruebas de campos, enums, validación local y POST del lector compartido en Kestrel. Verificados el archivo del build y las rutas protegidas en el backend local. La prueba de persistencia en SQL desechable queda para integración.
- `526ad7d` añade [la guía](../frontend/public/ai-import.txt), tipo de contenido y pruebas. `a61054e` integra el panel en Importar y las pruebas móviles. Cierre mediante `Check the AI guide in verification and record phase two results`.
- Superados ImportChecks y sus seis POST al lector real compartido en Kestrel, catálogo de campos y enums, 9 pruebas Node, build y lint del frontend y prueba HTTP anónima del backend con el build de Vite. GET de la guía devolvió 200, texto UTF-8 idéntico al original sin cookies ni redirección. Actividades, dashboard y OpenAPI devolvieron 401. [Reproducción](../tests/import-ui.md).
- Edge con Playwright y datos sintéticos a 320, 390 y 1440 px. Se probó la apertura en otra pestaña, la copia sin incluir el borrador, el rechazo del portapapeles con alternativa manual y las regresiones de importación. Capturas locales revisadas en `artifacts/import-phase2/guide-{320,390,1440}.png`. El test normaliza CRLF del portapapeles de Windows al comparar con el textarea.
- Se añadieron pruebas al trabajo verify, sin cambios de disparadores o publicación. Sin ejecución remota. La guía usa el contenido estático existente, sin consultas de actividad, procesos ni servicios nuevos. Sigue pendiente ejecutar `tests/api-smoke.mjs` con SQL Server desechable para crear, leer y borrar los seis ejemplos en fase 6. Docker no está disponible. No se probó en teléfono físico ni en producción.
- La fase 3 fue autorizada tras el cierre de esta fase. Sin push, despliegue ni operaciones en Azure.

### Fase 3 · Paletas de colores y fondos animados

- Primer hito. Tokens de seis paletas, selector con previsualización, persistencia local y control de movimiento en la interfaz y los gráficos. Build y lint del frontend superados. Tres pruebas Node de almacenamiento superadas. Commit `3ac54ac`.
- `60a060b` incorpora los fondos SVG, la vista compacta «Ver tema en el diario» y [las pruebas visuales](../tests/themes-ui.mjs). La revisión a 320 px motivó el modo compacto. Se corrigieron su posición en escritorio y una etiqueta accesible que coincidía con la vista previa de Importar.
- Superados build TypeScript/Vite, lint, 12 pruebas Node y las suites de temas e importación en Edge con Playwright a 320 × 568, 390 × 844 y 1440 × 960 para temas y los tres anchos para importación. Datos sintéticos e interceptación local. Se comprobaron teclado, Escape, cancelar, aplicar, recarga, almacenamiento bloqueado o inválido, gráficos, tooltip, movimiento reducido y visibilidad simulada. Se guardaron 27 capturas en `artifacts/themes/`, fuera de Git.
- Contrastes mínimos medidos en los pares de tokens probados, redondeados a dos decimales, de 5,06 a 1 para texto y 5,25 a 1 para elementos gráficos. Un fondo montado y hasta cinco animaciones CSS activas en las muestras del resumen. Cero solicitudes al recorrer los seis temas después de la carga. La personalización se procesa en el navegador, sin consultas propias a Cosmos DB ni servicios nuevos. La batería y el consumo de GPU en teléfono físico quedan por medir en integración.
- Para repetir con Node 24 y Playwright disponible según [las instrucciones de UI](../tests/import-ui.md), ejecutar desde la raíz `npm --prefix frontend run build`, `npm --prefix frontend run lint`, `node --test tests/themes.test.mjs tests/import-issues.test.mjs tests/import-export.test.mjs tests/ai-guide.test.mjs`, `node tests/themes-ui.mjs` y `node tests/import-ui.mjs`.
- Punto de recuperación local mediante el commit `Record phase three verification and save the original themes baseline`. La ampliación sobre paletas independientes, editor y biblioteca se aprobó después de este cierre. Sin push, despliegue ni operaciones en Azure.

### Fase 3A · Independencia entre paletas y fondos

- Ampliación aprobada sobre `1499214` y registrada en `0629874`. La composición exige en 3B un presupuesto global y compatibilidad entre dos geometrías. En 3C añade controles condicionales, bloqueos por geometría y persistencia de diseños compuestos. Se mantiene el alcance local y el despliegue conjunto sujeto a autorización independiente.
- `4de72d0` incorpora la lectura compatible con v1, validación de v2 y selección independiente de tokens y fondo. Build, lint y cuatro pruebas Node superados, incluidos los 36 pares con ambos valores de pausa. Las pruebas del selector corresponden al hito siguiente.
- `d59b7eb` añade el selector independiente y su prueba visual. El selector conserva los accesos originales en Temas y añade Personalizar con seis colores y miniaturas que heredan el color elegido. Al abrir una combinación mixta se muestra Personalizar. Al cambiar entre vistas se conserva el borrador. Aplicar escribe `trazo.appearance.v2` y mantiene la entrada anterior como respaldo. Si v2 es inválida se intenta recuperar v1 antes de volver a Ritmo.
- La primera pasada de las 36 combinaciones en tres anchos detectó visualmente que el nombre de la paleta heredaba el estilo de los círculos. Se acotó el selector CSS y se añadió una prueba de regresión. Build, lint, Prettier, 13 pruebas Node y regresiones de importación superadas.
- Verificación final en Edge con Playwright y datos sintéticos. Se ejecutaron los comandos de la fase 3 con las pruebas ampliadas. Las 36 combinaciones pasaron a 320, 390 y 1440 px (108 casos). Se comprobaron los SVG, la paleta en gráficos y miniaturas, el almacenamiento, teclado, cancelación, recarga, preferencia anterior, pausa, pestaña oculta simulada y movimiento reducido. Los pares de tokens comprobados mantienen mínimos de 5,06 a 1 en texto y 5,25 a 1 en elementos gráficos. Capturas y galería local en `artifacts/themes-3a/index.html`, fuera de Git.
- Un fondo activo y cero solicitudes adicionales durante los cambios en los tres tamaños. Sin servicios nuevos, procesamiento gráfico en servidor ni acceso a Cosmos DB. Batería y GPU en teléfono físico pendientes para integración. Sin push, despliegue ni operaciones en Azure.
- Cierre local mediante `Record phase 3A results and hand off to the generator phase`. La fase 3B se autorizó después de este cierre.

### Fase 3B · Motor matemático extensible y composición

- Inicio autorizado sobre `42e040d`. Alcance de esta fase según la sección 8 del plan. Se completó con razonamiento Alto.
- Catálogo de 12 familias con controles, recomendaciones y restricciones. Se aplaza la mariposa de Fay por el riesgo de perder detalle en su recorrido de múltiples vueltas a 256 puntos como máximo, especialmente al compartir presupuesto. Es un criterio de diseño pendiente de comparar visualmente. Build, lint y tres pruebas de catálogo superados, incluidos valores extremos, continuidad y cierre.
- `2d95d1a` incorpora el catálogo. `c49ef0d` incorpora el contrato y la geometría. Superadas siete pruebas Node, build y lint. Se validaron 144 pares ordenados, modulación con influencia, versiones, reproducción JSON, rechazo de entradas inválidas y límites antes de generar.
- `9eb3363` integra el SVG en ThemeBackdrop mediante carga bajo demanda. Un único fondo usa la paleta activa, una ruta por capa y copias SVG locales. El movimiento se aplica a los grupos mediante CSS. La opacidad conjunta se limita al 25 % y baja al 20 % en el ensayo de mayor densidad. Los cambios geométricos se aíslan del resumen y los gráficos mediante `DesignContext`.
- [Contrato](../frontend/src/themes/procedural/design.ts) con `schemaVersion` y `generatorVersion` en 1, sin paleta. Dos funciones como máximo. Se admiten dos capas independientes o una con modulación sinusoidal radial o vertical de influencia 0–1. Esta última preserva el dominio y cierre con frecuencias enteras. Se aplaza la mezcla ponderada de curvas arbitrarias porque requiere alinear orientación, fase y puntos y evitar emparejar extremos abiertos con cerrados.
- Límites conjuntos de 24 líneas, 4096 puntos y 6144 unidades de trabajo. Cada copia consume presupuesto, con peso 2 para Gielis y una unidad adicional por modulación. Se eligen entre 128 y 256 muestras por curva. Se rechaza el diseño si exige menos de 128. JSON limitado a 32 KiB. La superfórmula se restringe a coeficientes simétricos y exponentes positivos para evitar singularidades.
- Superados build, lint, Prettier, 20 pruebas Node, regresiones de [temas](../tests/themes-ui.mjs) en 108 casos y de importación a 320, 390 y 1440 px. Repetir los comandos de fase 3 añadiendo `tests/curve-catalog.test.mjs` y `tests/procedural.test.mjs` al comando Node y ejecutar `node tests/procedural-ui.mjs`. El [ensayo de navegador](../tests/procedural-ui.mjs) compila una entrada de prueba que suministra diseños a la aplicación real con API sintética. Galería local `artifacts/themes-3b/index.html` con 45 capturas de 12 familias, dos composiciones y una prueba de densidad en los tres anchos.
- Mediciones de Edge local en ventanas emuladas. Para 24 líneas y 4080 puntos, 50 cambios síncronos tras cinco de calentamiento con movimiento reducido. Mediana y p95 de actualización hasta leer las dimensiones del SVG de 0,5 y 1,0 ms a 320 px, 0,6 y 0,9 ms a 390 px y 0,4 y 0,9 ms a 1440 px. Contraste mínimo calculado de 4,67 a 1 entre texto secundario y la combinación de brillo máximo y trazos superpuestos en las seis paletas. Pendiente medir pintura, GPU y batería en teléfono físico.
- Pausa manual, visibilidad simulada, movimiento reducido, limpieza al cambiar y rechazo de datos inválidos verificados. Módulo JS bajo demanda de 3,72 kB gzip en este build. Cero solicitudes observadas al cambiar de diseño tras cargar el módulo. Sin cambios de backend, RU adicionales, push, Azure ni despliegue.
- Reanudación para 3C. Usar [generators](../frontend/src/themes/procedural/catalog.ts), `createLayer`, `inspectDesign` y `parseDesign`. Suministrar el diseño validado e inmutable por `DesignContext.Provider` y dejar el valor indefinido para los fondos originales. `ProceduralPattern` es estático por defecto. El selector y la biblioteca se conectaron en la fase 3C autorizada posteriormente. Cierre local mediante `Record phase 3B measurements and editor integration notes`.

### Fase 3C · Crea tu Trazo

- Autorizada sobre `0b43ea1`. Alcance de la sección 8 del plan.
- `acfe379` incorpora persistencia en `trazo.designs.v1` y referencia por identificador en apariencia. Se comprueba el contrato al leer, guardar e intercambiar. Siete pruebas de biblioteca y preferencias superadas, build correcto y aviso de dependencias del efecto corregido.
- `8235a51` añade composición y aleatorización de controles libres con bloqueos por parámetro, paleta, familia y geometría. Cuatro pruebas, incluidos 1080 ensayos reproducibles de las doce familias y los tres modos de composición.
- `7f7b036` conecta Apariencia → Crea tu Trazo. Modos simple y avanzado, dos capas o modulación, controles del catálogo, bloqueo individual o por geometría, Sorpréndeme y deshacer. Vista completa con controles ocultables mediante toque y vista en el diario. Se conserva la capa seleccionada al volver. La vista activa agrupa cambios por fotograma y suspende el fondo del diario mientras se ajusta la geometría.
- Biblioteca por navegador de hasta 50 diseños con nombres de 1 a 60 caracteres. Guardar, editar, duplicar, aplicar, eliminar con confirmación y restaurar preajustes. El borrado del diseño activo recupera el fondo de la paleta. Los archivos JSON de hasta 32 KiB se validan como diseño de 3B o como nombre y diseño. Importar abre un borrador pendiente de guardar. La exportación excluye identificación local, paleta y datos deportivos.
- Build TypeScript/Vite, lint y Prettier superados. Pasaron 27 pruebas Node. Repetir los comandos de 3B añadiendo `tests/design-library.test.mjs` y `tests/composer.test.mjs` al comando Node y ejecutar `node tests/studio-ui.mjs` tras el build. Superadas las suites de importación, temas (108 combinaciones por tamaño y paleta en total), motor procedural y [editor](../tests/studio-ui.mjs) en Edge con Playwright, datos sintéticos e interceptación local. Verificados usos a 320, 390 y 1440 px, orientación horizontal a 844 × 390, movimiento reducido, Escape, bloqueo de escritura y archivos incorrectos. Galería de 19 capturas en `artifacts/themes-3c/index.html` fuera de Git.
- Se corrigió una regresión de renderizado aislando las actualizaciones de geometría del resto del diario. Mediana de actualización síncrona de 0,5–0,8 ms y p95 de 0,8–1,3 ms al repetir el ensayo local de 4080 puntos de 3B. El editor se carga al abrirlo (módulo Studio de 6,86 kB gzip en este build). Cero solicitudes adicionales a la API en el recorrido medido. Sin cambios de backend, infraestructura o RU adicionales. Queda medir batería, GPU y teclado virtual en dispositivo físico en integración.
- Cierre mediante `Record phase 3C verification and hand off to sports analytics`. Trabajo local sin push, despliegue, Azure ni producción. Esperar autorización de fase 4 y selección manual de razonamiento Muy alto.

### Fase 4 · Motor estadístico de inteligencia deportiva

- Inicio local sobre `b2292da`. Revisados plan, servicios SQL y Cosmos y contratos de fuerza. Se conserva `.vite/` sin seguimiento.
- `d2ec1f1` comparte el cálculo de fuerza, `e4a3a55` incorpora ventanas, criterios de muestra y estadística pura. Pasan 45 comprobaciones en `tests/AnalyticsChecks` en Release.
- `26d1a7b` añade carga y continuidad, `5d75ea3` carrera y resistencia, `755551d` fuerza acotada, relaciones y priorización. Pasan 100 comprobaciones locales de cálculo.
- `8474677` incorpora proyecciones paginadas y `3e69c57` expone la API protegida. Tras la pausa se confirmó el alcance original de ambos proveedores. Pasan 137 comprobaciones, incluidas traducción de consultas SQL sin conexión, páginas sintéticas de Cosmos y Kestrel local.
- `da5313c` incorpora la medición reproducible. `ef872a3` documenta en la respuesta la distribución temporal, el sentido del resultado y la serie semanal. `c6eb641` añade motivos de exclusión y comparación de regresos. `478aa37` amplía los escenarios de integración compartidos sin generar nuevas actividades de prueba. Pasan 150 comprobaciones locales de analítica. También pasan CosmosChecks e ImportChecks. ReviewChecks compilado sin ejecución. Build Release sin errores ni advertencias. Sintaxis de los dos archivos de integración verificada con `node --check`.
- [Contrato, umbrales, comandos y mediciones](analytics.md). `GET /api/analytics` devuelve series, cobertura, evidencia y resultados explicados. Con una muestra escasa se conservan las observaciones y se informa del mínimo y los faltantes. Si se llega al conteo en una sola fecha, el control configurable de dos días distintos por grupo evita concluir sobre su evolución. Solo `includeStrength=true` solicita sets de fuerza en lote.
- Historial sintético de 100, 1.000 y 10.000 actividades a cinco por semana. En los tres casos se analizaron 60 sesiones y cinco de contexto en 12 semanas. Medianas locales de cálculo y serialización de 4,46, 3,99 y 4,10 ms respectivamente. Concentrando las 10.000 dentro del filtro se midieron 195,10 ms y 44.472.144 bytes asignados por ejecución. No son tiempos de red, memoria residente ni mediciones de RU.
- Para la fase 6 queda la integración de `tests/api-smoke.mjs` y `ReviewChecks` con SQL Server desechable. Las pruebas locales de proyecciones y HTTP no sustituyen al proveedor real. `tests/cosmos-api-smoke.mjs`, paginación y cargos reales de Cosmos requieren autorización independiente para Azure en entorno aislado. Sin instalaciones, recursos nuevos, cambios de infraestructura, push ni despliegue. Los cuatro temas de deuda futura se registraron al inicio de esta hoja sin investigación.
- Relevo para la fase 5. Mantener la selección del período y los detalles en la respuesta activa. Respetar `status`, `samples`, `timeCoverage` y `blocker`, incluso con una sesión. Revisar en esa interfaz la etiqueta de peso desconocido. No se tocó el frontend en la fase 4.
- Cierre mediante `Document phase 4 analytics, local evidence and integration follow-up`. Detenerse antes de la fase 5 y esperar autorización con razonamiento Alto.

### Fase 5 · Frontend de Evolución

- Inicio local sobre `202a830` tras separar la nota previa de auditoría. Revisados el plan, el contrato de fase 4, las rutas de Progreso y los tokens visuales. Se conserva `.vite/` sin seguimiento.
- `65e0a14` añade tipos, fechas y unidades con tres pruebas Node. `6c6eefa` integra las rutas, filtros, gráfico semanal, destacados y explicaciones. Build correcto, 150 comprobaciones del motor y primer recorrido en Edge con informes sintéticos de la API en seis anchos.
- `ee4df1a` incorpora análisis de pausas y regresos, carga por bloques, objetivos, tiempos, cobertura y detalle opcional de fuerza. `3945575` monta las explicaciones al abrirlas y verifica el cambio en vivo de paleta sobre un diseño guardado, la navegación por actividad y la distinción de peso cero y desconocido.
- [Interfaz, contrato y reproducción](analytics.md). Compilación TypeScript y Vite, Oxlint y Prettier correctos en los archivos de interfaz modificados. Pasaron 30 pruebas Node (`node --test tests/*.test.mjs`) y 150 comprobaciones de `AnalyticsChecks`. El módulo de Evolución se carga al abrir la vista (8,17 kB gzip de JS en este build). Se conserva el menú móvil de cinco destinos y la selección de Fuerza por nombre en la URL.
- `node tests/evolution-ui.mjs` pasó en Edge con Playwright a 320, 390, 430, 768, 1440 y 1920 px. Se probaron las seis paletas en el conjunto de anchos, combinaciones con fondo independiente y un diseño procedural guardado. Verificados historial vacío, primera sesión, muestra parcial, evidencia, límites de fecha, 12 y 24 semanas, filtro personalizado, error 422, reintento y cancelación con AbortSignal. Sin precarga desde Resumen. Una solicitud de analítica por selección aplicada, sin repetir al abrir detalles, cambiar métrica, explorar pausas ni modificar apariencia. Fuerza histórica solo al abrir esa ruta. Galería local con 25 capturas en `artifacts/evolution-5/index.html`. `node tests/themes-ui.mjs` pasó además 108 combinaciones en Resumen (36 por ancho a 320, 390 y 1440 px).
- Las respuestas de Evolución se generaron con el motor de la fase 4 sobre datos sintéticos, con interceptación de red local. Quedan para la fase 6 la integración real, la comprobación en dispositivos físicos y la evaluación de rendimiento integral. Siguen pendientes los proveedores y mediciones indicados en la fase 4. No se consultó producción para probar la interfaz. Sin push ni despliegue de Trazo.
- Cierre con `Record Evolution interface verification and hand off to integration`. La fase 6 requiere autorización y selección manual de razonamiento Alto.

### Fase 6 · Integración, regresiones y optimización

- Base `6d2a612`. Compilaciones locales de frontend y backend, 30 pruebas Node, ImportChecks, CosmosChecks, guía pública y 150 comprobaciones de analítica correctas. ReviewChecks compila. Sin Docker ni SQL Server para ejecutar las migraciones y pruebas desechables. Sin operaciones cloud.
- `be1d12b` conecta Playwright con la aplicación ASP.NET Core y EF Core en memoria mediante un proyecto exclusivo de pruebas. Autenticación, CSRF, límite de intentos, importación, actividades, caminata, fuerza, cuerpo, Resumen, Evolución y salida correctos. Solo se simula `/api/database-info` en el navegador. Revisadas las 11 capturas de `artifacts/integration-6/index.html`. Pasaron también import-ui, themes-ui, procedural-ui, studio-ui y evolution-ui.
- `8db3047` reutiliza el orden de las pendientes en el análisis de sensibilidad. 169 comprobaciones correctas. Los seis informes sintéticos del navegador conservaron el mismo contenido binario. La tendencia anual aislada bajó de 1.450.328 a 32.112 bytes asignados en esta máquina.
- `a26e4ce` compara 100, 1.000 y 10.000 actividades con la misma ventana de 60 carreras. Las 36 respuestas locales fueron idénticas, de 81.311 bytes. Medianas HTTP con EF en memoria de 5,51 / 8,45 / 31,24 ms. El [informe](integration.md) incluye también el caso concentrado, la evidencia visual, los comandos, la observación de formato preexistente y los límites de los dobles.
- Cierre local con `Document integration results and outstanding provider checks`. Build, Oxlint, 30 pruebas Node y 169 comprobaciones de analítica correctas. Playwright en Edge a 320, 390, 430, 768, 1440 y 1920 px. Pendientes SQL desechable, dispositivos físicos y validación de Cosmos y RU con autorización independiente. Sin push, despliegue ni acciones en Azure. Se conserva `.vite/` sin seguimiento. Fase 7 sin iniciar.

### Fase 7 · Revisión económica y preparación, 23-12-2026

- [Informe local](release-readiness.md) sobre `b93bd92`. Se revisaron el cambio conjunto desde `bdac815`, las mediciones de fase 6, la política de índices documentada, el flujo de publicación, el Dockerfile y el procedimiento de retorno. Sin necesidad prevista de recursos adicionales. El gasto vigente, las RU y el saldo del crédito quedan sin verificar.
- Controles locales de esta revisión: Git sin errores de espacios en el cambio conjunto, ascendencia de la base y del commit desplegado según el registro de noviembre, guía de 8.975 bytes idéntica al build local y sintaxis PowerShell del script de actualización verificada sin ejecutarlo. No se repitió la suite de la fase 6. Se conserva `.vite/` sin seguimiento.
- El workflow puede publicar en GHCR al integrar en `main`. El SHA integrado, el digest candidato y la imagen activa para retorno requieren verificación posterior. Pendientes proveedores reales y dispositivos físicos. No se hizo push, no se activó ningún workflow ni se consultó Azure o producción.
- Commit documental `Record local cost and release readiness review before publication`. Detenerse aquí. La autorización de esta revisión está agotada. Esperar permisos independientes para las operaciones que el propietario decida autorizar. Mantener un único despliegue conjunto.

### Fase 7 · Cierre de producción del 23-12-2026

- Tras autorizaciones separadas se verificaron configuración y costos, se publicó la rama y se ejecutó [CI sobre 0a654ea](https://github.com/crosbostol/Trazo/actions/runs/51448971072). Pasaron api-smoke y ReviewChecks con SQL Server desechable, pendientes de la fase 6. Se comprobaron los manifiestos, revisiones OCI y capas de ambas imágenes en GHCR.
- Con autorización de despliegue y retorno se actualizó solo la imagen. [Evidencia y digest de recuperación](near-zero-deployment.md). Revisión sana, tráfico completo y comprobaciones autenticadas de lectura correctas. Sin rollback ni registros de prueba en producción.
- Pendientes fuera del despliegue: navegador sobre SQL, pruebas completas de escritura en Cosmos aislado, medición de RU por informe, dispositivos físicos y seguimiento de costos efectivos. No se fusionó main. El commit local de cierre es `Record verified Trazo production rollout and rollback digest`.

### Cierre posterior al despliegue

El commit documental `93605d2` se integró junto con el historial de evolución en `main` mediante `bdb033b`. La [versión v0.3.0](https://github.com/crosbostol/Trazo/releases/tag/v0.3.0) identifica el commit de la imagen desplegada (`0a654ea`). Los resultados de cada fase se conservan como evidencia de su fecha.
