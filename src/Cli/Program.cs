using LabWork.Models;
using System.Text.Json;

const string usage = "FileFinder <каталог> [--name <подстрока>] [--duplicates]";
if (args is ["--help"])
{
    Console.WriteLine(usage);
    return 0;
}

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
try
{
    if (args.Length == 0 || args[0].StartsWith("--")) throw new ArgumentException(usage);
    string? name = null;
    bool duplicates = false;
    for (int i = 1; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--name" when name == null && i + 1 < args.Length && !args[i + 1].StartsWith("--"):
                name = args[++i];
                break;
            case "--duplicates" when !duplicates:
                duplicates = true;
                break;
            default:
                throw new ArgumentException(usage);
        }
    }

    var report = await FileSearch.RunAsync(args[0], name ?? "", duplicates, stop.Token);
    foreach (var warning in report.Warnings) Console.Error.WriteLine(warning);
    foreach (var file in report.Files)
    {
        stop.Token.ThrowIfCancellationRequested();
        Console.WriteLine(JsonSerializer.Serialize(file));
    }
    return report.Warnings.Count == 0 ? 0 : 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Поиск отменён.");
    return 130;
}
catch (Exception e) when (FileSearch.IsReadError(e) || e is ArgumentException or NotSupportedException)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}
