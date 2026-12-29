using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Azure.Cosmos;

namespace Trazo.Backup.Export;

internal static class ExportCommand
{
    internal const string Usage =
        "Trazo.Backup.Export --endpoint https://<cuenta>.documents.azure.com --output <archivo.trazo-backup>\n" +
        "Lee trazo/records con la identidad de Azure CLI. La frase se solicita dos veces sin eco.";

    internal static bool TryParse(string[] args, out string endpoint, out string path)
    {
        endpoint = path = "";
        if (args is not ["--endpoint", var address, "--output", var output]) return false;
        try
        {
            endpoint = CosmosReads.Endpoint(address).AbsoluteUri;
            path = Path.GetFullPath(output);
            return path.EndsWith(".trazo-backup", StringComparison.OrdinalIgnoreCase) &&
                Directory.Exists(Path.GetDirectoryName(path)) && !Path.Exists(path);
        }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }

    internal static byte[] ConfirmPassphrase(Func<ConsoleKeyInfo> read, TextWriter output)
    {
        byte[] first = PassphrasePrompt.Read("Frase de respaldo", read, output);
        try
        {
            var second = PassphrasePrompt.Read("Repite la frase", read, output);
            try
            {
                if (!CryptographicOperations.FixedTimeEquals(first, second)) throw new ArgumentException();
                return first;
            }
            finally { CryptographicOperations.ZeroMemory(second); }
        }
        catch
        {
            CryptographicOperations.ZeroMemory(first);
            throw;
        }
    }

    internal static async Task<int> RunAsync(ReadSession session, string path, byte[] password,
        TextWriter output, CancellationToken ct)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            var result = await new CosmosExporter(session).ExportAsync(path, password, ct);
            output.WriteLine($"Copia verificada. Actividades {result.Manifest.Activities}, mediciones {result.Manifest.Measurements}.");
            return 0;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            output.WriteLine("Exportación cancelada.");
            return 130;
        }
        catch (InvalidDataException)
        {
            output.WriteLine("Copia descartada por datos incompletos, incompatibles o modificados.");
            return 1;
        }
        catch (Exception error)
        {
            // Never log SDK exceptions, paths, tokens, identifiers, digests or private records.
            output.WriteLine(error switch
            {
                Azure.Identity.AuthenticationFailedException => "Comprueba la sesión de Azure CLI y el acceso de lectura.",
                CosmosException or IOException => "La lectura o escritura falló. Comprueba permisos, red y destino.",
                _ => "No se pudo completar la exportación."
            });
            return 1;
        }
        finally
        {
            var m = session.Metrics;
            output.WriteLine(FormattableString.Invariant($"RU {m.RequestUnits:F2}, páginas {m.Pages}, lecturas {m.Items}, bytes {m.Bytes}, intentos {m.Attempts}, 429 {m.Throttled}, reintentos {m.Retries}, segundos {timer.Elapsed.TotalSeconds:F2}."));
        }
    }
}
