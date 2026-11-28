using System.Windows;
using System.Windows.Controls;
using GameValueEditor.ModuleSdk;
namespace GameValueEditor.Modules.GuajiFumo;
internal abstract class GuajiPageBase : IGameEditorPage
{
    protected readonly GuajiFumoGameAdapter Adapter;
    protected readonly GameEditorPageContext Context;
    protected readonly UserControl Root = new();
    protected readonly TextBlock Status = Text("请点击刷新读取当前游戏。", 12);
    private bool _disposed, _loaded, _running;
    protected GuajiPageBase(GuajiFumoGameAdapter adapter, GameEditorPageContext context)
    {
        Adapter = adapter; Context = context;
        Root.SetResourceReference(Control.ForegroundProperty, ModuleVisualResources.TextBrush);
        Root.SetResourceReference(Control.BackgroundProperty, ModuleVisualResources.PanelBrush);
        Root.Loaded += Loaded;
        Status.SetResourceReference(TextBlock.ForegroundProperty, ModuleVisualResources.MutedTextBrush);
    }
    public FrameworkElement View => Root;
    protected abstract Task RefreshAsync();
    private async void Loaded(object sender, RoutedEventArgs args)
    { if (_loaded) return; _loaded = true; await Run(RefreshAsync, false); }
    protected void Check() { Context.Lifetime.ThrowIfCancellationRequested(); ObjectDisposedException.ThrowIf(_disposed, this); }
    protected async Task Run(Func<Task> action, bool showError = true)
    {
        if (_disposed || Context.Lifetime.IsCancellationRequested || _running) return;
        _running = true;
        Root.IsEnabled = false;
        try { await action(); }
        catch (OperationCanceledException) when (_disposed || Context.Lifetime.IsCancellationRequested) { }
        catch (GameEditorSnapshotChangedException error) { Status.Text = error.Message; }
        catch (Exception error)
        {
            if (_disposed || Context.Lifetime.IsCancellationRequested) return;
            Status.Text = error.Message;
            if (showError) Context.Host.ShowError("模块操作未完成", error.Message);
        }
        finally { _running = false; if (!_disposed && !Context.Lifetime.IsCancellationRequested) Root.IsEnabled = true; }
    }
    protected Task Snapshot<T>(Func<T> read, Action<T> apply)
    {
        Check();
        return Context.Host is IGameEditorSnapshotOperations bridge
            ? bridge.ReadSnapshotAsync(read, value => { Check(); apply(value); })
            : throw new InvalidOperationException("当前主程序缺少安全刷新能力，请更新主程序。");
    }
    protected Task<AdapterFieldValue> Write(string key, string value)
    {
        Check(); return Context.Host is IGameEditorFieldOperations bridge ? bridge.WriteFieldAsync(key, value)
            : throw new InvalidOperationException("当前主程序缺少协调写入能力，请更新主程序。");
    }
    protected static TextBlock Text(string text, double size = 14) => new() { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
    protected static Button Button(string title) => new() { Content = title, MinWidth = 96, Margin = ModuleVisualResources.InlineControlSpacing };
    protected static Grid Rows(params GridLength[] heights)
    {
        var grid = new Grid { Margin = ModuleVisualResources.PagePadding };
        foreach (var height in heights) grid.RowDefinitions.Add(new() { Height = height }); return grid;
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; Root.Loaded -= Loaded; Root.Content = null; Root.DataContext = null;
    }
}
