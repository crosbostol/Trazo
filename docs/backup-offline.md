# DT-01D · Inspección y simulación sin conexión

[Seguimiento y autorizaciones](backup-recovery.md) · [Formato v1](backup-format.md) · [Consola](../tools/Trazo.Backup.Recovery/) · [Pruebas con dobles](../tests/BackupRecoveryChecks/)

## Alcance

La herramienta lee archivos locales `.trazo-backup`. No tiene cliente de Azure, conexión SQL, comando de restauración persistente, sobrescritura, borrado ni recuperación selectiva. La prueba de acceso se limita a crear y leer datos en un doble aislado en memoria. El archivo conserva el formato v1.

DT-01D se validó exclusivamente con archivos sintéticos. En [DT-01E](backup-recovery.md) se volvió a abrir y verificar la primera copia real autorizada con la biblioteca local. [DT-01F1](backup-rehearsal.md) comprobó el inicio de sesión y la consulta de datos sintéticos recuperados en memoria. F2 está autorizada y pendiente de completar el ensayo con la copia real.

## Preparación y pruebas

Se necesita .NET 10, el runtime de ASP.NET Core del codec y las dependencias del [formato portátil](backup-format.md). Con esos paquetes ya disponibles, desde la raíz en PowerShell se puede compilar y validar sin red. El ejemplo usa el caché local de NuGet. En el equipo de desarrollo se utilizó el ejecutable `artifacts/tooling/dotnet/dotnet.exe`.

```powershell
dotnet restore tests/BackupRecoveryChecks --source "$HOME/.nuget/packages" -p:NuGetAudit=false
dotnet build tests/BackupRecoveryChecks -c Release --no-restore -p:UseAppHost=false
dotnet tests/BackupRecoveryChecks/bin/Release/net10.0/BackupRecoveryChecks.dll
$tool = "tools/Trazo.Backup.Recovery/bin/Release/net10.0/Trazo.Backup.Recovery.dll"
dotnet $tool --help
```

La suite crea y retira sus propios archivos sintéticos en una carpeta temporal privada. No hace falta disponer de una copia previa, identidad de Azure ni base de datos. La restauración de paquetes desde el caché omite la auditoría en línea únicamente para esa invocación.

## Uso de la consola

Sustituir las rutas de ejemplo por archivos autorizados en un medio local de confianza. Evitar recursos de red, carpetas sincronizadas y enlaces a ubicaciones remotas. Se rechazan URL, rutas UNC explícitas y archivos con extensión `.partial`. Abrir siempre el archivo completo y conservar intacto el original.

```powershell
dotnet $tool inspect --file ./ejemplo.trazo-backup
dotnet $tool verify --file ./ejemplo.trazo-backup
dotnet $tool dry-run --file ./ejemplo.trazo-backup --target empty-memory
dotnet $tool dry-run --file ./ejemplo.trazo-backup --against ./referencia.trazo-backup
```

La consola solicita la frase sin eco. Para comparar, introducir primero la frase de la copia y después la de la referencia. Se rechazan frases en argumentos y entrada redirigida. Escape cancela la captura. Ctrl+C solicita cancelación durante el procesamiento. La salida se escribe en la consola de error y el código de proceso se consulta con `$LASTEXITCODE`.

| Operación | Qué acredita |
| --- | --- |
| `inspect` | Autentica el archivo entero antes de mostrar versión, fecha UTC de creación, actividades, mediciones, actividades con JSON original, vueltas, ejercicios y series. |
| `verify` | Comprueba encabezado, versión, autenticación de cada mensaje, límites, estructura, relaciones, recuentos, SHA-256, cierre y fin exacto del archivo. |
| `dry-run --target empty-memory` | Simula la creación y lectura de cada registro en un doble nuevo y vacío. Compara contenido, huellas y recuentos. Informa documentos físicos, fragmentos y bytes serializados sin metadatos agregados por el servicio. |
| `dry-run --against` | Compara los dos inventarios lógicos por ID y SHA-256 del registro serializado en v1. Distingue registros exclusivos de cada lado, idénticos y con el mismo ID pero distinto contenido. El orden y la fecha de creación del archivo no afectan a la comparación. |

`inspect`, `verify` y la simulación avisan si la copia está vacía, tiene fecha futura o supera el objetivo semanal de siete días. Una copia histórica íntegra puede ser útil ante corrupción antigua. Confirmar su fecha y recuentos esperados por separado. Una copia íntegra no garantiza que el origen estuviera completo.

| Salida | Interpretación |
| --- | --- |
| 0 | Operación correcta o ayuda. En la comparación, referencia vacía. |
| 1 | Fallo de apertura, frase, integridad, compatibilidad o simulación. Descartar el resultado. |
| 2 | Sintaxis, modo o destino no admitidos, o entrada redirigida. |
| 3 | Referencia ocupada, incluso con registros idénticos o sin IDs comunes. No continuar hacia ese destino. |
| 130 | Cancelación. |

Una referencia es otra copia cifrada. No certifica el estado actual de un destino ni concede autorización para restaurar. Nunca fusionar registros automáticamente. Antes de una recuperación efectiva en F, volver a verificar la copia y comprobar aislamiento, autorización, acceso y ausencia de datos en el destino explícito. Si alguna comprobación falla, detenerse. No eliminar datos para vaciarlo.

## Controles y límites de la simulación

- La [biblioteca](../tools/Trazo.Backup/PortableBackup.cs) verifica el archivo completo antes de entregar registros al simulador. Vuelve al inicio sobre el mismo flujo, comprueba de nuevo los mensajes y exige coincidencia entre ambos informes al terminar. Los efectos intermedios se limitan a la memoria del proceso. No reutilizar este recorrido para escrituras externas.
- Cada actividad pasa por [CosmosActivityCodec](../backend/Persistence/CosmosActivityCodec.cs), que decide si fragmenta el JSON. Se crea la representación de los fragmentos antes de la raíz y se reconstruye el JSON original. Las fechas históricas sin zona se comparan conservando los ticks que el codec interpreta como UTC. Las mediciones reproducen el ID físico con prefijo `body-` y su `measurementId`.
- El doble exige identidad `empty-memory`, aislamiento, permisos simulados de lectura y creación y recuento inicial cero. Solo admite altas con ID único. Revalida estado y acceso entre registros y al finalizar. Comprueba propietario, tipo, versión, JSON original, SHA-256 lógico y totales de actividades, mediciones y fragmentos.
- Mantiene los IDs y los documentos del registro actual. Limpia los buffers del lote anterior y del último al salir, también ante fallo. La comparación conserva identificadores y huellas de una copia. El consumo depende del número de registros y del registro mayor. No se promete borrado de todas las copias internas del runtime.
- La consola omite rutas, identificadores, notas, JSON, huellas y detalles de excepciones. No genera informes en disco ni copias en claro. Conservar la frase por separado. El acceso a la aplicación y las claves de Data Protection quedan fuera del archivo.

## Evidencia sintética

51 comprobaciones de recuperación en Release. Cubren, entre otros casos, 10.000 actividades, JSON de más de 2 MB con fragmentos, texto preciso y Unicode, archivos vacíos y corruptos, sustitución entre pasadas, frase incorrecta, cancelación, pérdida de acceso, cambios de recuento, referencias ocupadas y redacción de la salida. También se verificó que el archivo de entrada permanece intacto.

Las pruebas no miden RU, costos de transferencia, tiempos reales de recuperación ni compatibilidad con una segunda máquina. No hubo lecturas de datos personales, restauraciones reales ni consultas a Azure.
