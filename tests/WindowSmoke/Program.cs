#nullable enable
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LabWork;
using LabWork.Models;

static void Check(bool ok, string detail)
{
    if (!ok) throw new InvalidOperationException(detail);
}

static void Click(Button button)
{
    Check(button.IsEnabled, $"Disabled button: {button.Name}");
    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}

var free = new DriveInfo(Path.GetTempPath()).AvailableFreeSpace;
Console.WriteLine($"Space check — {free / (1024 * 1024)} MiB available in temp (window)");
Check(free >= 16 * 1024 * 1024, "Need 16 MiB free for isolated window checks");
AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).SetupWithoutStarting();
var folder = Directory.CreateTempSubdirectory();
try
{
    var sub = folder.CreateSubdirectory("вложенная папка");
    var first = Path.Combine(folder.FullName, "A.txt");
    var copy = Path.Combine(sub.FullName, "copy.txt");
    var other = Path.Combine(sub.FullName, "A.txt");
    var empty = Path.Combine(folder.FullName, "empty");
    File.WriteAllText(first, "demo");
    File.WriteAllText(copy, "demo");
    File.WriteAllText(other, "test");
    File.WriteAllText(empty, "");
    Directory.CreateSymbolicLink(Path.Combine(sub.FullName, "loop"), folder.FullName);
    File.CreateSymbolicLink(Path.Combine(folder.FullName, "alias"), first);

    // Keep the real Browse handler. Only replace the system dialog.
    string? selection = folder.FullName;
    var window = new MainWindow(() => Task.FromResult<string?>(selection));
    window.Show();
    var browse = window.FindControl<Button>("Browse")!;
    var path = window.FindControl<TextBox>("Folder")!;
    var query = window.FindControl<TextBox>("Query")!;
    var duplicates = window.FindControl<CheckBox>("Duplicates")!;
    var search = window.FindControl<Button>("Search")!;
    var cancel = window.FindControl<Button>("Cancel")!;
    var results = window.FindControl<ListBox>("Results")!;
    var status = window.FindControl<SelectableTextBlock>("Status")!;

    void Run(params Match[] expected)
    {
        Click(search);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (!search.IsEnabled && timer.Elapsed < TimeSpan.FromSeconds(10))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Check(search.IsEnabled && browse.IsEnabled && path.IsEnabled && query.IsEnabled &&
              duplicates.IsEnabled && !cancel.IsEnabled, "Controls did not reset");
        var rows = results.ItemsSource?.Cast<Match>().ToArray() ?? [];
        Check(results.ItemCount == expected.Length && rows.Length == expected.Length &&
              rows.ToHashSet().SetEquals(expected), $"Unexpected results. {status.Text}");
        if (expected.Length > 0)
            Check(status.Text?.Contains("Ошибок: 0") == true, $"Unexpected warnings. {status.Text}");
    }

    Check(results.ItemCount == 0 && !cancel.IsEnabled, "Unexpected initial state");
    Click(browse);
    Check(path.Text == folder.FullName && results.ItemCount == 0, "Folder selection");
    selection = null;
    Click(browse);
    Check(path.Text == folder.FullName, "Dismissing the picker changed the path");
    Run(new(first, 4), new(copy, 4), new(other, 4), new(empty, 0));
    query.Text = "a.TXT";
    Run(new(first, 4), new(other, 4));
    duplicates.IsChecked = true;
    Run();
    Check(status.Text?.Contains("Найдено файлов: 0. Ошибок: 0") == true, "Expected no matches");
    query.Text = "";
    string hash = Convert.ToHexString(SHA256.HashData("demo"u8));
    Run(new(first, 4, hash), new(copy, 4, hash));
    Console.WriteLine("Headless OK — simulated picker, 4 paths and sizes, 2 name matches, 1 SHA-256 pair, links");

    path.Text = Path.Combine(folder.FullName, "absent");
    Run();
    Check(status.Text?.StartsWith("Ошибка поиска.") == true, "Missing folder was not reported");
    path.Text = folder.FullName;

    // Cancel as soon as the button becomes enabled, independent of disk speed.
    void OnBusy(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == Button.IsEnabledProperty && cancel.IsEnabled) Click(cancel);
    }
    cancel.PropertyChanged += OnBusy;
    Run();
    cancel.PropertyChanged -= OnBusy;
    Check(status.Text == "Поиск отменён.", $"Cancellation failed. {status.Text}");
    Run(new(first, 4, hash), new(copy, 4, hash));
    Check(File.ReadAllText(first) == "demo" && File.ReadAllText(copy) == "demo" &&
          File.ReadAllText(other) == "test" && new FileInfo(empty).Length == 0, "Files changed");
    Console.WriteLine("Headless OK — missing directory, cancel, restart, original files intact");
    window.Close();
}
finally
{
    folder.Delete(recursive: true);
}
