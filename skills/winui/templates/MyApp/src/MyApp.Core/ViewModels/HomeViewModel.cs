using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using MyApp.Core.Abstractions;

namespace MyApp.Core.ViewModels;

public interface IItemSource
{
    Task<IReadOnlyList<string>> LoadAsync(CancellationToken ct);
}

public sealed partial class HomeViewModel(
    IItemSource source,
    IDialogService dialogs,
    IFilePickerService picker,
    ILogger<HomeViewModel> logger) : ObservableObject, INavigationAware
{
    public ObservableCollection<string> Items { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial bool IsLoaded { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? Error { get; set; }

    public bool HasError => Error is not null;

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task LoadAsync(CancellationToken ct)
    {
        Error = null;
        try
        {
            var items = await source.LoadAsync(ct);   // continuation resumes on the UI thread
            Items.Clear();
            foreach (var item in items)
            {
                Items.Add(item);
            }

            IsLoaded = true;
        }
        catch (OperationCanceledException)
        {
            // navigated away or user cancelled
        }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "Loading items failed");
            Error = "Items could not be loaded.";
        }
    }

    [RelayCommand(CanExecute = nameof(IsLoaded))]
    private async Task ExportAsync(CancellationToken ct)
    {
        var path = await picker.PickSaveFileAsync("items.txt", "Text file", ".txt");
        if (path is null)
        {
            return;
        }

        try
        {
            await File.WriteAllLinesAsync(path, Items, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Export to {Path} failed", path);
            await dialogs.ShowErrorAsync("Export failed", ex.Message);
        }
    }

    public Task OnNavigatedToAsync(object? parameter) => LoadCommand.ExecuteAsync(null);

    public void OnNavigatedFrom() => LoadCommand.Cancel();
}
