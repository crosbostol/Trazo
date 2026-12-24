# DT-01 · Respaldo y recuperación de Trazo

Plan aprobado tras v0.3.0. Este documento conserva las decisiones, la auditoría inicial y el punto de reanudación. Cada etapa requiere autorización independiente. Un commit local nunca autoriza publicación, lecturas de datos reales ni cambios de infraestructura.

## Seguimiento

| Etapa | Resultado | Evidencia |
| --- | --- | --- |
| DT-01A | Auditoría terminada y aprobada. Sin restauración. | Informe incluido abajo y plan en `8a7acc7`. |
| DT-01B | [Contrato portátil v1](backup-format.md), escritura cifrada y verificación local terminadas. | Implementación y pruebas en `832a5b0`, referencia de compatibilidad y límites en `8daee0d`. |
| DT-01C | [Exportador de solo lectura](backup-export.md) completado con dobles y datos sintéticos. | Transporte y métricas en `9e4df88`, reconstrucción y comprobación del inventario en `ab86beb`, consola y escala en `26b7d55`, cargos de respuestas rechazadas en `2686696`. |
| DT-01D | [Inspección, verificación y simulación sin conexión](backup-offline.md) completadas con datos sintéticos y dobles. | Lectura autenticada en `5abc12c`, simulación y comparación en `a3bbbb1`, consola en `1d4abc9` y validación de escala en `8399151`. |
| DT-01E | **Bloqueada antes de exportar por el firewall**. Data Reader temporal retirado y verificado. Razonamiento **Alto**. | Requiere conectividad autorizada y volver a comprobar permisos. Siguen pendientes la copia real, las RU de exportación y la verificación de ambas copias. |
| DT-01F | Pendiente. | Ensayo aislado, acceso efectivo, tiempos y costos de recuperación sin comprobar. |

Validación de B con .NET 10 en Windows, compilación Release sin advertencias ni errores. Pasaron las 54 comprobaciones de BackupChecks, incluidas la lectura independiente del perfil con la misma biblioteca, JSON sintético de más de 2 MB, 10.000 actividades generadas progresivamente, frase errónea, alteración, truncamiento, orden, versión, límites, cancelación, limpieza y protección del destino. Pasaron también CosmosChecks (cinco grupos del codec local), ImportChecks (incluidos seis recorridos HTTP locales), AnalyticsChecks (169) y las 30 pruebas de Node de `tests/*.test.mjs`.

Sin acceso a Azure, bases reales, copias históricas ni datos personales en B. Sin cambios en la aplicación desplegada, push o despliegue. Sin consumo de RU por las pruebas. No se midió el costo de una exportación real ni se verificó portabilidad en otra máquina. Mantener DT-01 abierto.

Validación de C en Release sin errores ni advertencias. Pasaron BackupExportChecks (66), BackupChecks (54), CosmosChecks (cinco grupos de codec), ImportChecks (incluidos seis recorridos HTTP locales), AnalyticsChecks (169) y Node (30). Se probó la ayuda local del ejecutable. El escenario de 10.000 actividades simuló dos inventarios y una lectura completa por actividad. La comprobación del origen se ejecuta después de verificar el temporal cifrado y antes de publicarlo. El contrato binario v1 se conserva.

Sin acceso a Azure ni a datos reales en C. Sin push, despliegue ni cambios en producción. No se verificaron RBAC, firewall, respuestas reales del SDK ni costos. La primera exportación real requiere autorización independiente en E. El control de cambios multipágina no garantiza una instantánea transaccional.

Validación de D en Windows con .NET 10, compilación Release sin errores ni advertencias. Pasaron BackupRecoveryChecks (51), BackupChecks (59), BackupExportChecks (66), CosmosChecks (cinco grupos), ImportChecks (incluidos seis recorridos HTTP locales), AnalyticsChecks (169) y Node (30). Se verificó la ayuda del ejecutable. El ensayo incluyó 10.000 actividades sintéticas y una prueba separada con JSON de más de 2 MB. El formato binario v1 se conserva.

Sin contacto con Azure ni datos reales en D. La herramienta solo simula la creación y lectura de documentos en memoria. La comparación usa otra copia cifrada como referencia. El inicio de sesión real, la recuperación en otra máquina, PITR y los objetivos RPO y RTO siguen pendientes. Sin push ni despliegue.

### DT-01E · Comprobación inicial del 24 de diciembre de 2026

- Verificada la suscripción activa Visual Studio Professional, la coincidencia del endpoint de la aplicación con la cuenta de Cosmos y el contenedor `trazo/records` con partición `/ownerId`. Claves locales deshabilitadas.
- Se encontró una sola asignación nativa de datos en la cuenta. Corresponde a la identidad administrada que utiliza la aplicación, con Data Contributor en el contenedor. Se confirmó el tenant y se contrastó el identificador del usuario de Azure CLI. Este usuario no tiene asignación de datos y no hay asignaciones para grupos.
- Red pública filtrada por 162 reglas, sin excepción general ni endpoint privado. La petición de diagnóstico sin credenciales a la raíz de la cuenta devolvió HTTP 401 sin cabecera de RU. La conectividad autenticada desde el equipo sigue sin comprobar. El diagnóstico de permisos se basa en las asignaciones consultadas.
- No se consultaron documentos deportivos ni se ejecutó el exportador. No se solicitó la frase. Sin archivo generado, verificación offline ni segunda copia. RU de exportación y costo efectivo sin medir. Ningún cambio en Azure.
- Para retomar, confirmar una identidad autorizada o solicitar autorización específica para asignar temporalmente [Cosmos DB Built-in Data Reader](https://learn.microsoft.com/en-us/azure/cosmos-db/reference-data-plane-security) al usuario de la CLI solo en `/dbs/trazo/colls/records` y retirar exclusivamente esa asignación al terminar, incluso ante error. El ámbito del contenedor permitiría leer también la partición de claves. El exportador restringe todas sus lecturas a `personal`. No usar la identidad de la aplicación ni modificar el firewall. Volver a verificar acceso antes de solicitar la frase en consola privada. Mantener F pendiente.

### DT-01E · Segundo intento con lector temporal

- Con autorización explícita se asignó Cosmos DB Built-in Data Reader exclusivamente al usuario de Azure CLI en `/dbs/trazo/colls/records`. Se verificaron el principal, la definición y el ámbito de la asignación antes de comprobar el acceso.
- La prueba autenticada de metadatos antes del permiso devolvió HTTP 403 por permisos (subestado 5301). Con el permiso confirmado, el SDK devolvió HTTP 403 por firewall. Cada intento notificó 0 RU. No se consultaron documentos, no se inició la exportación y no se pidió la frase. Las RU de exportación y su costo siguen sin medirse.
- Se retiró la asignación temporal al fallar. Dos lecturas consecutivas y una comprobación independiente confirmaron su ausencia. Quedó únicamente la asignación original de la identidad administrada de la aplicación, sin roles de datos para el usuario. El firewall se mantuvo intacto con 162 reglas. Sin push ni despliegue.
- Para reintentar, utilizar una salida de red ya permitida o solicitar una decisión independiente sobre acceso de red. No se autorizó modificar el firewall. Volver a limitar la lectura al usuario y contenedor autorizados y retirar el permiso temporal al terminar, también ante error. Confirmar el medio independiente de la segunda copia antes de cerrar E. F sigue pendiente.

## Objetivos y estrategia

| Incidente | Pérdida de datos tolerable (RPO) | Recuperación objetivo (RTO) |
| --- | --- | --- |
| Regresión de aplicación con datos intactos | Ninguna | Volver a la imagen anterior en menos de 30 min |
| Borrado o corrupción reciente | Hasta 5 min mediante recuperación a un instante anterior (PITR) | 4 h |
| Pérdida de acceso a Azure o al equipo | Hasta 7 días con copia semanal independiente | Datos legibles localmente en 24 h |
| Corrupción detectada tarde | Última copia sana disponible | Identificarla en 24 h |

Son objetivos por comprobar. Un rollback de imagen no revierte escrituras. El tiempo hasta volver a disponer del servicio completo depende también de red, permisos, identidad y aprovisionamiento.

- Conservar PITR continuo de siete días. Considerar 30 días si el tiempo real de detección lo justifica. Combinarlo con exportaciones lógicas completas, manuales, portátiles y cifradas. PITR solo depende de la cuenta y de la ventana de retención. La copia independiente cubre otros fallos, con menor frecuencia y riesgo de olvido o pérdida de la frase.
- Aplicar 3-2-1 con producción, una copia local y otra en un medio independiente, preferiblemente desconectado y fuera del equipo, utilizando almacenamiento disponible. Verificar ambas copias. Conservar cuatro semanales, doce mensuales, una anual por año y copias previas a migraciones o borrados masivos. Sin eliminación automática.
- Conservar identificadores, fechas y auditoría, métricas, laps, caminatas, ejercicios y series, sensaciones, notas, mediciones y texto original del JSON, incluso campos desconocidos. Reconstruir fragmentos antes de archivar. Excluir infraestructura, credenciales, hashes de acceso, cookies, claves de Data Protection, índices y cálculos derivados. Las preferencias y diseños del navegador se respaldan aparte mediante JSON donde exista esa opción. El acceso se recupera por separado.
- Usar una frase larga, única e independiente del acceso a Trazo. Custodiarla separada del archivo con una vía de recuperación independiente del PC. No pasarla por argumentos, registrarla en logs ni guardar datos o claves en Git. Sin la frase se pierde la copia portátil.
- Mantener la herramienta local fuera de la API y de la imagen de aplicación. Sin endpoints de descarga, procesos periódicos, sincronización incremental, change feed, servicios de pago ni cambios en el proveedor SQL histórico.

## Secuencia aprobada

| Fase y razonamiento | Alcance y condición de salida |
| --- | --- |
| A · Alto | Auditar en lectura configuración, ventana, volumen, acceso, red y costos. Conservar evidencia sin datos personales. |
| B · Muy alto | Definir formato portátil versionado, compresión, cifrado autenticado, integridad y límites. Probar escritura y verificación local con casos exclusivamente sintéticos, incluidos daños e incompatibilidades. |
| C · Muy alto | Implementar exportador de Cosmos de solo lectura. Usar SDK e identidad Entra con permisos mínimos, sin claves locales. Limitar consultas a `personal`, proyectar inventario de IDs y ETags al inicio y al final, paginar y reconstruir JSON con los codecs. Invalidar o reintentar ante cambios, faltantes, duplicados o fragmentos corruptos. La lectura multipágina no es transaccional. Medir RU, bytes, páginas, reintentos y 429. Concurrencia baja, cancelación y objetivo medio inicial de 40 RU/s sujeto a medición. Probar con dobles antes de la primera copia real. |
| D · Muy alto | Implementar inspección y verificación sin conexión, simulación de recuperación y detección de conflictos. Requerir archivo verificado y destino vacío, aislado y explícito para recuperación efectiva. Comparar contenido, hashes, recuentos y acceso. Prohibir sobrescritura, borrado y restauración sobre producción. Diferir recuperación selectiva. |
| E · Alto | Con autorización separada para datos reales, verificar RBAC y firewall, medir costo de la primera exportación, verificarla offline y comprobar la segunda copia. Registrar únicamente resultados agregados. |
| F · Muy alto | Ensayar recuperación en otro contexto aislado, medir RPO y RTO y documentar procedimiento operativo y acceso. Una restauración PITR requiere autorización específica para cuenta temporal, presupuesto y posterior limpieza. Si se omite, queda pendiente de validación. |

Detenerse al final de cada etapa, registrar pruebas y commits locales independientes. C y D dependen del formato de B. E requiere C y verificación de D. F requiere una copia verificada. Cerrar DT-01 únicamente con evidencia de recuperación aislada, tiempos, costos, fidelidad y acceso.

## DT-01A · Informe aprobado del 24 de diciembre de 2026

Observaciones de la auditoría de solo lectura. Son una fotografía histórica. En B no se repiten consultas a Azure.

| Área | Evidencia e interpretación |
| --- | --- |
| Cuenta | Cosmos DB for NoSQL, Central US, una región, consistencia Session, Free Tier, 400 RU/s manuales y límite de 1.000 RU/s. `trazo/records`, partición `/ownerId`, TTL predeterminado sin configurar. Separar `personal` de `system:dataprotection`. |
| PITR | `Continuous7Days`. El 24 a las 05:31:07 UTC la ventana observada iba del 17 a las 05:29:57 al 24 a las 05:30:42 UTC. Desfase puntual de 25 s. El catálogo mostraba base y contenedor el 17 a las 06:00 y el 24 a las 05:25 UTC. No hubo restauración ni prueba de integridad de datos. |
| Volumen | Azure Monitor indicaba 256 KiB de datos y 95 KiB de índice, unos 351 KiB. Otra lectura administrativa estimaba 335 KB, 34 documentos físicos y dos particiones. Las muestras son distintas y no permiten contar actividades ni calcular RU de exportación. No se leyeron registros deportivos. |
| Copias históricas | Dos archivos del 8 de noviembre de 2026 protegidos con DPAPI, 83.926 bytes cada uno, permisos heredados de usuario, administradores y SYSTEM. Solo se comprobó existencia y metadatos. La [copia final de migración](near-zero-deployment.md) depende del usuario de Windows y no demuestra recuperación actual o portátil. |
| Acceso | Claves locales deshabilitadas. Solo se observó Data Contributor de la identidad administrada de la aplicación en el contenedor. El usuario de la auditoría carecía de asignación nativa de datos. La administración de recursos no equivale a leer registros. Evaluar Data Reader mínimo para la exportación. Su alcance de contenedor incluiría la partición de claves, de ahí la restricción explícita a `personal`. |
| Red | Acceso público filtrado por 162 reglas, sin excepción general ni endpoint privado. De 321 salidas anunciadas por Container Apps, 161 coincidían y 160 no. Una regla adicional. No demuestra indisponibilidad. Acceso desde IP local sin comprobar. No abrir globalmente. |

### Costos y límites

Precios públicos de referencia consultados en A para Central US, en USD, sin recalcular facturas. Fuentes de la auditoría · [PITR](https://learn.microsoft.com/en-us/azure/cosmos-db/continuous-backup-restore-introduction) y [Azure Retail Prices](https://learn.microsoft.com/en-us/rest/api/cost-management/retail-prices/azure-retail-prices).

- Almacenamiento continuo de siete días incluido. Referencia de 30 días de 0,246 USD/GB al mes. Presupuestar la restauración como facturable. El precio observado de 0,184 USD/GB correspondía a restauración de 30 días. No se confirmó la tarifa específica de siete días.
- Almacenamiento ordinario de referencia de 0,25 USD/GB al mes y capacidad de 0,008 USD por 100 RU/s y hora. Sin asumir una segunda franquicia Free Tier, una cuenta temporal de 400 RU/s representaría 0,032 USD/h, 0,128 USD en cuatro horas, 0,768 USD/día o 23,04 USD en 30 días, solo capacidad. Excluye restauración, almacenamiento, transferencia y otros cargos. Objetivo tentativo inferior a cuatro horas y 1 USD, sujeto a cotización y aprobación. Ningún gasto autorizado.
- Objetivo de costo fijo adicional cero con espacio existente. Suponiendo 20 KB por actividad, 100, 1.000 y 10.000 actividades serían 2, 20 y 200 MB sin comprimir, más metadatos y mediciones. Dieciséis copias de 200 MB ocuparían 3,2 GB por ubicación antes de anuales y excepcionales. Medir tamaño, RU y transferencia en E.
