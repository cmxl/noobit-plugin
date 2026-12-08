using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using MyApp.Services;
using MyApp.Core.ViewModels;

namespace MyApp.Views;

public sealed partial class SettingsPage : Page, IViewFor
{
    public SettingsPage()
    {
        ViewModel = App.Services.GetRequiredService<SettingsViewModel>();
        InitializeComponent();
    }

    public SettingsViewModel ViewModel { get; }

    object IViewFor.ViewModel => ViewModel;
}
