# Cosmos DB local · DT-02 y DT-01F4

Pruebas de integración y recuperación sintética en una sola fase. [Script](../scripts/Test-CosmosLocal.ps1) y [adaptador](../tests/CosmosLocal/Emulator.cs). Mantener SQL en desarrollo y en CI. El workflow actual también publica imágenes, por lo que este recorrido se ejecuta por separado.

## Ejecución en Windows

Desde la raíz del repositorio, con .NET 10, paquetes NuGet locales y Node 24. Para la suite completa se necesita el [emulador de Windows](https://learn.microsoft.com/en-us/azure/cosmos-db/emulator-release-notes) instalado, detenido y con su certificado local válido. Usar PowerShell normal y atender los avisos de administrador al iniciar y apagar el emulador. No desactivar la validación TLS ni permitir el acceso por red.

```powershell
# Solo compilación, esquema y barreras, sin iniciar el emulador.
.\scripts\Test-CosmosLocal.ps1 -CheckOnly

# Integración y recuperación. Omitir -Scale para terminar después de 257 actividades.
.\scripts\Test-CosmosLocal.ps1 -Scale
```

El script utiliza la caché local de paquetes y comprueba la firma del [ejecutable del emulador](https://learn.microsoft.com/en-us/azure/cosmos-db/emulator-windows-arguments). Genera una clave local de prueba, usa `artifacts/cosmos-local/data`, solicita arranque sin telemetría ni cambios en el firewall y comprueba el apagado al terminar. Si ya hay una sesión activa o está ocupado el puerto 8081, se detiene antes de intervenir. Si se cancela el aviso de apagado, comprobar el estado del proceso antes de volver a ejecutar.

## Qué verificar

- El [ejecutor local](../tests/cosmos-local.mjs) solo admite el modificador de escala. El SDK usa Gateway HTTPS con conexión limitada a `127.0.0.1:8081`, sin proxy, redirección ni identidad Azure. La API escucha en loopback y un puerto efímero. Los puntos de entrada normales de la aplicación, el exportador y la prueba de Azure mantienen sus restricciones.
- Cada sesión crea una base aleatoria `trazo_test_<GUID>`. El esquema toma la partición `/ownerId`, exclusiones y el índice compuesto de la [plantilla del repositorio](../infrastructure/near-zero/cosmos-free.json). Se reutilizan los [casos HTTP](../tests/cosmos-scenarios.mjs) y se comprueba que la cookie sobreviva a la recreación del host de la API.
- La [prueba de recuperación](../tests/CosmosLocal/RecoveryChecks.cs) recorre límites de paginación, empates, nulos, cancelación, particiones y dos JOIN. Exporta un archivo v1 temporal cifrado de 257 actividades y una medición. Comprueba la integridad antes de escribir en un segundo contenedor recién creado y vacío. Compara las huellas al releer, excluye claves de sesión, detecta un fragmento perdido en origen y comprueba el JSON recuperado de más de 2 MB. Verifica por HTTP el acceso, Resumen y Evolución. La opción de escala amplía la prueba a 1.000 y 10.000 actividades.
- Exigir código de salida 0 y confirmación de eliminación de la base local con HTTP 404. Solo se intenta eliminar la base cuya creación se confirmó durante la ejecución. Ante interrupción abrupta, verificar primero el estado del proceso y de los recursos sintéticos. Nunca limpiar una base de identidad incierta ni purgar la carpeta general del emulador.

No se reciben rutas de respaldo ni datos personales. Los resultados locales no acreditan costos ni RU de producción, RBAC, recuperación física o PITR. La prueba real de F2 y la [simulación sin conexión](backup-offline.md) son recorridos distintos.

## Seguimiento

- `fbf506d` y `7b94948`. Casos compartidos, aislamiento y prueba de recuperación local.
- El 25 de diciembre de 2026 se instaló el emulador 2.14.29 firmado por Microsoft. Las pruebas iniciales revelaron un fallo al eliminar una actividad, una lectura sin espera de reintento y un 429 en la comprobación del destino. Se corrigió el adaptador para que la API y la gestión local reintenten como la aplicación. El exportador mantiene su cliente separado y aplica sus propias pausas. Se mantuvieron 400 RU/s simuladas por contenedor.
- Pasaron la compilación y los controles sin conexión, CosmosChecks, ImportChecks, 169 comprobaciones de analítica, 176 de respaldo y recuperación, 30 de Node y las pruebas locales de integración visual y recuperación en memoria. La prueba sin emulador falló de forma controlada antes de abrir la API. Las mediciones de escala de analítica se ejecutaron en memoria.

## Resultado sobre el emulador de Windows

Ejecución local satisfactoria el 25 de diciembre de 2026 con la corrección `8d59aa0`. Durante la depuración se mantuvo el emulador encendido para repetir la suite con una base nueva tras cada fallo. La carga paralela de datos sintéticos falló al crecer el historial. La ejecución final espació las escrituras en lotes de 20 y mantuvo la capacidad local.

| Comprobación | Resultado |
| --- | --- |
| API y SDK 3.63.0 por Gateway HTTPS | Pasaron autenticación, CSRF, importación, altas, lecturas, bajas, mediciones, caminatas, fuerza, Unicode y sesión tras recrear el host. |
| Consultas | Pasaron la proyección de nulos, dos JOIN, cancelación, aislamiento por partición, Resumen con empates e índice compuesto y Evolución con fuerza. |
| Recuperación sintética | Coincidieron las huellas de 257 actividades y una medición. Se rechazó un destino ocupado y la cookie original no sirvió en el contenedor recuperado. El JSON superior a 2 MB permaneció intacto tras eliminar un fragmento en origen. Se detectaron tanto el cambio de inventario como la lectura incompleta. |
| Escala en el emulador | Identificadores y recuentos exactos a ambos lados de 128 y 256. La consulta de Evolución recorrió 4 páginas con 1.000 actividades y 40 con 10.000. La escala adicional prueba las proyecciones, no una restauración de 10.000 actividades. |
| Cierre | La base desechable devolvió 404 después de eliminarla. Se comprobó el cierre del proceso y del puerto 8081. Permanecen la instalación y el directorio de trabajo local, excluido de Git. |

Sin acceso a Azure, respaldo personal, publicación de imágenes ni despliegue. Los reintentos y tiempos del emulador no permiten estimar el costo real del servicio.
