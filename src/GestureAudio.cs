using System;
using System.Collections.Generic;
using System.Threading;

// One worker owns the audio device. Only clips from the same gesture queue together.
internal sealed class GestureAudio : IDisposable {
    readonly GestureOutput output;
    readonly Queue<Tuple<string,string>> clips=new Queue<Tuple<string,string>>();
    readonly Func<string,Func<bool>,bool> play;
    readonly Action reset,closeDevice;
    volatile int gesture;
    bool running,closed,resetPending,closePending;
    internal GestureAudio(){output=new GestureOutput();play=output.Play;reset=output.Reset;closeDevice=output.CloseDevice;}
    internal GestureAudio(Func<string,Func<bool>,bool> play,Action reset,Action closeDevice=null){
        this.play=play;this.reset=reset;this.closeDevice=closeDevice??reset;
    }
    internal void SetVolume(int percent){if(output!=null)output.VolumePercent=Math.Max(0,Math.Min(100,percent));}
    internal void BeginGesture(){CancelGesture(false);}
    internal void InvalidateDevice(){CancelGesture(true);}
    void CancelGesture(bool close){
        lock(clips){
            if(closed)return;
            gesture++;
            clips.Clear();
            resetPending=true;
            closePending|=close; // A new gesture must not undo a pending device change.
            StartWorker();
        }
    }
    void StartWorker(){
        if(running)return;
        running=true;
        ThreadPool.QueueUserWorkItem(Drain);
    }
    internal void Enqueue(string path,string fallback=null){
        if(path==null)return;
        lock(clips){
            if(closed)return;
            clips.Enqueue(Tuple.Create(path,fallback));
            StartWorker();
        }
    }
    void Drain(object state){
        try{
            while(true){
                Tuple<string,string> clip=null;
                int current;
                bool close;
                lock(clips){
                    current=gesture;
                    close=closePending;
                    if(resetPending){resetPending=closePending=false;}
                    else if(clips.Count>0){clip=clips.Dequeue();}
                    else return;
                }
                if(clip==null){
                    try{if(close)closeDevice();else reset();}
                    catch(Exception ex){ErrorLog.Write(close?"GestureAudio.CloseDevice":"GestureAudio.Reset",ex);}
                    continue;
                }
                Func<bool> cancelled=()=>current!=gesture;
                try{
                    if(!cancelled() && !play(clip.Item1,cancelled) && clip.Item2!=null &&
                       !string.Equals(clip.Item2,clip.Item1,StringComparison.OrdinalIgnoreCase) && !cancelled())
                        play(clip.Item2,cancelled);
                }catch(Exception ex){ErrorLog.Write("GestureAudio.Play",ex);}
            }
        }finally{
            lock(clips){
                // Release ownership only once, including work that arrived as the loop exited.
                running=false;
                if(closed){if(output!=null)output.Dispose();}
                else if(resetPending || clips.Count>0)StartWorker();
            }
        }
    }
    public void Dispose(){lock(clips){if(closed)return;closed=true;gesture++;resetPending=closePending=false;clips.Clear();if(!running && output!=null)output.Dispose();}}
}
