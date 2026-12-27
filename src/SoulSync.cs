using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;

internal sealed class SoulSync {
    internal const string HydrogenCardId="hydrogen-kimi";
    internal const string HeliumCardId="helium-kimi";
    internal const string NeonCardId="neon-kimi";
    internal const string CarbonCardId="carbon-kimi";

    readonly object gate=new object();
    readonly Func<string,bool> executor;
    readonly Func<string> readGlobalCharId;
    readonly bool synchronous;
    string lastSyncedCharId;
    string pendingCharId;
    bool running;

    internal SoulSync():this(ExecuteDefaultBind,ReadDefaultGlobalCharId,false){}

    SoulSync(Func<string,bool> executor,Func<string> readGlobalCharId,bool synchronous){
        this.executor=executor;
        this.readGlobalCharId=readGlobalCharId;
        this.synchronous=synchronous;
    }

    internal static SoulSync CreateNoOp(){
        return new SoulSync(delegate(string _){return true;},null,true);
    }

    internal static SoulSync CreateForTest(Func<string,bool> executor,bool synchronous,Func<string> readGlobalCharId=null){
        return new SoulSync(executor,readGlobalCharId,synchronous);
    }

    internal static string MapModelToCharacter(string modelId){
        if(string.IsNullOrWhiteSpace(modelId))return null;
        string normalized=modelId.Trim();
        if(normalized.IndexOf("hydrogen",StringComparison.OrdinalIgnoreCase)>=0)return HydrogenCardId;
        if(normalized.IndexOf("helium",StringComparison.OrdinalIgnoreCase)>=0)return HeliumCardId;
        if(normalized.IndexOf("neon",StringComparison.OrdinalIgnoreCase)>=0)return NeonCardId;
        if(normalized.IndexOf("carbon",StringComparison.OrdinalIgnoreCase)>=0)return CarbonCardId;
        return null;
    }

    internal static string ResolveCliPath(string homeDir){
        if(string.IsNullOrWhiteSpace(homeDir))return null;
        return Path.Combine(homeDir,".gemini","config","plugins","agy-soul","scripts","card-cli.mjs");
    }

    internal static string ResolveDataDir(string homeDir){
        string envDir=Environment.GetEnvironmentVariable("AGY_SOUL_DATA_DIR");
        if(!string.IsNullOrWhiteSpace(envDir))return envDir.Trim();
        if(string.IsNullOrWhiteSpace(homeDir))return null;
        return Path.Combine(homeDir,".gemini","config","agy-soul");
    }

    internal static string ResolveNodeExecutable(){
        string pathEnv=Environment.GetEnvironmentVariable("PATH")??"";
        string[] parts=pathEnv.Split(new char[]{';'},StringSplitOptions.RemoveEmptyEntries);
        for(int i=0;i<parts.Length;i++){
            string dir=parts[i].Trim().Trim('"');
            if(string.IsNullOrEmpty(dir))continue;
            try{
                string candidate=Path.Combine(dir,"node.exe");
                if(File.Exists(candidate))return candidate;
            }catch(ArgumentException){}
        }
        string[] fallbacks=new string[]{
            @"E:\NodeJS\node.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"nodejs","node.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","nodejs","node.exe")
        };
        for(int i=0;i<fallbacks.Length;i++){
            try{
                if(!string.IsNullOrWhiteSpace(fallbacks[i]) && File.Exists(fallbacks[i]))return fallbacks[i];
            }catch(ArgumentException){}
        }
        return null;
    }

    internal void ResetCache(){
        lock(gate){
            lastSyncedCharId=null;
        }
    }

    internal void RequestSync(string modelId,bool enabled){
        string target=enabled?MapModelToCharacter(modelId):null;
        lock(gate){
            if(target==pendingCharId)return;
            pendingCharId=target;
            if(running){
                Monitor.Pulse(gate);
                return;
            }
            if(target==null || (readGlobalCharId==null && target==lastSyncedCharId)){
                pendingCharId=null;
                return;
            }
            running=true;
        }
        if(synchronous)DrainLoop();
        else ThreadPool.QueueUserWorkItem(delegate{DrainLoop();});
    }

    void DrainLoop(){
        while(true){
            string next;
            lock(gate){
                // Restart the settling interval on a different selection or cancellation.
                if(!synchronous && pendingCharId!=null && Monitor.Wait(gate,200))continue;
                next=pendingCharId;
                if(next==null){
                    running=false;
                    return;
                }
            }
            string current=null;
            try{
                if(readGlobalCharId!=null)current=readGlobalCharId();
            }catch(Exception){}
            lock(gate){
                if(pendingCharId!=next)continue;
                pendingCharId=null;
            }
            // Never let the CLI rebuild unreadable bindings from defaults.
            if(readGlobalCharId!=null && (current==null || current==next))continue;
            try{
                if(executor!=null && executor(next)){
                    lock(gate){lastSyncedCharId=next;}
                }
            }catch(Exception){}
        }
    }

    static string ReadDefaultGlobalCharId(){
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string dataDir=ResolveDataDir(home);
        if(string.IsNullOrWhiteSpace(dataDir))return null;
        return ReadGlobalCharId(Path.Combine(dataDir,"bindings.json"));
    }

    internal static string ReadGlobalCharId(string bindingsPath){
        try{
            string json=File.ReadAllText(bindingsPath);
            var root=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
            object globalObj;
            if(root==null || !root.TryGetValue("global",out globalObj))return null;
            var global=globalObj as Dictionary<string,object>;
            object charObj;
            if(global==null || !global.TryGetValue("characterId",out charObj))return null;
            string id=charObj as string;
            return id!=null && System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-z0-9][a-z0-9_-]{0,63}\z")?id:null;
        }catch(Exception){
            return null;
        }
    }

    static bool ExecuteDefaultBind(string charId){
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string cliPath=ResolveCliPath(home);
        if(string.IsNullOrWhiteSpace(cliPath) || !File.Exists(cliPath))return false;
        string dataDir=ResolveDataDir(home);
        if(string.IsNullOrWhiteSpace(dataDir))return false;
        string cardPath=Path.Combine(dataDir,"characters",charId+".md");
        if(!File.Exists(cardPath))return false;
        string nodeExe=ResolveNodeExecutable();
        if(string.IsNullOrWhiteSpace(nodeExe))return false;

        // Widget has no active conversation ID. Only update the global fallback;
        // agy-soul gives explicit pill locks and conversation pauses precedence.
        var psi=new ProcessStartInfo{
            FileName=nodeExe,
            Arguments="\""+cliPath+"\" bind --scope global --char "+charId,
            UseShellExecute=false,
            CreateNoWindow=true,
            RedirectStandardOutput=true,
            RedirectStandardError=true
        };
        try{
            using(var proc=Process.Start(psi)){
                if(proc==null)return false;
                if(!proc.WaitForExit(5000)){
                    try{proc.Kill();}catch(Exception){}
                    return false;
                }
                return proc.ExitCode==0;
            }
        }catch(Exception){
            return false;
        }
    }
}
