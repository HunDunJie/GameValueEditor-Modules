using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using GameValueEditor.ModuleSdk;

namespace GameValueEditor.Modules.GuajiFumo;

internal sealed class GuajiPage : GuajiPageBase
{
    private readonly string _editor;
    private readonly ObservableCollection<GameRow> _items = [];
    private readonly System.ComponentModel.ICollectionView _view;
    private readonly TextBox _search = new() { MinWidth = 160, ToolTip = "按名称、分类或角色搜索" };
    private readonly CheckBox _owned = new() { Content = "仅显示已有", VerticalAlignment = VerticalAlignment.Center, Margin = ModuleVisualResources.InlineControlSpacing };
    private readonly DataGrid _grid = new() { IsReadOnly = true, AutoGenerateColumns = false, SelectionMode = DataGridSelectionMode.Single,
        MinRowHeight = 32, ColumnHeaderHeight = 34, HeadersVisibility = DataGridHeadersVisibility.Column };
    internal GuajiPage(GuajiFumoGameAdapter adapter, GameEditorPageContext context, string editorId) : base(adapter,context)
    {
        _editor = editorId["game.guaji-fumo.".Length..];
        _view = CollectionViewSource.GetDefaultView(_items);
        _view.Filter = item => item is GameRow row && (!_owned.IsChecked.GetValueOrDefault() || row.HasQuantity) &&
            (string.IsNullOrWhiteSpace(_search.Text) || (row.Name+" "+row.Category).Contains(_search.Text.Trim(),StringComparison.CurrentCultureIgnoreCase));
        _search.TextChanged += (_,_)=>_view.Refresh(); _owned.Checked += (_,_)=>_view.Refresh(); _owned.Unchecked += (_,_)=>_view.Refresh();
        var root = Rows(GridLength.Auto,GridLength.Auto,new(1,GridUnitType.Star),GridLength.Auto);
        var description = _editor switch {
            "resources" => "资源 · 修改银两与各项物资，游戏内立即更新并保存。",
            "inventory" => "背包 · 按游戏物品定义列出全部条目；数量为零的物品也可添加。",
            _ => "角色成长 · 只列出已有角色；输入值会经过游戏自身关系校验。"
        };
        root.Children.Add(Text(description));
        var toolbar = new DockPanel { Margin = ModuleVisualResources.SectionSpacing };
        var refresh = Button("刷新"); DockPanel.SetDock(refresh,Dock.Right);refresh.Click += async (_,_)=>await Run(RefreshAsync);toolbar.Children.Add(refresh);
        if(_editor=="inventory"){DockPanel.SetDock(_owned,Dock.Right);toolbar.Children.Add(_owned);}
        var searchPanel = new DockPanel(); var label=Text("搜索",12);label.Margin=new(0,0,8,0);label.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(label,Dock.Left);
        searchPanel.Children.Add(label);searchPanel.Children.Add(_search);toolbar.Children.Add(searchPanel);
        Grid.SetRow(toolbar,1);root.Children.Add(toolbar);
        _grid.ItemsSource = _view;
        foreach(var col in new[]{("名称","Name",1.5,120.0),("分类 / 角色","Category",1.2,100.0),("当前数值","Quantity",1.0,144.0),
            ("存档数值","SavedQuantity",1.0,144.0),("允许范围","Range",1.8,206.0),("状态","Status",1.5,145.0)})
            _grid.Columns.Add(new DataGridTextColumn { Header=col.Item1,Binding=new Binding(col.Item2),MinWidth=col.Item4,Width=new(col.Item3,DataGridLengthUnitType.Star) });
        _grid.MouseDoubleClick += async (_,args)=>{if(ItemsControl.ContainerFromElement(_grid,args.OriginalSource as DependencyObject) is DataGridRow)await Run(Edit);};
        Grid.SetRow(_grid,2);root.Children.Add(_grid);
        var actions=new DockPanel { Margin=ModuleVisualResources.SectionSpacing };
        var buttons=new StackPanel { Orientation=Orientation.Horizontal };
        var save=Button("保存字段…");save.Click+=async(_,_)=>await Run(Save);
        var edit=Button("修改数值…");edit.Click+=async(_,_)=>await Run(Edit);
        buttons.Children.Add(save);buttons.Children.Add(edit);DockPanel.SetDock(buttons,Dock.Right);actions.Children.Add(buttons);actions.Children.Add(Status);
        Grid.SetRow(actions,3);root.Children.Add(actions);Root.Content=root;
    }
    protected override Task RefreshAsync() => Snapshot(()=>Adapter.Read(Context.Process),data=>{
        var selected=(_grid.SelectedItem as GameRow)?.FieldKey;
        _items.Clear();foreach(var row in data.Rows.Where(r=>r.Editor==_editor))_items.Add(row);_view.Refresh();
        _grid.SelectedItem=_items.FirstOrDefault(r=>r.FieldKey==selected)??_items.FirstOrDefault();
        Status.Text=$"存档位 {data.Slot+1} · {_items.Count} 项，{_items.Count(r=>r.HasQuantity)} 项已有数值。"+data.ConnectionWarning;
        if(_items.Count==0)Status.Text="当前能力结构未通过校验，暂不提供修改。";
        Context.Host.ReportStatus(Status.Text);
    });
    private GameRow Selected(){Check();return _grid.SelectedItem as GameRow??throw new InvalidOperationException("请先选择一项数值。");}
    private async Task Edit()
    {
        var row=Selected();if(!row.CanWrite)throw new InvalidOperationException("当前字段不可修改。");
        var text=await Context.Host.PromptValueAsync(new("修改数值",$"{row.Category} · {row.Name}\n允许范围：{row.Range}",row.Value));
        Check();if(text is null)return;
        var result=await Write(row.FieldKey,text);Check();await RefreshAsync();Status.Text=result.Status;
    }
    private async Task Save(){var row=Selected();if(!row.CanWrite)throw new InvalidOperationException("当前字段不可保存。");await Context.Host.SaveFieldAsync(new(row.FieldKey,row.Category+" · "+row.Name));Check();}
}
