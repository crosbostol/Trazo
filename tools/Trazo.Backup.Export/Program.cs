using System.Security.Cryptography;
using Trazo.Backup.Export;

if (args is ["--help"] or [])
{
    Console.WriteLine(ExportCommand.Usage);
    return 0;
}
if (!ExportCommand.TryParse(args, out var endpoint, out var path))
{
    Console.Error.WriteLine(ExportCommand.Usage);
    return 2;
}
if (Console.IsInputRedirected)
{
    Console.Error.WriteLine("Se requiere una consola interactiva.");
    return 2;
}

using var cancellation = new CancellationTokenSource();
byte[]? password = null;
try
{
    password = ExportCommand.ConfirmPassphrase(() => Console.ReadKey(intercept: true), Console.Error);
    Console.CancelKeyPress += Cancel;
    using var source = new CosmosReads(endpoint);
    return await ExportCommand.RunAsync(new ReadSession(source), path, password, Console.Error, cancellation.Token);
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Operación cancelada.");
    return 130;
}
catch (ArgumentException)
{
    Console.Error.WriteLine("Frase inválida o confirmación distinta. Se requieren entre 16 y 1.024 bytes UTF-8.");
    return 2;
}
catch (Exception)
{
    Console.Error.WriteLine("No se pudo completar la operación. Comprueba el entorno local.");
    return 1;
}
finally
{
    Console.CancelKeyPress -= Cancel;
    if (password is not null) CryptographicOperations.ZeroMemory(password);
}

void Cancel(object? sender, ConsoleCancelEventArgs e)
{
    e.Cancel = true;
    cancellation.Cancel();
}
