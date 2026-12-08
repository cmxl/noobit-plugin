using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using MyApp.Core.Abstractions;
using MyApp.Core.ViewModels;

namespace MyApp.Core.Tests;

public sealed class HomeViewModelTests
{
    private readonly IItemSource _source = Substitute.For<IItemSource>();
    private readonly IDialogService _dialogs = Substitute.For<IDialogService>();
    private readonly IFilePickerService _picker = Substitute.For<IFilePickerService>();

    private HomeViewModel CreateSut() => new(_source, _dialogs, _picker, NullLogger<HomeViewModel>.Instance);

    [Fact]
    public async Task OnNavigatedToAsync_LoadsItems_AndEnablesExport()
    {
        _source.LoadAsync(Arg.Any<CancellationToken>()).Returns(["a", "b"]);
        var sut = CreateSut();
        Assert.False(sut.ExportCommand.CanExecute(null));

        await sut.OnNavigatedToAsync(null);

        Assert.Equal(["a", "b"], sut.Items);
        Assert.True(sut.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedFrom_WhileLoading_CancelsTheLoad()
    {
        var gate = new TaskCompletionSource<IReadOnlyList<string>>();
        CancellationToken seen = default;
        _source.LoadAsync(Arg.Do<CancellationToken>(t => seen = t)).Returns(gate.Task);
        var sut = CreateSut();

        var loading = sut.OnNavigatedToAsync(null);
        sut.OnNavigatedFrom();
        gate.SetCanceled(seen);
        await loading;

        Assert.True(seen.IsCancellationRequested);
        Assert.False(sut.IsLoaded);
        Assert.False(sut.HasError);
    }

    [Fact]
    public async Task Load_IoFailure_ShowsErrorInsteadOfThrowing()
    {
        _source.LoadAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("disk"));
        var sut = CreateSut();

        await sut.LoadCommand.ExecuteAsync(null);

        Assert.True(sut.HasError);
    }

    [Fact]
    public async Task Export_PickerCancelled_WritesNothing()
    {
        _source.LoadAsync(Arg.Any<CancellationToken>()).Returns(["a"]);
        _picker.PickSaveFileAsync(default!, default!, default!).ReturnsForAnyArgs((string?)null);
        var sut = CreateSut();
        await sut.OnNavigatedToAsync(null);

        await sut.ExportCommand.ExecuteAsync(null);

        await _dialogs.DidNotReceiveWithAnyArgs().ShowErrorAsync(default!, default!);
    }

    [Fact]
    public async Task Export_WritesItemsToChosenFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"export-{Guid.NewGuid():N}.txt");
        _source.LoadAsync(Arg.Any<CancellationToken>()).Returns(["a", "b"]);
        _picker.PickSaveFileAsync(default!, default!, default!).ReturnsForAnyArgs(path);
        var sut = CreateSut();
        await sut.OnNavigatedToAsync(null);

        await sut.ExportCommand.ExecuteAsync(null);

        Assert.Equal(["a", "b"], await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken));
        File.Delete(path);
    }
}
