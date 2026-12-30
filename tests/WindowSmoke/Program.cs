using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LabWork;

AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).SetupWithoutStarting();
var folder = Directory.CreateTempSubdirectory();
try
{
    File.WriteAllText(Path.Combine(folder.FullName, "one.txt"), "demo");
    File.WriteAllText(Path.Combine(folder.FullName, "two.txt"), "demo");
    File.WriteAllText(Path.Combine(folder.FullName, "three.txt"), "text");
    var window = new MainWindow();
    window.Show();
    window.FindControl<TextBox>("Folder")!.Text = folder.FullName;
    window.FindControl<CheckBox>("Duplicates")!.IsChecked = true;
    var button = window.FindControl<Button>("Search")!;
    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    var timer = System.Diagnostics.Stopwatch.StartNew();
    while (!button.IsEnabled && timer.Elapsed < TimeSpan.FromSeconds(10))
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(10);
    }
    var status = window.FindControl<SelectableTextBlock>("Status")!.Text;
    if (window.FindControl<ListBox>("Results")!.ItemCount != 2)
        throw new Exception(status);
    Console.WriteLine($"Headless OK — {status}");
    window.Close();
}
finally
{
    folder.Delete(recursive: true);
}
