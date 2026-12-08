namespace MyApp.Core.Abstractions;

/// <summary>Everything a ViewModel needs from the UI layer — implemented in the WinUI project.</summary>
public interface IDialogService
{
    Task<bool> ConfirmAsync(string title, string message, string primaryText, string closeText = "Cancel");
    Task ShowErrorAsync(string title, string message);
}

public interface IFilePickerService
{
    /// <returns>The chosen path, or null when the user cancelled.</returns>
    Task<string?> PickSaveFileAsync(string suggestedName, string fileTypeLabel, string extension);
}

public interface INavigationService
{
    bool CanGoBack { get; }
    bool NavigateTo<TViewModel>(object? parameter = null) where TViewModel : class;
    bool GoBack();
}

/// <summary>Implemented by ViewModels that load on navigation and cancel when the user leaves.</summary>
public interface INavigationAware
{
    Task OnNavigatedToAsync(object? parameter);
    void OnNavigatedFrom();
}

public enum AppTheme { System, Light, Dark }

public interface IThemeService
{
    AppTheme Current { get; }
    void Apply(AppTheme theme);
}
