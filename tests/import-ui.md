# Comprobación de UI de importación

## Guía pública para IA · Fase 2

Tras compilar backend y frontend como se indica debajo, ejecutar además `node --test tests/ai-guide.test.mjs` y `node tests/ai-guide-http.mjs`. La última prueba inicia el backend Debug en loopback con el build de Vite como raíz estática, proveedor SQL local sin inicialización y credenciales sintéticas. Si dotnet no está en PATH, indicar su ruta en `DOTNET_EXECUTABLE`. Se comprueban bytes, MIME, ausencia de cookies y protección anónima de las API. No se necesita una base de datos para estas pruebas.

ImportChecks verifica los nombres del modelo y enumeraciones en la guía, y envía los seis JSON al lector HTTP compartido. La suite SQL desechable añade creación, recuperación y borrado por API real. Import-ui comprueba apertura en otra pestaña, copia de URL y prompt, privacidad del borrador y copia manual si se deniega el permiso.

## Pruebas locales de fase 1

Con .NET 10, Node 24 y las dependencias del frontend instaladas, ejecutar desde la raíz.

```powershell
dotnet build backend
dotnet run --project tests/ImportChecks
dotnet run --project tests/CosmosChecks
node --test tests/import-export.test.mjs tests/import-issues.test.mjs
npm --prefix frontend run build
npm --prefix frontend run lint
node tests/import-ui.mjs
```

[ImportChecks](ImportChecks/Program.cs) inicia un servidor HTTP efímero en loopback para probar el lector y validador compartidos. Comprueba HTTP 400, `errors` e `issues`, rutas con índices, redacción de datos, campos relacionados, nulos y precisión. El servidor de prueba no guarda actividades.

[La prueba de interfaz](import-ui.mjs) requiere Playwright disponible para Node o `PLAYWRIGHT_MODULE` con la ruta local de su `index.mjs`. Usa Edge por defecto y admite `PLAYWRIGHT_CHANNEL`. Intercepta todas las solicitudes en el navegador, sirve el build local y simula el API con datos sintéticos. No requiere levantar Vite ni conectarse a una base de datos. Las capturas de 320, 390 y 1440 px quedan fuera de Git en `artifacts/import-phase2/`.

Comprobar que Validar y Formatear no envíen el registro. En un error, el JSON permanece en el editor. Las rutas únicas se pueden localizar y las ambiguas no deben saltar a una posición arbitraria. En un móvil, verificar que el teclado no cubra la selección. La copia solo debe contener indicaciones controladas. La expiración de sesión permite recuperar el borrador en la misma pestaña sin reenviar el POST. El cierre explícito, la navegación fuera del flujo, la recarga y el guardado exitoso descartan el borrador.

La integración con persistencia SQL requiere el contenedor local y `node tests/api-smoke.mjs` con su base desechable. Sus [comprobaciones de importación](import-checks.mjs) incluyen ida y vuelta de vueltas sin IDs generados y errores múltiples. No ejecutar las pruebas de nube como sustituto.

## Antecedente de la verificación manual

Ejecutada con el navegador integrado el 23 de septiembre de 2026, contra una
base PostgreSQL desechable `progress_test_1790088098033`, sin modificar `progress`.
No requiere instalar una librería E2E. Esta es una prueba de aceptación asistida
por navegador, no un test de navegador ejecutado por `api-smoke.mjs`.

Para repetir, conecta la API local a una base de pruebas vacía, con seed apagado,
y abre el frontend. Usa la fecha actual de Santiago en el JSON:

```json
{
  "date": "2026-09-23",
  "type": "Running",
  "durationSeconds": 1800,
  "notes": "Prueba UI importación aislada",
  "running": {
    "distanceKm": 5,
    "averagePaceSecondsPerKm": 360,
    "averageHeartRate": 145,
    "maxHeartRate": 170,
    "aerobicTrainingEffect": 3.2
  },
  "rawPayload": { "id": 9007199254740993, "big": 1e400 }
}
```

1. Navegación → Importar. Pegar JSON y pulsar Validar.
   **Verificado:** preview con fecha, 30:00 min, 5 km, 6:00/km, FC 145/170,
   Training Effect 3,2; ausencia de métricas opcionales indicada con `—`.
2. Elegir Mood 4, Energy 3, RPE 6 y escribir notas subjetivas. Formatear JSON.
   **Verificado:** descripciones legibles, JSON actualizado; tokens
   `9007199254740993` y `1e400` intactos.
3. Pulsar Importar actividad.
   **Verificado:** aparece confirmación y destino; `GET /api/activities` sigue
   devolviendo `[]` antes de Confirmar y guardar.
4. Confirmar y guardar.
   **Verificado:** se abre el detalle con métricas y sensaciones. Ir a Actividades
   muestra inmediatamente la fila nueva. Resumen muestra 1 sesión, 5 km semanales,
   6:00/km, FC 145, última actividad y puntos de los gráficos.
5. Regresar a Importar, pegar el ejemplo Strength del README y validar.
   **Verificado:** preview de Fuerza, ejercicios y cantidad de sets.
6. Probar a 390×844.
   **Verificado:** navegación inferior con cuatro accesos, textarea, preview,
   selects y confirmación utilizables; ancho del contenido igual al viewport,
   sin desplazamiento horizontal de la página. Restaurar viewport al finalizar.
7. Sustituir el texto por `{invalid` y pulsar Validar.
   **Verificado:** mensaje de sintaxis en español; desaparece la vista previa
   y no hay botón de importación para contenido inválido.

Los tests automáticos de `import-checks.mjs`, invocados desde `api-smoke.mjs`,
cubren además Strength efectivo, nulls, dominio inválido, JSONB no representable,
precisión después de leer, actualización de series y eliminación con cascadas.
La confirmación de eliminación existente no se modificó.


## Copiar una actividad para importar

En un entorno de prueba HTTPS o localhost, abre el detalle y pulsa **Copiar JSON para importar**. No debe abrirse una vista de JSON: debe anunciar copia exitosa. Pega el portapapeles en Importar y valida métricas, vueltas/sets, sensaciones y payload. Los IDs de respuesta no deben estar en el request; una nueva importación crea otra actividad. No confirmar duplicados en producción.

Repetir en escritorio y teléfono. Denegar el permiso de portapapeles debe mostrar un error y permitir reintentar. Verificar también una actividad sin payload y números de payload mayores al rango seguro de JavaScript. Las caminatas antiguas sin detalles deben incluir `walking: {}`.
