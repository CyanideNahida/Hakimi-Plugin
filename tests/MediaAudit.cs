using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class MediaAudit {
    static void CheckPortraitColors(ImageSource portrait,string model,bool pressed){
        string file=model.ToLowerInvariant()+(pressed?".pressed.png":".png");
        var uri=new Uri(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","assets",file));
        var original=new FormatConvertedBitmap(new BitmapImage(uri),PixelFormats.Bgra32,null,0);
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.DrawImage(portrait,new Rect(original.PixelWidth-portrait.Width,original.PixelHeight-portrait.Height,portrait.Width,portrait.Height));
        }
        var frame=new RenderTargetBitmap(original.PixelWidth,original.PixelHeight,96,96,PixelFormats.Pbgra32);
        frame.Render(visual);
        // Source-sheet coordinates on both shoulders, the chest and the lower hem.
        foreach(int[] p in new[]{new[]{701,1191},new[]{989,1190},new[]{842,1210},new[]{854,1247},new[]{1030,1247}}){
            var rect=new Int32Rect(p[0],p[1],1,1);
            var source=new byte[4];var actual=new byte[4];
            original.CopyPixels(rect,source,4,0);frame.CopyPixels(rect,actual,4,0);
            if(actual[3]!=255 || !source.SequenceEqual(actual))
                throw new Exception(file+" lost original color at "+p[0]+","+p[1]);
        }
        var outside=new byte[4];
        frame.CopyPixels(new Int32Rect(380,655,1,1),outside,4,0);
        if(outside[3]!=0)throw new Exception(file+" contains the detached speech-bubble dot");
    }
    static byte[] HeliumPixels(ImageSource portrait){
        var image=portrait as BitmapSource;
        if(image==null || image.PixelWidth!=512 || image.PixelHeight!=512 || image.Width!=512 || image.Height!=512 || !image.IsFrozen)
            throw new Exception("Helium must be a frozen, centered 512x512 sprite");
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())dc.DrawImage(image,new Rect(0,0,512,512));
        var rendered=new RenderTargetBitmap(512,512,96,96,PixelFormats.Pbgra32);
        rendered.Render(visual);
        var result=new byte[512*512*4];
        rendered.CopyPixels(result,512*4,0);
        return result;
    }
    static void CheckHeliumFrames(ImageSource idle,ImageSource pressed){
        var a=HeliumPixels(idle);
        var b=HeliumPixels(pressed);
        int left=0,right=0;
        for(int y=0;y<512;y++)for(int x=0;x<512;x++){
            int i=(y*512+x)*4;
            if(a[i+3]!=b[i+3])throw new Exception("Helium pressed alpha mismatch");
            if(a[i]==b[i] && a[i+1]==b[i+1] && a[i+2]==b[i+2])continue;
            if(x>=143 && x<=261 && y>=270 && y<=358 && !(y>=349 && x<184))left++;
            else if(x>=287 && x<=392 && y>=272 && y<=360)right++;
            else throw new Exception("Helium moved outside eye regions at "+x+","+y);
        }
        if(left<1000 || right<1000 || a[3]!=0 || a[(511*512+256)*4+3]<240)
            throw new Exception("Helium needs two distinct eye edits and a bottom-aligned transparent portrait");
    }
    static void CheckAppearanceMenu(string folder){
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        string preference=Path.Combine(folder,"appearance.txt");
        using(var widget=new Widget(null,Quota.Read,preference)){
            var button=(Button)((Canvas)widget.Child).Children[0];
            var portrait=(Image)button.Content;
            var menu=button.ContextMenu.Items.OfType<MenuItem>().Single(m=>Equals(m.Header,"角色形象"));
            var choices=menu.Items.Cast<MenuItem>().ToArray();
            var expectedTags=new string[]{null,"Gemini","Helium","Hydrogen","Neon","Carbon","Argon","Roll"};
            if(!choices.Select(c=>c.Tag as string).SequenceEqual(expectedTags))throw new Exception("Incorrect character menu");
            // Verify Argon displays official deprecation badge & Roll displays chroma shuffle badge
            int argon=Array.IndexOf(expectedTags,"Argon");
            int carbon=Array.IndexOf(expectedTags,"Carbon");
            int roll=Array.IndexOf(expectedTags,"Roll");
            var argonHeader=choices[argon].Header as StackPanel;
            if(argonHeader==null || !argonHeader.Children.OfType<Border>().Any(b=>((TextBlock)b.Child).Text=="官方已下架"))
                throw new Exception("Argon menu item must display 官方已下架 badge");
            var rollHeader=choices[roll].Header as StackPanel;
            if(rollHeader==null || !rollHeader.Children.OfType<TextBlock>().Any(t=>t.Text=="Roll"))
                throw new Exception("Roll menu item must display Roll title");
            var widths=new double[roll];
            var media=(MascotMedia)typeof(Widget).GetField("media",flags).GetValue(widget);
            for(int i=1;i<roll;i++){
                string tag=expectedTags[i];
                widget.SetSelectedModel(i==1?null:tag=="Helium"?"Gemini Helium":"Gemini 4 "+tag+" High");
                widths[i]=portrait.Source.Width;
                var idle=portrait.Source;
                bool checkColors=tag=="Hydrogen" || tag=="Carbon";
                if(checkColors)CheckPortraitColors(idle,tag,false);
                media.SetPressed(true);
                if(checkColors)CheckPortraitColors(portrait.Source,tag,true);
                if(tag=="Helium")CheckHeliumFrames(idle,portrait.Source);
                if(portrait.Source==idle || portrait.Source.Width!=idle.Width || portrait.Source.Height!=idle.Height)
                    throw new Exception(tag+" needs a matching pressed portrait with the same bounds");
                media.SetPressed(false);
                if(portrait.Source!=idle)throw new Exception("Release must restore the exact idle image");
                if(tag=="Helium"){
                    string hostLabel=ModelSelectorEvents.ModelName("Select model, current: Gemini Helium High. Applies to /btw and messages sent after this turn");
                    if(hostLabel!="Gemini Helium High")throw new Exception("Unexpected host Helium accessibility label");
                    foreach(string alias in new[]{hostLabel,"Helium","Gemini Helium Low","Gemini Helium (Medium)","Gemini Helium High",
                        "Gemini Helium Extra","Gemini Helium (Extra High)","Gemini 4 Helium XHigh","models/gemini-helium-xhigh",
                        "Gemini Helium 高","Gemini Helium 超高","Gemini Helium（极高）","Orchestrator Gemini Helium 高"}){
                        widget.SetSelectedModel(alias);
                        if(portrait.Source!=idle)throw new Exception("Helium alias missed: "+alias);
                    }
                }else if(i>1){
                    foreach(string alias in new[]{"Gemini "+tag+" High","Gemini "+tag+" (Extra High)","models/gemini-"+tag.ToLowerInvariant()+"-high",
                        "Orchestrator Gemini "+tag+" High","Orchestrator ("+tag+")","Orchestrator · Gemini "+tag+" · High",
                        "models/gemini-pro-orchestrator-"+tag.ToLowerInvariant(),
                        "Gemini "+tag+" 高","Gemini "+tag+" 中","Gemini "+tag+"（超高）","Orchestrator Gemini "+tag+" 高"}){
                        widget.SetSelectedModel(alias);
                        if(portrait.Source!=idle)throw new Exception(tag+" alias missed: "+alias);
                    }
                }
            }
            if(widths.Skip(1).Distinct().Count()<4)throw new Exception("Expected distinct built-in sprites including Neon");
            for(int i=1;i<roll;i++){
                string tag=expectedTags[i];
                choices[i].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                var idle=portrait.Source;
                media.SetPressed(true);
                var pressed=portrait.Source;
                if(tag=="Helium"){
                    CheckHeliumFrames(idle,pressed);
                    if(File.ReadAllText(preference).Trim()!="Helium")throw new Exception("Pinned Helium must persist by name");
                    using(var restored=new Widget(null,Quota.Read,preference)){
                        typeof(Widget).GetMethod("LoadAppearance",flags).Invoke(restored,null);
                        restored.SetSelectedModel("Gemini 4 Carbon High");
                        var restoredButton=(Button)((Canvas)restored.Child).Children[0];
                        if(!HeliumPixels(((Image)restoredButton.Content).Source).SequenceEqual(HeliumPixels(idle)))
                            throw new Exception("Pinned Helium lost on restart");
                    }
                }
                widget.SetSelectedModel("Gemini 4 Hydrogen Medium");
                widget.SetSelectedModel(null); // Host reattaches.
                widget.SetSelectedModel("Gemini 4 Carbon High");
                if(portrait.Source!=pressed || pressed==idle)throw new Exception("Press must use the pinned portrait");
                button.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
                    RoutedEvent=System.Windows.Input.Mouse.LostMouseCaptureEvent});
                if(portrait.Source!=idle)throw new Exception("Losing capture must restore the pinned portrait");
                if(portrait.Source.Width!=widths[i] || !choices[i].IsChecked || choices.Count(c=>c.IsChecked)!=1)
                    throw new Exception("Pinned "+tag+" must survive model changes");
            }
            using(var restarted=new Widget(null,Quota.Read,preference)){
                typeof(Widget).GetMethod("LoadAppearance",flags).Invoke(restarted,null);
                var other=(Button)((Canvas)restarted.Child).Children[0];
                if(((Image)other.Content).Source.Width!=widths[argon])throw new Exception("Pinned skin lost on restart");
            }
            // Test Roll chroma roulette: non-repeating switch across assets/chroma/ and persistence across restart
            choices[roll].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            string firstRoll=File.ReadAllText(preference).Trim();
            if(!firstRoll.StartsWith("chroma:",StringComparison.OrdinalIgnoreCase) || !choices[roll].IsChecked)
                throw new Exception("Roll must select and persist a chroma skin");
            choices[roll].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            string secondRoll=File.ReadAllText(preference).Trim();
            if(secondRoll==firstRoll || !secondRoll.StartsWith("chroma:",StringComparison.OrdinalIgnoreCase))
                throw new Exception("Consecutive Roll clicks must switch to a different chroma skin");
            using(var restartedRoll=new Widget(null,Quota.Read,preference)){
                typeof(Widget).GetMethod("LoadAppearance",flags).Invoke(restartedRoll,null);
                string reloadedPinned=(string)typeof(Widget).GetField("pinnedName",flags).GetValue(restartedRoll);
                if(reloadedPinned!=secondRoll)throw new Exception("Rolled chroma skin lost on restart");
            }
            var chromaSkins=media.ListChromaSkins();
            if(chromaSkins.Length<5)throw new Exception("Expected all chroma skins in assets/chroma");
            foreach(string chromaFile in chromaSkins){
                media.Select(null,"chroma:"+chromaFile);
                var chromaIdle=portrait.Source;
                media.SetPressed(true);
                if(portrait.Source==chromaIdle || portrait.Source.Width!=chromaIdle.Width || portrait.Source.Height!=chromaIdle.Height)
                    throw new Exception(chromaFile+" needs a matching pressed portrait with the same bounds");
                media.SetPressed(false);
                if(portrait.Source!=chromaIdle)throw new Exception("Release must restore idle chroma image for "+chromaFile);
            }
            choices[argon].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            File.SetLastWriteTimeUtc(preference,DateTime.UtcNow.AddDays(-2));
            var savedAt=File.GetLastWriteTimeUtc(preference);
            choices[argon].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if(File.GetLastWriteTimeUtc(preference)!=savedAt || !choices[argon].IsChecked)
                throw new Exception("Re-selecting a saved skin must retain the checkmark without rewriting the file");
            choices[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if(portrait.Source.Width!=widths[carbon] || !choices[0].IsChecked || File.ReadAllText(preference)!="auto")
                throw new Exception("Following models must immediately restore the current model and persist");
            using(var locked=new FileStream(preference,FileMode.Open,FileAccess.Read,FileShare.None)){
                choices[1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if(!choices[1].IsChecked || portrait.Source.Width!=widths[1])
                    throw new Exception("A failed save must keep the current session's choice");
            }
            choices[1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if(File.ReadAllText(preference)!="Gemini")throw new Exception("Re-selecting a previously unsaved skin must retry");
        }
    }
    static void CheckPointerSounds(){
        var assets=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\assets");
        var media=new MascotMedia(assets,new Image());
        var played=new System.Collections.Generic.List<string>();
        var sounds=new PointerSounds(media,(file,fallback)=>played.Add(Path.GetFileName(file)));
        int limit=PointerSounds.HoldMilliseconds;
        sounds.Down(100);sounds.Up(100+limit-1,false);
        sounds.Down(500);sounds.Up(500+limit,false);
        sounds.Down(900);sounds.StartHold();sounds.Up(920,true);
        sounds.Down(1200);sounds.Cancel();sounds.Up(1250,false);
        if(!played.SequenceEqual(new[]{"tap.wav","press.wav","release.wav","press.wav","release.wav"}))
            throw new Exception("Tap, hold boundary, drag and capture cancellation must select exactly one sound sequence");
        sounds.Down(Environment.TickCount);
        var frame=new System.Windows.Threading.DispatcherFrame();
        var timeout=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(limit+100)};
        timeout.Tick+=(s,e)=>{timeout.Stop();frame.Continue=false;};timeout.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        if(played.Count!=6 || played.Last()!="press.wav")throw new Exception("Holding must start the press before release");
        sounds.Up(Environment.TickCount,false);
        if(played.Count!=7 || played.Last()!="release.wav")throw new Exception("Hold must release exactly once");
    }
    static void CheckGestureAudio(){
        using(var started=new AutoResetEvent(false))
        using(var finishPress=new AutoResetEvent(false))
        using(var released=new AutoResetEvent(false))
        using(var audio=new GestureAudio((path,cancelled)=>{
            if(path=="press"){started.Set();return finishPress.WaitOne(2000);}
            released.Set();return true;
        },()=>{})){
            audio.Enqueue("press");
            if(!started.WaitOne(2000))throw new Exception("Press did not start on mouse down");
            audio.Enqueue("release");
            if(released.WaitOne(30))throw new Exception("Quick tap overlapped its press");
            finishPress.Set();
            if(!released.WaitOne(2000))throw new Exception("Queued release was lost");
            audio.Enqueue("press");
            if(!started.WaitOne(2000))throw new Exception("Second press was lost");
            finishPress.Set();
            if(released.WaitOne(60))throw new Exception("Hold played release before mouse up");
            audio.Enqueue("release");
            if(!released.WaitOne(2000))throw new Exception("Release after a hold was lost");
        }
    }
    static void CheckRapidClicks(){
        var played=new System.Collections.Generic.List<string>();
        using(var started=new ManualResetEvent(false))
        using(var unblock=new ManualResetEvent(false))
        using(var finished=new ManualResetEvent(false))
        using(var audio=new GestureAudio((path,cancelled)=>{
            played.Add(path);
            if(path=="old"){
                started.Set();
                if(!unblock.WaitOne(2000) || !cancelled())throw new Exception("Old gesture was not cancelled");
                return false;
            }
            if(path=="release")finished.Set();
            return true;
        },()=>played.Add("reset"))){
            audio.BeginGesture();audio.Enqueue("old","obsolete fallback");
            if(!started.WaitOne(2000))throw new Exception("First gesture did not start");
            for(int i=0;i<50;i++){audio.BeginGesture();audio.Enqueue("tap");}
            audio.BeginGesture();audio.Enqueue("press");audio.Enqueue("release");
            unblock.Set();
            if(!finished.WaitOne(2000) || !played.SequenceEqual(new[]{"reset","old","reset","press","release"}))
                throw new Exception("Repeated clicks must discard stale clips and reset the device before the final gesture");
        }
    }
    internal static void Run(){
        CheckGestureAudio();CheckRapidClicks();CheckPointerSounds();
        string assets=Path.Combine(Path.GetTempPath(),"quota-buddy-media-audit-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(assets);
        try{
            CheckAppearanceMenu(assets);
            string fallback=Path.Combine(assets,"default.wav"),special=Path.Combine(assets,"special.wav");
            File.WriteAllBytes(fallback,new byte[0]);
            File.WriteAllBytes(special,new byte[0]);
            File.WriteAllText(Path.Combine(assets,"mascots.json"),@"{
                ""Default"":{""clickSound"":""default.wav""},
                ""models"":{
                    ""broken"":42,
                    ""duplicate"":{""CLICKsound"":""missing.wav"",""clickSound"":""special.wav""},
                    ""good"":{""clickSound"":""special.wav""},
                    ""partial"":{""image"":[""mistyped""],""clickSound"":""special.wav""}
                }
            }");
            var original=new DrawingImage();
            var image=new Image{Source=original};
            var media=new MascotMedia(assets,image);
            if(media.ClickSoundPath!=fallback)throw new Exception("invalid model erased the default sound");
            media.Select("duplicate");
            if(media.ClickSoundPath!=special)throw new Exception("Prefer the canonical field when custom profile casing is mixed");
            media.Select("Good");
            if(media.ClickSoundPath!=special)throw new Exception("invalid model erased another model");
            media.Select("unknown","good");
            if(media.ClickSoundPath!=fallback)throw new Exception("pinning a portrait changed the active model sound");
            media.Select(null);
            media.Select("good Medium");
            if(media.ClickSoundPath!=special)throw new Exception("model effort suffix blocks mascot selection");
            media.Select(null);
            media.Select("good XHigh");
            if(media.ClickSoundPath!=special)throw new Exception("XHigh effort suffix must resolve mapped mascot");
            foreach(string suffix in new[]{"Extra","(Extra)","Extreme High","Extra High","Ex High","X-High","Med","(Extreme High)","(High)"}){
                media.Select(null);
                media.Select("good "+suffix);
                if(media.ClickSoundPath!=special)throw new Exception("Effort suffix '"+suffix+"' must resolve mapped mascot");
                if(MascotMedia.StripEffortSuffix("Gemini 4 Neon "+suffix)!="Gemini 4 Neon")
                    throw new Exception("StripEffortSuffix failed for '"+suffix+"'");
            }
            media.Select("partial");
            if(image.Source!=original || media.ClickSoundPath!=special)throw new Exception("invalid image erased valid sound");
        }finally{
            foreach(string file in Directory.GetFiles(assets))File.Delete(file);
            Directory.Delete(assets);
        }
    }
}
