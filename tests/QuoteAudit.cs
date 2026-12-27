using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

internal static class QuoteAudit {
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Click(Button button){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    static void ExpireBubble(Widget widget){
        var t=typeof(Widget);
        t.GetField("idleDeadline",Private).SetValue(widget,TimeSpan.Zero);
        ((DispatcherTimer)t.GetField("bubbleIdle",Private).GetValue(widget)).Stop();
        var deadline=(TimeSpan)t.GetField("idleDeadline",Private).GetValue(widget);
        var elapsed=((System.Diagnostics.Stopwatch)t.GetField("lifetime",Private).GetValue(widget)).Elapsed;
        if(deadline-elapsed<=TimeSpan.Zero)t.GetMethod("Collapse",Private).Invoke(widget,null);
    }
    internal static void Run(){
        string folder=Path.Combine(Path.GetTempPath(),"qb-quote-audit-"+Guid.NewGuid().ToString("N"));
        string path=Path.Combine(folder,"quotes.txt");
        string assets=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\assets"));
        try{
            Directory.CreateDirectory(folder);
            // 1. Legacy quotes.txt upgrade & compatibility
            const string legacy="极其极其极其极其",revised="极其极其极其极其极其";
            File.WriteAllLines(path,new[]{"第一句",legacy,"第三句"});
            var migrated=new QuoteBook(path);
            Check(migrated.Lines.SequenceEqual(new[]{"第一句",revised,"第三句"}),"Upgrade legacy saved default phrase once");
            File.WriteAllLines(path,new[]{"自定义句"});
            Check(new QuoteBook(path).Lines.SequenceEqual(new[]{"自定义句"}),"Keep removed built-ins removed");
            File.Delete(path);

            // 2. Dynamic variables, weighted non-repeating selection, image import & cleanup
            string formatted=QuoteBook.FormatText("今天由 {model} 扛反重力，5h剩 {5h}，周剩 {week}",
                new QuoteContext{ModelName="Gemini 4 Neon",FiveHourRemaining="82%",WeeklyRemaining="91%"});
            Check(formatted=="今天由 Gemini 4 Neon 扛反重力，5h剩 82%，周剩 91%","FormatText substitutes model/5h/week variables");
            string missingCtx=QuoteBook.FormatText("5h:{5h} week:{week}",new QuoteContext{ModelName="Neon"});
            Check(missingCtx=="5h:暂无数据 week:暂无数据","FormatText uses 暂无数据 when quota values are unavailable");
            var richBook=new QuoteBook(path);
            Check(richBook.Items.Count>=20 && richBook.Items.Any(i=>i.IsImage) && richBook.Items.Any(i=>i.Weight<=3),
                "Built-in Hakimi pack includes weighted rare easter eggs and image stickers");
            foreach(var imgItem in richBook.Items.Where(i=>i.IsImage)){
                string resolved=richBook.ResolveImagePath(imgItem.Image,assets);
                Check(!string.IsNullOrEmpty(resolved) && File.Exists(resolved),"Built-in sticker asset exists: "+imgItem.Image);
            }
            var weightedTest=new QuoteBook(Path.Combine(folder,"weighted.txt"));
            weightedTest.SaveItems(new[]{
                new QuoteItem{Text="高频",Weight=90,Size=QuoteSize.Large},
                new QuoteItem{Text="稀有",Weight=1,Size=QuoteSize.Small}
            });
            string prev=null;
            for(int i=0;i<8;i++){
                var picked=weightedTest.PickItem();
                Check(picked!=null && picked.Text!=prev,"Weighted pick never repeats consecutively when >=2 items");
                prev=picked.Text;
            }
            string importedRef=richBook.ImportImage(Path.Combine(assets,"logo.png"));
            Check(importedRef.StartsWith("user:",StringComparison.OrdinalIgnoreCase),"ImportImage stores managed user sticker");
            richBook.SaveItems(new[]{new QuoteItem{Text="带图",Weight=10,Size=QuoteSize.Small,Image=importedRef}});
            string importedPath=richBook.ResolveImagePath(importedRef,assets);
            Check(!string.IsNullOrEmpty(importedPath) && File.Exists(importedPath),"Imported sticker resolves cleanly");
            // Unmanaged user files in quote-images must never be deleted by CleanupUnusedUserImages,
            // and arbitrary absolute paths outside managed directories must be rejected.
            string unmanagedImg=Path.Combine(Path.GetDirectoryName(importedPath),"custom-keep.png");
            File.WriteAllBytes(unmanagedImg,new byte[]{1,2,3,4});
            string outsideImg=Path.Combine(folder,"outside.png");
            File.Copy(Path.Combine(assets,"logo.png"),outsideImg,true);
            Check(richBook.ResolveImagePath(outsideImg,assets)==null,"ResolveImagePath rejects arbitrary absolute path outside managed dirs");
            richBook.SaveItems(new[]{new QuoteItem{Text="纯字",Weight=10,Size=QuoteSize.Large}});
            Check(!File.Exists(importedPath),"Saving without an imported sticker cleans up unused image");
            Check(File.Exists(unmanagedImg),"CleanupUnusedUserImages preserves non-GUID files placed manually");
            File.Delete(unmanagedImg);
            File.Delete(outsideImg);
            foreach(string f in Directory.GetFiles(folder))File.Delete(f);

            // 3. Widget + QuoteEditor end-to-end integration
            using(var widget=new Widget(null,w=>new Quota.Balance{Error="test"},Path.Combine(folder,"appearance.txt"))){
                var t=typeof(Widget);
                Func<string,object> field=name=>t.GetField(name,Private).GetValue(widget);
                ((DispatcherTimer)field("tick")).Stop();
                var cat=(Button)((Canvas)widget.Child).Children[0];
                var book=(QuoteBook)field("quotes");
                int builtInCount=book.Items.Count;
                Check(builtInCount>=20,"Widget loads new Hakimi built-in quote pack");

                var manage=cat.ContextMenu.Items.OfType<MenuItem>().Single(m=>Equals(m.Header,"管理自动语录"));
                manage.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                var editor=(QuoteEditor)field("quoteEditor");
                var list=(ListBox)typeof(QuoteEditor).GetField("list",Private).GetValue(editor);
                var input=(TextBox)typeof(QuoteEditor).GetField("input",Private).GetValue(editor);
                var weightBox=(TextBox)typeof(QuoteEditor).GetField("weightBox",Private).GetValue(editor);
                var add=(Button)typeof(QuoteEditor).GetField("add",Private).GetValue(editor);
                var saveEdit=(Button)typeof(QuoteEditor).GetField("saveEdit",Private).GetValue(editor);
                var remove=(Button)typeof(QuoteEditor).GetField("remove",Private).GetValue(editor);

                if(!SystemParameters.HighContrast){
                    foreach(bool dark in new[]{true,false}){
                        t.GetMethod("ApplyMenuTheme",Private).Invoke(widget,new object[]{dark});
                        list.SelectedIndex=0;editor.UpdateLayout();
                        var item=(ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
                        var row=(Border)item.Template.FindName("Row",item);
                        Check(editor.Background.ToString()==(dark?"#FF1E1F20":"#FFF8F9FA") && row.Background.ToString()==(dark?"#FF334357":"#FFE8F0FE"),
                            "Editor colors must follow the menu palette");
                        Check(input.Template.FindName("PART_ContentHost",input)!=null,"Themed input needs a native editing surface");
                    }
                }

                // Edit first item's weight and text in place
                list.SelectedIndex=0;
                input.Text="  编辑后的猫猫梗  ";
                weightBox.Text="7";
                Click(saveEdit);
                Check(new QuoteBook(path).Items[0].Text=="编辑后的猫猫梗" && new QuoteBook(path).Items[0].Weight==7,
                    "In-place editing must persist updated text and weight");

                // Add a new quote and delete all prior entries
                input.Text="  新的一句！  ";weightBox.Text="15";Click(add);
                Check(new QuoteBook(path).Items.Last().Text=="新的一句！" && new QuoteBook(path).Items.Last().Weight==15,
                    "Adding must persist trimmed text and weight");
                for(int i=0;i<builtInCount;i++){list.SelectedIndex=0;Click(remove);}
                editor.Close();
                Check(new QuoteBook(path).Lines.SequenceEqual(new[]{"新的一句！"}),"Deleting built-ins must persist");

                // Verify 1-2-3 click cycle on mascot (Quota -> Quote -> Close) AND clicking bubble directly (Observer 3-step loop)
                Click(cat);Check((bool)field("balanceBubble"),"First click shows quota");
                Click(cat);Check((bool)field("quoteBubble") && ((TextBlock)field("message")).Text=="新的一句！","Second click on mascot switches directly to quote");
                var message=(TextBlock)field("message");
                Check(message.FontFamily.Source==BalanceCard.BubbleFont.Source && message.Foreground.ToString()=="#FF283870",
                    "Quote uses indigo bubble font");
                Click(cat);
                Check(!(bool)field("expanded") && ((UIElement)field("bubble")).Visibility==Visibility.Collapsed,"Third click closes quote");

                var bubbleEl=(UIElement)field("bubble");
                Click(cat);Check((bool)field("balanceBubble"),"First click opens balance before bubble-click test");
                bubbleEl.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
                    RoutedEvent=UIElement.MouseLeftButtonUpEvent});
                Check((bool)field("quoteBubble") && message.Text=="新的一句！","Clicking balance bubble directly switches to quote");
                bubbleEl.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
                    RoutedEvent=UIElement.MouseLeftButtonUpEvent});
                Check(!(bool)field("expanded") && bubbleEl.Visibility==Visibility.Collapsed,"Clicking quote bubble directly closes bubble");

                // Verify exclusive model tag isolation (Neon never gets Helium/Carbon lines; Orchestrator+Neon gets both)
                book.SaveItems(new[]{
                    new QuoteItem{Text="通用喵",Weight=5,Size=QuoteSize.Medium},
                    new QuoteItem{Text="氖专属喵",Weight=10,Size=QuoteSize.Medium,ModelTag="Neon"},
                    new QuoteItem{Text="氦专属喵",Weight=10,Size=QuoteSize.Medium,ModelTag="Helium"},
                    new QuoteItem{Text="碳专属喵",Weight=10,Size=QuoteSize.Medium,ModelTag="Carbon"},
                    new QuoteItem{Text="总控专属喵",Weight=10,Size=QuoteSize.Medium,ModelTag="Orchestrator"}
                });
                bool sawNeon=false;
                for(int i=0;i<40;i++){
                    var p=book.PickItem("Gemini 4 Neon High",null);
                    Check(p.Text!="氦专属喵" && p.Text!="碳专属喵" && p.Text!="总控专属喵","Neon must never pick another model's exclusive quote");
                    if(p.Text=="氖专属喵")sawNeon=true;
                }
                Check(sawNeon,"Neon must surface its own exclusive quotes");
                bool sawOrch=false,sawSubNeon=false;
                for(int i=0;i<60;i++){
                    var p=book.PickItem("Orchestrator Gemini Neon High",null);
                    Check(p.Text!="氦专属喵" && p.Text!="碳专属喵","Orchestrator Neon must not leak Helium/Carbon quotes");
                    if(p.Text=="总控专属喵")sawOrch=true;
                    if(p.Text=="氖专属喵")sawSubNeon=true;
                }
                Check(sawOrch && sawSubNeon,"Orchestrator Neon can surface both Orchestrator and Neon exclusive quotes");
                Check(new QuoteBook(path).Items.Any(i=>i.NormalizedModelTag=="Neon"),"ModelTag persists across quotes.v3.json reload");

                book.SaveItems(new[]{
                    new QuoteItem{Text="小字委屈喵",Weight=10,Size=QuoteSize.Small},
                    new QuoteItem{Text="贴图彩蛋",Weight=10,Size=QuoteSize.Small,Image="quotes/hakimi-proud.png"}
                });

                // Verify sticker image bubble renders cleanly and gracefully falls back if missing
                var showQuote=t.GetMethod("ShowQuote",Private,null,new[]{typeof(QuoteItem)},null);
                showQuote.Invoke(widget,new object[]{new QuoteItem{Text="好模型！",Weight=5,Size=QuoteSize.Small,Image="quotes/hakimi-proud.png"}});
                var bubbleContent=(Viewbox)field("bubbleContent");
                Check((bool)field("quoteBubble") && bubbleContent.Child is StackPanel && ((StackPanel)bubbleContent.Child).Children.OfType<Image>().Any(),
                    "Sticker quote renders Image inside thought bubble");
                showQuote.Invoke(widget,new object[]{new QuoteItem{Text="降级文字",Weight=5,Size=QuoteSize.Medium,Image="quotes/nonexistent.png"}});
                Check(bubbleContent.Child==message && message.Text=="降级文字" && message.FontSize==16.5,
                    "Missing sticker falls back cleanly to formatted caption text");

                // Reset and verify expire + empty book behavior
                ExpireBubble(widget);
                Check(!(bool)field("expanded") && message.FontSize==14 && message.FontWeight==FontWeights.Normal,
                    "Collapse restores default message typography");
                book.SaveItems(new QuoteItem[0]);
                Click(cat);
                Check((bool)field("balanceBubble") && new QuoteBook(path).PickItem()==null,"Empty list shows quota and stays empty across restarts");
                Click(cat);
                Check(!(bool)field("expanded") && !(bool)field("quoteBubble"),"Second click with empty quote list closes bubble cleanly");
            }
        }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
}
