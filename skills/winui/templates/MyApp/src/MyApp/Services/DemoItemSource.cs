using MyApp.Core.ViewModels;

namespace MyApp.Services;

internal sealed class DemoItemSource : IItemSource
{
    public async Task<IReadOnlyList<string>> LoadAsync(CancellationToken ct)
    {
        await Task.Delay(400, ct);
        return Enumerable.Range(1, 500).Select(i => $"Item {i}").ToList();
    }
}
