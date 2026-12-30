using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LabWork.Models;

namespace LabWork;

public partial class MainWindow : Window
{
    private CancellationTokenSource? active;

    public MainWindow()
    {
        InitializeComponent();
        Closed += (_, _) => active?.Cancel();
    }

    private async void PickFolder(object? sender, RoutedEventArgs e)
    {
        try
        {
            var selection = await StorageProvider.OpenFolderPickerAsync(new() { AllowMultiple = false });
            if (selection.Count > 0) Folder.Text = selection[0].TryGetLocalPath();
        }
        catch (Exception error)
        {
            Status.Text = $"Введите путь вручную. {error.Message}";
        }
    }

    private void Stop(object? sender, RoutedEventArgs e) => active?.Cancel();

    private async void Start(object? sender, RoutedEventArgs e)
    {
        if (active != null) return;
        var path = Folder.Text ?? "";
        var name = Query.Text ?? "";
        var duplicates = Duplicates.IsChecked == true;
        using var source = new CancellationTokenSource();
        active = source;
        SetBusy(true);
        Results.ItemsSource = null;
        Status.Text = "Идёт поиск…";
        try
        {
            var report = await Task.Run(() => FileSearch.RunAsync(path, name, duplicates, source.Token));
            source.Token.ThrowIfCancellationRequested();
            Results.ItemsSource = report.Files;
            Status.Text = $"Найдено файлов: {report.Files.Count}. Ошибок: {report.Warnings.Count}. " +
                          report.Warnings.FirstOrDefault();
        }
        catch (OperationCanceledException) { Status.Text = "Поиск отменён."; }
        catch (Exception error) { Status.Text = $"Ошибка поиска. {error.Message}"; }
        finally
        {
            active = null;
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        Cancel.IsEnabled = busy;
        Browse.IsEnabled = Folder.IsEnabled = Search.IsEnabled =
            Query.IsEnabled = Duplicates.IsEnabled = !busy;
    }
}
