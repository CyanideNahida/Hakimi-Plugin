using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

internal enum ChimeKind { Approval, Refill, Mascot, TurnComplete, Question, WeeklyReset }
internal enum ToastErrorKind { Unexpected, BlockedBySettings, PlatformUnavailable }

internal sealed class AlertSettings {
    internal static readonly string DefaultPath=Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuotaBuddy","alerts.txt");
    internal bool RefillToast=true;
    internal bool ApprovalAlert=true;
    internal bool QuestionAlert=true;
    internal bool TurnCompleteSound=true;
    internal bool TurnCompleteToast=true;
    internal bool WorkingPulse=true;
    internal bool MicroAnim=true;
    internal bool CrawlerMode=false;
    internal bool PatrolLoop=false;
    internal bool ShowAllModels=false;
    internal bool SyncSoulPersona=true;
    internal bool AvoidSidePane=true;
    internal bool MiniPeek=false;
    internal bool MiniQuotaPill=false;
    internal bool RecordAccountSnapshots=true;
    internal int SoundVolume=100;
    internal int UsageBubbleSeconds=8;
    internal int IdleBubbleSeconds=5;
    internal int TurnDebounceMs=2500;

    internal static AlertSettings Load(string path){
        var settings=new AlertSettings();
        if(string.IsNullOrEmpty(path) || !File.Exists(path))return settings;
        try{
            foreach(string raw in File.ReadAllLines(path)){
                int eq=raw.IndexOf('=');
                if(eq<=0)continue;
                string key=raw.Substring(0,eq).Trim();
                string val=raw.Substring(eq+1).Trim();
                if(key.Equals("soundVolume",StringComparison.OrdinalIgnoreCase)){
                    int vol;
                    if(int.TryParse(val,out vol))settings.SoundVolume=Math.Max(0,Math.Min(100,vol));
                    continue;
                }
                if(key.Equals("usageBubbleSec",StringComparison.OrdinalIgnoreCase)){
                    int sec;
                    if(int.TryParse(val,out sec))settings.UsageBubbleSeconds=Math.Max(4,Math.Min(20,sec));
                    continue;
                }
                if(key.Equals("idleBubbleSec",StringComparison.OrdinalIgnoreCase)){
                    int sec;
                    if(int.TryParse(val,out sec))settings.IdleBubbleSeconds=Math.Max(3,Math.Min(15,sec));
                    continue;
                }
                if(key.Equals("turnDebounceMs",StringComparison.OrdinalIgnoreCase)){
                    int ms;
                    if(int.TryParse(val,out ms))settings.TurnDebounceMs=Math.Max(1000,Math.Min(5000,ms));
                    continue;
                }
                bool enabled=val!="0" && !val.Equals("false",StringComparison.OrdinalIgnoreCase);
                if(key.Equals("refillToast",StringComparison.OrdinalIgnoreCase))settings.RefillToast=enabled;
                else if(key.Equals("approvalAlert",StringComparison.OrdinalIgnoreCase))settings.ApprovalAlert=enabled;
                else if(key.Equals("questionAlert",StringComparison.OrdinalIgnoreCase))settings.QuestionAlert=enabled;
                else if(key.Equals("turnCompleteSound",StringComparison.OrdinalIgnoreCase))settings.TurnCompleteSound=enabled;
                else if(key.Equals("turnCompleteToast",StringComparison.OrdinalIgnoreCase))settings.TurnCompleteToast=enabled;
                else if(key.Equals("workingPulse",StringComparison.OrdinalIgnoreCase))settings.WorkingPulse=enabled;
                else if(key.Equals("microAnim",StringComparison.OrdinalIgnoreCase))settings.MicroAnim=enabled;
                else if(key.Equals("crawlerMode",StringComparison.OrdinalIgnoreCase))settings.CrawlerMode=enabled;
                else if(key.Equals("patrolLoop",StringComparison.OrdinalIgnoreCase))settings.PatrolLoop=enabled;
                else if(key.Equals("showAllModels",StringComparison.OrdinalIgnoreCase))settings.ShowAllModels=enabled;
                else if(key.Equals("syncSoulPersona",StringComparison.OrdinalIgnoreCase))settings.SyncSoulPersona=enabled;
                else if(key.Equals("avoidSidePane",StringComparison.OrdinalIgnoreCase))settings.AvoidSidePane=enabled;
                else if(key.Equals("miniPeek",StringComparison.OrdinalIgnoreCase))settings.MiniPeek=enabled;
                else if(key.Equals("miniQuotaPill",StringComparison.OrdinalIgnoreCase))settings.MiniQuotaPill=enabled;
                else if(key.Equals("recordAccountSnapshots",StringComparison.OrdinalIgnoreCase))settings.RecordAccountSnapshots=enabled;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return settings;
    }

    internal void Save(string path){
        if(string.IsNullOrEmpty(path))return;
        string content=string.Format(
            "refillToast={0}\r\napprovalAlert={1}\r\nturnCompleteSound={2}\r\nturnCompleteToast={3}\r\nworkingPulse={4}\r\nshowAllModels={5}\r\nsoundVolume={6}\r\nusageBubbleSec={7}\r\nidleBubbleSec={8}\r\nturnDebounceMs={9}\r\nsyncSoulPersona={10}\r\nquestionAlert={11}\r\nmicroAnim={12}\r\ncrawlerMode={13}\r\npatrolLoop={14}\r\n"+
            "avoidSidePane={15}\r\nminiPeek={16}\r\nrecordAccountSnapshots={17}\r\nminiQuotaPill={18}\r\n",
            RefillToast?1:0,ApprovalAlert?1:0,TurnCompleteSound?1:0,TurnCompleteToast?1:0,WorkingPulse?1:0,ShowAllModels?1:0,
            Math.Max(0,Math.Min(100,SoundVolume)),
            Math.Max(4,Math.Min(20,UsageBubbleSeconds)),
            Math.Max(3,Math.Min(15,IdleBubbleSeconds)),
            Math.Max(1000,Math.Min(5000,TurnDebounceMs)),
            SyncSoulPersona?1:0,
            QuestionAlert?1:0,
            MicroAnim?1:0,
            CrawlerMode?1:0,
            PatrolLoop?1:0,
            AvoidSidePane?1:0,
            MiniPeek?1:0,
            RecordAccountSnapshots?1:0,
            MiniQuotaPill?1:0);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try{
                File.WriteAllText(tmp,content);
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            }finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}

internal static class DesktopAlert {
    internal const string AppId="AntigravityCatgirl.QuotaBuddy";
    const string FallbackAppId="electron.app.Antigravity";
    static readonly object ChimeCacheLock=new object();
    static readonly object ChimePlayLock=new object();
    static readonly Dictionary<ChimeKind,byte[]> ChimeCache=new Dictionary<ChimeKind,byte[]>();
    static readonly object RegLock=new object();
    static string registeredIcon;

    // Unit tests can install sinks so assertions verify alerts without popping real desktop toasts or audio.
    internal static Action<string,string,bool,string> TestToastSink { get; set; }
    internal static Action<ChimeKind> TestChimeSink { get; set; }
    internal static volatile int GlobalVolumePercent=100;

    static string EscapeXml(string value){
        if(string.IsNullOrEmpty(value))return "";
        var cleaned=new StringBuilder(value.Length);
        for(int i=0;i<value.Length;i++){
            char ch=value[i];
            if(char.IsHighSurrogate(ch)){
                if(i+1<value.Length && char.IsLowSurrogate(value[i+1])){
                    cleaned.Append(ch).Append(value[++i]);
                }
                continue;
            }
            if(char.IsLowSurrogate(ch) || ch==0xFFFE || ch==0xFFFF)continue;
            if(ch>=0x20 || ch=='\t' || ch=='\n' || ch=='\r')cleaned.Append(ch);
        }
        return SecurityElement.Escape(cleaned.ToString())??"";
    }

    internal static string BuildToastXml(string title,string body,string iconPath,bool silent){
        var sb=new StringBuilder();
        sb.Append("<toast><visual><binding template=\"ToastGeneric\">");
        sb.Append("<text>").Append(EscapeXml(title??"")).Append("</text>");
        if(!string.IsNullOrWhiteSpace(body))
            sb.Append("<text>").Append(EscapeXml(body)).Append("</text>");
        if(!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath)){
            try{
                string uri=new Uri(Path.GetFullPath(iconPath)).AbsoluteUri;
                sb.Append("<image placement=\"appLogoOverride\" hint-crop=\"circle\" src=\"")
                  .Append(EscapeXml(uri)).Append("\"/>");
            }catch(UriFormatException){}catch(ArgumentException){}
        }
        sb.Append("</binding></visual>");
        if(silent)sb.Append("<audio silent=\"true\"/>");
        sb.Append("</toast>");
        return sb.ToString();
    }

    static void EnsureRegistered(string iconPath){
        string resolved=null;
        if(!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath)){
            try{resolved=Path.GetFullPath(iconPath);}catch(ArgumentException){}
        }
        lock(RegLock){
            if(registeredIcon!=null && string.Equals(registeredIcon,resolved??"",StringComparison.OrdinalIgnoreCase))return;
            try{
                using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\"+AppId)){
                    if(key!=null){
                        key.SetValue("DisplayName","反重力猫猫插件",RegistryValueKind.String);
                        key.SetValue("IconBackgroundColor","0",RegistryValueKind.String);
                        key.SetValue("ShowInSettings",1,RegistryValueKind.DWord);
                        if(resolved!=null)key.SetValue("IconUri",resolved,RegistryValueKind.String);
                    }
                }
                registeredIcon=resolved??"";
            }catch(Exception){}
        }
    }

    static readonly object ActiveToastsLock=new object();
    static readonly HashSet<ToastNotification> ActiveToasts=new HashSet<ToastNotification>();
    const int ToastBlockedBySettings=unchecked((int)0x803E0111);
    const int ToastPlatformUnavailable=unchecked((int)0x803E0105);
    static readonly object ToastSuppressLock=new object();
    static readonly TimeSpan ToastSuppressedCooldown=TimeSpan.FromMinutes(30);
    static bool toastSuppressedLogged,toastSuppressedBySetting;
    static DateTime toastSuppressedAtUtc=DateTime.MinValue;
    internal static Func<DateTime> UtcNowProvider=()=>DateTime.UtcNow;

    internal static ToastErrorKind ClassifyToastError(Exception error){
        for(var cur=error;cur!=null;cur=cur.InnerException){
            if(cur.HResult==ToastBlockedBySettings)return ToastErrorKind.BlockedBySettings;
            if(cur.HResult==ToastPlatformUnavailable)return ToastErrorKind.PlatformUnavailable;
            var agg=cur as AggregateException;
            if(agg!=null && agg.InnerExceptions!=null){
                foreach(var inner in agg.InnerExceptions){
                    var kind=ClassifyToastError(inner);
                    if(kind!=ToastErrorKind.Unexpected)return kind;
                }
                return ToastErrorKind.Unexpected;
            }
        }
        return ToastErrorKind.Unexpected;
    }

    internal static void ResetToastSuppressionForTest(){
        lock(ToastSuppressLock){
            toastSuppressedLogged=false;
            toastSuppressedBySetting=false;
            toastSuppressedAtUtc=DateTime.MinValue;
        }
    }

    internal static void RecordToastDeliveryHealthy(){
        lock(ToastSuppressLock){
            toastSuppressedLogged=false;
            toastSuppressedBySetting=false;
            toastSuppressedAtUtc=DateTime.MinValue;
        }
    }

    internal static void RecordToastSettingEnabled(){
        lock(ToastSuppressLock){
            if(toastSuppressedBySetting){
                toastSuppressedLogged=false;
                toastSuppressedBySetting=false;
                toastSuppressedAtUtc=DateTime.MinValue;
            }
        }
    }

    internal static bool TryLogToastSuppressed(string appId,string reason,bool fromSetting=false){
        var now=(UtcNowProvider??(()=>DateTime.UtcNow))();
        bool shouldLog=false;
        lock(ToastSuppressLock){
            if(!toastSuppressedLogged){
                toastSuppressedLogged=true;
                toastSuppressedBySetting=fromSetting;
                toastSuppressedAtUtc=now;
                shouldLog=true;
            }else{
                if(!fromSetting)toastSuppressedBySetting=false;
                var elapsed=now-toastSuppressedAtUtc;
                if(elapsed<TimeSpan.Zero || elapsed>=ToastSuppressedCooldown){
                    toastSuppressedAtUtc=now;
                    toastSuppressedBySetting=fromSetting;
                    shouldLog=true;
                }
            }
        }
        if(shouldLog)ErrorLog.WriteAt("DesktopAlert.ToastSuppressed","appId="+(appId??"")+" reason="+(reason??""),null,now,true);
        return shouldLog;
    }

    internal static void RecordToastFailure(string appId,Exception error){
        var kind=ClassifyToastError(error);
        if(kind!=ToastErrorKind.Unexpected){
            string hresult=error!=null?string.Format("0x{0:X8}",error.HResult):"none";
            TryLogToastSuppressed(appId,kind+" ("+hresult+")",false);
            return;
        }
        ErrorLog.Write("DesktopAlert.ToastFailed","appId="+(appId??"")+" error="+error);
    }

    internal static bool DispatchWithFallback(string[] appIds,Func<string,Action,bool> trySend,Action onFallback,bool asyncRetryOnThreadPool=true){
        return DispatchToastWithFallback(appIds,(id,failed)=>trySend(id,()=>failed(null)),onFallback,asyncRetryOnThreadPool);
    }

    internal static bool DispatchToastWithFallback(string[] appIds,Func<string,Action<Exception>,bool> trySend,Action onFallback,bool asyncRetryOnThreadPool=true){
        int fallbackFired=0;
        Action fireFallback=()=>{
            if(onFallback!=null && Interlocked.Exchange(ref fallbackFired,1)==0){
                try{onFallback();}catch(Exception){}
            }
        };
        if(appIds==null || appIds.Length==0){fireFallback();return false;}
        Func<int,bool> sendFrom=null;
        sendFrom=index=>{
            for(int i=index;i<appIds.Length;i++){
                int nextIndex=i+1;
                // Failed may run before Show returns, or later on a WinRT thread.
                int state=0; // 0 = in-flight, 1 = accepted, -1 = retry, -2 = blocked
                Action<Exception> onAsyncFailed=error=>{
                    bool blocked=ClassifyToastError(error)!=ToastErrorKind.Unexpected;
                    int failure=blocked?-2:-1;
                    int previous=Interlocked.CompareExchange(ref state,failure,0);
                    if(previous!=0 && Interlocked.CompareExchange(ref state,failure,1)!=1)return;
                    if(blocked){fireFallback();return;}
                    if(previous==0)return;
                    Action next=()=>{
                        if(nextIndex<appIds.Length)sendFrom(nextIndex);
                        else fireFallback();
                    };
                    if(asyncRetryOnThreadPool)ThreadPool.QueueUserWorkItem(_=>next());
                    else next();
                };
                bool accepted=false;
                try{accepted=trySend(appIds[i],onAsyncFailed);}catch(Exception ex){onAsyncFailed(ex);}
                int result=Interlocked.CompareExchange(ref state,accepted?1:-1,0);
                if(result==-2)return false;
                if(result==0 && accepted)return true;
            }
            fireFallback();
            return false;
        };
        return sendFrom(0);
    }

    internal static void ShowToastAsync(string title,string body,string iconPath=null,bool silent=false,string tag=null,Action onActivated=null,Action onFallback=null){
        if(string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))return;
        bool effectiveSilent=silent || GlobalVolumePercent<=0;
        var sink=TestToastSink;
        if(sink!=null){
            DispatchToastWithFallback(new[]{AppId,FallbackAppId},(appId,failed)=>{
                sink(title??"",body??"",effectiveSilent,tag??"");
                return true;
            },onFallback,false);
            return;
        }
        ThreadPool.QueueUserWorkItem(_=>{
            try{
                ShowToastInternal(title,body,iconPath,effectiveSilent,tag,onActivated,onFallback);
            }catch(Exception ex){
                ErrorLog.Write("DesktopAlert.ShowToastAsync",ex);
                if(onFallback!=null){try{onFallback();}catch(Exception){}}
            }
        });
    }

    internal static bool ShowToast(string title,string body,string iconPath=null,bool silent=false,string tag=null,Action onActivated=null){
        if(string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))return false;
        bool effectiveSilent=silent || GlobalVolumePercent<=0;
        var sink=TestToastSink;
        if(sink!=null){
            sink(title??"",body??"",effectiveSilent,tag??"");
            return true;
        }
        return ShowToastInternal(title,body,iconPath,effectiveSilent,tag,onActivated,null);
    }

    static bool ShowToastInternal(string title,string body,string iconPath,bool effectiveSilent,string tag,Action onActivated,Action onFallback){
        EnsureRegistered(iconPath);
        string xml=null;
        return DispatchToastWithFallback(new[]{AppId,FallbackAppId},(appId,onAsyncFailed)=>{
            ToastNotifier notifier;
            try{
                notifier=ToastNotificationManager.CreateToastNotifier(appId);
            }catch(Exception ex){
                onAsyncFailed(ex);
                RecordToastFailure(appId,ex);
                return false;
            }
            NotificationSetting setting;
            try{
                setting=notifier.Setting;
            }catch(Exception ex){
                onAsyncFailed(ex);
                RecordToastFailure(appId,ex);
                return false;
            }
            if(setting!=NotificationSetting.Enabled){
                TryLogToastSuppressed(appId,"setting="+setting,true);
                onAsyncFailed(new COMException("Notifications disabled: "+setting,ToastBlockedBySettings));
                return false;
            }
            RecordToastSettingEnabled();
            if(xml==null)xml=BuildToastXml(title,body,iconPath,effectiveSilent);
            var doc=new XmlDocument();
            doc.LoadXml(xml);
            var toast=new ToastNotification(doc);
            if(!string.IsNullOrWhiteSpace(tag)){
                toast.Tag=tag.Length<=16?tag:tag.Substring(0,16);
                toast.Group="QuotaBuddy";
            }
            Action release=()=>{lock(ActiveToastsLock)ActiveToasts.Remove(toast);};
            lock(ActiveToastsLock){
                if(ActiveToasts.Count>=32)ActiveToasts.Clear();
                ActiveToasts.Add(toast);
            }
            int handled=0;
            toast.Dismissed+=(sender,args)=>{
                release();
                RecordToastDeliveryHealthy();
            };
            Action<Exception> failed=error=>{
                if(Interlocked.Exchange(ref handled,1)!=0)return;
                release();
                onAsyncFailed(error);
                RecordToastFailure(appId,error);
            };
            toast.Failed+=(sender,args)=>failed(args.ErrorCode);
            toast.Activated+=(sender,args)=>{
                release();
                RecordToastDeliveryHealthy();
                if(onActivated!=null){try{onActivated();}catch(Exception){}}
            };
            try{
                notifier.Show(toast);
                return true;
            }catch(Exception ex){failed(ex);return false;}
        },onFallback,true);
    }

    internal static byte[] BuildChimeWav(ChimeKind kind){
        const int sampleRate=48000;
        const int channels=2;
        const int bitsPerSample=16;
        double[] freqs;
        int[] durationsMs;
        double gain;
        if(kind==ChimeKind.WeeklyReset){
            freqs=new[]{523.25,659.25,783.99,1046.50};
            durationsMs=new[]{65,65,75,230};
            gain=0.23;
        }else if(kind==ChimeKind.Refill){
            freqs=new[]{523.25,659.25,1046.50};
            durationsMs=new[]{75,75,210};
            gain=0.22;
        }else if(kind==ChimeKind.TurnComplete){
            freqs=new[]{783.99,1046.50};
            durationsMs=new[]{70,180};
            gain=0.22;
        }else if(kind==ChimeKind.Question){
            freqs=new[]{523.25,783.99};
            durationsMs=new[]{80,170};
            gain=0.21;
        }else if(kind==ChimeKind.Mascot){
            freqs=new[]{659.25,783.99};
            durationsMs=new[]{65,125};
            gain=0.19;
        }else{
            freqs=new[]{587.33,880.00};
            durationsMs=new[]{95,170};
            gain=0.21;
        }
        int totalSamples=0;
        for(int i=0;i<durationsMs.Length;i++)totalSamples+=(sampleRate*durationsMs[i])/1000;
        int dataBytes=totalSamples*channels*(bitsPerSample/8);
        using(var ms=new MemoryStream(44+dataBytes))
        using(var bw=new BinaryWriter(ms,Encoding.ASCII)){
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36+dataBytes);
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)channels);
            bw.Write(sampleRate);
            bw.Write(sampleRate*channels*(bitsPerSample/8));
            bw.Write((short)(channels*(bitsPerSample/8)));
            bw.Write((short)bitsPerSample);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(dataBytes);
            for(int n=0;n<freqs.Length;n++){
                int count=(sampleRate*durationsMs[n])/1000;
                double f=freqs[n];
                double attack=Math.Max(1.0,sampleRate*0.008);
                double decayRate=5.5/(durationsMs[n]/1000.0);
                for(int i=0;i<count;i++){
                    double t=(double)i/sampleRate;
                    double env=(i<attack?i/attack:1.0)*Math.Exp(-decayRate*t);
                    double wave=Math.Sin(2.0*Math.PI*f*t)*0.78+Math.Sin(2.0*Math.PI*f*2.0*t)*0.22;
                    short pcm=(short)Math.Max(short.MinValue,Math.Min(short.MaxValue,(int)Math.Round(wave*env*gain*32767.0)));
                    bw.Write(pcm);
                    bw.Write(pcm);
                }
            }
            bw.Flush();
            return ms.ToArray();
        }
    }

    internal static byte[] NormalizeToCanonicalPcmWav(string filePath){
        if(string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))return null;
        byte[] raw=File.ReadAllBytes(filePath);
        if(raw.Length<44 || BitConverter.ToUInt32(raw,0)!=0x46464952 || BitConverter.ToUInt32(raw,8)!=0x45564157)return null;
        ushort fmtTag=0,channels=0,bits=0;
        uint sampleRate=0;
        int dataOffset=-1,dataLength=0;
        for(int off=12;off<=raw.Length-8;){
            uint chunkId=BitConverter.ToUInt32(raw,off);
            int len=BitConverter.ToInt32(raw,off+4);
            off+=8;
            if(len<0 || len>raw.Length-off)break;
            if(chunkId==0x20746d66 && len>=16){
                fmtTag=BitConverter.ToUInt16(raw,off);
                channels=BitConverter.ToUInt16(raw,off+2);
                sampleRate=BitConverter.ToUInt32(raw,off+4);
                bits=BitConverter.ToUInt16(raw,off+14);
            }else if(chunkId==0x61746164 && len>0){
                dataOffset=off;dataLength=len;break;
            }
            off+=len+(len&1);
        }
        if(fmtTag!=1 || channels==0 || sampleRate==0 || bits==0 || dataOffset<0 || dataLength<=0)return null;
        ushort blockAlign=(ushort)(channels*(bits/8));
        uint byteRate=sampleRate*blockAlign;
        var canonical=new byte[44+dataLength];
        using(var ms=new MemoryStream(canonical,true))
        using(var bw=new BinaryWriter(ms,Encoding.ASCII)){
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36+dataLength);
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)channels);
            bw.Write(sampleRate);
            bw.Write(byteRate);
            bw.Write((short)blockAlign);
            bw.Write((short)bits);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(dataLength);
            bw.Flush();
        }
        Buffer.BlockCopy(raw,dataOffset,canonical,44,dataLength);
        return canonical;
    }

    internal static byte[] ScalePcmWav(byte[] wav,int volumePercent){
        if(wav==null || wav.Length<=44 || volumePercent>=100)return wav;
        if(BitConverter.ToInt16(wav,20)!=1 || BitConverter.ToInt16(wav,34)!=16)return wav;
        double gain=Math.Max(0,Math.Min(100,volumePercent))/100.0;
        var scaled=new byte[wav.Length];
        Buffer.BlockCopy(wav,0,scaled,0,44);
        for(int i=44;i+1<wav.Length;i+=2){
            short sample=BitConverter.ToInt16(wav,i);
            int v=(int)Math.Round(sample*gain);
            if(v>short.MaxValue)v=short.MaxValue;
            else if(v<short.MinValue)v=short.MinValue;
            scaled[i]=(byte)(v&0xFF);
            scaled[i+1]=(byte)((v>>8)&0xFF);
        }
        return scaled;
    }

    // BuildChimeWav and NormalizeToCanonicalPcmWav both produce a 44-byte header.
    internal static bool TryParseCanonicalPcm(byte[] wav,out GestureOutput.Format format,out int dataLength){
        format=default(GestureOutput.Format);
        dataLength=0;
        if(wav==null || wav.Length<=44 || BitConverter.ToUInt32(wav,0)!=0x46464952 ||
           BitConverter.ToInt32(wav,4)!=wav.Length-8 || BitConverter.ToUInt32(wav,8)!=0x45564157 ||
           BitConverter.ToUInt32(wav,12)!=0x20746d66 || BitConverter.ToInt32(wav,16)!=16 ||
           BitConverter.ToUInt32(wav,36)!=0x61746164 || BitConverter.ToInt32(wav,40)!=wav.Length-44)return false;
        var pcm=new GestureOutput.Format{
            tag=BitConverter.ToUInt16(wav,20),channels=BitConverter.ToUInt16(wav,22),
            rate=BitConverter.ToUInt32(wav,24),bytesPerSecond=BitConverter.ToUInt32(wav,28),
            align=BitConverter.ToUInt16(wav,32),bits=BitConverter.ToUInt16(wav,34)
        };
        if(pcm.tag!=1 || pcm.channels==0 || pcm.rate==0 || pcm.bits==0 || pcm.bits%8!=0 ||
           pcm.align!=pcm.channels*(pcm.bits/8) || pcm.bytesPerSecond!=(long)pcm.rate*pcm.align ||
           (wav.Length-44)%pcm.align!=0)return false;
        format=pcm;
        dataLength=wav.Length-44;
        return true;
    }

    static void PlayPcmWaveOut(byte[] wav){
        GestureOutput.Format format;
        int length;
        if(!TryParseCanonicalPcm(wav,out format,out length))throw new InvalidDataException("Invalid PCM WAV header");
        GestureOutput.PlayPcmWaveOut(wav,wav.Length-length,format,null);
    }

    static void PlayPcm(byte[] wav,string source){
        try{PlayPcmWaveOut(wav);return;}
        catch(Exception ex){ErrorLog.Write(source,ex);}
        using(var stream=new MemoryStream(wav,false))
        using(var player=new SoundPlayer(stream))player.PlaySync();
    }

    internal static void PlayWavFile(string filePath,ChimeKind fallbackKind){
        var sink=TestChimeSink;
        if(sink!=null){
            sink(fallbackKind);
            return;
        }
        int vol=GlobalVolumePercent;
        if(vol<=0)return;
        if(string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)){
            PlayChime(fallbackKind);
            return;
        }
        ThreadPool.QueueUserWorkItem(_=>{
            lock(ChimePlayLock){
                try{
                    byte[] canonical=NormalizeToCanonicalPcmWav(filePath);
                    if(canonical!=null){
                        PlayPcm(ScalePcmWav(canonical,vol),"DesktopAlert.PlayWavFile");
                        return;
                    }
                    using(var player=new SoundPlayer(filePath)){
                        player.PlaySync();
                    }
                }catch(Exception ex){
                    ErrorLog.Write("DesktopAlert.PlayWavFile",ex);
                    PlayChime(fallbackKind);
                }
            }
        });
    }

    internal static void PlayChime(ChimeKind kind){
        var sink=TestChimeSink;
        if(sink!=null){
            sink(kind);
            return;
        }
        int vol=GlobalVolumePercent;
        if(vol<=0)return;
        byte[] wav;
        lock(ChimeCacheLock){
            if(!ChimeCache.TryGetValue(kind,out wav)){
                wav=BuildChimeWav(kind);
                ChimeCache[kind]=wav;
            }
        }
        byte[] playBytes=ScalePcmWav(wav,vol);
        ThreadPool.QueueUserWorkItem(_=>{
            lock(ChimePlayLock){
                try{PlayPcm(playBytes,"DesktopAlert.PlayChime");}
                catch(Exception ex){ErrorLog.Write("DesktopAlert.PlayChime",ex);}
            }
        });
    }
}
