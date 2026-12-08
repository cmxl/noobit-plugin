using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using MyApp.Services;
using MyApp.Core.ViewModels;

namespace MyApp.Views;

public sealed partial class HomePage : Page, IViewFor
{
    public HomePage()
    {
        // Frame creates pages with the parameterless ctor, so the page resolves its ViewModel.
        ViewModel = App.Services.GetRequiredService<HomeViewModel>();
        InitializeComponent();
    }

    public HomeViewModel ViewModel { get; }

    object IViewFor.ViewModel => ViewModel;
}


