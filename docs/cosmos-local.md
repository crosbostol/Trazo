# Cosmos DB local · DT-02 y DT-01F4

Pruebas de integración y recuperación sintética en una sola fase. [Script](../scripts/Test-CosmosLocal.ps1) y [adaptador](../tests/CosmosLocal/Emulator.cs). Mantener SQL en desarrollo y en CI. El workflow actual también publica imágenes, por lo que este recorrido se ejecuta por separado.

## Ejecución en Windows

Desde la raíz del repositorio, con .NET 10, paquetes NuGet locales y Node 24. Para la suite completa se necesita el [emulador de Windows](https://learn.microsoft.com/en-us/azure/cosmos-db/emulator-release-notes) instalado, detenido y con su certificado local válido. Si el módulo de Microsoft necesita elevación, atender el aviso de Windows. No desactivar la validación TLS ni permitir el acceso por red.

```powershell
# Solo compilación, esquema y barreras, sin iniciar el emulador.
.\scripts\Test-CosmosLocal.ps1 -CheckOnly

# Integración y recuperación. Omitir -Scale para terminar después de 257 actividades.
.\scripts\Test-CosmosLocal.ps1 -Scale
```

El script utiliza la caché local de paquetes y el [módulo del emulador](https://learn.microsoft.com/en-us/azure/cosmos-db/emulator-windows-arguments). Genera una clave local de prueba, usa `artifacts/cosmos-local/data`, solicita arranque sin telemetría ni cambios en el firewall y comprueba el apagado al terminar. Si ya hay una sesión activa, se detiene antes de intervenir.

## Qué verificar

- El [ejecutor local](../tests/cosmos-local.mjs) solo admite el modificador de escala. El SDK usa Gateway HTTPS con conexión limitada a `127.0.0.1:8081`, sin proxy, redirección ni identidad Azure. La API escucha en loopback y un puerto efímero. Los puntos de entrada normales de la aplicación, el exportador y la prueba de Azure mantienen sus restricciones.
- Cada sesión crea una base aleatoria `trazo_test_<GUID>`. El esquema toma la partición `/ownerId`, exclusiones y el índice compuesto de la [plantilla del repositorio](../infrastructure/near-zero/cosmos-free.json). Se reutilizan los [casos HTTP](../tests/cosmos-scenarios.mjs) y se comprueba que la cookie sobreviva a la recreación del host de la API.
- La [prueba de recuperación](../tests/CosmosLocal/RecoveryChecks.cs) recorre límites de paginación, empates, nulos, cancelación, particiones y dos JOIN. Exporta un archivo v1 temporal cifrado de 257 actividades y una medición. Comprueba la integridad antes de escribir en un segundo contenedor recién creado y vacío. Compara las huellas al releer, excluye claves de sesión, detecta un fragmento perdido en origen y comprueba el JSON recuperado de más de 2 MB. Verifica por HTTP el acceso, Resumen y Evolución. La opción de escala amplía la prueba a 1.000 y 10.000 actividades.
- Exigir código de salida 0 y confirmación de eliminación de la base local con HTTP 404. Solo se intenta eliminar la base cuya creación se confirmó durante la ejecución. Ante interrupción abrupta, verificar primero el estado del proceso y de los recursos sintéticos. Nunca limpiar una base de identidad incierta ni purgar la carpeta general del emulador.

No se reciben rutas de respaldo ni datos personales. Los resultados locales no acreditan costos ni RU de producción, RBAC, recuperación física o PITR. La prueba real de F2 y la [simulación sin conexión](backup-offline.md) son recorridos distintos.

## Seguimiento

- `fbf506d` y `7b94948`. Casos compartidos, aislamiento y prueba de recuperación local.
- El 25 de diciembre de 2026 se verificó la firma Microsoft del instalador 2.14.29. La solicitud de elevación se cerró sin completar la instalación. Pendiente ejecutar la suite contra el emulador y verificar el cierre efectivo.
- Pasaron la compilación y los controles sin conexión, CosmosChecks, ImportChecks, 169 comprobaciones de analítica, 176 de respaldo y recuperación, 30 de Node y las pruebas locales de integración visual y recuperación en memoria. La prueba sin emulador falló de forma controlada antes de abrir la API. Las mediciones de escala de analítica se ejecutaron en memoria.
