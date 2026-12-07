using ClipNest.Core.Launcher;

namespace ClipNest.App.Launcher.Sources;

internal sealed class CalculatorSource(AppHost host) : ILauncherSource
{
    public string Id => "calculator";

    public bool Handles(LauncherMode mode) => mode is LauncherMode.All or LauncherMode.Calculator;

    public Task<IReadOnlyList<LauncherItem>> SearchAsync(LauncherQuery query, int limit, CancellationToken ct)
    {
        var looksRight = query.Mode == LauncherMode.Calculator || Calculator.LooksLikeExpression(query.Text);
        if (!looksRight || !Calculator.TryEvaluate(query.Text, out var value))
            return Task.FromResult<IReadOnlyList<LauncherItem>>([]);
        var result = Calculator.Format(value);
        return Task.FromResult<IReadOnlyList<LauncherItem>>(
        [
            new LauncherItem
            {
                Key = "calc", Kind = LauncherItemKind.Calculator, Title = "= " + result, Subtitle = Loc.Get("Launcher_CalcHint"),
                Glyph = "\uE8EF", Score = 500, Payload = result,
            },
        ]);
    }

    public IReadOnlyList<LauncherAction> Actions(LauncherItem item)
    {
        var result = (string)item.Payload!;
        return
        [
            LauncherActions.CopyText(host, "Launcher_CopyResult", result, "Enter"),
            new LauncherAction(Loc.Get("Launcher_PasteResult"), "\uE77F", "Ctrl+Enter", () => host.PasteTextAsync(result)),
        ];
    }
}
