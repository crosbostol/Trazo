using System.Security.Cryptography;

namespace Trazo.Backup.Recovery;

internal static class RecoveryCommand
{
    private const string Help = """
        Trazo.Backup.Recovery · Solo lectura, sin conexión
          inspect --file <copia.trazo-backup>
          verify --file <copia.trazo-backup>
          dry-run --file <copia.trazo-backup> --target empty-memory
          dry-run --file <copia.trazo-backup> --against <referencia.trazo-backup>
        La comparación solo informa diferencias. La simulación usa memoria temporal.
        """;

    internal static int Run(string[] args, Func<ConsoleKeyInfo>? read, TextWriter output, CancellationToken ct)
    {
        if (args is [] or ["--help"])
        {
            output.WriteLine(Help);
            return 0;
        }
        if (args is not (["inspect" or "verify", "--file", _] or
            ["dry-run", "--file", _, "--target", MemorySandbox.Target] or
            ["dry-run", "--file", _, "--against", _]))
        {
            output.WriteLine(Help);
            return 2;
        }
        if (read is null)
        {
            output.WriteLine("Se requiere una consola interactiva.");
            return 2;
        }

        byte[]? password = null, second = null;
        try
        {
            ct.ThrowIfCancellationRequested();
            using var source = Open(args[2]);
            using var reference = args.Length == 5 && args[3] == "--against" ? Open(args[4]) : null;
            password = PassphrasePrompt.Read("Frase de la copia", read, output);
            if (reference != null)
            {
                ct.ThrowIfCancellationRequested();
                second = PassphrasePrompt.Read("Frase de la referencia", read, output);
                var diff = OfflineRecovery.Compare(source, password, reference, second, ct);
                output.WriteLine($"Solo en la copia {diff.SourceOnly}, idénticos {diff.Identical}, distintos con el mismo ID {diff.Different}, solo en la referencia {diff.ReferenceOnly}.");
                if (diff.HasExistingRecords)
                {
                    output.WriteLine("La referencia contiene registros. Recuperación bloqueada incluso si coinciden.");
                    return 3;
                }
                output.WriteLine("Referencia vacía. Comprueba por separado el destino efectivo.");
                return 0;
            }

            switch (args[0])
            {
                case "verify":
                    var report = PortableBackup.Verify(source, password, ct);
                    output.WriteLine("Integridad, autenticidad y recuentos verificados.");
                    Summary(report.Manifest, output);
                    break;
                case "inspect":
                    var inspection = PortableBackup.Inspect(source, password, ct);
                    Summary(inspection.Manifest, output);
                    output.WriteLine($"Con JSON original {inspection.WithRawPayload}, vueltas {inspection.Laps}, ejercicios {inspection.Exercises}, series {inspection.Sets}.");
                    break;
                case "dry-run":
                    var simulation = OfflineRecovery.Simulate(source, password, new MemorySandbox(), ct);
                    Summary(simulation.Manifest, output);
                    output.WriteLine($"Simulación en memoria verificada. Documentos {simulation.Documents}, fragmentos {simulation.Fragments}, bytes de documentos {simulation.DocumentBytes}.");
                    output.WriteLine("Sin escritura persistente. El acceso real a la aplicación sigue pendiente.");
                    break;
            }
            return 0;
        }
        catch (OperationCanceledException)
        {
            output.WriteLine("Operación cancelada.");
            return 130;
        }
        catch (Exception error)
        {
            // Do not surface paths, data, exception details or record fingerprints.
            output.WriteLine(error switch
            {
                UnauthorizedAccessException or IOException => "No se pudo leer el archivo local.",
                InvalidDataException => "La copia, la frase o la comprobación de contenido no son válidas.",
                ArgumentException => "Comprueba la ruta local y la frase de respaldo.",
                _ => "La comprobación no pudo completarse. No se autoriza ninguna recuperación."
            });
            return 1;
        }
        finally
        {
            if (password is not null) CryptographicOperations.ZeroMemory(password);
            if (second is not null) CryptographicOperations.ZeroMemory(second);
        }
    }

    private static FileStream Open(string path)
    {
        if (!path.EndsWith(".trazo-backup", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("://", StringComparison.Ordinal) || Path.GetFullPath(path).Replace('\\', '/').StartsWith("//", StringComparison.Ordinal))
            throw new ArgumentException();
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    private static void Summary(BackupManifest manifest, TextWriter output)
    {
        output.WriteLine($"Formato v{manifest.SchemaVersion}, creación UTC {manifest.CreatedUtc:O}.");
        output.WriteLine($"Actividades {manifest.Activities}, mediciones {manifest.Measurements}.");
        var age = DateTime.UtcNow - manifest.CreatedUtc;
        if (age < TimeSpan.Zero) output.WriteLine("Aviso. La fecha de la copia es futura.");
        if (age > TimeSpan.FromDays(7)) output.WriteLine("Aviso. La copia supera el objetivo de siete días.");
        if (manifest.Activities + manifest.Measurements == 0) output.WriteLine("Aviso. La copia está vacía.");
    }
}
