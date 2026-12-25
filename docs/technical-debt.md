# Trazo · Deuda técnica y pendientes

Estado al cierre de [v0.3.0](https://github.com/crosbostol/Trazo/releases/tag/v0.3.0). Este es el registro vigente para priorizar el trabajo. El [seguimiento](evolution-progress.md) y los [informes históricos](README.md) conservan las decisiones y la evidencia de cada etapa.

**Primero proteger el historial y comprobar la recuperación.** En paralelo se pueden ampliar las pruebas locales y definir las mediciones de costo. Mantener SQL Server en desarrollo y CI y Cosmos DB en producción mientras se evalúan las alternativas. El crédito mensual aproximado de 50 USD es un techo de diseño para toda la suscripción. Este registro no autoriza operaciones en Azure, gastos, eliminaciones ni despliegues.

Los identificadores son permanentes. Al avanzar, actualizar el estado y enlazar la prueba, el informe o la decisión que permita cerrar cada punto. Las prioridades indican orden recomendado, sin comprometer una fecha de entrega.

## P1 · Protección de datos y costos

| ID y estado | Riesgo y próximo paso | Criterio de cierre |
|---|---|---|
| DT-01 · Parcial | **Recuperación de Cosmos DB.** [Plan y seguimiento](backup-recovery.md). A confirmó la ventana de siete días. B–D validaron formato, [exportador](backup-export.md) y [simulación sin conexión](backup-offline.md) con datos sintéticos. E verificó la primera copia real cifrada y la retirada del rol y de la IP. [F1 y F2](backup-rehearsal.md) validaron la consulta autenticada en memoria. En F2 coincidieron los 32 registros reales y el resumen estuvo visible en 3,254 s con el equipo preparado. F3 documentó el [procedimiento de emergencia](backup-emergency.md). | Priorizar la segunda copia independiente y su verificación, diferidas por decisión del usuario. Comprobar frecuencia, recuperación en otro equipo y acceso para otras generaciones. Pendientes de validación los fragmentos en el proveedor y la recuperación física en Cosmos. Mantener datos y claves fuera de Git. |
| DT-02 · Parcial | **Integración representativa de Cosmos.** Evaluar un emulador o adaptador local. Los [dobles paginados](../tests/AnalyticsChecks/ProjectionChecks.cs) y las lecturas de producción cubren solo parte del comportamiento. | Disponer de un procedimiento reproducible con datos sintéticos. Verificar altas, lecturas, bajas, nulos históricos, paginación con empates, cancelación y fragmentación. Identificar las diferencias locales y validar las restantes en un entorno aislado autorizado con la [suite de Cosmos](../tests/cosmos-api-smoke.mjs). |
| DT-03 · Parcial | **Costo de Evolución.** Comparar los [ensayos locales](integration.md) con uso posterior al despliegue. Medir 12, 24 y 52 semanas, con y sin fuerza. El [contador por petición](../backend/Analytics/IAnalyticsSource.cs) suma las RU de las páginas recibidas. | Registrar RU, páginas, 429, reintentos, bytes, latencia, CPU, memoria y frecuencia de uso. Comparar un ciclo representativo con la referencia previa, separando Trazo de las cuotas compartidas y el gasto efectivo de las proyecciones. |

## P2 · Operación, escala y pruebas

| ID y estado | Riesgo y próximo paso | Criterio de cierre |
|---|---|---|
| DT-04 · Abierto | **CPU de Container Apps del 9 al 14 de diciembre de 2026.** El incremento precede a v0.3.0. Priorizar la revisión de la evidencia disponible antes de que expire. | Contrastar CPU, solicitudes, réplicas y reinicios con días comparables. Registrar causa y acción recomendada o límites de la evidencia. Conservar la réplica mínima durante el diagnóstico. |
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

## Evidencia de cierre y límites

- [CI de v0.3.0](https://github.com/crosbostol/Trazo/actions/runs/51448971072) completó las pruebas de API y ReviewChecks con SQL desechable. La prueba pendiente de navegador se registra en DT-09.
- El [despliegue conjunto](near-zero-deployment.md) verificó lecturas autenticadas con Cosmos y el retorno disponible por digest. Volver a una imagen anterior no recupera datos perdidos. SQL histórico carece de las escrituras posteriores al corte.
- El [plan multiusuario](multi-user-roadmap.md) queda como propuesta independiente. No se presupone la necesidad de nuevos servicios, procesos permanentes o sincronización de diseños.
