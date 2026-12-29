using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Progress.Api.Data;
using Progress.Api.Security;
using Trazo.Backup;
using Trazo.Integration;

namespace Trazo.Rehearsal;

internal static class PrivateRehearsal
{
    // Only the portable export from DT-01E. Never guess among multiple files.
    private static FileStream OpenExport()
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Trazo", "backups");
        var file = new DirectoryInfo(directory).GetFiles("*.trazo-backup").Single();
        if (file.Length != 38034 || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException();
        return file.Open(FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    private static StreamWriter OpenSummary()
    {
        var folder = Directory.CreateDirectory("artifacts/recovery-f2");
        return new StreamWriter(new FileStream(Path.Combine(folder.FullName, $"{Environment.ProcessId}.txt"),
            FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
    }

    internal static async Task<int> RunAsync(bool real)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
        var ct = stop.Token;
        using var summary = real ? OpenSummary() : null;
        // Only literal stage labels and aggregate counts/durations. Never forward exceptions or child logs.
        void Report(string message)
        {
            summary?.WriteLine(message);
            Console.WriteLine(message);
        }

        var stage = "origen";
        try
        {
            using var synthetic = real ? null : new SyntheticArchive();
            if (synthetic != null) await synthetic.BuildAsync(ct);
            using Stream source = synthetic == null ? OpenExport() :
                new MemoryStream(synthetic.Content.GetBuffer(), 0, (int)synthetic.Content.Length, writable: false);
            if (source.CanWrite) throw new InvalidOperationException();
            var initial = SHA256.HashData(source);
            source.Position = 0;
            try
            {
                if (real)
                {
                    Console.Title = "Trazo | DT-01F2 | Recuperación privada";
                    Console.WriteLine("Trazo · DT-01F2 · Solo lectura local. Sin capturas.");
                    Console.WriteLine("Escribe la frase de DT-01E y pulsa Intro. No verás caracteres. Esc cancela.");
                    Report("Esperando frase privada");
                }
                stage = "entrada";
                ConsoleKeyInfo ReadKey()
                {
                    while (!Console.KeyAvailable) { ct.ThrowIfCancellationRequested(); Thread.Sleep(30); }
                    return Console.ReadKey(intercept: true);
                }

                var store = new RehearsalStore();
                var secret = synthetic?.Secret ?? PassphrasePrompt.Read("Frase de respaldo", ReadKey, Console.Out);
                var total = Stopwatch.StartNew();
                var step = Stopwatch.StartNew();
                BackupManifest manifest;
                try
                {
                    stage = "verificación";
                    var verified = PortableBackup.Verify(source, secret, ct);
                    manifest = verified.Manifest;
                    if (manifest.Activities != (real ? 31 : 3) || manifest.Measurements != 1 ||
                        (real && DateOnly.FromDateTime(manifest.CreatedUtc) != new DateOnly(2026, 12, 24)))
                        throw new InvalidDataException();
                    Report($"Verificación completa ms={step.ElapsedMilliseconds} antigüedad_min={(long)(DateTime.UtcNow - manifest.CreatedUtc).TotalMinutes}");
                    stage = "carga y fidelidad";
                    step.Restart();
                    source.Position = 0;
                    if (await store.LoadAsync(source, secret, ct) != verified) throw new InvalidDataException();
                    if (store.HasUnspecifiedTime) Report("Conservadas fechas sin zona");
                    if (store.HasNonSequentialArrays) Report("Conservado orden de archivo distinto del orden deportivo");
                    Report($"Carga y lectura exacta ms={step.ElapsedMilliseconds} actividades={manifest.Activities} mediciones={manifest.Measurements}");
                }
                finally { CryptographicOperations.ZeroMemory(secret); }

                stage = "arranque";
                step.Restart();
                var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
                RecoveryBoundary.PrepareProcess(PersonalAuthenticator.CreateHasher().HashPassword("personal", password));
                Uri address;
                await using (var factory = LocalApplication.Create(store.ConfigureReadOnly, host => RecoveryBoundary.Configure(host, real)))
                {
                    using var client = factory.CreateClient();
                    Environment.SetEnvironmentVariable("Auth__PasswordHash", null);
                    address = client.BaseAddress!;
                    using (var scope = factory.Services.CreateScope())
                    {
                        var db = scope.ServiceProvider.GetRequiredService<ProgressDbContext>();
                        if (address.Host != "127.0.0.1" || !db.Database.IsInMemory() ||
                            await db.Activities.CountAsync(ct) != manifest.Activities ||
                            await db.BodyMeasurements.CountAsync(ct) != manifest.Measurements ||
                            await db.DataProtectionKeys.AnyAsync(ct)) throw new InvalidDataException();
                    }
                    Report($"Arranque local ms={step.ElapsedMilliseconds}");
                    stage = "navegación";
                    await CheckBrowserAsync(address, password, real, total, Report, ct);
                    stage = "cierre";
                }
                using var probe = new TcpClient();
                try
                {
                    await probe.ConnectAsync(IPAddress.Loopback, address.Port, ct);
                    throw new InvalidOperationException();
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionRefused) { }
                Report($"Sesión y puerto cerrados total_ms={total.ElapsedMilliseconds}");
            }
            finally
            {
                source.Position = 0;
                if (!SHA256.HashData(source).AsSpan().SequenceEqual(initial))
                    throw new InvalidDataException();
                Report("Archivo intacto");
            }
            Report("PASS");
            return 0;
        }
        catch (OperationCanceledException) { Report("Cancelado"); return 2; }
        catch (Exception ex) { Report($"Fallo en {stage} ({ex.GetType().Name})"); return 1; }
    }

    private static async Task CheckBrowserAsync(Uri address, string password, bool real, Stopwatch total,
        Action<string> report, CancellationToken ct)
    {
        var start = new ProcessStartInfo("node", "tests/recovery-access.mjs")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var name in new[] { "DEBUG", "NODE_OPTIONS", "NODE_DEBUG", "PWDEBUG", "SSLKEYLOGFILE" })
            start.Environment.Remove(name);
        using var child = Process.Start(start) ?? throw new InvalidOperationException();
        try
        {
            var errors = child.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { url = address.GetLeftPart(UriPartial.Authority), password, real }));
            child.StandardInput.Close();
            foreach (var label in new[] { "login", "dashboard" })
            {
                var fields = (await child.StandardOutput.ReadLineAsync(ct))?.Split(' ');
                if (fields?.Length != 2 || fields[0] != label || !int.TryParse(fields[1], out int ms) || ms < 0)
                    throw new InvalidDataException();
                report($"{label} ms={ms} acumulado_ms={total.ElapsedMilliseconds}");
            }
            var result = await child.StandardOutput.ReadLineAsync(ct);
            await child.WaitForExitAsync(ct);
            await errors;
            if (result != "PASS" || child.ExitCode != 0)
            {
                if (child.ExitCode is >= 11 and <= 19) report($"Control fallido={child.ExitCode}");
                throw new InvalidDataException();
            }
            report("Acceso, detalles, medición, filtros, Evolución, móvil, escritorio y logout OK");
        }
        finally { if (!child.HasExited) child.Kill(entireProcessTree: true); }
    }
}
