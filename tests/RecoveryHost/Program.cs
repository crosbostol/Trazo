using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Progress.Api.Data;
using Progress.Api.Security;
using Trazo.Integration;
using Trazo.Rehearsal;

if (args is ["--check"])
{
    await StoreChecks.RunAsync();
    return 0;
}
if (args is ["--check-session"]) return await PrivateRehearsal.RunAsync(false);
if (args is ["--dt01e"] && !Console.IsInputRedirected && !Console.IsOutputRedirected && !Console.IsErrorRedirected)
    return await PrivateRehearsal.RunAsync(true);
if (args is not ["--synthetic"] || Console.IsInputRedirected != Console.IsOutputRedirected)
{
    Console.Error.WriteLine("RecoveryHost --synthetic | --check | --check-session | --dt01e");
    return 2;
}

using var shutdown = new CancellationTokenSource(TimeSpan.FromMinutes(30));
Console.CancelKeyPress += (_, e) => { e.Cancel = true; shutdown.Cancel(); };
try
{
    // Interactive use displays a fresh synthetic login locally. Automated checks
    // supply only a fresh hash on a private pipe. No credentials in arguments/logs.
    string? password = Console.IsOutputRedirected ? null : Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
    var hash = password == null ? await Task.Run(Console.ReadLine).WaitAsync(shutdown.Token) :
        PersonalAuthenticator.CreateHasher().HashPassword("personal", password);
    if (hash == null || !PersonalAuthenticator.IsValidHash(hash)) return 2;
    RecoveryBoundary.PrepareProcess(hash);
    var store = new RehearsalStore();
    using (var archive = new SyntheticArchive())
    {
        await archive.BuildAsync(shutdown.Token);
        await store.LoadAsync(archive, shutdown.Token);
    }
    await using var factory = LocalApplication.Create(store.ConfigureReadOnly, RecoveryBoundary.Configure);
    using var client = factory.CreateClient();
    Environment.SetEnvironmentVariable("Auth__PasswordHash", null);
    using (var scope = factory.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<ProgressDbContext>();
        if (!db.Database.IsInMemory() || await db.Activities.CountAsync(shutdown.Token) != 3 ||
            await db.BodyMeasurements.CountAsync(shutdown.Token) != 1 || await db.DataProtectionKeys.AnyAsync(shutdown.Token) ||
            client.BaseAddress?.Host != "127.0.0.1") return 1;
    }
    if (password != null)
    {
        Console.WriteLine("Recuperación local · Datos sintéticos · Solo lectura");
        Console.WriteLine($"Contraseña temporal para esta sesión: {password}");
        Console.WriteLine("Usa una ventana privada. Pulsa Intro para cerrar. Caduca en 30 minutos.");
    }
    Console.WriteLine($"READY {client.BaseAddress}");
    await Task.Run(Console.ReadLine).WaitAsync(shutdown.Token);
    return 0;
}
catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { return 0; }
catch (Exception e)
{
    Console.Error.WriteLine($"Se detuvo el ensayo local ({e.GetType().Name}).");
    return 1;
}
