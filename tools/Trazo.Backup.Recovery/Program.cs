using Trazo.Backup.Recovery;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += Cancel;
try
{
    return RecoveryCommand.Run(args, Console.IsInputRedirected ? null : () => Console.ReadKey(intercept: true),
        Console.Error, cancellation.Token);
}
finally { Console.CancelKeyPress -= Cancel; }

void Cancel(object? sender, ConsoleCancelEventArgs e)
{
    e.Cancel = true;
    cancellation.Cancel();
}
