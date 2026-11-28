using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GameValueEditor.ModuleSdk;
using GameValueEditor.Modules.GuajiFumo;
using GameValueEditor.Services;

internal static class UiTests
{
    internal static void Run(string output)
    {
        Exception? failure=null;
        var thread=new Thread(()=>{
            var app=new GameValueEditor.App();app.InitializeComponent();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            Dispatcher.CurrentDispatcher.BeginInvoke(async()=>{
                try{await Verify(output);}catch(Exception ex){failure=ex;}finally{Dispatcher.CurrentDispatcher.InvokeShutdown();}
            });Dispatcher.Run();
        });thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();
        if(failure is not null)throw failure;
    }
    private static async Task Call(object page,string name)=>await (Task)page.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(page,null)!;
    private static async Task Verify(string output)
    {
        Directory.CreateDirectory(output);var checks=0;
        void Check(bool value){checks++;if(!value)throw new Exception("UI check failed: "+checks);}
        foreach(var theme in Enum.GetValues<ApplicationTheme>())
        foreach(var editor in new GuajiFumoGameAdapter().Editors){
            new ThemeService().Apply(theme);
            var fake=new Fake();var adapter=new GuajiFumoGameAdapter(fake);var host=new Host(adapter);
            var context=new GameEditorPageContext(new(0,"fixture","fixture",DateTime.UtcNow),new("","","",""),host,CancellationToken.None);
            using var page=adapter.CreateEditorPage(editor.Id,context);await Call(page,"RefreshAsync");
            const int width=1040,height=650;
            var frame=new Border{Width=width,Height=height,Background=(Brush)Application.Current.FindResource(ModuleVisualResources.PanelBrush),Child=page.View};
            System.Windows.Documents.TextElement.SetFontFamily(frame,new FontFamily("Segoe UI, Microsoft YaHei UI"));
            frame.Measure(new(width,height));frame.Arrange(new(0,0,width,height));frame.UpdateLayout();await Dispatcher.Yield(DispatcherPriority.ContextIdle);frame.UpdateLayout();
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(frame);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file=File.Create(Path.Combine(output,editor.Id.Split('.').Last()+"-"+theme+".png")))encoder.Save(file);
            Check((((Control)page.View).Foreground as SolidColorBrush)?.Color == ((SolidColorBrush)Application.Current.FindResource(ModuleVisualResources.TextBrush)).Color);
            Check(fake.Writes==0&&host.Writes==0);
            host.Value=null;await Call(page,"Edit");Check(fake.Writes==0);
            host.Value=editor.Id.EndsWith("characters",StringComparison.Ordinal)?"25":"9007199254740991";
            await Call(page,"Edit");Check(host.Writes==1&&fake.Writes==1&&fake.LastValue==host.Value);
            Check(host.LastKey?.StartsWith(editor.Id+"|")==true);
            frame.Child=null;
        }
        Console.WriteLine($"Page interaction/theme verification: {checks} checks, 15 offscreen renders; no window shown.");
    }
    private sealed class Fake : IGuajiClient
    {
        internal int Writes;
        internal string? LastValue;
        private const string QuantityMax="9007199254740991", SuppliesMax="27021597764222973";
        private GameRow[] Rows=[new("resources","copper","quantity","银两","资源","13975","13975","0",QuantityMax,true,"已保存"),
            new("resources","supplies","quantity","物资","资源",SuppliesMax,SuppliesMax,"0",SuppliesMax,true,"已保存"),
            new("inventory","blood","quantity","妖魂","材料","12","12","0",QuantityMax,true,"已保存"),
            new("inventory","herb","quantity","灵药草","材料","0","0","0",QuantityMax,true,"已保存"),
            new("characters","hero","level","等级","顾长风","18","18","1","60",true,"已保存"),
            new("characters","hero","cult","修为","顾长风","200.5","200.5","0",QuantityMax,true,"已保存")];
        public GameRead Read(GameProcessContext context)=>new(0,Rows);
        public JsonElement Write(GameProcessContext context,string editor,string id,string field,string target){
            Writes++;LastValue=target;Rows=Rows.Select(r=>r.Editor==editor&&r.Id==id&&r.Field==field?r with{Value=target,SavedValue=target}:r).ToArray();
            return JsonSerializer.SerializeToElement(new{ok=true,value=target});
        }
    }
    private sealed class Host(GuajiFumoGameAdapter adapter) : IGameEditorHostServices,IGameEditorFieldOperations,IGameEditorSnapshotOperations
    {
        internal int Writes;internal string? LastKey,Value;
        public Task<string?> PromptValueAsync(GameEditorTextPrompt p)=>Task.FromResult(Value);
        public Task SaveFieldAsync(GameEditorSavedFieldRequest r)=>Task.CompletedTask;
        public void ReportStatus(string message){}
        public void ShowError(string title,string message)=>throw new Exception(message);
        public Task<AdapterFieldValue> WriteFieldAsync(string key,string value){Writes++;LastKey=key;return Task.FromResult(adapter.WriteField(new(0,"","",DateTime.UtcNow),key,value));}
        public Task ReadSnapshotAsync<T>(Func<T> read,Action<T> apply){apply(read());return Task.CompletedTask;}
    }
}
