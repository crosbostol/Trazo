# Documentación de Trazo

**Versión de referencia: [v0.3.0](https://github.com/crosbostol/Trazo/releases/tag/v0.3.0)** · [Pendientes y prioridades](technical-debt.md) · [Operación y retorno](near-zero-deployment.md)

Consulta las guías vigentes para trabajar con la aplicación. Para decidir qué queda por hacer usa el registro de deuda, que incorpora los resultados posteriores a los informes de cada fase.

## Desarrollo local de v0.4.0

[Importación FIT de running y seguimiento por fases](fit-v0.4.0.md). Incluye el contrato del detalle, las pruebas locales y el trabajo pendiente antes de publicar.

## Evidencia histórica de v0.3.0

- [Plan aprobado](evolution-plan.md) con alcance, contratos, metodología estadística y criterios de costo.
- [Seguimiento por fases](evolution-progress.md) con pruebas, commits y cierre de producción.
- [Integración local](integration.md) con pruebas, evidencia y mediciones de la fase 6.
- [Revisión económica y preparación de la versión](release-readiness.md) con riesgos, verificaciones pendientes y estrategia de retorno de la fase 7.

## Guías vigentes

| Documento | Uso |
| --- | --- |
| [README principal](../README.md) | Inicio local con SQL Server, funcionalidades, API, importación y pruebas por provider |
| [Producción y operaciones](near-zero-deployment.md) | Cosmos Free Tier, GHCR, ACA con una réplica encendida, costos estimados, límites y rollback |
| [Emergencia de datos](backup-emergency.md) | Primeros pasos, elección de copia, comprobación local, objetivos RPO y RTO y criterios para detenerse |
| [Evolución](analytics.md) | Contrato de la API, indicadores, umbrales, interpretación y pruebas |
| [Respaldo y recuperación](backup-recovery.md) | DT-01, objetivos, auditoría de Cosmos DB, costos y seguimiento por etapas |
| [Exportador de respaldo](backup-export.md) | Alcance de lectura, control de RU, límites y pruebas con datos sintéticos |
| [Recuperación sin conexión](backup-offline.md) | Inspección, verificación, comparación de copias y simulación en memoria |
| [Ensayo local de recuperación](backup-rehearsal.md) | DT-01F1 con datos sintéticos y resultados de integridad, acceso y tiempos de F2 con la copia real |
| [Cosmos DB local](cosmos-local.md) | DT-02 y DT-01F4, integración con el emulador de Windows y recuperación sintética |
| [Guía pública de importación](../frontend/public/ai-import.txt) | Campos y ejemplos de los seis tipos de actividad |
| [Frontend](../frontend/README.md) | Desarrollo React, proxy, compilación y autenticación |
| [Progreso de fuerza](strength-progress.md) | Contratos, agrupación y PRs; implementaciones SQL y Cosmos |
| [Caminatas](walking-details.md) | Reglas del bloque walking e historia del modelo SQL |
| [Importación: verificación de UI](../tests/import-ui.md) | Procedimiento de navegador en entorno de prueba |
| [Autenticación: verificación de UI](../tests/auth-ui.md) | Procedimiento de sesión, CSRF y estados de UI |
| [Roadmap multiusuario](multi-user-roadmap.md) | Propuesta futura; no es una función implementada |

El JSON de importación conserva el contrato de `POST /api/activities`. Cambiar de SQL a Cosmos no exige reformatear los JSON existentes. Las diferencias de almacenamiento, límites de metadatos y fragmentación se explican en la guía de producción.

## Código publicado y aplicación desplegada

[v0.1.0](https://github.com/crosbostol/Trazo/releases/tag/v0.1.0) conserva el checkpoint anterior a Cosmos. [v0.2.0](https://github.com/crosbostol/Trazo/releases/tag/v0.2.0) apunta al commit `9e343e0a36f2ba63f786cb16ae349495c47d640d` e incluye bundle Git, manifiesto y checksums. Estos bundles son respaldo de código, no de los datos personales.

La etiqueta `v0.3.0` apunta al código desplegado el 23-12-2026 (`0a654ea`). La integración en `main` (`bdb033b`) incluye también el registro documental posterior. La [guía de producción](near-zero-deployment.md) identifica la revisión activa en ese corte, el digest desplegado y la imagen Cosmos de retorno. La publicación de una imagen y el despliegue son pasos independientes.

## Informes históricos

Estos documentos conservan evidencia de su etapa original; sus referencias a producción, costos o tareas pendientes deben leerse con esa fecha. No usar las guías SQL/ACR para desplegar sobre la aplicación Cosmos actual.

- [Diseño Ritmo y estudios locales](ink-concept.md), anteriores a la personalización de v0.3.0.
- [Revisión técnica inicial](technical-review.md) y [verificación de fase 3](phase3-verification.md).
- [Comparación original de persistencia](persistence-comparison.md) y [migración de PostgreSQL a SQL Server](sql-server-migration.md). SQL sigue vigente localmente.
- [Provisioning SQL/ACR](azure-deployment.md), [estado histórico](azure-deployment-status.md), [ofertas gratuitas](azure-free-offers-verification.md) y [operación de SQL Free](azure-sql-free-operational-check.md).
- [Despliegue del 27-09-2026](azure-iteration-deployment-20260927.md) e [iteración Other/dashboard](other-dashboard-iteration.md).
- [Viabilidad Cosmos del 08-11-2026](cosmos-feasibility-20261108.md), [spike aislado](../experiments/cosmos-spike/README.md) y [plan inicial de costo cercano a cero](near-zero-plan.md). El plan inicial consideró escala a cero; la decisión final fue mantener una réplica.
- `legacy/` conserva migraciones, referencias PostgreSQL y el workflow de preservación de la imagen original; queda fuera del flujo operativo actual.

Los exports de datos, claves y backups privados se mantienen fuera de Git. Para restaurar datos, consultar las condiciones y la deuda de restauración PITR en la guía vigente; un rollback a SQL después de nuevas escrituras en Cosmos requiere reconciliación.
