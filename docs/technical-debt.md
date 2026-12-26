# Trazo · Deuda técnica y pendientes

Estado al cierre de [v0.3.0](https://github.com/crosbostol/Trazo/releases/tag/v0.3.0). Este es el registro vigente para priorizar el trabajo. El [seguimiento](evolution-progress.md) y los [informes históricos](README.md) conservan las decisiones y la evidencia de cada etapa.

**Ciclo de deuda técnica cerrado por ahora.** DT-03 y DT-04 quedan revisados. La CPU queda bajo observación manual y la segunda copia independiente sigue pendiente. Los demás puntos se conservan para futuras decisiones, sin trabajo programado. Se mantienen SQL Server en desarrollo y CI, Cosmos DB en producción y la réplica mínima actual. El crédito aproximado de 50 USD al mes corresponde a toda la suscripción.

Los identificadores son permanentes. Al avanzar, actualizar el estado y enlazar la prueba, el informe o la decisión que permita cerrar cada punto. Las prioridades indican orden recomendado, sin comprometer una fecha de entrega.

## P1 · Protección de datos y costos

| ID y estado | Riesgo y próximo paso | Criterio de cierre |
|---|---|---|
| DT-01 · Parcial | **Recuperación de Cosmos DB.** [Plan y seguimiento](backup-recovery.md). A confirmó la ventana de siete días. B–D validaron formato, [exportador](backup-export.md) y [simulación sin conexión](backup-offline.md). E verificó la primera copia real cifrada y la retirada del rol y de la IP. [F1 y F2](backup-rehearsal.md) comprobaron el acceso en memoria, incluidos los 32 registros reales. F3 documentó el [procedimiento de emergencia](backup-emergency.md). [F4](cosmos-local.md) validó la recuperación de 258 registros sintéticos y sus fragmentos en el emulador. | Priorizar la segunda copia independiente y su verificación, diferidas por decisión del usuario. Comprobar frecuencia, recuperación en otro equipo y acceso para otras generaciones. La recuperación física en Cosmos sigue pendiente. Mantener datos y claves fuera de Git. |
| DT-02 · Validada en local | **Integración representativa de Cosmos.** [Suite de Windows y recuperación sintética con DT-01F4](cosmos-local.md) verificadas con el SDK. Pasaron operaciones de la API, nulos, empates, paginación hasta 10.000 actividades, cancelación, fragmentos y aislamiento. | Quedan fuera de la validación local RBAC, consumo real de RU y comportamiento distribuido. Cualquier validación adicional con la [suite de Azure](../tests/cosmos-api-smoke.mjs) necesita autorización independiente. |
| DT-03 · Revisado | **Costo de Evolución.** La [auditoría de diciembre](#auditoría-de-diciembre) no identificó saturación ni un aumento sostenido tras el despliegue. Las métricas agregadas no aíslan el costo por pantalla. | Sin cambios. Si crece el consumo, contrastar los [ensayos locales](integration.md) con el [contador por petición](../backend/Analytics/IAnalyticsSource.cs) para 12, 24 y 52 semanas, con y sin fuerza. |

## P2 · Operación, escala y pruebas

| ID y estado | Riesgo y próximo paso | Criterio de cierre |
|---|---|---|
| DT-04 · Revisado, en observación | **CPU de Container Apps.** El incremento del 9 al 14 de diciembre precedió a v0.3.0. El consumo se normalizó. La [auditoría de diciembre](#auditoría-de-diciembre) confirmó el efecto en la facturación. La causa sigue sin determinarse. | Si vuelve a aumentar la CPU sin tráfico, revisar por réplica CPU, solicitudes, reinicios, cambios de instancia y facturación activa antes de que expire la evidencia. No se configuraron alertas ni tareas periódicas. |
| DT-05 · En espera de DT-01 y DT-02 | **Proveedor SQL Server del código.** Comparar el mantenimiento de dos proveedores con el costo de sustituir las pruebas y el desarrollo local. | Documentar la decisión con cobertura comparada y una ruta de desarrollo y CI sin acceso a producción. Si se propone retirar SQL, exigir paridad y un plan reversible antes de implementarlo. |
| DT-06 · En espera de DT-01 | **Azure SQL histórico.** Evaluar por separado su utilidad, dependencias, costos y valor como copia del corte. Revisar también si el segundo entorno de Container Apps tiene consumidores. | Registrar una decisión por recurso basada en inventario y factura. Para proponer una retirada, acreditar recuperación y ausencia de dependencias. Cualquier eliminación requiere autorización aparte. |
| DT-07 · Abierto | **Listados completos.** [Actividades](other-dashboard-iteration.md) filtra por deporte en el navegador. Medir también Cuerpo. Priorizar filtros de fecha y deporte en servidor y paginación con orden estable. | Verificar que no haya duplicados ni omisiones con fechas iguales. Comprobar retorno desde el detalle en móvil y comparar bytes y latencia con 100, 1.000 y 10.000 registros. |
| DT-08 · Abierto | **Fragmentos huérfanos.** Un fallo de escritura puede dejar fragmentos sin documento principal. Es un [riesgo del modelo](near-zero-deployment.md#modelo-físico-y-límites), sin evidencia de incidencia actual. | Probar con fallos simulados una auditoría de solo lectura y una simulación de limpieza. Excluir escrituras en curso y referencias válidas. Condicionar cualquier borrado a DT-01 y autorización independiente. |
| DT-09 · Parcial | **Cobertura de CI.** El [workflow](../.github/workflows/container.yml) ya ejecuta integración de API sobre SQL. Faltan la suite Node completa, AnalyticsChecks y un recorrido de navegador. | Ejecutar las suites en verificación sin publicar imágenes, comprobar [integración efímera](../tests/integration-ui.mjs) y completar [dashboard-ui sobre SQL](../tests/dashboard-ui.mjs). Documentar qué pruebas visuales se reservan para cada versión. |
| DT-10 · Parcial | **Móviles físicos.** Ya se probaron seis anchos emulados. Validar el flujo habitual desde ChatGPT en el teléfono de uso diario. | Registrar dispositivo, navegador y resultados de pegado, teclado, portapapeles, corrección, gráficos, movimiento reducido, fluidez, batería y persistencia de diseños. Usar datos sintéticos en pruebas de escritura. |

## P3 · Mantenibilidad y gestión del historial

| ID y estado | Riesgo y próximo paso | Criterio de cierre |
|---|---|---|
| DT-11 · Cerrado en esta revisión | **Vigencia documental.** El índice aún identificaba la imagen de noviembre y algunas guías repetían pendientes ya resueltos. | Se actualizan índice, README, analítica y seguimiento. Se conserva la evidencia histórica. En futuras versiones contrastar etiqueta, imagen, resultados de CI y pendientes antes de cerrar. |
| DT-12 · Abierto | **Contrato de importación.** [CreateRequests](../backend/DTOs/CreateRequests.cs) reutiliza modelos de carrera y caminata. Separar los contratos externos del almacenamiento antes de ampliar la edición. | Verificar compatibilidad con ejemplos de la guía, documentos históricos, errores por campo, exportación y reimportación sin pérdida de precisión. |
| DT-13 · Abierto | **Historial de fuerza.** La [agrupación actual](strength-progress.md) lee metadatos de todos los ejercicios. Medir antes de introducir paginación o índices. | Documentar el costo y decidir con evidencia. Si se modifica, conservar agrupación por nombre, tratamiento de acentos, ceros y nulos, récords globales y sesiones del mismo día. |
| DT-14 · Propuesta de producto | **Edición y recuperación de actividades.** Tras DT-01, definir tratamiento del JSON original, cambios posteriores y posible papelera. Considerar DT-12. | Probar que editar, eliminar y restaurar conserva la procedencia del registro, evita duplicados y actualiza correctamente Resumen, Evolución y récords. |

## P4 · Mejoras opcionales

**DT-15 · Propuesta de producto.** Mejorar la captura manual de ritmos en `mm:ss` y la edición de vueltas. Cerrar con pruebas en móvil de conversión a segundos, validación de duración y distancia, valores ausentes y compatibilidad con el JSON importado.

## Auditoría de diciembre

Consulta de solo lectura de Azure Cost Management y Azure Monitor. Importes de Trazo antes de impuestos en USD, con corte al 25 de diciembre de 2026 UTC. El último día tenía facturación parcial.

| Período | Costo | Base |
| --- | ---: | --- |
| 1–25 de diciembre | 5,71 USD | Acumulado registrado, casi todo de Container Apps. Cosmos por debajo de un centavo y SQL en cero. |
| 26 de noviembre–25 de diciembre | 6,68 USD | 30 días registrados, incluidos los días del período anterior. |
| Diciembre completo | 7,00 USD | Estimación con el acumulado al día 24 y siete días al promedio diario del 18 al 24. |

**DT-03.** Cosmos mantuvo Free Tier y 400 RU/s. El consumo normalizado máximo fue del 12 % y no se observaron respuestas 429. La ventana posterior al despliegue del día 23 fue breve. No se midió el costo individual de las consultas de Evolución.

**DT-04.** La CPU media pasó de 6,30 milinúcleos del 5 al 8 a 12,61 del 9 al 14, con una réplica, cero solicitudes registradas y cero reinicios. Volvió a 6,32 del 18 al 24. La facturación activa aumentó durante el episodio, en línea con el [umbral de reposo de Container Apps](https://learn.microsoft.com/en-us/azure/container-apps/billing). Los seis días costaron 3,46 USD. El exceso estimado fue de 2,28 USD frente a seis días al promedio del 18 al 24.

## Evidencia de cierre y límites

- [CI de v0.3.0](https://github.com/crosbostol/Trazo/actions/runs/51448971072) completó las pruebas de API y ReviewChecks con SQL desechable. La prueba pendiente de navegador se registra en DT-09.
- El [despliegue conjunto](near-zero-deployment.md) verificó lecturas autenticadas con Cosmos y el retorno disponible por digest. Volver a una imagen anterior no recupera datos perdidos. SQL histórico carece de las escrituras posteriores al corte.
- El [plan multiusuario](multi-user-roadmap.md) queda como propuesta independiente. No se presupone la necesidad de nuevos servicios, procesos permanentes o sincronización de diseños.
