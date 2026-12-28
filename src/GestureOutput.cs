using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using WaveBuffer=System.Collections.Generic.KeyValuePair<System.IntPtr,System.Runtime.InteropServices.GCHandle>;

// PCM buffers submitted to one output device are played consecutively by Windows.
internal sealed class GestureOutput : IDisposable {
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    internal struct Format {
        public ushort tag,channels;
        public uint rate,bytesPerSecond;
        public ushort align,bits,extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header {
        public IntPtr data;
        public uint length,recorded;
        public UIntPtr user;
        public uint flags,loops;
        public IntPtr next,reserved;
    }
    [DllImport("winmm.dll")] static extern uint waveOutOpen(out IntPtr device,uint id,ref Format format,IntPtr signal,IntPtr instance,uint flags);
    [DllImport("winmm.dll")] static extern uint waveOutPrepareHeader(IntPtr device,IntPtr header,uint size);
    [DllImport("winmm.dll")] static extern uint waveOutUnprepareHeader(IntPtr device,IntPtr header,uint size);
    [DllImport("winmm.dll")] static extern uint waveOutWrite(IntPtr device,IntPtr header,uint size);
    [DllImport("winmm.dll")] static extern uint waveOutClose(IntPtr device);
    [DllImport("winmm.dll")] static extern uint waveOutReset(IntPtr device);
    [DllImport("winmm.dll",CharSet=CharSet.Unicode,EntryPoint="mciSendStringW",ExactSpelling=true)]
    static extern uint Mci(string command,StringBuilder result,int capacity,IntPtr callback);
    static readonly uint HeaderSize=(uint)Marshal.SizeOf(typeof(Header));
    static readonly int FlagsOffset=(int)Marshal.OffsetOf(typeof(Header),"flags");
    const uint WaveMapper=UInt32.MaxValue,CallbackEvent=0x50000,StillPlaying=33,InvalidHandle=5;
    const int HeaderDone=1;
    static readonly List<Func<bool>> PendingCloses=new List<Func<bool>>();
    readonly Dictionary<string,byte[]> clips=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    readonly Queue<string> clipOrder=new Queue<string>();
    Queue<WaveBuffer> queued=new Queue<WaveBuffer>();
    AutoResetEvent completed;
    IntPtr device;
    internal volatile int VolumePercent=100;

    static void CheckWaveResult(string operation,uint result){
        if(result!=0)throw new InvalidOperationException(operation+" failed (MMRESULT "+result+")");
    }
    static IntPtr Open(Format format,AutoResetEvent done){
        lock(PendingCloses)PendingCloses.RemoveAll(retry=>retry());
        IntPtr opened;
        CheckWaveResult("waveOutOpen",waveOutOpen(out opened,WaveMapper,ref format,
            done.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,CallbackEvent));
        if(opened==IntPtr.Zero)throw new InvalidOperationException("waveOutOpen returned a null device");
        return opened;
    }
    internal void Prepare(){
        if(device!=IntPtr.Zero)return;
        var pcm=new Format{tag=1,channels=2,rate=48000,bytesPerSecond=192000,align=4,bits=16};
        completed=new AutoResetEvent(false);
        try{device=Open(pcm,completed);}
        finally{if(device==IntPtr.Zero)completed.Dispose();}
    }
    // Media Foundation may add metadata chunks ahead of the PCM samples.
    byte[] ReadClip(string path){
        byte[] bytes;
        if(clips.TryGetValue(path,out bytes))return bytes;
        var info=new FileInfo(path);
        if(!info.Exists || info.Length<48 || info.Length>1024*1024)return null;
        bytes=File.ReadAllBytes(path);
        if(bytes.Length<12 || BitConverter.ToUInt32(bytes,0)!=0x46464952 || BitConverter.ToUInt32(bytes,8)!=0x45564157)return null;
        bool pcm=false;
        for(int offset=12;offset<=bytes.Length-8;){
            uint type=BitConverter.ToUInt32(bytes,offset);
            int length=BitConverter.ToInt32(bytes,offset+4);
            offset+=8;
            if(length<0 || length>bytes.Length-offset)return null;
            if(type==0x20746d66 && length>=16)
                pcm=BitConverter.ToUInt16(bytes,offset)==1 && BitConverter.ToUInt16(bytes,offset+2)==2 &&
                    BitConverter.ToUInt32(bytes,offset+4)==48000 && BitConverter.ToUInt16(bytes,offset+14)==16;
            if(type==0x61746164 && pcm && length>0 && length%4==0){
                var samples=new byte[length];
                Buffer.BlockCopy(bytes,offset,samples,0,length);
                if(clips.Count>=12 && clipOrder.Count>0)clips.Remove(clipOrder.Dequeue());
                clipOrder.Enqueue(path);
                clips[path]=samples;return samples;
            }
            offset+=length+(length&1);
        }
        return null;
    }
    static void Release(WaveBuffer buffer){
        buffer.Value.Free();Marshal.FreeHGlobal(buffer.Key);
    }
    static bool ReapBuffers(IntPtr handle,Queue<WaveBuffer> buffers){
        while(buffers.Count>0){
            // The driver plays headers in submission order.
            uint result=waveOutUnprepareHeader(handle,buffers.Peek().Key,HeaderSize);
            if(result!=0)return result==StillPlaying;
            Release(buffers.Dequeue());
        }
        return true;
    }
    void Reap(){
        if(!ReapBuffers(device,queued))CloseDevice();
    }
    static bool TryClose(IntPtr handle,Queue<WaveBuffer> buffers,AutoResetEvent done){
        if(handle!=IntPtr.Zero){
            waveOutReset(handle);
            ReapBuffers(handle,buffers);
            uint result=waveOutClose(handle);
            if(result!=0 && result!=InvalidHandle){
                ErrorLog.Write("GestureOutput.CloseDevice","waveOutClose failed (MMRESULT "+result+")");
                return false;
            }
            // A disconnected device can reject unprepare even after surrendering its buffers.
            while(buffers.Count>0)Release(buffers.Dequeue());
        }
        done.Dispose();
        return true;
    }
    static void Close(IntPtr handle,Queue<WaveBuffer> buffers,AutoResetEvent done){
        if(TryClose(handle,buffers,done))return;
        // Never free a driver-owned buffer or callback event. Retry on the next open.
        lock(PendingCloses)PendingCloses.Add(()=>TryClose(handle,buffers,done));
    }
    internal void CloseDevice(){
        if(device==IntPtr.Zero)return;
        IntPtr old=device;
        device=IntPtr.Zero;
        var buffers=queued;
        queued=new Queue<WaveBuffer>();
        Close(old,buffers,completed);
    }
    internal void Reset(){
        Reap();
        if(queued.Count>0){
            if(waveOutReset(device)!=0)CloseDevice();
            else Reap();
        }
    }
    static byte[] ScalePcm16(byte[] source,int percent){
        if(source==null || percent>=100)return source;
        double gain=Math.Max(0,Math.Min(100,percent))/100.0;
        var scaled=new byte[source.Length];
        for(int i=0;i+1<source.Length;i+=2){
            short sample=BitConverter.ToInt16(source,i);
            int v=(int)Math.Round(sample*gain);
            if(v>short.MaxValue)v=short.MaxValue;
            else if(v<short.MinValue)v=short.MinValue;
            scaled[i]=(byte)(v&0xFF);
            scaled[i+1]=(byte)((v>>8)&0xFF);
        }
        return scaled;
    }
    // Parse any 16-bit PCM WAV (any sample rate, 1 or 2 channels) so custom non-48kHz clips also respect VolumePercent.
    static byte[] ReadAnyPcm16(string path,out Format format){
        format=default(Format);
        var info=new FileInfo(path);
        if(!info.Exists || info.Length<44 || info.Length>4*1024*1024)return null;
        byte[] bytes=File.ReadAllBytes(path);
        if(bytes.Length<44 || BitConverter.ToUInt32(bytes,0)!=0x46464952 || BitConverter.ToUInt32(bytes,8)!=0x45564157)return null;
        bool hasFmt=false;
        for(int offset=12;offset<=bytes.Length-8;){
            uint type=BitConverter.ToUInt32(bytes,offset);
            int length=BitConverter.ToInt32(bytes,offset+4);
            offset+=8;
            if(length<0 || length>bytes.Length-offset)return null;
            if(type==0x20746d66 && length>=16){
                ushort tag=BitConverter.ToUInt16(bytes,offset);
                ushort channels=BitConverter.ToUInt16(bytes,offset+2);
                uint rate=BitConverter.ToUInt32(bytes,offset+4);
                ushort bits=BitConverter.ToUInt16(bytes,offset+14);
                if(tag==1 && (channels==1 || channels==2) && rate>=8000 && rate<=192000 && bits==16){
                    ushort align=(ushort)(channels*2);
                    format=new Format{tag=1,channels=channels,rate=rate,bytesPerSecond=rate*align,align=align,bits=16};
                    hasFmt=true;
                }
            }
            if(type==0x61746164 && hasFmt && length>0 && length%format.align==0){
                var samples=new byte[length];
                Buffer.BlockCopy(bytes,offset,samples,0,length);
                return samples;
            }
            offset+=length+(length&1);
        }
        return null;
    }
    static IntPtr QueueBuffer(IntPtr handle,Queue<WaveBuffer> buffers,byte[] bytes,int offset){
        var pin=GCHandle.Alloc(bytes,GCHandleType.Pinned);
        IntPtr buffer=IntPtr.Zero;
        bool queued=false;
        try{
            buffer=Marshal.AllocHGlobal((int)HeaderSize);
            var header=new Header{data=IntPtr.Add(pin.AddrOfPinnedObject(),offset),length=(uint)(bytes.Length-offset)};
            Marshal.StructureToPtr(header,buffer,false);
            CheckWaveResult("waveOutPrepareHeader",waveOutPrepareHeader(handle,buffer,HeaderSize));
            // The queue owns the prepared header even if write fails and we have to reset.
            buffers.Enqueue(new WaveBuffer(buffer,pin));
            queued=true;
            CheckWaveResult("waveOutWrite",waveOutWrite(handle,buffer,HeaderSize));
            return buffer;
        }finally{
            if(!queued){Marshal.FreeHGlobal(buffer);pin.Free();}
        }
    }
    // Alerts and arbitrary-rate custom gestures use a fresh default device for each play.
    internal static bool PlayPcmWaveOut(byte[] bytes,int offset,Format format,Func<bool> cancelled){
        var buffers=new Queue<WaveBuffer>(1);
        var done=new AutoResetEvent(false);
        IntPtr handle=IntPtr.Zero;
        try{
            handle=Open(format,done);
            if(cancelled!=null && cancelled())return false;
            IntPtr buffer=QueueBuffer(handle,buffers,bytes,offset);
            // CALLBACK_EVENT also signals device open. Only WHDR_DONE confirms playback.
            long timeoutMs=(long)(bytes.Length-offset)*1000/format.bytesPerSecond+1500;
            var clock=Stopwatch.StartNew();
            while((Marshal.ReadInt32(buffer,FlagsOffset)&HeaderDone)==0){
                if(cancelled!=null && cancelled())return false;
                long remaining=timeoutMs-clock.ElapsedMilliseconds;
                if(remaining<=0)throw new TimeoutException("waveOut playback timed out after "+timeoutMs+" ms");
                done.WaitOne((int)Math.Min(remaining,cancelled==null?Int32.MaxValue:10));
            }
            return true;
        }finally{Close(handle,buffers,done);}
    }
    static bool PlayCustomPcm(byte[] samples,Format format,Func<bool> cancelled){
        try{return PlayPcmWaveOut(samples,0,format,cancelled);}
        catch(InvalidOperationException ex){ErrorLog.Write("GestureOutput.PlayCustomPcm",ex);}
        catch(TimeoutException ex){ErrorLog.Write("GestureOutput.PlayCustomPcm",ex);}
        return false;
    }
    internal bool Play(string path,Func<bool> cancelled){
        int vol=VolumePercent;
        if(vol<=0)return true;
        byte[] bytes=null;
        try{bytes=ReadClip(path);}catch(IOException){}catch(UnauthorizedAccessException){}
        Reap();
        if(bytes!=null){
            bytes=ScalePcm16(bytes,vol);
            // Only retry a cached handle. A failed fresh open/write takes the fallback path.
            int attempts=device==IntPtr.Zero?1:2;
            for(int i=0;i<attempts && !cancelled();i++){
                try{
                    Prepare();
                    QueueBuffer(device,queued,bytes,0);
                    return true;
                }catch(InvalidOperationException ex){
                    CloseDevice();
                    ErrorLog.Write("GestureOutput.Play",ex);
                }
            }
        }
        while(queued.Count>0 && !cancelled()){completed.WaitOne(10);Reap();}
        if(cancelled())return false;
        // Handle arbitrary sample-rate/channel 16-bit PCM WAVs directly via waveOut so VolumePercent always applies.
        try{
            Format customFmt;
            byte[] customSamples=ReadAnyPcm16(path,out customFmt);
            if(customSamples!=null)return PlayCustomPcm(ScalePcm16(customSamples,vol),customFmt,cancelled);
        }catch(IOException){}catch(UnauthorizedAccessException){}
        // Non-PCM fallback: prefer mpegvideo (supports setaudio volume) and fall back to waveaudio.
        string alias="qb"+Guid.NewGuid().ToString("N");
        bool isMpeg=Mci("open \""+path+"\" type mpegvideo alias "+alias,null,0,IntPtr.Zero)==0;
        if(!isMpeg && Mci("open \""+path+"\" type waveaudio alias "+alias,null,0,IntPtr.Zero)!=0)return false;
        try{
            if(isMpeg)Mci("setaudio "+alias+" volume to "+(Math.Max(0,Math.Min(100,vol))*10),null,0,IntPtr.Zero);
            if(cancelled() || Mci("play "+alias,null,0,IntPtr.Zero)!=0)return false;
            var mode=new StringBuilder(32);
            while(!cancelled()){
                mode.Length=0;
                if(Mci("status "+alias+" mode",mode,mode.Capacity,IntPtr.Zero)!=0)return false;
                if(!string.Equals(mode.ToString(),"playing",StringComparison.OrdinalIgnoreCase))return true;
                Thread.Sleep(10);
            }
            return false;
        }finally{Mci("close "+alias,null,0,IntPtr.Zero);}
    }
    public void Dispose(){
        CloseDevice();
        clips.Clear();
        clipOrder.Clear();
    }
}
