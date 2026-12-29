# DT-01B · Formato portátil v1

[Plan, auditoría y seguimiento](backup-recovery.md) · [Biblioteca local](../tools/Trazo.Backup/PortableBackup.cs) · [Pruebas sintéticas](../tests/BackupChecks/Program.cs)

## Alcance

Biblioteca .NET 10 sin acceso al backend, Azure ni bases de datos. Recibe un inventario y dos secuencias asíncronas de objetos lógicos ya reconstruidos. Produce un único archivo `.trazo-backup`. La API pública de verificación devuelve solo el manifiesto y la huella al validar el archivo entero. El [exportador de C](backup-export.md) usa una validación opcional del origen antes de publicar. La [consola de D](backup-offline.md) permite inspeccionar agregados, verificar y simular la recuperación sin conexión.

El formato de contenedor es propio de Trazo. Usa [Argon2id de libsodium](https://doc.libsodium.org/password_hashing/default_phf) y [secretstream de libsodium](https://doc.libsodium.org/secret-key_cryptography/secretstream) a través de [Geralt 4.5.1](https://www.nuget.org/packages/Geralt/4.5.1). La biblioteca nativa resuelta en las pruebas fue libsodium 1.0.22. Requiere un entorno compatible con ambas. No depende del usuario de Windows, de DPAPI ni de la contraseña de la aplicación.

## Contrato binario

Los enteros de longitud son positivos de 32 bits en orden little-endian. Todas las longitudes se expresan en bytes. Solo se admite v1.

| Posición | Contenido |
| --- | --- |
| 0–6 | ASCII `TRAZOBK` |
| 7 | Versión binaria `0x01` |
| 8–23 | Sal aleatoria de 16 bytes por archivo |
| 24–47 | Cabecera de 24 bytes generada por secretstream |
| Desde 48 | Secuencia de mensajes concatenados. Cada uno contiene longitud JSON, longitud cifrada y texto cifrado con autenticador incluido |

1. Derivar 32 bytes con `crypto_pwhash_argon2id` v1.3, tres iteraciones, 67.108.864 bytes de memoria y la sal de la cabecera. Perfil fijo. La entrada de la API son 16–1.024 bytes. Para una frase humana, usar UTF-8 sin BOM, recortes, normalización ni salto de línea añadido. La longitud mínima no garantiza entropía. Generar una frase aleatoria larga y custodiarla por separado. El llamador debe limpiar sus bytes tras el uso.
2. Inicializar `crypto_secretstream_xchacha20poly1305`. Comprimir cada JSON de forma independiente con Brotli (escritor con calidad 4 y ventana 22), luego cifrarlo. Añadir como datos autenticados los 48 bytes de cabecera seguidos por los dos campos de longitud del mensaje (8 bytes). La longitud cifrada incluye 17 bytes de sobrecarga. Cada mensaje usa `TAG_MESSAGE` salvo el cierre, que exige `TAG_FINAL` y fin de archivo inmediato.
3. Verificar la autenticidad antes de descomprimir. Rechazar longitudes inválidas antes de reservar buffers, consumo parcial de los datos comprimidos, diferencias de tamaño, errores de autenticación, falta de cierre, huella distinta o bytes sobrantes. Los límites de lectura son 4 KiB de JSON para manifiesto y cierre, 16 MiB por registro y 2 GiB acumulados sin comprimir. El tamaño cifrado máximo por mensaje es `BrotliEncoder.GetMaxCompressedLength(longitudJSON) + 17`.
4. La cabecera y longitudes son públicas. Revelan el tamaño de cada registro y permiten contar mensajes. Fechas, identificadores, contenido, huella y recuentos por tipo permanecen cifrados. No hay nombres de entradas, extracción de rutas, credenciales de aplicación ni claves de descifrado en la cabecera.

## Contrato lógico

Objetos JSON UTF-8 compactos, campos camelCase, enums por nombre. Los campos declarados deben existir, incluso cuando su valor admisible sea `null`. Se rechazan campos estructurales duplicados o desconocidos. El orden de mensajes es obligatorio.

1. Manifiesto, por ejemplo `{"schemaVersion":1,"createdUtc":"2026-01-01T00:00:00Z","activities":3,"measurements":1}`. Fecha UTC no predeterminada y recuentos no negativos. Máximo combinado de 100.000 registros.
2. Exactamente `activities` objetos [Activity](../backend/Models/Activity.cs), incluidos datos de carrera, vueltas, [caminata](../backend/Models/WalkingDetails.cs), ejercicios, series y notas. Se omite `rawPayload` y se incluye únicamente `rawPayloadJson` como texto JSON original o `null` si está ausente. La cadena `"null"` representa el literal JSON nulo. Preservar el texto del elemento raíz, números, duplicados internos, espacios internos, caracteres y escapes sin reinterpretarlos. Las fechas de auditoría pueden ser UTC o históricas sin zona, nunca locales del equipo.
3. Exactamente `measurements` objetos `BodyMeasurement` con `id`, `date`, `weightKg`, `bodyFatPercentage` y `notes`. Fechas deportivas ISO. Los IDs de los registros principales deben ser únicos y no vacíos. Validar las relaciones de los elementos anidados. Los datos de seguridad y documentos físicos del proveedor quedan fuera del contrato. Las notas y el JSON opaco se conservan íntegros y pueden contener información sensible.
4. Cierre `{"sha256":"…"}` con SHA-256 hexadecimal en minúsculas de los **bytes JSON originales** del manifiesto y de cada registro en orden, añadiendo un byte LF después de cada uno, incluido el último. Excluir el cierre. La huella incluye el instante de creación y el orden. Sirve para comparar dos lecturas del mismo archivo. La autenticidad la aporta secretstream.

La [prueba del contrato](../tests/BackupChecks/VersionOneChecks.cs) relee la muestra con el perfil v1 literal y comprueba una huella conocida. Si cambian los modelos enlazados, preservar el lector v1 antes de introducir un esquema incompatible. No sustituir la huella para hacer pasar una regresión.

## Operación local y límites

- `CreateAsync` escribe en el directorio indicado por el operador, con nombre aleatorio exclusivo y extensión `.trazo-backup.partial`. Fuerza el vaciado a disco, verifica de principio a fin y renombra sin reemplazar el destino. Usar un directorio privado en un sistema de archivos local de confianza. Ante error o cancelación intenta retirar su temporal. Un corte de energía podría dejar un parcial cifrado. Nunca tratarlo como copia válida.
- `Verify` consume desde la posición actual hasta EOF y deja el flujo abierto. Un archivo íntegro puede ser antiguo o contener un inventario incompleto si el origen fue incorrecto. Validar la consistencia en C y la antigüedad y el destino al recuperar. El cifrado no evita que se reemplace una copia por otra válida anterior.
- El proceso mantiene identificadores y trabaja registro por registro. El pico incluye la derivación, objetos, serialización y buffers del registro mayor. Los topes de formato no son una cota de memoria total del proceso. La cancelación es cooperativa entre registros. La derivación y la operación en curso pueden tardar en concluir.
- No se crea historial temporal en claro. Se borra la clave derivada y se limpian buffers de trabajo sensibles, sin garantizar borrado de cadenas, copias del runtime, memoria virtual o volcados. No registrar entradas, frase, huellas de datos reales ni excepciones del proveedor sin sanitizar. No almacenar copias en el repositorio.

## Reproducción con datos sintéticos

Con SDK .NET 10 y dependencias de NuGet disponibles, ejecutar desde la raíz.

```powershell
dotnet restore tests/BackupChecks
dotnet build tests/BackupChecks -c Release --no-restore -p:UseAppHost=false
dotnet tests/BackupChecks/bin/Release/net10.0/BackupChecks.dll
```

En el equipo de desarrollo se usó el ejecutable local `artifacts/tooling/dotnet/dotnet.exe`. La suite genera una clave de prueba aleatoria y un directorio temporal propio. No necesita variables de conexión, identidad de Azure, archivos de producción ni SQL Server.
