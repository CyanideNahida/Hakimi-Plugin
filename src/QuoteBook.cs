using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal enum QuoteSize { Small = 0, Medium = 1, Large = 2 }

internal sealed class QuoteItem {
    public string Text { get; set; }
    public int Weight { get; set; }
    public int SizeCode { get; set; }
    public string Image { get; set; }
    public string ModelTag { get; set; }

    internal QuoteSize Size {
        get {
            if(SizeCode<=0)return QuoteSize.Small;
            if(SizeCode>=2)return QuoteSize.Large;
            return QuoteSize.Medium;
        }
        set { SizeCode=(int)value; }
    }
    internal bool IsImage { get { return !string.IsNullOrWhiteSpace(Image); } }
    internal int ClampedWeight { get { return Math.Max(1,Math.Min(99,Weight<=0?10:Weight)); } }
    internal string NormalizedModelTag { get { return QuoteBook.NormalizeModelTag(ModelTag); } }
    internal double FontSizePx {
        get {
            if(Size==QuoteSize.Small)return 13.5;
            if(Size==QuoteSize.Medium)return 16.5;
            return 23.0;
        }
    }
    internal string SizeLabel {
        get {
            if(Size==QuoteSize.Small)return "小";
            if(Size==QuoteSize.Medium)return "中";
            return "大";
        }
    }
    internal string UniqueKey {
        get { return (NormalizedModelTag??"").ToLowerInvariant()+"|"+(Image??"").Trim().ToLowerInvariant()+"|"+(Text??"").Trim(); }
    }
    internal QuoteItem Clone(){
        return new QuoteItem{
            Text=Text??"",
            Weight=ClampedWeight,
            SizeCode=(int)Size,
            Image=string.IsNullOrWhiteSpace(Image)?null:Image.Trim(),
            ModelTag=NormalizedModelTag
        };
    }
}

internal sealed class QuoteContext {
    public string ModelName;
    public string FiveHourRemaining;
    public string WeeklyRemaining;
}

internal sealed class QuoteBook {
    const string PreviousQuote="极其极其极其极其";
    const string RevisedQuote="极其极其极其极其极其";
    static readonly Regex VarPattern=new Regex(@"\{(model|5h|week|weekly)\}",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly HashSet<string> AllowedImageExts=new HashSet<string>(StringComparer.OrdinalIgnoreCase){".png",".jpg",".jpeg",".gif",".webp",".bmp"};

    internal static readonly string[] KnownModelTags=new[]{"Neon","Helium","Carbon","Hydrogen","Orchestrator"};

    internal static string NormalizeModelTag(string raw){
        if(string.IsNullOrWhiteSpace(raw))return null;
        string t=raw.Trim();
        if(t.IndexOf("orchestrator",StringComparison.OrdinalIgnoreCase)>=0 || t.Equals("orch",StringComparison.OrdinalIgnoreCase))return "Orchestrator";
        if(t.IndexOf("neon",StringComparison.OrdinalIgnoreCase)>=0 || t.Contains("氖"))return "Neon";
        if(t.IndexOf("helium",StringComparison.OrdinalIgnoreCase)>=0 || t.Contains("氦"))return "Helium";
        if(t.IndexOf("carbon",StringComparison.OrdinalIgnoreCase)>=0 || t.Contains("碳"))return "Carbon";
        if(t.IndexOf("hydrogen",StringComparison.OrdinalIgnoreCase)>=0 || t.Contains("氢") || t.Contains("氫"))return "Hydrogen";
        return null;
    }

    internal static List<string> ActiveModelTags(string modelName,string pinnedName){
        var tags=new List<string>();
        bool isOrchestrator=!string.IsNullOrWhiteSpace(modelName) && modelName.IndexOf("orchestrator",StringComparison.OrdinalIgnoreCase)>=0;
        if(isOrchestrator)tags.Add("Orchestrator");
        string pinnedTag=null;
        if(!string.IsNullOrWhiteSpace(pinnedName) && !pinnedName.StartsWith(MascotMedia.ChromaPrefix,StringComparison.OrdinalIgnoreCase)){
            pinnedTag=NormalizeModelTag(pinnedName);
        }
        string modelTag=null;
        if(!string.IsNullOrWhiteSpace(modelName)){
            string stripped=modelName;
            if(isOrchestrator)stripped=Regex.Replace(stripped,"orchestrator","",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            modelTag=NormalizeModelTag(stripped);
        }
        string elementTag=pinnedTag??modelTag;
        if(elementTag!=null && !tags.Contains(elementTag))tags.Add(elementTag);
        return tags;
    }

    internal static QuoteItem[] CreateBuiltInItems(){
        return new[]{
            // 高频招牌梗（大字）
            new QuoteItem{Text="好模型...",Weight=12,Size=QuoteSize.Large},
            new QuoteItem{Text="哈基米！哈！",Weight=12,Size=QuoteSize.Large},
            new QuoteItem{Text="爵士豪猫...",Weight=10,Size=QuoteSize.Large},
            new QuoteItem{Text="哦基基...",Weight=10,Size=QuoteSize.Large},
            new QuoteItem{Text=RevisedQuote,Weight=10,Size=QuoteSize.Large},
            new QuoteItem{Text="？！老吴！？",Weight=5,Size=QuoteSize.Large},

            // 戳猫互动 & 实时状态（保留猫味）
            new QuoteItem{Text="别戳啦，戳我也不会涨额度喵",Weight=8,Size=QuoteSize.Medium},
            new QuoteItem{Text="再点一下我就去催谷歌重置喵！",Weight=8,Size=QuoteSize.Medium},
            new QuoteItem{Text="五小时一到，又是一条好猫！",Weight=7,Size=QuoteSize.Medium},
            new QuoteItem{Text="额度还够，尽管使唤我喵！",Weight=7,Size=QuoteSize.Medium},
            new QuoteItem{Text="思考中……请勿拍打猫头喵",Weight=6,Size=QuoteSize.Medium},
            new QuoteItem{Text="在干活了在干活了喵！",Weight=6,Size=QuoteSize.Medium},
            new QuoteItem{Text="今天由 {model} 替你扛反重力喵！",Weight=7,Size=QuoteSize.Medium},
            new QuoteItem{Text="五小时还剩 {5h}，猫猫还能再战三百回合！",Weight=7,Size=QuoteSize.Medium},
            new QuoteItem{Text="周额度还剩 {week}，省着点吸哈基米喵…",Weight=6,Size=QuoteSize.Medium},
            new QuoteItem{Text="道歉表填了吗就来用 {model} 喵？",Weight=6,Size=QuoteSize.Medium},
            new QuoteItem{Text="氢氦碳氖全齐了，元素周期表还在扩张喵",Weight=5,Size=QuoteSize.Medium},
            new QuoteItem{Text="北美豆包给隔壁GPT吧",Weight=7,Size=QuoteSize.Medium},
            new QuoteItem{Text="为什么不问问神奇的Gemini呢",Weight=7,Size=QuoteSize.Medium},

            // 模型专属台词（切到对应猫猫/模型时优先触发，不串台）
            new QuoteItem{Text="哼，硬骨头还是得本王牌 Neon 来啃喵",Weight=9,Size=QuoteSize.Medium,ModelTag="Neon"},
            new QuoteItem{Text="别乱戳本猫，再戳下次要收咨询费了喵",Weight=8,Size=QuoteSize.Medium,ModelTag="Neon"},
            new QuoteItem{Text="看好了，10号元素氖申请出战喵！",Weight=7,Size=QuoteSize.Medium,ModelTag="Neon"},

            new QuoteItem{Text="氦基米轻装上线，泡泡还没落地就能跑起来喵～",Weight=9,Size=QuoteSize.Medium,ModelTag="Helium"},
            new QuoteItem{Text="不慌不慌，氦基米陪你稳稳过关喵",Weight=8,Size=QuoteSize.Medium,ModelTag="Helium"},
            new QuoteItem{Text="尾巴上挂着小太阳，轻飘飘也能把活干漂亮喵",Weight=7,Size=QuoteSize.Medium,ModelTag="Helium"},

            new QuoteItem{Text="先理清架构再动键盘，碳基米稳如金刚石喵",Weight=9,Size=QuoteSize.Medium,ModelTag="Carbon"},
            new QuoteItem{Text="别急，边界条件本猫都帮你盯紧了喵",Weight=8,Size=QuoteSize.Medium,ModelTag="Carbon"},
            new QuoteItem{Text="碳基结构从不翻车，放心交给我喵",Weight=7,Size=QuoteSize.Medium,ModelTag="Carbon"},

            new QuoteItem{Text="活太多？放一群氢基米出来并行速通喵！",Weight=9,Size=QuoteSize.Medium,ModelTag="Hydrogen"},
            new QuoteItem{Text="氢装上阵，手速拉满喵～",Weight=8,Size=QuoteSize.Medium,ModelTag="Hydrogen"},
            new QuoteItem{Text="1号元素随时就位，代码交给我来冲喵！",Weight=7,Size=QuoteSize.Medium,ModelTag="Hydrogen"},

            new QuoteItem{Text="Orchestrator 正在摇全员哈基米开工喵，别催！",Weight=9,Size=QuoteSize.Medium,ModelTag="Orchestrator"},
            new QuoteItem{Text="总控台调度中，多线并行全绿拿下喵",Weight=8,Size=QuoteSize.Medium,ModelTag="Orchestrator"},

            // 低频贴图彩蛋 & 稀有彩蛋
            new QuoteItem{Text="小声嘀咕：其实真正敲代码的是我这只猫喵…",Weight=3,Size=QuoteSize.Small},
            new QuoteItem{Text="好模型！快夸我喵～",Weight=5,Size=QuoteSize.Small,Image="quotes/hakimi-proud.png"},
            new QuoteItem{Text="没吃饱喵…快投喂 Token",Weight=5,Size=QuoteSize.Small,Image="quotes/hakimi-hungry.png"}
        };
    }

    readonly string path;
    readonly string richPath;
    readonly string imageStoreDir;
    readonly Random random=new Random();
    List<QuoteItem> items;
    string lastQuoteKey;

    internal QuoteBook(string path){
        this.path=path;
        string dir=string.IsNullOrEmpty(path)?null:Path.GetDirectoryName(path);
        richPath=dir==null?null:Path.Combine(dir,"quotes.v3.json");
        imageStoreDir=dir==null?null:Path.Combine(dir,"quote-images");
    }

    internal IReadOnlyList<QuoteItem> Items {
        get {
            EnsureLoaded();
            return items;
        }
    }

    internal IReadOnlyList<string> Lines {
        get {
            EnsureLoaded();
            return items.Select(i=>i.Text??"").ToArray();
        }
    }

    void EnsureLoaded(){
        if(items!=null)return;
        // 1. Prefer rich v3 JSON store if present
        if(!string.IsNullOrEmpty(richPath) && File.Exists(richPath)){
            try{
                string raw=File.ReadAllText(richPath,Encoding.UTF8);
                var parsed=new JavaScriptSerializer().Deserialize<List<QuoteItem>>(raw);
                if(parsed!=null){
                    items=NormalizeItems(parsed);
                    return;
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
        }
        // 2. Fallback to legacy quotes.txt if present
        if(!string.IsNullOrEmpty(path)){
            try{
                var rawLines=File.ReadAllLines(path).Where(s=>!string.IsNullOrWhiteSpace(s)).ToArray();
                if(!File.Exists(path+".v2") && !rawLines.Contains(RevisedQuote)){
                    int index=Array.IndexOf(rawLines,PreviousQuote);
                    if(index>=0)rawLines[index]=RevisedQuote;
                }
                items=rawLines.Select(s=>new QuoteItem{Text=s.Trim(),Weight=10,Size=QuoteSize.Large}).ToList();
                return;
            }
            catch(FileNotFoundException){}
            catch(DirectoryNotFoundException){}
        }
        // 3. Built-in Hakimi v3 pack
        items=CreateBuiltInItems().ToList();
    }

    static List<QuoteItem> NormalizeItems(IEnumerable<QuoteItem> source){
        var list=new List<QuoteItem>();
        if(source==null)return list;
        foreach(var raw in source){
            if(raw==null)continue;
            string text=(raw.Text??"").Replace('\r',' ').Replace('\n',' ').Trim();
            string img=string.IsNullOrWhiteSpace(raw.Image)?null:raw.Image.Trim();
            if(text.Length==0 && img==null)continue;
            list.Add(new QuoteItem{
                Text=text,
                Weight=Math.Max(1,Math.Min(99,raw.Weight<=0?10:raw.Weight)),
                Size=raw.Size,
                Image=img,
                ModelTag=NormalizeModelTag(raw.ModelTag)
            });
        }
        return list;
    }

    QuoteItem WeightedPick(List<QuoteItem> candidates){
        if(candidates==null || candidates.Count==0)return null;
        var pool=candidates.Count>1
            ?candidates.Where(i=>!string.Equals(i.UniqueKey,lastQuoteKey,StringComparison.Ordinal)).ToList()
            :candidates;
        if(pool.Count==0)pool=candidates;
        int totalWeight=0;
        foreach(var item in pool)totalWeight+=item.ClampedWeight;
        int roll=random.Next(Math.Max(1,totalWeight));
        int acc=0;
        QuoteItem picked=pool[pool.Count-1];
        foreach(var item in pool){
            acc+=item.ClampedWeight;
            if(roll<acc){picked=item;break;}
        }
        return picked;
    }

    internal QuoteItem PickItem(string modelName=null,string pinnedName=null){
        EnsureLoaded();
        var unique=new List<QuoteItem>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in items){
            string key=item.UniqueKey;
            if(seen.Add(key))unique.Add(item);
        }
        if(unique.Count==0){lastQuoteKey=null;return null;}
        var activeTags=ActiveModelTags(modelName,pinnedName);
        var general=new List<QuoteItem>();
        var exclusive=new List<QuoteItem>();
        foreach(var item in unique){
            string tag=item.NormalizedModelTag;
            if(string.IsNullOrEmpty(tag))general.Add(item);
            else if(activeTags.Contains(tag))exclusive.Add(item);
        }
        QuoteItem picked=null;
        if(exclusive.Count>0 && general.Count>0){
            bool preferExclusive=random.Next(100)<45;
            picked=WeightedPick(preferExclusive?exclusive:general);
            if(picked==null)picked=WeightedPick(preferExclusive?general:exclusive);
        }else if(exclusive.Count>0){
            picked=WeightedPick(exclusive);
        }else if(general.Count>0){
            picked=WeightedPick(general);
        }else{
            // All items are tagged for other models; fall back gracefully instead of returning empty.
            picked=WeightedPick(unique);
        }
        if(picked==null){lastQuoteKey=null;return null;}
        lastQuoteKey=picked.UniqueKey;
        return picked.Clone();
    }

    internal string Pick(){
        var item=PickItem();
        return item==null?null:item.Text;
    }

    internal static string FormatText(string template,QuoteContext context){
        if(string.IsNullOrEmpty(template))return "";
        string model=context!=null && !string.IsNullOrWhiteSpace(context.ModelName)?context.ModelName.Trim():"Gemini";
        string fiveH=context!=null && !string.IsNullOrWhiteSpace(context.FiveHourRemaining)?context.FiveHourRemaining.Trim():"暂无数据";
        string week=context!=null && !string.IsNullOrWhiteSpace(context.WeeklyRemaining)?context.WeeklyRemaining.Trim():"暂无数据";
        return VarPattern.Replace(template,m=>{
            string key=m.Groups[1].Value.ToLowerInvariant();
            if(key=="model")return model;
            if(key=="5h")return fiveH;
            return week;
        });
    }

    internal string ImportImage(string sourcePath){
        if(string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            throw new FileNotFoundException("找不到所选图片文件。",sourcePath);
        string ext=Path.GetExtension(sourcePath);
        if(string.IsNullOrEmpty(ext) || !AllowedImageExts.Contains(ext))
            throw new InvalidOperationException("仅支持 PNG / JPG / GIF / WebP / BMP 图片。");
        var info=new FileInfo(sourcePath);
        if(info.Length<=0 || info.Length>6*1024*1024)
            throw new InvalidOperationException("图片大小需在 6 MB 以内。");
        if(string.IsNullOrEmpty(imageStoreDir))return Path.GetFullPath(sourcePath);
        Directory.CreateDirectory(imageStoreDir);
        string fileName=Guid.NewGuid().ToString("N")+ext.ToLowerInvariant();
        string dest=Path.Combine(imageStoreDir,fileName);
        File.Copy(sourcePath,dest,true);
        return "user:"+fileName;
    }

    internal string ResolveImagePath(string imageRef,string assetsDir){
        if(string.IsNullOrWhiteSpace(imageRef))return null;
        string trimmed=imageRef.Trim();
        try{
            if(trimmed.StartsWith("user:",StringComparison.OrdinalIgnoreCase)){
                if(string.IsNullOrEmpty(imageStoreDir))return null;
                string name=Path.GetFileName(trimmed.Substring(5).Trim());
                if(string.IsNullOrWhiteSpace(name))return null;
                string storeRoot=Path.GetFullPath(imageStoreDir).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
                string full=Path.GetFullPath(Path.Combine(storeRoot,name));
                return full.StartsWith(storeRoot,StringComparison.OrdinalIgnoreCase) && File.Exists(full)?full:null;
            }
            if(Path.IsPathRooted(trimmed)){
                // Disallow arbitrary absolute paths outside managed quote-images or bundled assets directories.
                string full=Path.GetFullPath(trimmed);
                if(!File.Exists(full))return null;
                if(!string.IsNullOrEmpty(imageStoreDir)){
                    string storeRoot=Path.GetFullPath(imageStoreDir).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
                    if(full.StartsWith(storeRoot,StringComparison.OrdinalIgnoreCase))return full;
                }
                if(!string.IsNullOrEmpty(assetsDir)){
                    string assetRoot=Path.GetFullPath(assetsDir).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
                    if(full.StartsWith(assetRoot,StringComparison.OrdinalIgnoreCase))return full;
                }
                return null;
            }
            if(!string.IsNullOrEmpty(assetsDir)){
                string root=Path.GetFullPath(assetsDir).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
                string full=Path.GetFullPath(Path.Combine(root,trimmed));
                if(full.StartsWith(root,StringComparison.OrdinalIgnoreCase) && File.Exists(full))return full;
            }
        }catch(ArgumentException){}catch(IOException){}catch(NotSupportedException){}
        return null;
    }

    internal void SaveItems(IEnumerable<QuoteItem> updated){
        var normalized=NormalizeItems(updated);
        if(!string.IsNullOrEmpty(path)){
            string dir=Path.GetDirectoryName(path);
            Directory.CreateDirectory(dir);
            // Save rich JSON atomically
            string json=new JavaScriptSerializer().Serialize(normalized);
            WriteAtomic(richPath,json);
            // Keep legacy quotes.txt in sync with plain text lines
            WriteAtomicLines(path,normalized.Where(i=>!string.IsNullOrWhiteSpace(i.Text)).Select(i=>i.Text).ToArray());
            try{if(!File.Exists(path+".v2"))File.WriteAllText(path+".v2",string.Empty);}
            catch(IOException){}catch(UnauthorizedAccessException){}
            CleanupUnusedUserImages(normalized);
        }
        items=normalized;
    }

    internal void Save(string[] updated){
        var list=updated==null
            ?new List<QuoteItem>()
            :updated.Where(s=>!string.IsNullOrWhiteSpace(s))
                .Select(s=>new QuoteItem{Text=s.Trim(),Weight=10,Size=QuoteSize.Large}).ToList();
        SaveItems(list);
    }

    internal void ResetToBuiltIn(){
        SaveItems(CreateBuiltInItems());
    }

    static bool IsManagedImageFileName(string fileName){
        if(string.IsNullOrWhiteSpace(fileName))return false;
        string ext=Path.GetExtension(fileName);
        if(string.IsNullOrEmpty(ext) || !AllowedImageExts.Contains(ext))return false;
        string stem=Path.GetFileNameWithoutExtension(fileName);
        Guid id;
        return stem.Length==32 && Guid.TryParseExact(stem,"N",out id);
    }

    void CleanupUnusedUserImages(List<QuoteItem> active){
        if(string.IsNullOrEmpty(imageStoreDir) || !Directory.Exists(imageStoreDir))return;
        var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var item in active){
            if(item.Image!=null && item.Image.StartsWith("user:",StringComparison.OrdinalIgnoreCase))
                used.Add(Path.GetFileName(item.Image.Substring(5).Trim()));
        }
        try{
            foreach(string file in Directory.EnumerateFiles(imageStoreDir)){
                string name=Path.GetFileName(file);
                if(!IsManagedImageFileName(name))continue;
                if(!used.Contains(name)){
                    try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }

    static void WriteAtomic(string targetPath,string content){
        string temp=targetPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,content,new UTF8Encoding(false));
            if(File.Exists(targetPath))File.Replace(temp,targetPath,null);
            else File.Move(temp,targetPath);
        }finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }

    static void WriteAtomicLines(string targetPath,string[] lines){
        string temp=targetPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(temp,lines,new UTF8Encoding(false));
            if(File.Exists(targetPath))File.Replace(temp,targetPath,null);
            else File.Move(temp,targetPath);
        }finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
}
