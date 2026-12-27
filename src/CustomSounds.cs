using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Storage;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;

internal sealed class SoundClip {
    internal readonly string Path,Name;
    internal SoundClip(string path,string name){Path=path;Name=name;}
}

internal sealed class CustomSounds {
    readonly string folder;
    readonly SemaphoreSlim saveGate=new SemaphoreSlim(1,1);
    internal bool Enabled {get;private set;}
    internal SoundClip Press {get;private set;}
    internal SoundClip Release {get;private set;}
    internal SoundClip TurnComplete {get;private set;}
    internal SoundClip Approval {get;private set;}
    internal SoundClip Question {get;private set;}
    internal Func<string,string,CancellationToken,Task> TestTranscoderOverride {get;set;}
    internal CustomSounds(string folder){this.folder=folder;}
    internal void Load(){
        if(folder==null)return;
        bool safeToClean=false;
        try{
            var rows=File.ReadAllLines(Path.Combine(folder,"settings.txt"));
            bool validCount=rows.Length==5 || rows.Length==9 || rows.Length==11;
            bool validHeader=validCount && (rows[0]=="custom" || rows[0]=="default");
            if(validHeader){
                Enabled=rows[0]=="custom";
                Press=Enabled?ReadSlot(rows[1],rows[2]):null;
                Release=Enabled?ReadSlot(rows[3],rows[4]):null;
                TurnComplete=(Enabled && rows.Length>=9)?ReadSlot(rows[5],rows[6]):null;
                Approval=(Enabled && rows.Length>=9)?ReadSlot(rows[7],rows[8]):null;
                Question=(Enabled && rows.Length>=11)?ReadSlot(rows[9],rows[10]):null;
                safeToClean=true;
            }else{
                // Malformed or truncated manifest: disable custom audio in memory but never wipe imported WAVs.
                Enabled=false;Press=null;Release=null;TurnComplete=null;Approval=null;Question=null;
                ErrorLog.Write("CustomSounds.Load","settings.txt malformed ("+rows.Length+" lines); skipped orphan cleanup");
            }
        }catch(FileNotFoundException){Enabled=false;Press=null;Release=null;TurnComplete=null;Approval=null;Question=null;}
        catch(DirectoryNotFoundException){Enabled=false;Press=null;Release=null;TurnComplete=null;Approval=null;Question=null;}
        catch(IOException ex){ErrorLog.Write("CustomSounds.Load",ex);}
        catch(UnauthorizedAccessException ex){ErrorLog.Write("CustomSounds.Load",ex);}
        if(safeToClean)CleanupOrphans();
    }
    void CleanupOrphans(){
        if(folder==null || !Directory.Exists(folder))return;
        try{
            foreach(string file in Directory.EnumerateFiles(folder,"*.wav")){
                string name=Path.GetFileName(file);
                Guid id;
                if(name.Length!=36 || !name.EndsWith(".wav",StringComparison.Ordinal) ||
                    !Guid.TryParseExact(name.Substring(0,32),"N",out id))continue;
                if(Press!=null && string.Equals(Press.Path,file,StringComparison.OrdinalIgnoreCase))continue;
                if(Release!=null && string.Equals(Release.Path,file,StringComparison.OrdinalIgnoreCase))continue;
                if(TurnComplete!=null && string.Equals(TurnComplete.Path,file,StringComparison.OrdinalIgnoreCase))continue;
                if(Approval!=null && string.Equals(Approval.Path,file,StringComparison.OrdinalIgnoreCase))continue;
                if(Question!=null && string.Equals(Question.Path,file,StringComparison.OrdinalIgnoreCase))continue;
                DeleteImported(file);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    SoundClip ReadSlot(string file,string name){
        Guid id;
        if(file.Length!=36 || !file.EndsWith(".wav",StringComparison.Ordinal) ||
            !Guid.TryParseExact(file.Substring(0,32),"N",out id))return null;
        var path=Path.Combine(folder,file);
        return File.Exists(path)?new SoundClip(path,name):null;
    }
    static void DeleteImported(string file){
        try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal Task SaveAsync(bool enabled,SoundClip press,SoundClip release,CancellationToken cancel){
        return SaveAsync(enabled,press,release,enabled?TurnComplete:null,enabled?Approval:null,enabled?Question:null,cancel);
    }
    internal Task SaveAsync(bool enabled,SoundClip press,SoundClip release,SoundClip turnComplete,SoundClip approval,CancellationToken cancel){
        return SaveAsync(enabled,press,release,turnComplete,approval,enabled?Question:null,cancel);
    }
    internal async Task SaveAsync(bool enabled,SoundClip press,SoundClip release,SoundClip turnComplete,SoundClip approval,SoundClip question,CancellationToken cancel){
        if(string.IsNullOrWhiteSpace(folder))throw new InvalidOperationException("音效目录不可用。");
        await saveGate.WaitAsync(cancel);
        try{
            Directory.CreateDirectory(folder);
            var created=new List<string>();
            var manifest=Path.Combine(folder,"settings.txt");
            var temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
            try{
                SoundClip down=null,up=null,done=null,approve=null,ask=null;
                if(enabled){
                    var importedBySrc=new Dictionary<string,SoundClip>(StringComparer.OrdinalIgnoreCase);
                    Func<SoundClip,Task<SoundClip>> importUnique=async clip=>{
                        if(clip==null)return null;
                        string key=Path.GetFullPath(clip.Path);
                        SoundClip reused;
                        if(importedBySrc.TryGetValue(key,out reused))return reused;
                        var res=await Import(clip,created,cancel);
                        importedBySrc[key]=res;
                        return res;
                    };
                    down=await importUnique(press);
                    up=await importUnique(release);
                    done=await importUnique(turnComplete);
                    approve=await importUnique(approval);
                    ask=await importUnique(question);
                }
                cancel.ThrowIfCancellationRequested();
                File.WriteAllLines(temp,new[]{
                    enabled?"custom":"default",
                    down==null?"":Path.GetFileName(down.Path),down==null?"":down.Name,
                    up==null?"":Path.GetFileName(up.Path),up==null?"":up.Name,
                    done==null?"":Path.GetFileName(done.Path),done==null?"":done.Name,
                    approve==null?"":Path.GetFileName(approve.Path),approve==null?"":approve.Name,
                    ask==null?"":Path.GetFileName(ask.Path),ask==null?"":ask.Name
                });
                if(File.Exists(manifest))File.Replace(temp,manifest,null);else File.Move(temp,manifest);
                created.Clear();
                var oldAll=new[]{Press,Release,TurnComplete,Approval,Question};
                var newAll=new[]{down,up,done,approve,ask};
                Enabled=enabled;Press=down;Release=up;TurnComplete=done;Approval=approve;Question=ask;
                foreach(var old in oldAll){
                    if(old==null)continue;
                    bool kept=false;
                    foreach(var cur in newAll){if(SameFile(old,cur)){kept=true;break;}}
                    if(!kept)DeleteImported(old.Path);
                }
                CleanupOrphans();
            }finally{
                DeleteImported(temp);
                foreach(var file in created)DeleteImported(file);
            }
        }finally{saveGate.Release();}
    }
    static void ClearReadOnly(string path){
        try{
            var attrs=File.GetAttributes(path);
            if((attrs & System.IO.FileAttributes.ReadOnly)!=0)File.SetAttributes(path,attrs & ~System.IO.FileAttributes.ReadOnly);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static bool SameFile(SoundClip first,SoundClip second){
        return first!=null && second!=null && string.Equals(first.Path,second.Path,StringComparison.OrdinalIgnoreCase);
    }
    static bool ReadExact(Stream stream,byte[] buffer,int count){
        int read=0;
        while(read<count){
            int n=stream.Read(buffer,read,count-read);
            if(n<=0)return false;
            read+=n;
        }
        return true;
    }
    internal static bool TryInspectPcmWav(string path,out bool isFastPath48kStereo16){
        isFastPath48kStereo16=false;
        if(string.IsNullOrEmpty(path))return false;
        try{
            using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(fs.Length<44 || fs.Length>50L*1024*1024)return false;
                var riff=new byte[12];
                if(!ReadExact(fs,riff,12))return false;
                if(BitConverter.ToUInt32(riff,0)!=0x46464952 || BitConverter.ToUInt32(riff,8)!=0x45564157)return false;
                var chunk=new byte[8];
                var fmt=new byte[16];
                bool hasFmt=false,hasData=false;
                ushort channels=0,blockAlign=0,bitsPerSample=0;
                uint sampleRate=0,dataLength=0;
                int count=0;
                while(fs.Position<=fs.Length-8 && ++count<=256){
                    if(!ReadExact(fs,chunk,8))return false;
                    uint type=BitConverter.ToUInt32(chunk,0);
                    uint length=BitConverter.ToUInt32(chunk,4);
                    long dataStart=fs.Position;
                    if(length>(ulong)(fs.Length-dataStart))return false;
                    if(type==0x20746d66){ // "fmt "
                        if(length<16 || length>4096 || !ReadExact(fs,fmt,16))return false;
                        ushort tag=BitConverter.ToUInt16(fmt,0);
                        ushort ch=BitConverter.ToUInt16(fmt,2);
                        uint rate=BitConverter.ToUInt32(fmt,4);
                        ushort align=BitConverter.ToUInt16(fmt,12);
                        ushort bits=BitConverter.ToUInt16(fmt,14);
                        // Keep strictly 16-bit PCM so GestureOutput and DesktopAlert master volume scaling always apply.
                        if(tag!=1 || (ch!=1 && ch!=2) || rate<8000 || rate>192000 || bits!=16 || align!=ch*2)
                            return false;
                        hasFmt=true;channels=ch;sampleRate=rate;blockAlign=align;bitsPerSample=bits;
                    }else if(type==0x61746164){ // "data"
                        if(!hasFmt || length==0 || blockAlign==0 || (length%blockAlign)!=0)return false;
                        hasData=true;dataLength=length;
                        break;
                    }
                    long next=dataStart+(long)length+(long)(length&1);
                    if(next>=fs.Length)break;
                    fs.Position=next;
                }
                if(!hasFmt || !hasData)return false;
                isFastPath48kStereo16=fs.Length>=48 && fs.Length<=1024*1024 &&
                    channels==2 && sampleRate==48000 && bitsPerSample==16 && (dataLength%4)==0;
                return true;
            }
        }catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    static bool IsMissingMediaRuntime(Exception e){
        if(e is TypeLoadException || e is PlatformNotSupportedException || e is BadImageFormatException || e is FileNotFoundException)
            return true;
        var com=e as COMException;
        if(com!=null){
            int hr=com.HResult;
            return hr==unchecked((int)0x80040154) // REGDB_E_CLASSNOTREG
                || hr==unchecked((int)0x80040111) // CLASS_E_CLASSNOTAVAILABLE
                || hr==unchecked((int)0x80004002) // E_NOINTERFACE
                || hr==unchecked((int)0xC00D36B0); // MF_E_PLATFORM_NOT_INITIALIZED
        }
        return false;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static async Task TranscodeWithWinRtAsync(string fullSource,string fullDestination,CancellationToken cancel){
        var source=await Finish(StorageFile.GetFileFromPathAsync(fullSource));
        var destination=await Finish(StorageFile.GetFileFromPathAsync(fullDestination));
        var profile=MediaEncodingProfile.CreateWav(AudioEncodingQuality.High);
        profile.Audio=AudioEncodingProperties.CreatePcm(48000,2,16);
        var job=await Finish(new MediaTranscoder().PrepareFileTranscodeAsync(source,destination,profile));
        if(!job.CanTranscode)throw new InvalidDataException("Windows 无法解码这个音频。");
        var operation=job.TranscodeAsync();
        var completion=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        operation.Completed=(op,status)=>{
            if(status==AsyncStatus.Canceled){completion.TrySetCanceled();return;}
            try{op.GetResults();completion.TrySetResult(true);}catch(Exception e){completion.TrySetException(e);}
        };
        using(cancel.Register(()=>{try{operation.Cancel();}catch(Exception){}})){await completion.Task;}
    }
    async Task<SoundClip> Import(SoundClip clip,List<string> created,CancellationToken cancel){
        if(clip==null)return null;
        if((SameFile(clip,Press) || SameFile(clip,Release) || SameFile(clip,TurnComplete) || SameFile(clip,Approval) || SameFile(clip,Question)) && File.Exists(clip.Path))
            return clip;
        cancel.ThrowIfCancellationRequested();
        string fullSource=Path.GetFullPath(clip.Path);
        if(!File.Exists(fullSource))throw new FileNotFoundException("找不到指定的音频文件。",fullSource);
        bool isFastPath;
        bool isValidPcm16Wav=TryInspectPcmWav(fullSource,out isFastPath);
        string path=Path.Combine(folder,Guid.NewGuid().ToString("N")+".wav");
        created.Add(path);
        if(isValidPcm16Wav && isFastPath){
            File.Copy(fullSource,path,true);
            ClearReadOnly(path);
            return new SoundClip(path,clip.Name);
        }
        using(File.Create(path)){}
        try{
            var transcoder=TestTranscoderOverride;
            if(transcoder!=null)await transcoder(fullSource,path,cancel);
            else await TranscodeWithWinRtAsync(fullSource,Path.GetFullPath(path),cancel);
            return new SoundClip(path,clip.Name);
        }catch(OperationCanceledException){throw;}
        catch(Exception e){
            if(cancel.IsCancellationRequested)throw new OperationCanceledException(cancel);
            if(isValidPcm16Wav){
                File.Copy(fullSource,path,true);
                ClearReadOnly(path);
                return new SoundClip(path,clip.Name);
            }
            if(IsMissingMediaRuntime(e))
                throw new InvalidDataException("当前 Windows 缺少媒体转码组件，请先转为 16-bit PCM WAV 后再导入。",e);
            throw;
        }
    }
    static Task<T> Finish<T>(IAsyncOperation<T> operation){
        var completion=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        operation.Completed=(op,status)=>{
            try{completion.TrySetResult(op.GetResults());}catch(Exception e){completion.TrySetException(e);}
        };
        return completion.Task;
    }
}
