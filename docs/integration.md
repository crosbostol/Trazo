# Trazo · Informe de integración local de la fase 6

Base `6d2a612`. Pruebas con datos sintéticos y sin usar Azure, producción ni bases persistentes. El [seguimiento](evolution-progress.md) distingue el cierre local de las validaciones pendientes con proveedores reales.

## Cambios y resultados

- `be1d12b` conecta [Playwright](../tests/integration-ui.mjs) con el [servidor de pruebas](../tests/IntegrationHost/Program.cs). Ejecuta el punto de entrada real, Kestrel en loopback, los archivos compilados de Vite y los endpoints autenticados. Solo el proyecto de pruebas incorpora MVC Testing y EF Core InMemory. Sustituye el almacenamiento antes del arranque y desactiva migraciones y datos demo. La contraseña se genera por ejecución. El navegador solo simula `/api/database-info` porque esa ruta necesita una conexión relacional. Bloquea orígenes externos.
- `8db3047` ordena una vez las pendientes de Theil-Sen y reutiliza un único arreglo al omitir cada semana. Calcula límites de medianas sin copiar los segmentos. Se mantuvieron umbrales y contrato. Se compararon 18 series de entre 2 y 52 semanas con una implementación que reconstruye los pares en cada omisión. También se verificaron los límites para muestras pares e impares. Los seis informes serializados de `--ui-fixtures` coincidieron byte a byte antes y después.
- `a26e4ce` añade la medición HTTP opcional y comprueba que aumentar solo el historial anterior al período y su contexto deja intacta la respuesta.

| Área | Resultado local |
|---|---|
| Construcción y regresión | TypeScript, Vite, Oxlint sin advertencias, 30/30 pruebas Node. Backend y proyectos de prueba compilados. Prettier correcto en el archivo nuevo. La comprobación global señaló 17 archivos con la configuración por defecto y solo `frontend/src/Auth.tsx` al aceptar los finales de línea del checkout. Se conservaron los archivos anteriores. |
| Guía e importación | Guía pública UTF-8 idéntica al archivo, sin cookies ni redirección, API privada protegida. ImportChecks pasó seis ejemplos HTTP y casos de sintaxis, dominio, rutas anidadas, privacidad y conservación del JSON. |
| Analítica y códecs | 169 comprobaciones de AnalyticsChecks. CosmosChecks pasó precisión, Unicode, valores nulos, fragmentación de más de 2 MB, corrupción y recuperación del texto original. |
| Sesión y navegador | 401 anónimo, acceso fallido y correcto, cookies, CSRF, 429 por intentos y cierre. Se usa un proceso independiente tras agotar la cuota de acceso. En móvil se corrigió un error de duración, se verificó la vista previa sin escritura y se guardó una sola caminata con 1.616 pasos y un entero de alta precisión en el JSON. Se comprobó la lista y se guardó una medición corporal. |
| Integración entre vistas | Carrera y fuerza introducidas por la API autenticada. Progreso mostró el volumen de 200 kg. Resumen contó tres sesiones y 5 km de carrera. Evolución contó tres sesiones y 6,26 km incluyendo caminata. Ninguna consulta de analítica antes de abrirla, una al entrar y una segunda solo al aplicar el detalle de fuerza. Se volvió al historial de Press y se verificó el 401 tras salir. |
| Interfaz aislada | Pasaron importación, 108 combinaciones de paleta y fondo, generador, editor y Evolución. Se probaron informes vacíos, parciales, filtros, cancelación y recuperación de errores. Estas suites interceptan la red localmente. |

## Mediciones reproducibles

.NET 10 en Release. Para ambas series se descartaron tres ejecuciones de calentamiento y se tomó la mediana de las nueve siguientes. Los tiempos de pared dependen del equipo. Los bytes de JSON excluyen cabeceras y transporte.

**Cálculo y serialización** con [historial sintético mixto](../tests/AnalyticsChecks/Measurements.cs) y ventana de 84 días. El cronómetro empieza con las filas ya proyectadas. Las asignaciones del hilo durante el cálculo incluyen objetos temporales y no miden el pico de memoria residente.

| Distribución | Almacenadas | Con contexto | En filtro | ms | Bytes asignados | Bytes JSON |
|---|---:|---:|---:|---:|---:|---:|
| 5 por semana | 100 | 65 | 60 | 2,76 | 680.584 | 97.964 |
| 5 por semana | 1.000 | 65 | 60 | 2,60 | 680.584 | 97.964 |
| 5 por semana | 10.000 | 65 | 60 | 2,53 | 680.584 | 97.964 |
| Concentradas | 100 | 100 | 100 | 3,31 | 844.984 | 89.030 |
| Concentradas | 1.000 | 1.000 | 1.000 | 79,58 | 4.694.384 | 80.070 |
| Concentradas | 10.000 | 10.000 | 10.000 | 139,91 | 43.989.264 | 80.590 |

El ensayo aislado de una tendencia estable de 52 semanas pasó de 1.450.328 a 32.112 bytes asignados por cálculo tras el calentamiento. En el informe mixto a cinco sesiones semanales las asignaciones pasaron de 714.048 a 680.584 bytes. La densidad dentro del filtro sigue siendo el mayor riesgo observado en el motor. Un JSON pequeño puede ocultar trabajo considerable.

**Petición HTTP autenticada en loopback** desde el cliente Node hasta terminar de leer el texto. Incluye middleware, consulta EF en memoria, motor y serialización. Se excluyeron el arranque, la carga inicial, el login y el análisis del JSON en el cliente. Esta muestra usa únicamente carreras, del 13 de octubre de 2025 al 4 de enero de 2026, sin detalle de fuerza. Las 36 respuestas fueron idénticas y excluyeron las notas sintéticas.

| Almacenadas | En filtro | Mediana HTTP (ms) | Bytes JSON |
|---:|---:|---:|---:|
| 100 | 60 | 5,51 | 81.311 |
| 1.000 | 60 | 8,45 | 81.311 |
| 10.000 | 60 | 31,24 | 81.311 |

La latencia del proveedor en memoria creció aunque la respuesta se mantuvo constante. Las dos series usan datos diferentes. No corresponde restar sus tiempos ni inferir rendimiento de SQL, consumo de RU o costos de producción.

## Evidencia y reproducción

Se revisaron las 11 capturas de `artifacts/integration-6/index.html`, incluidas las vistas de Evolución a 320, 390, 430, 768, 1440 y 1920 px. Sin desbordamiento horizontal detectado. Edge con Playwright y ventanas emuladas. La galería complementaria `artifacts/evolution-5/index.html` utiliza respuestas sintéticas del motor. Otras evidencias en `artifacts/import-phase2/` y `artifacts/themes-3a/`, `themes-3b/` y `themes-3c/`. Los artefactos locales quedan fuera de Git.

Desde la raíz, con SDK .NET 10, Node 24, dependencias de frontend restauradas y Playwright disponible mediante `PLAYWRIGHT_MODULE` (ruta absoluta a `index.mjs`) o instalado localmente. Edge es el navegador predeterminado. Si el SDK está fuera del PATH, usar su ruta y definir `DOTNET_HOST_PATH` y `DOTNET_EXECUTABLE` para los scripts Node.

```powershell
Push-Location frontend
node node_modules/typescript/bin/tsc -b
node node_modules/vite/bin/vite.js build
node node_modules/oxlint/bin/oxlint . --deny-warnings
Pop-Location
node --test tests/*.test.mjs
dotnet build backend -p:UseAppHost=false
node tests/ai-guide-http.mjs
foreach ($project in 'ImportChecks','CosmosChecks','ReviewChecks','AnalyticsChecks','IntegrationHost') {
    dotnet build tests/$project -c Release -p:UseAppHost=false
}
dotnet tests/ImportChecks/bin/Release/net10.0/ImportChecks.dll
dotnet tests/CosmosChecks/bin/Release/net10.0/CosmosChecks.dll
dotnet tests/AnalyticsChecks/bin/Release/net10.0/AnalyticsChecks.dll --measure
foreach ($suite in 'import','themes','procedural','studio','evolution') {
    node "tests/$suite-ui.mjs"
}
node tests/integration-ui.mjs --measure
```

## Límites pendientes antes del despliegue conjunto

- **SQL Server desechable.** Sin Docker ni SQL Server local en este equipo. ReviewChecks compiló. `tests/api-smoke.mjs` y `tests/dashboard-ui.mjs` pasaron comprobación de sintaxis, pero faltan sus ejecuciones con SQL, incluidas migraciones, restricciones, cascadas, borrado, traducción de consultas y escenarios de reloj y concurrencia. EF en memoria no reproduce esas garantías.
- **Cosmos DB.** Los [dobles paginados](../tests/AnalyticsChecks/ProjectionChecks.cs) comprueban la clave solicitada, proyecciones, paridad sobre datos sintéticos, cancelación, límites y suma de cargos ficticios, incluso en páginas vacías. No ejecutan el lenguaje de consultas de Cosmos ni validan índices, reintentos, particiones físicas, RU, 429 del proveedor o latencia real. El 429 observado en autenticación es del límite de login. La prueba de Cosmos real requiere autorización aparte y un entorno aislado.
- **Dispositivos físicos.** Quedan teclado virtual, portapapeles real, áreas seguras, rendimiento gráfico y batería. No se verificaron CPU ni memoria de Container Apps. Sin cambios de infraestructura, acceso remoto, publicación o despliegue.
