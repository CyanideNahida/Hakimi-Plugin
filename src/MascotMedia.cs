using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed class MascotMedia {
    static readonly System.Text.RegularExpressions.Regex EffortTail=new System.Text.RegularExpressions.Regex(
        @"^(.*?)(?:\s*[(（]\s*(?:Minimal|Min|Low|Medium|Med|High|X-?High|Ex\s*High|Extra(?:\s*High)?|Extreme\s*High|Max|极低|極低|最低|中等|超高|极高|極高|特高|额外高?|額外高?|最大|低|中|高)\s*[)）]|(?:\s*[·•]\s*|\s+)(?:Minimal|Min|Low|Medium|Med|High|X-?High|Ex\s*High|Extra(?:\s*High)?|Extreme\s*High|Max|极低|極低|最低|中等|超高|极高|極高|特高|额外高?|額外高?|最大|低|中|高))$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    static readonly System.Text.RegularExpressions.Regex OrchestratorParen=new System.Text.RegularExpressions.Regex(
        @"^(?:Gemini\s+Pro\s+)?Orchestrator\s*\(\s*([^)]+)\s*\)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    static readonly System.Text.RegularExpressions.Regex OrchestratorPrefix=new System.Text.RegularExpressions.Regex(
        @"^(?:Gemini\s+Pro\s+)?Orchestrator(?:\s*[·•:\-]\s*|\s+)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    static readonly System.Text.RegularExpressions.Regex GeminiPrefix=new System.Text.RegularExpressions.Regex(
        @"^Gemini(?:\s+\d+(?:\.\d+)?)?\s+",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    internal static string StripEffortSuffix(string modelId){
        if(string.IsNullOrWhiteSpace(modelId))return "";
        string name=modelId.Trim();
        var match=EffortTail.Match(name);
        if(match.Success && !string.IsNullOrWhiteSpace(match.Groups[1].Value))
            return match.Groups[1].Value.Trim();
        return name;
    }
    internal const string ChromaPrefix="chroma:";
    internal const string CustomSkinPrefix=CustomSkins.IdPrefix;
    static readonly Dictionary<string,string> ChromaNames=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
        {"01-ice-cyan.png","冰蓝·电光青"},
        {"02-violet-magenta.png","紫罗兰·洋红"},
        {"03-acid-lime.png","酸性青柠"},
        {"04-emerald.png","深海·祖母绿"},
        {"05-sakura-pearl.png","樱花·珠白"}
    };
    readonly Random chromaRng=new Random();
    public sealed class Profile {
        public string Image {get;set;}
        public string ClickSound {get;set;}
        public string PressSound {get;set;}
        public string TapSound {get;set;}
    }
    public sealed class Catalog {
        public Profile Default {get;set;}
        public Dictionary<string,Profile> Models {get;set;}
    }

    readonly Image portrait;
    readonly string folder;
    readonly Dictionary<string,Profile> models;
    readonly ImageSource defaultImage,defaultPressedImage;
    readonly string defaultImageName;
    ImageSource defaultLowImage,defaultDozeImage,defaultBlinkImage;
    bool defaultLowLoaded,defaultDozeLoaded,defaultBlinkLoaded;
    ImageSource idleImage,pressedImage,lowImage,dozeImage,blinkImage;
    bool lowLoaded,dozeLoaded,blinkLoaded;
    string currentSkinImageName;
    bool isPressed,isLowWeekly,isBlinking,isDozing,isWorking;
    bool crawlerMode,activeBuiltInCrawler,forcePortraitRefresh;
    string activeBuiltInCrawlerFile;
    ImageSource[] activeIdleFrames,activeWorkingFrames;
    int animFrameIndex;
    readonly Dictionary<string,ImageSource[]> builtInCrawlerFramesCache=new Dictionary<string,ImageSource[]>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,ImageSource[]> builtInCrawlerWorkingFramesCache=new Dictionary<string,ImageSource[]>(StringComparer.OrdinalIgnoreCase);
    internal bool IsLowWeekly {get{return isLowWeekly;}}
    internal bool IsDozing {get{return isDozing;}}
    internal bool IsBlinking {get{return isBlinking;}}
    internal bool IsWorking {get{return isWorking;}}
    internal bool IsCrawlerMode {get{return crawlerMode;}}
    internal bool IsPatrolSkin {get{return activeBuiltInCrawler;}}
    internal bool PatrolFacesLeft {get{return activeBuiltInCrawler;}}
    internal double PatrolBaseSpeed {get{return 65.0;}}
    internal bool HasWorkingSprite {get{return activeWorkingFrames!=null && activeWorkingFrames.Length>0;}}
    internal int SpriteAnimationFps {
        get{
            if(isWorking && activeWorkingFrames!=null && activeWorkingFrames.Length>1)return 24;
            if(activeBuiltInCrawler && activeIdleFrames!=null && activeIdleFrames.Length>1)return 12;
            return 0;
        }
    }
    internal bool HasSpriteAnimation {
        get{
            var frames=CurrentAnimFrames();
            return frames!=null && frames.Length>1;
        }
    }
    readonly Stretch defaultStretch;
    readonly string defaultSound,defaultPressSound;
    readonly Dictionary<string,ImageSource> images=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
    readonly Queue<string> imageOrder=new Queue<string>();
    // Only the active portrait's expressions or animation frames need hit masks.
    readonly Dictionary<ImageSource,AlphaHitMask> portraitMasks=new Dictionary<ImageSource,AlphaHitMask>();
    sealed class CustomFrames {
        internal CustomSkinInfo Skin;
        internal BitmapSource Idle,Pressed,Avatar;
    }
    readonly Dictionary<string,CustomSkinInfo> customSkins=new Dictionary<string,CustomSkinInfo>(StringComparer.OrdinalIgnoreCase);
    readonly List<CustomFrames> customCache=new List<CustomFrames>(4);
    string customSkinsFingerprint;
    internal IReadOnlyList<CustomSkinInfo> CustomSkinList {get;private set;}
    Profile selected;
    string selectedPortraitKey="";
    internal string ClickSoundPath {get;private set;}
    internal string DefaultTapSound {get;private set;}
    internal string TapSoundPath {get;private set;}
    internal string DefaultClickSound {get{return defaultSound;}}
    internal string DefaultPressSound {get{return defaultPressSound;}}
    internal string PressSoundPath {get;private set;}

    internal MascotMedia(string assets,Image portrait){
        folder=Path.GetFullPath(assets).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        this.portrait=portrait;
        CustomSkinList=new CustomSkinInfo[0];
        var catalog=ReadCatalog(Path.Combine(folder,"mascots.json"));
        var fallback=catalog.Default??new Profile();
        models=new Dictionary<string,Profile>(StringComparer.OrdinalIgnoreCase);
        if(catalog.Models!=null)foreach(var pair in catalog.Models)models[pair.Key]=pair.Value;
        string imageName=fallback.Image;
        var custom=ReadImage(imageName);
        if(custom==null){imageName="mascot.png";custom=ReadImage(imageName);}
        defaultImage=custom??portrait.Source;
        defaultImageName=custom==null?"character-sheet.png":imageName;
        defaultPressedImage=ReadVariantImage(defaultImageName,".pressed.png",defaultImage);
        idleImage=defaultImage;pressedImage=defaultPressedImage;
        currentSkinImageName=defaultImageName;
        defaultStretch=custom==null?portrait.Stretch:Stretch.Uniform;
        defaultSound=AssetPath(fallback.ClickSound,".wav");
        PressSoundPath=defaultPressSound=AssetPath(fallback.PressSound,".wav");
        TapSoundPath=DefaultTapSound=AssetPath(fallback.TapSound,".wav");
        portrait.Source=defaultImage;portrait.Stretch=defaultStretch;ClickSoundPath=defaultSound;
    }
    static Catalog ReadCatalog(string path){
        try{
            var root=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
            var catalog=new Catalog{Models=new Dictionary<string,Profile>()};
            if(root==null)return catalog;
            catalog.Default=ReadProfile(Field(root,"default"));
            var entries=Field(root,"models") as Dictionary<string,object>;
            if(entries!=null)foreach(var entry in entries)catalog.Models[entry.Key]=ReadProfile(entry.Value);
            return catalog;
        }
        catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
        return new Catalog();
    }
    static object Field(Dictionary<string,object> fields,string name){
        object exact;
        if(fields.TryGetValue(name,out exact))return exact;
        foreach(var field in fields)
            if(string.Equals(field.Key,name,StringComparison.OrdinalIgnoreCase))return field.Value;
        return null;
    }
    static Profile ReadProfile(object value){
        var fields=value as Dictionary<string,object>;
        if(fields==null)return null;
        return new Profile{Image=Field(fields,"image") as string,ClickSound=Field(fields,"clickSound") as string,
            PressSound=Field(fields,"pressSound") as string,TapSound=Field(fields,"tapSound") as string};
    }
    string AssetPath(string name,string extension){
        if(string.IsNullOrWhiteSpace(name))return null;
        try{
            if(Path.IsPathRooted(name) || name.Contains(":") || !extension.Equals(Path.GetExtension(name),StringComparison.OrdinalIgnoreCase))return null;
            var full=Path.GetFullPath(Path.Combine(folder,name));
            if(full.StartsWith(folder,StringComparison.OrdinalIgnoreCase) && File.Exists(full))return full;
        }catch(ArgumentException){}catch(IOException){}catch(NotSupportedException){}
        return null;
    }
    internal static DrawingImage ClipSheet(BitmapSource sheet,string clipPath){
        var drawing=new DrawingGroup();
        drawing.ClipGeometry=Geometry.Parse(File.ReadAllText(clipPath));
        drawing.Children.Add(new ImageDrawing(sheet,new System.Windows.Rect(0,0,sheet.PixelWidth,sheet.PixelHeight)));
        var result=new DrawingImage(drawing);result.Freeze();return result;
    }
    ImageSource ReadImage(string name){
        string path=AssetPath(name,".png");
        if(path==null)return null;
        ImageSource image;
        if(images.TryGetValue(path,out image))return image;
        try{
            using(var stream=File.OpenRead(path)){
                var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                var source=decoder.Frames[0];source.Freeze();
                string clip=Path.ChangeExtension(path,".clip");
                image=File.Exists(clip)?(ImageSource)ClipSheet(source,clip):source;
                if(imageOrder.Count>=32)images.Remove(imageOrder.Dequeue());
                imageOrder.Enqueue(path);images.Add(path,image);
                return image;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(FormatException){}catch(NotSupportedException){}catch(OverflowException){}
        return null;
    }
    static bool SameSpriteAlpha(BitmapSource idle,BitmapSource pressed){
        if(idle.PixelWidth!=pressed.PixelWidth || idle.PixelHeight!=pressed.PixelHeight ||
           idle.Width!=pressed.Width || idle.Height!=pressed.Height || idle.Format!=pressed.Format ||
           (idle.Format!=PixelFormats.Bgra32 && idle.Format!=PixelFormats.Pbgra32))return false;
        int stride=idle.PixelWidth*4;
        // Compare in bands so even full-size artwork needs no extra frame-sized buffer.
        int rows=Math.Max(1,32768/stride);
        var a=new byte[rows*stride];
        var b=new byte[rows*stride];
        for(int y=0;y<idle.PixelHeight;y+=rows){
            var rect=new Int32Rect(0,y,idle.PixelWidth,Math.Min(rows,idle.PixelHeight-y));
            idle.CopyPixels(rect,a,stride,0);
            pressed.CopyPixels(rect,b,stride,0);
            for(int i=3;i<rect.Height*stride;i+=4)if(a[i]!=b[i])return false;
        }
        return true;
    }
    ImageSource ReadVariantImage(string name,string suffix,ImageSource idle){
        if(string.IsNullOrWhiteSpace(name) || idle==null)return null;
        var sheet=ReadImage(Path.ChangeExtension(name,suffix)) as BitmapSource;
        if(sheet==null)return null;
        var group=new DrawingGroup();
        var drawing=idle as DrawingImage;
        var original=drawing==null?null:drawing.Drawing as DrawingGroup;
        if(original!=null && original.ClipGeometry!=null){
            // Sheet-based portraits share one outline across expressions.
            group.ClipGeometry=original.ClipGeometry;
            group.Children.Add(new ImageDrawing(sheet,new Rect(0,0,sheet.PixelWidth,sheet.PixelHeight)));
        }else{
            var sprite=idle as BitmapSource;
            if(sprite==null || sheet.PixelWidth<sprite.PixelWidth || sheet.PixelHeight<sprite.PixelHeight)return null;
            // A matching alpha channel is already its own mask. Applying it twice darkens anti-aliased edges.
            if(SameSpriteAlpha(sprite,sheet))return sheet;
            // Transparent sprites are cropped from the lower-right of the source sheet.
            var crop=new Int32Rect(sheet.PixelWidth-sprite.PixelWidth,sheet.PixelHeight-sprite.PixelHeight,
                sprite.PixelWidth,sprite.PixelHeight);
            group.OpacityMask=new ImageBrush(sprite){Stretch=Stretch.Fill};
            group.Children.Add(new ImageDrawing(new CroppedBitmap(sheet,crop),new Rect(0,0,idle.Width,idle.Height)));
        }
        var result=new DrawingImage(group);result.Freeze();return result;
    }
    void EnsureLowImageLoaded(){
        if(lowLoaded)return;
        lowLoaded=true;
        if(ReferenceEquals(idleImage,defaultImage)){
            if(!defaultLowLoaded){
                defaultLowLoaded=true;
                defaultLowImage=ReadVariantImage(defaultImageName,".low.png",defaultImage);
            }
            lowImage=defaultLowImage;
            return;
        }
        lowImage=ReadVariantImage(currentSkinImageName,".low.png",idleImage);
    }
    void EnsureDozeImageLoaded(){
        if(dozeLoaded)return;
        dozeLoaded=true;
        if(ReferenceEquals(idleImage,defaultImage)){
            if(!defaultDozeLoaded){
                defaultDozeLoaded=true;
                defaultDozeImage=ReadImage(Path.ChangeExtension(defaultImageName,".doze.png"));
            }
            dozeImage=defaultDozeImage;
            return;
        }
        dozeImage=string.IsNullOrWhiteSpace(currentSkinImageName)?null:ReadImage(Path.ChangeExtension(currentSkinImageName,".doze.png"));
    }
    void EnsureBlinkImageLoaded(){
        if(blinkLoaded)return;
        blinkLoaded=true;
        if(ReferenceEquals(idleImage,defaultImage)){
            if(!defaultBlinkLoaded){
                defaultBlinkLoaded=true;
                defaultBlinkImage=ReadImage(Path.ChangeExtension(defaultImageName,".blink.png"));
                if(defaultBlinkImage==null){EnsureDozeImageLoaded();defaultBlinkImage=dozeImage;}
            }
            blinkImage=defaultBlinkImage;
            return;
        }
        blinkImage=string.IsNullOrWhiteSpace(currentSkinImageName)?null:ReadImage(Path.ChangeExtension(currentSkinImageName,".blink.png"));
        if(blinkImage==null){EnsureDozeImageLoaded();blinkImage=dozeImage;}
    }
    internal bool HasDozeImage(){
        EnsureDozeImageLoaded();
        return dozeImage!=null;
    }
    internal bool HasBlinkImage(){
        EnsureBlinkImageLoaded();
        return blinkImage!=null;
    }
    internal bool HasLowImage(){
        EnsureLowImageLoaded();
        return lowImage!=null;
    }
    static BitmapSource MaterializeFrame(BitmapSource src){
        if(src==null || src.PixelWidth<=0 || src.PixelHeight<=0)return null;
        BitmapSource bgra=src.Format==PixelFormats.Bgra32?src:new FormatConvertedBitmap(src,PixelFormats.Bgra32,null,0);
        int w=bgra.PixelWidth,h=bgra.PixelHeight,stride=w*4;
        var pixels=new byte[stride*h];
        bgra.CopyPixels(pixels,stride,0);
        var flat=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,stride);
        flat.Freeze();
        return flat;
    }
    internal static ImageSource[] LoadSpriteFrames(string path,int frameCount){
        if(string.IsNullOrWhiteSpace(path) || !File.Exists(path))return null;
        int count=Math.Max(1,Math.Min(64,frameCount));
        try{
            var info=new FileInfo(path);
            if(info.Length<=0 || info.Length>16L*1024*1024)return null;
            using(var fs=File.OpenRead(path)){
                var dec=new PngBitmapDecoder(fs,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
                if(dec.Frames==null || dec.Frames.Count==0)return null;
                var sheet=dec.Frames[0];
                if(sheet.PixelWidth<=0 || sheet.PixelHeight<=0 || sheet.PixelWidth>16384 || sheet.PixelHeight>4096)return null;
                int cellW=sheet.PixelWidth/count;
                int cellH=sheet.PixelHeight;
                if(cellW<=0 || cellH<=0)return null;
                var frames=new ImageSource[count];
                for(int i=0;i<count;i++){
                    var cell=new CroppedBitmap(sheet,new Int32Rect(i*cellW,0,cellW,cellH));
                    frames[i]=MaterializeFrame(cell);
                }
                return frames;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(FormatException){}catch(NotSupportedException){}catch(OverflowException){}catch(ArgumentException){}
        return null;
    }
    bool TryLoadBuiltInCrawlerFrames(string imageName,out string resolvedFile,out ImageSource[] frames){
        resolvedFile=null;frames=null;
        string candidate=string.IsNullOrWhiteSpace(imageName)?null:Path.ChangeExtension(imageName,".crawler.png");
        string path=AssetPath(candidate,".png");
        if(path==null){
            candidate=Path.ChangeExtension(defaultImageName,".crawler.png");
            path=AssetPath(candidate,".png");
        }
        if(path==null)return false;
        if(builtInCrawlerFramesCache.TryGetValue(path,out frames) && frames!=null && frames.Length>0){
            resolvedFile=path;
            return true;
        }
        frames=LoadSpriteFrames(path,3);
        if(frames==null || frames.Length==0)return false;
        builtInCrawlerFramesCache[path]=frames;
        resolvedFile=path;
        return true;
    }
    bool TryLoadBuiltInCrawlerWorkingFrames(string crawlerResolvedFile,out ImageSource[] frames){
        frames=null;
        if(string.IsNullOrWhiteSpace(crawlerResolvedFile))return false;
        string workPath=Path.ChangeExtension(crawlerResolvedFile,".working.png");
        if(string.IsNullOrWhiteSpace(workPath) || !File.Exists(workPath))return false;
        if(builtInCrawlerWorkingFramesCache.TryGetValue(workPath,out frames) && frames!=null && frames.Length>0)return true;
        frames=LoadSpriteFrames(workPath,24);
        if(frames==null || frames.Length==0)return false;
        builtInCrawlerWorkingFramesCache[workPath]=frames;
        return true;
    }
    ImageSource[] CurrentAnimFrames(){
        if(isWorking && activeWorkingFrames!=null && activeWorkingFrames.Length>0)return activeWorkingFrames;
        if(activeIdleFrames!=null && activeIdleFrames.Length>0)return activeIdleFrames;
        return null;
    }
    ImageSource CurrentIdleFrame(){
        if(activeIdleFrames!=null && activeIdleFrames.Length>0)
            return activeIdleFrames[animFrameIndex%activeIdleFrames.Length];
        return idleImage;
    }
    internal void SetSpriteFrameIndex(long index){
        var frames=CurrentAnimFrames();
        if(frames==null || frames.Length<=1)return;
        int next=(int)(((index%frames.Length)+frames.Length)%frames.Length);
        if(next==animFrameIndex)return;
        animFrameIndex=next;
        UpdatePortraitSource();
    }
    internal void SetCrawlerMode(bool enabled){
        if(crawlerMode==enabled)return;
        crawlerMode=enabled;
        forcePortraitRefresh=true;
    }
    internal void SetWorking(bool working){
        if(isWorking==working)return;
        isWorking=working;
        animFrameIndex=0;
        UpdatePortraitSource();
    }
    void UpdatePortraitSource(){
        ImageSource next;
        bool useUniform=false;
        if(activeBuiltInCrawler){
            if(isWorking && activeWorkingFrames!=null && activeWorkingFrames.Length>0){
                next=activeWorkingFrames[animFrameIndex%activeWorkingFrames.Length];
            }else{
                next=CurrentIdleFrame();
            }
            useUniform=true;
        }else if(isPressed && pressedImage!=null){
            next=pressedImage;
        }else if(isLowWeekly){
            EnsureLowImageLoaded();
            next=lowImage??idleImage;
        }else if(isDozing){
            EnsureDozeImageLoaded();
            if(dozeImage!=null){next=dozeImage;useUniform=true;}
            else next=idleImage;
        }else if(isBlinking){
            EnsureBlinkImageLoaded();
            if(blinkImage!=null){next=blinkImage;useUniform=true;}
            else next=idleImage;
        }else{
            next=idleImage;
        }
        portrait.Source=next;
        portrait.Stretch=useUniform?Stretch.Uniform:(ReferenceEquals(idleImage,defaultImage)?defaultStretch:Stretch.Uniform);
    }
    internal void SetPressed(bool pressed){
        isPressed=pressed;
        UpdatePortraitSource();
    }
    internal bool HitTestPortrait(Point pointInButton,Size buttonSize,double facingScaleX=1.0,double patrolAngleDeg=0.0){
        var source=portrait.Source;
        if(source==null)return false;
        AlphaHitMask mask;
        if(!portraitMasks.TryGetValue(source,out mask)){
            if(!activeBuiltInCrawler && pressedImage!=null && (source==idleImage || source==pressedImage)){
                mask=AlphaHitMask.Union(AlphaHitMask.FromImageSource(idleImage),AlphaHitMask.FromImageSource(pressedImage));
                portraitMasks[idleImage]=portraitMasks[pressedImage]=mask;
            }else{
                mask=AlphaHitMask.FromImageSource(source);
                portraitMasks[source]=mask;
            }
        }
        return mask!=null && mask.HitTest(pointInButton,buttonSize,portrait.Stretch,facingScaleX,patrolAngleDeg);
    }
    internal void SetLowWeekly(bool low){
        if(isLowWeekly==low)return;
        isLowWeekly=low;
        UpdatePortraitSource();
    }
    internal void SetBlinking(bool blinking){
        if(isBlinking==blinking)return;
        isBlinking=blinking;
        UpdatePortraitSource();
    }
    internal void SetDozing(bool dozing){
        if(isDozing==dozing)return;
        isDozing=dozing;
        UpdatePortraitSource();
    }
    static string UnwrapOrchestrator(string candidate){
        if(string.IsNullOrWhiteSpace(candidate))return candidate;
        var paren=OrchestratorParen.Match(candidate);
        if(paren.Success)return paren.Groups[1].Value.Trim();
        string stripped=OrchestratorPrefix.Replace(candidate,"").Trim();
        return string.IsNullOrEmpty(stripped)?candidate:stripped;
    }
    Profile LookupProfile(string candidate){
        Profile profile=null;
        if(string.IsNullOrWhiteSpace(candidate))return null;
        if(models.TryGetValue(candidate,out profile))return profile;
        string unwrapped=UnwrapOrchestrator(candidate);
        if(!string.Equals(unwrapped,candidate,StringComparison.OrdinalIgnoreCase)){
            unwrapped=StripEffortSuffix(unwrapped);
            if(models.TryGetValue(unwrapped,out profile))return profile;
            candidate=unwrapped;
        }
        string stripped=GeminiPrefix.Replace(candidate,"").Trim();
        if(!string.IsNullOrEmpty(stripped) && !string.Equals(stripped,candidate,StringComparison.OrdinalIgnoreCase))
            models.TryGetValue(stripped,out profile);
        return profile;
    }
    Profile ProfileFor(string modelId){
        Profile profile=null;
        if(!string.IsNullOrWhiteSpace(modelId)){
            string name=modelId.Trim();
            profile=LookupProfile(name);
            if(profile==null){
                string baseName=StripEffortSuffix(name);
                if(!string.IsNullOrEmpty(baseName) && !string.Equals(baseName,name,StringComparison.Ordinal))
                    profile=LookupProfile(baseName);
                if(profile==null && (name.Contains("-") || name.StartsWith("models/",StringComparison.OrdinalIgnoreCase)))
                    profile=LookupProfile(StripEffortSuffix(UsageHistory.FormatModelName(name)));
            }
        }
        return profile;
    }
    internal string[] ListChromaSkins(){
        string dir=Path.Combine(folder,"chroma");
        if(!Directory.Exists(dir))return new string[0];
        var list=new List<string>();
        try{
            foreach(string file in Directory.EnumerateFiles(dir,"*.png")){
                string name=Path.GetFileName(file);
                if(string.IsNullOrWhiteSpace(name) || name.EndsWith(".pressed.png",StringComparison.OrdinalIgnoreCase))continue;
                list.Add(name);
            }
            list.Sort(StringComparer.OrdinalIgnoreCase);
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return list.ToArray();
    }
    internal string RollChromaSkin(string currentFile){
        var pool=ListChromaSkins();
        if(pool.Length==0)return null;
        if(pool.Length==1)return pool[0];
        var candidates=new List<string>(pool.Length);
        foreach(string file in pool){
            if(!string.Equals(file,currentFile,StringComparison.OrdinalIgnoreCase))candidates.Add(file);
        }
        if(candidates.Count==0)return pool[0];
        return candidates[chromaRng.Next(candidates.Count)];
    }
    internal static string FormatChromaDisplayName(string fileName){
        if(string.IsNullOrWhiteSpace(fileName))return "炫彩哈基米";
        string key=Path.GetFileName(fileName);
        string label;
        if(ChromaNames.TryGetValue(key,out label))return label;
        return Path.GetFileNameWithoutExtension(key);
    }
    internal bool HasChromaFile(string fileName){
        if(string.IsNullOrWhiteSpace(fileName))return false;
        return AssetPath(Path.Combine("chroma",Path.GetFileName(fileName)),".png")!=null;
    }
    internal bool ReloadCustomSkins(string skinsDir){
        string fp=CustomSkins.ComputeFingerprint(skinsDir);
        if(customSkinsFingerprint!=null && string.Equals(customSkinsFingerprint,fp,StringComparison.Ordinal))
            return false;
        var skins=CustomSkins.LoadAll(skinsDir);
        customSkinsFingerprint=fp;
        customCache.Clear();
        customSkins.Clear();
        foreach(var skin in skins)customSkins.Add(skin.Key,skin);
        CustomSkinList=skins.AsReadOnly();
        if(selectedPortraitKey.StartsWith(CustomSkinPrefix,StringComparison.OrdinalIgnoreCase))forcePortraitRefresh=true;
        return true;
    }
    internal bool HasCustomSkin(string key){
        return key!=null && customSkins.ContainsKey(key);
    }
    CustomFrames GetCustomFrames(string key){
        CustomSkinInfo skin;
        if(key==null || !customSkins.TryGetValue(key,out skin))return null;
        foreach(var cached in customCache)if(cached.Skin==skin)return cached;
        var frames=new CustomFrames{Skin=skin};
        if(!skin.Load(out frames.Idle,out frames.Pressed))return null;
        // Menu previews may visit every skin. Don't evict the one still on screen.
        if(customCache.Count==4)customCache.RemoveAt(customCache[0].Idle==idleImage?1:0);
        customCache.Add(frames);
        return frames;
    }
    internal BitmapSource GetCustomSkinAvatar(string key){
        var frames=GetCustomFrames(key);
        if(frames==null)return null;
        if(frames.Avatar==null)frames.Avatar=CustomSkins.BuildMenuAvatar(frames.Idle);
        return frames.Avatar;
    }
    internal void Select(string modelId,string pinnedName=null){
        var profile=ProfileFor(modelId);
        CustomFrames custom=null;
        if(pinnedName!=null && pinnedName.StartsWith(CustomSkinPrefix,StringComparison.OrdinalIgnoreCase)){
            if(!crawlerMode)custom=GetCustomFrames(pinnedName);
            // Static skins have no crawler or expression sheets. Fall back to the current model.
            pinnedName=null;
        }
        string imageRel=null;
        if(pinnedName!=null && pinnedName.StartsWith(ChromaPrefix,StringComparison.OrdinalIgnoreCase)){
            string file=Path.GetFileName(pinnedName.Substring(ChromaPrefix.Length).Trim());
            if(!string.IsNullOrWhiteSpace(file))imageRel=Path.Combine("chroma",file);
        }else{
            var skin=pinnedName==null?profile:(pinnedName=="Gemini"?null:ProfileFor(pinnedName));
            imageRel=skin==null?null:skin.Image;
        }
        string nextKey=custom==null?(imageRel??""):custom.Skin.Key;
        bool usedBuiltInCrawler=false;
        if(crawlerMode){
            string targetName=string.IsNullOrWhiteSpace(imageRel)?defaultImageName:imageRel;
            string resolvedCrawler;
            ImageSource[] crawlerFrames;
            if(TryLoadBuiltInCrawlerFrames(targetName,out resolvedCrawler,out crawlerFrames)){
                usedBuiltInCrawler=true;
                if(forcePortraitRefresh || !activeBuiltInCrawler || !string.Equals(activeBuiltInCrawlerFile,resolvedCrawler,StringComparison.OrdinalIgnoreCase)){
                    ImageSource[] crawlerWorkingFrames;
                    TryLoadBuiltInCrawlerWorkingFrames(resolvedCrawler,out crawlerWorkingFrames);
                    portraitMasks.Clear();
                    idleImage=crawlerFrames[0];
                    pressedImage=null;
                    activeIdleFrames=crawlerFrames;
                    activeWorkingFrames=crawlerWorkingFrames;
                    activeBuiltInCrawler=true;
                    activeBuiltInCrawlerFile=resolvedCrawler;
                    forcePortraitRefresh=false;
                    currentSkinImageName=null;
                    animFrameIndex=0;
                    lowImage=null;lowLoaded=true;
                    dozeImage=null;dozeLoaded=true;
                    blinkImage=null;blinkLoaded=true;
                    selectedPortraitKey=nextKey;
                    UpdatePortraitSource();
                }else{
                    selectedPortraitKey=nextKey;
                }
            }
        }
        if(!usedBuiltInCrawler && (forcePortraitRefresh || activeBuiltInCrawler || !string.Equals(nextKey,selectedPortraitKey,StringComparison.OrdinalIgnoreCase))){
            portraitMasks.Clear();
            if(custom!=null){
                idleImage=custom.Idle;
                pressedImage=custom.Pressed;
                currentSkinImageName=null;
            }else{
                var image=string.IsNullOrEmpty(imageRel)?null:ReadImage(imageRel);
                idleImage=image??defaultImage;
                currentSkinImageName=image==null?defaultImageName:imageRel;
                pressedImage=image==null?defaultPressedImage:ReadVariantImage(imageRel,".pressed.png",image);
            }
            activeBuiltInCrawler=false;
            activeBuiltInCrawlerFile=null;
            activeIdleFrames=null;
            activeWorkingFrames=null;
            builtInCrawlerWorkingFramesCache.Clear();
            forcePortraitRefresh=false;
            animFrameIndex=0;
            lowImage=null;lowLoaded=custom!=null;
            dozeImage=null;dozeLoaded=custom!=null;
            blinkImage=null;blinkLoaded=custom!=null;
            selectedPortraitKey=nextKey;
            UpdatePortraitSource();
        }
        if(profile!=selected){
            ClickSoundPath=(profile==null?null:AssetPath(profile.ClickSound,".wav"))??defaultSound;
            PressSoundPath=(profile==null?null:AssetPath(profile.PressSound,".wav"))??defaultPressSound;
            TapSoundPath=(profile==null?null:AssetPath(profile.TapSound,".wav"))??DefaultTapSound;
            selected=profile;
        }
    }
}
