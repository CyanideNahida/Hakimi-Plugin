using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal static class SoundAudit {
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Save(CustomSounds settings,bool enabled,SoundClip down,SoundClip up){
        Task.Run(()=>settings.SaveAsync(enabled,down,up,CancellationToken.None)).GetAwaiter().GetResult();
    }
    static void CheckDeviceInvalidation(){
        var events=new List<string>();
        using(var started=new ManualResetEvent(false))
        using(var resume=new ManualResetEvent(false))
        using(var finished=new ManualResetEvent(false))
        using(var audio=new GestureAudio((path,cancelled)=>{
            if(path=="old"){
                started.Set();
                if(resume.WaitOne(2000) && cancelled())events.Add("cancelled");
                return false;
            }
            events.Add(path);
            if(path=="new")finished.Set();
            return true;
        },()=>{},()=>events.Add("close"))){
            audio.Enqueue("old","stale fallback");
            Check(started.WaitOne(2000),"GestureAudio must start the old clip");
            audio.Enqueue("stale release");
            audio.InvalidateDevice();
            audio.BeginGesture(); // A fresh press must not downgrade the queued close to a reset.
            audio.Enqueue("new");
            resume.Set();
            Check(finished.WaitOne(2000) && events.SequenceEqual(new[]{"cancelled","close","new"}),
                "Invalidation must cancel old playback, close on the worker and play the next clip without stale audio");
        }
    }
    static void CheckToastBlocked(){
        var ids=new[]{"primary","secondary"};
        var blocked=new COMException("Notifications blocked",unchecked((int)0x803E0111));
        int attempts=0,fallbacks=0;
        bool sent=DesktopAlert.DispatchWithFallback(ids,(id,fail)=>{
            attempts++;throw blocked;
        },()=>fallbacks++,false);
        Check(!sent && attempts==1 && fallbacks==1,"Blocked Show must fall back once without retrying another AppId");

        attempts=fallbacks=0;
        Action<Exception> failed=null;
        sent=DesktopAlert.DispatchToastWithFallback(ids,(id,fail)=>{
            attempts++;failed=fail;return true;
        },()=>fallbacks++,false);
        Check(sent && failed!=null && fallbacks==0,"Accepted Toast waits for a Failed event");
        failed(blocked);failed(blocked);
        Check(attempts==1 && fallbacks==1,"Blocked Failed events must skip AppId retry and fire fallback only once");

        attempts=fallbacks=0;
        sent=DesktopAlert.DispatchToastWithFallback(ids,(id,fail)=>{
            attempts++;fail(blocked);return true;
        },()=>fallbacks++,false);
        Check(!sent && attempts==1 && fallbacks==1,"A blocked Failed event during Show must also short-circuit retries");

        attempts=fallbacks=0;
        sent=DesktopAlert.DispatchToastWithFallback(ids,(id,fail)=>{
            attempts++;
            if(id==ids[0])fail(new COMException("Other failure",unchecked((int)0x80004005)));
            return true;
        },()=>fallbacks++,false);
        Check(sent && attempts==2 && fallbacks==0,"Other Toast errors must still try the second AppId");

        attempts=fallbacks=0;
        sent=DesktopAlert.DispatchToastWithFallback(ids,(id,fail)=>{
            attempts++;failed=fail;return true;
        },()=>fallbacks++,false);
        var firstFailure=failed;
        firstFailure(new InvalidOperationException());
        firstFailure(blocked);
        Check(sent && attempts==2 && fallbacks==0,"A delayed retryable failure starts exactly one secondary send");
        failed(blocked);
        Check(fallbacks==1,"A blocked secondary send fires the fallback once");
    }
    internal static void Run(){
        CheckDeviceInvalidation();
        CheckToastBlocked();
        string folder=Path.Combine(Path.GetTempPath(),"qb-sound-audit-"+Guid.NewGuid().ToString("N"));
        var assets=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\assets"));
        try{
            Directory.CreateDirectory(folder);
            string source=Path.Combine(folder,"自定义.wav");
            File.Copy(Path.Combine(assets,@"sounds\press.wav"),source);
            var original=new SoundClip(source,Path.GetFileName(source));
            var settings=new CustomSounds(Path.Combine(folder,"sounds"));
            Save(settings,true,original,original);
            var down=settings.Press;var up=settings.Release;
            Check(down.Path==up.Path && File.Exists(down.Path),"Two slots using the same source share one imported WAV");
            using(var output=new GestureOutput()){
                var samples=(byte[])typeof(GestureOutput).GetMethod("ReadClip",BindingFlags.NonPublic|BindingFlags.Instance)
                    .Invoke(output,new object[]{down.Path});
                Check(samples!=null && samples.Length>0 && samples.Length%4==0,"Imported PCM must use the fast sound path");
            }
            try{Save(settings,true,original,new SoundClip(Path.Combine(folder,"missing.mp3"),"missing.mp3"));throw new InvalidOperationException("Invalid file was accepted");}
            catch(FileNotFoundException){}
            Check(Directory.GetFiles(Path.Combine(folder,"sounds"),"*.wav").Length==1 && settings.Press==down,"Failed two-file import must roll back");
            File.Delete(source);
            var played=new List<string>();
            var media=new MascotMedia(assets,new Image());
            var pointer=new PointerSounds(media,(p,f)=>{if(settings.Enabled)Check(f==null,"Empty slot cannot fall back");played.Add(p);},settings);
            pointer.Down(100);Check(played.SequenceEqual(new[]{down.Path}),"Press must play immediately on a tap");
            pointer.Up(101,false);
            Check(played.SequenceEqual(new[]{down.Path,up.Path}),"Short tap must play press then release");
            Save(settings,true,null,up);played.Clear();
            Check(File.Exists(up.Path),"Clearing one slot must retain the other slot's file");
            pointer.Down(200);pointer.StartHold();Check(played.Count==0,"Empty press must be silent");
            pointer.Up(600,true);Check(played.SequenceEqual(new[]{up.Path}),"Release-only works on drag");
            Save(settings,true,up,null);played.Clear();
            pointer.Down(700);pointer.Up(710,false);
            Check(played.Count==1 && File.Exists(settings.Press.Path),"Press-only works after moving the source file");
            const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
            using(var widget=new Widget(null,w=>new Quota.Balance{Error="test"},Path.Combine(folder,"appearance.txt"))){
                var current=(CustomSounds)typeof(Widget).GetField("customSounds",flags).GetValue(widget);
                current.Load();
                Check(current.Enabled && current.Press.Name==original.Name && current.Release==null,"Saved choices must reload");
                var cat=(Button)((Canvas)widget.Child).Children[0];
                var item=cat.ContextMenu.Items.OfType<MenuItem>().Single(m=>Equals(m.Header,"自定义音效"));
                Action open=()=>item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Func<DockPanel> rootPanel=()=> (DockPanel)((SoundEditor)typeof(Widget).GetField("soundEditor",flags).GetValue(widget)).Content;
                Func<StackPanel> cardsPanel=()=> (StackPanel)rootPanel().Children.OfType<ScrollViewer>().Single().Content;
                open();
                var scroll=rootPanel().Children.OfType<ScrollViewer>().Single();
                Check(scroll.VerticalScrollBarVisibility==ScrollBarVisibility.Auto && scroll.HorizontalScrollBarVisibility==ScrollBarVisibility.Disabled,
                    "SoundEditor wraps slots and volume card in a vertical ScrollViewer");
                var rows=cardsPanel().Children.OfType<Border>().ToArray();
                var select=(DockPanel)((StackPanel)rows[0].Child).Children[1];
                var clear=select.Children.OfType<Button>().First(b=>Equals(b.Content,"清空"));
                clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Action<string> action=label=>rootPanel().Children.OfType<DockPanel>().Single().Children.OfType<Button>().Single(b=>Equals(b.Content,label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                action("保存自定义");settings.Load();played.Clear();
                pointer.Down(800);pointer.Up(810,false);
                Check(settings.Enabled && played.Count==0,"Save two empty slots for full silence");
                open();action("恢复默认");settings.Load();
                pointer.Down(900);pointer.Up(910,false);
                Check(!settings.Enabled && played.Count==1 && Path.GetFileName(played[0])=="tap.wav","Restore bundled tap audio");
                // Setting ONLY Question voice must also persist independently and keep default tap sound.
                Task.Run(()=>settings.SaveAsync(true,null,null,null,null,new SoundClip(Path.Combine(assets,@"sounds\press.wav"),"ask.wav"),CancellationToken.None)).GetAwaiter().GetResult();
                var reloadedQ=new CustomSounds(Path.Combine(folder,"sounds"));
                reloadedQ.Load();
                Check(reloadedQ.Enabled && reloadedQ.Question!=null && reloadedQ.Question.Name=="ask.wav" && reloadedQ.Approval==null,
                    "Question voice slot persists independently from Approval slot");
                var qOnlyPlayed=new List<string>();
                var qOnlyPointer=new PointerSounds(media,(p,f)=>qOnlyPlayed.Add(p),reloadedQ);
                qOnlyPointer.Down(970);qOnlyPointer.Up(980,false);
                Check(qOnlyPlayed.Count==1 && Path.GetFileName(qOnlyPlayed[0])=="tap.wav",
                    "Question-only voice config must preserve default tap sound");
                // Setting ONLY TurnComplete voice must preserve default tap/click gesture sound and strip JUNK WAV chunks cleanly.
                Task.Run(()=>settings.SaveAsync(true,null,null,new SoundClip(Path.Combine(assets,@"sounds\press.wav"),"done.wav"),null,CancellationToken.None)).GetAwaiter().GetResult();
                var voiceOnlyPlayed=new List<string>();
                var voiceOnlyPointer=new PointerSounds(media,(p,f)=>voiceOnlyPlayed.Add(p),settings);
                voiceOnlyPointer.Down(950);voiceOnlyPointer.Up(960,false);
                Check(settings.Enabled && settings.TurnComplete!=null && voiceOnlyPlayed.Count==1 && Path.GetFileName(voiceOnlyPlayed[0])=="tap.wav",
                    "Voice-only custom config must keep default tap sound");
                byte[] canonical=DesktopAlert.NormalizeToCanonicalPcmWav(settings.TurnComplete.Path);
                Check(canonical!=null && canonical.Length>44 && BitConverter.ToInt32(canonical,16)==16 && BitConverter.ToInt16(canonical,20)==1,
                    "NormalizeToCanonicalPcmWav produces standard 44-byte PCM WAV header");
                GestureOutput.Format format;
                int dataLength;
                Check(DesktopAlert.TryParseCanonicalPcm(canonical,out format,out dataLength) &&
                    format.tag==1 && format.rate==48000 && format.channels==2 && format.bits==16 &&
                    format.align==4 && format.bytesPerSecond==192000 && dataLength==canonical.Length-44,
                    "TurnComplete waveOut must use the exact 48 kHz stereo PCM format and omit the WAV header");
                Array.Resize(ref canonical,canonical.Length-4);
                Check(!DesktopAlert.TryParseCanonicalPcm(canonical,out format,out dataLength),
                    "waveOut must reject a truncated sample buffer before handing it to the driver");
                string orphanGuid=Path.Combine(folder,"sounds",Guid.NewGuid().ToString("N")+".wav");
                string keepUser=Path.Combine(folder,"sounds","keep-me.wav");
                File.WriteAllBytes(orphanGuid,new byte[]{1,2,3,4});
                File.WriteAllBytes(keepUser,new byte[]{1,2,3,4});
                settings.Load();
                Check(!File.Exists(orphanGuid) && File.Exists(keepUser),"Load cleans orphaned imported GUID WAVs while preserving unrelated files");
                // Transient lock on settings.txt must never trigger CleanupOrphans and wipe valid imported WAVs.
                string guardedGuid=Path.Combine(folder,"sounds",Guid.NewGuid().ToString("N")+".wav");
                File.WriteAllBytes(guardedGuid,new byte[]{1,2,3,4});
                string manifestPath=Path.Combine(folder,"sounds","settings.txt");
                using(var locked=new FileStream(manifestPath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                    var fresh=new CustomSounds(Path.Combine(folder,"sounds"));
                    fresh.Load();
                }
                Check(File.Exists(guardedGuid),"transient IOException reading settings.txt must not delete imported WAVs");
                // Malformed or truncated settings.txt (wrong line count or invalid header) must never delete imported WAVs.
                string malformedGuid=Path.Combine(folder,"sounds",Guid.NewGuid().ToString("N")+".wav");
                File.WriteAllBytes(malformedGuid,new byte[]{1,2,3,4});
                string savedManifest=File.ReadAllText(manifestPath);
                try{
                    File.WriteAllText(manifestPath,"custom\r\nonly-two-lines\r\n");
                    var broken=new CustomSounds(Path.Combine(folder,"sounds"));
                    broken.Load();
                    Check(!broken.Enabled && File.Exists(malformedGuid),"truncated settings.txt must not delete imported WAVs");
                    File.WriteAllText(manifestPath,"garbage\r\n\r\n\r\n\r\n\r\n");
                    broken.Load();
                    Check(!broken.Enabled && File.Exists(malformedGuid),"invalid header in settings.txt must not delete imported WAVs");
                }finally{
                    File.WriteAllText(manifestPath,savedManifest);
                    if(File.Exists(malformedGuid))File.Delete(malformedGuid);
                }
                // GestureAudio must survive a failing play/reset callback and keep processing subsequent clips.
                int audioAttempts=0;
                var resilientDone=new ManualResetEventSlim(false);
                using(var ga=new GestureAudio(
                    (p,c)=>{
                        audioAttempts++;
                        if(audioAttempts==1)throw new InvalidOperationException("simulated audio device fault");
                        resilientDone.Set();
                        return true;
                    },
                    ()=>{throw new InvalidOperationException("simulated reset fault");})){
                    ga.BeginGesture();
                    ga.Enqueue("bad.wav");
                    ga.Enqueue("good.wav");
                    Check(resilientDone.Wait(2000) && audioAttempts==2,"GestureAudio worker must recover from play/reset exceptions");
                }
                // TryInspectPcmWav accepts 16-bit PCM WAV (fast-path 48k stereo & fallback 44.1k mono) and rejects 8-bit PCM.
                bool fast48;
                Check(CustomSounds.TryInspectPcmWav(Path.Combine(assets,@"sounds\press.wav"),out fast48) && fast48,
                    "TryInspectPcmWav identifies 48kHz 16-bit stereo PCM fast path");
                // Master volume 0 must silence Windows Toast notifications too.
                int savedVol=DesktopAlert.GlobalVolumePercent;
                bool? observedToastSilent=null;
                var prevSink=DesktopAlert.TestToastSink;
                try{
                    DesktopAlert.TestToastSink=(t,b,s,tag)=>{observedToastSilent=s;};
                    DesktopAlert.GlobalVolumePercent=0;
                    DesktopAlert.ShowToastAsync("mute-test","body",null,false,"mute");
                    Check(observedToastSilent==true,"GlobalVolumePercent=0 must force Toast silent=true");
                    DesktopAlert.GlobalVolumePercent=50;
                    DesktopAlert.ShowToastAsync("loud-test","body",null,false,"loud");
                    Check(observedToastSilent==false,"GlobalVolumePercent>0 preserves requested Toast audio");
                }finally{
                    DesktopAlert.GlobalVolumePercent=savedVol;
                    DesktopAlert.TestToastSink=prevSink;
                }
                // Verify AlertSettings SoundVolume persistence & clamping, plus PCM WAV & arbitrary-rate GestureOutput volume scaling.
                string alertsFile=Path.Combine(folder,"alerts-vol.txt");
                var volSettings=new AlertSettings{SoundVolume=35};
                volSettings.Save(alertsFile);
                Check(AlertSettings.Load(alertsFile).SoundVolume==35,"SoundVolume must persist in alerts.txt");
                File.WriteAllText(alertsFile,"soundVolume=180\r\n");
                Check(AlertSettings.Load(alertsFile).SoundVolume==100,"SoundVolume must clamp above 100");
                File.WriteAllText(alertsFile,"soundVolume=-12\r\n");
                Check(AlertSettings.Load(alertsFile).SoundVolume==0,"SoundVolume must clamp below 0");
                byte[] chime=DesktopAlert.BuildChimeWav(ChimeKind.TurnComplete);
                byte[] halfChime=DesktopAlert.ScalePcmWav(chime,50);
                Check(halfChime!=null && halfChime.Length==chime.Length && !halfChime.SequenceEqual(chime),"ScalePcmWav must scale 16-bit PCM samples");
                short peakOrig=0,peakHalf=0;
                for(int i=44;i+1<chime.Length;i+=2){
                    peakOrig=Math.Max(peakOrig,Math.Abs(BitConverter.ToInt16(chime,i)));
                    peakHalf=Math.Max(peakHalf,Math.Abs(BitConverter.ToInt16(halfChime,i)));
                }
                Check(peakOrig>0 && Math.Abs(peakHalf-(peakOrig/2))<=2,"50% ScalePcmWav peak must be half original");
                string mono44=Path.Combine(folder,"mono44k.wav");
                using(var bw=new BinaryWriter(File.Create(mono44),System.Text.Encoding.ASCII)){
                    bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));bw.Write(36+8);
                    bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
                    bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));bw.Write(16);
                    bw.Write((short)1);bw.Write((short)1);bw.Write(44100);bw.Write(88200);bw.Write((short)2);bw.Write((short)16);
                    bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));bw.Write(8);
                    bw.Write((short)10000);bw.Write((short)-10000);bw.Write((short)20000);bw.Write((short)-20000);
                }
                var readAny=typeof(GestureOutput).GetMethod("ReadAnyPcm16",BindingFlags.NonPublic|BindingFlags.Static);
                var callArgs=new object[]{mono44,null};
                var anySamples=(byte[])readAny.Invoke(null,callArgs);
                Check(anySamples!=null && anySamples.Length==8,"ReadAnyPcm16 must parse non-48kHz mono 16-bit PCM WAV");
                Check(DesktopAlert.TryParseCanonicalPcm(File.ReadAllBytes(mono44),out format,out dataLength) &&
                    format.rate==44100 && format.channels==1 && format.align==2 && format.bytesPerSecond==88200 && dataLength==8,
                    "Alert playback must also honor the original format of 44.1 kHz mono clips");
            }
        }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
}
