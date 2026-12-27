using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// PCM buffers submitted to one output device are played consecutively by Windows.
internal sealed class GestureOutput : IDisposable {
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    struct Format {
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
    readonly Dictionary<string,byte[]> clips=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    readonly Queue<string> clipOrder=new Queue<string>();
    readonly Queue<KeyValuePair<IntPtr,GCHandle>> queued=new Queue<KeyValuePair<IntPtr,GCHandle>>();
    readonly AutoResetEvent completed=new AutoResetEvent(false);
    IntPtr device;
    internal volatile int VolumePercent=100;

    internal void Prepare(){
        if(device!=IntPtr.Zero)return;
        var pcm=new Format{tag=1,channels=2,rate=48000,bytesPerSecond=192000,align=4,bits=16};
        waveOutOpen(out device,UInt32.MaxValue,ref pcm,completed.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,0x50000); // CALLBACK_EVENT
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
    void Reap(){
        while(queued.Count>0){
            var buffer=queued.Peek();
            // The driver plays headers in submission order.
            if(waveOutUnprepareHeader(device,buffer.Key,HeaderSize)!=0)break;
            queued.Dequeue();buffer.Value.Free();Marshal.FreeHGlobal(buffer.Key);
        }
    }
    internal void Reset(){
        Reap();
        if(queued.Count>0){waveOutReset(device);Reap();}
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
    static bool PlayCustomPcm(byte[] samples,Format format,Func<bool> cancelled){
        using(var done=new AutoResetEvent(false)){
            IntPtr tempDev=IntPtr.Zero;
            if(waveOutOpen(out tempDev,UInt32.MaxValue,ref format,done.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,0x50000)!=0 || tempDev==IntPtr.Zero)
                return false;
            var pin=GCHandle.Alloc(samples,GCHandleType.Pinned);
            IntPtr buffer=Marshal.AllocHGlobal((int)HeaderSize);
            bool prepared=false;
            try{
                var header=new Header{data=pin.AddrOfPinnedObject(),length=(uint)samples.Length};
                Marshal.StructureToPtr(header,buffer,false);
                if(waveOutPrepareHeader(tempDev,buffer,HeaderSize)!=0)return false;
                prepared=true;
                if(cancelled() || waveOutWrite(tempDev,buffer,HeaderSize)!=0)return false;
                while(true){
                    if(waveOutUnprepareHeader(tempDev,buffer,HeaderSize)==0){prepared=false;return true;}
                    if(cancelled()){waveOutReset(tempDev);return false;}
                    done.WaitOne(10);
                }
            }finally{
                if(prepared){
                    waveOutReset(tempDev);
                    waveOutUnprepareHeader(tempDev,buffer,HeaderSize);
                }
                Marshal.FreeHGlobal(buffer);
                pin.Free();
                waveOutClose(tempDev);
            }
        }
    }
    internal bool Play(string path,Func<bool> cancelled){
        int vol=VolumePercent;
        if(vol<=0)return true;
        byte[] bytes=null;
        try{bytes=ReadClip(path);}catch(IOException){}catch(UnauthorizedAccessException){}
        Reap();
        if(bytes!=null){
            bytes=ScalePcm16(bytes,vol);
            Prepare();
            if(device!=IntPtr.Zero){
                var pin=GCHandle.Alloc(bytes,GCHandleType.Pinned);
                IntPtr buffer=Marshal.AllocHGlobal((int)HeaderSize);
                var header=new Header{data=pin.AddrOfPinnedObject(),length=(uint)bytes.Length};
                Marshal.StructureToPtr(header,buffer,false);
                if(waveOutPrepareHeader(device,buffer,HeaderSize)==0){
                    if(waveOutWrite(device,buffer,HeaderSize)==0){queued.Enqueue(new KeyValuePair<IntPtr,GCHandle>(buffer,pin));return true;}
                    waveOutUnprepareHeader(device,buffer,HeaderSize);
                }
                Marshal.FreeHGlobal(buffer);pin.Free();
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
        bool canDisposeEvent=true;
        if(device!=IntPtr.Zero){
            waveOutReset(device);Reap();
            uint closeResult=waveOutClose(device);
            if(closeResult==0)device=IntPtr.Zero;
            else canDisposeEvent=false; // Driver may still hold the callback event handle.
        }
        clips.Clear();
        clipOrder.Clear();
        if(canDisposeEvent)completed.Dispose();
    }
}
