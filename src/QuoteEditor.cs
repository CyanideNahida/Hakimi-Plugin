using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

internal sealed class QuoteEditor : EditorWindow {
    readonly QuoteBook book;
    readonly string assetsDir;
    readonly Action<QuoteItem> onPreview;
    readonly ListBox list=new ListBox();
    readonly TextBox input=new TextBox{MinHeight=32,VerticalContentAlignment=VerticalAlignment.Center};
    readonly TextBox weightBox=new TextBox{Width=50,MinHeight=28,Text="10",TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};
    readonly Button btnSmall,btnMedium,btnLarge;
    readonly List<Tuple<string,Button>> modelTagButtons=new List<Tuple<string,Button>>();
    readonly Button pickImage=new Button{Content="选贴图"};
    readonly Button clearImage=new Button{Content="×"};
    readonly Border imageTag;
    readonly TextBlock imageTagText=new TextBlock{FontSize=11,MaxWidth=120,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    readonly Button preview=new Button{Content="试播",IsEnabled=false};
    readonly Button saveEdit=new Button{Content="保存修改",IsEnabled=false};
    readonly Button add=new Button{Content="添加",IsEnabled=false};
    readonly Button remove=new Button{Content="删除所选",IsEnabled=false};
    readonly TextBlock countText=new TextBlock{FontSize=11,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
    QuoteSize draftSize=QuoteSize.Medium;
    string draftImage;
    string draftModelTag;
    bool syncingSelection;

    internal QuoteEditor(QuoteBook book,ResourceDictionary theme,bool dark,string assetsDir=null,Action<QuoteItem> onPreview=null):base(theme,dark){
        this.book=book;
        this.assetsDir=assetsDir;
        this.onPreview=onPreview;
        Title="管理自动语录";Width=548;Height=548;MinWidth=480;MinHeight=420;
        ApplyDefaultWorkAreaClamp();
        var panel=new DockPanel{Margin=new Thickness(18,14,18,16)};

        // Top Header (Grid inside StackPanel)
        var header=new StackPanel{Margin=new Thickness(2,0,2,12)};
        var titleGrid=new Grid();
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var titleRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        titleRow.Children.Add(new TextBlock{Text="自动语录",FontSize=16,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center});
        var countPill=new Border{CornerRadius=new CornerRadius(6),Padding=new Thickness(7,1.5,7,1.5),Margin=new Thickness(8,1,0,0),VerticalAlignment=VerticalAlignment.Center,Child=countText};
        if(!SystemParameters.HighContrast){
            countPill.SetResourceReference(Border.BackgroundProperty,"EditorSelected");
            countText.SetResourceReference(TextBlock.ForegroundProperty,"MenuAccent");
        }
        titleRow.Children.Add(countPill);
        Grid.SetColumn(titleRow,0);
        titleGrid.Children.Add(titleRow);

        var resetBtn=new Button{Content="恢复默认梗库",FontSize=11.5,Padding=new Thickness(8,4,8,4),MinHeight=26};
        if(!SystemParameters.HighContrast)resetBtn.SetResourceReference(StyleProperty,"GhostButton");
        resetBtn.Click+=(s,e)=>ResetBuiltIn();
        Grid.SetColumn(resetBtn,1);
        titleGrid.Children.Add(resetBtn);
        header.Children.Add(titleGrid);

        var hint=new TextBlock{Text="按权重不连重抽取 · 支持 {model} {5h} {week} 实时变量与本地 PNG/GIF 贴图",FontSize=12,Margin=new Thickness(0,3,0,0)};
        if(!SystemParameters.HighContrast)hint.SetResourceReference(TextBlock.ForegroundProperty,"MenuMuted");
        header.Children.Add(hint);
        DockPanel.SetDock(header,Dock.Top);
        panel.Children.Add(header);

        // Bottom Composer Card
        var composerCard=new Border{Margin=new Thickness(0,12,0,0),Padding=new Thickness(12,10,12,10)};
        if(!SystemParameters.HighContrast)composerCard.SetResourceReference(StyleProperty,"EditorCard");
        var composerStack=new StackPanel();

        // Row 1: Text input + Sticker picker + attached chip
        var textRow=new DockPanel();
        if(!SystemParameters.HighContrast){
            list.Style=(Style)theme["QuoteList"];list.ItemContainerStyle=(Style)theme["QuoteRow"];
            input.Style=(Style)theme["QuoteInput"];
            weightBox.Style=(Style)theme["QuoteInput"];
            pickImage.Style=(Style)theme["QuoteButton"];
            clearImage.Style=(Style)theme["GhostButton"];
            preview.Style=(Style)theme["TintedButton"];
            saveEdit.Style=(Style)theme["QuoteButton"];
            add.Style=(Style)theme["QuoteAdd"];
            remove.Style=(Style)theme["GhostButton"];
            remove.SetResourceReference(ForegroundProperty,"MenuCloseInk");
            clearImage.SetResourceReference(ForegroundProperty,"MenuCloseInk");
        }
        pickImage.Padding=new Thickness(10,4,10,4);pickImage.MinHeight=32;pickImage.Margin=new Thickness(8,0,0,0);
        clearImage.Padding=new Thickness(5,0,5,0);clearImage.MinHeight=20;clearImage.FontSize=12;clearImage.Margin=new Thickness(2,0,0,0);
        var chipRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        chipRow.Children.Add(imageTagText);chipRow.Children.Add(clearImage);
        imageTag=new Border{CornerRadius=new CornerRadius(6),Padding=new Thickness(7,2,3,2),Margin=new Thickness(6,0,0,0),VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed,Child=chipRow};
        if(!SystemParameters.HighContrast){
            imageTag.SetResourceReference(Border.BackgroundProperty,"EditorSelected");
            imageTagText.SetResourceReference(TextBlock.ForegroundProperty,"MenuAccent");
        }
        DockPanel.SetDock(pickImage,Dock.Right);
        DockPanel.SetDock(imageTag,Dock.Right);
        textRow.Children.Add(pickImage);
        textRow.Children.Add(imageTag);
        textRow.Children.Add(input);
        composerStack.Children.Add(textRow);

        // Row 2: Weight + Size segmented control + Action buttons
        var actionRow=new DockPanel{Margin=new Thickness(0,9,0,0)};
        var leftControls=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        var wLabel=new TextBlock{Text="权重",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(2,0,6,0)};
        if(!SystemParameters.HighContrast)wLabel.SetResourceReference(TextBlock.ForegroundProperty,"MenuMuted");
        weightBox.Padding=new Thickness(4,3,4,3);
        weightBox.ToolTip="出现权重（1–99，越大越容易抽中）";
        AutomationProperties.SetName(weightBox,"语录权重");

        var sLabel=new TextBlock{Text="字号",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,6,0)};
        if(!SystemParameters.HighContrast)sLabel.SetResourceReference(TextBlock.ForegroundProperty,"MenuMuted");
        btnSmall=MakeSizeButton("小",QuoteSize.Small);
        btnMedium=MakeSizeButton("中",QuoteSize.Medium);
        btnLarge=MakeSizeButton("大",QuoteSize.Large);
        var sizeStack=new StackPanel{Orientation=Orientation.Horizontal};
        sizeStack.Children.Add(btnSmall);sizeStack.Children.Add(btnMedium);sizeStack.Children.Add(btnLarge);
        var sizeShell=new Border{CornerRadius=new CornerRadius(8),Padding=new Thickness(2),VerticalAlignment=VerticalAlignment.Center,Child=sizeStack};
        if(!SystemParameters.HighContrast)sizeShell.SetResourceReference(Border.BackgroundProperty,"UsageTrack");

        leftControls.Children.Add(wLabel);
        leftControls.Children.Add(weightBox);
        leftControls.Children.Add(sLabel);
        leftControls.Children.Add(sizeShell);

        add.Padding=new Thickness(13,5,13,5);add.MinHeight=30;add.Margin=new Thickness(6,0,0,0);
        saveEdit.Padding=new Thickness(10,5,10,5);saveEdit.MinHeight=30;saveEdit.Margin=new Thickness(6,0,0,0);saveEdit.Visibility=Visibility.Collapsed;
        preview.Padding=new Thickness(10,5,10,5);preview.MinHeight=30;preview.Margin=new Thickness(6,0,0,0);
        remove.Padding=new Thickness(8,5,8,5);remove.MinHeight=30;remove.Margin=new Thickness(4,0,0,0);

        DockPanel.SetDock(add,Dock.Right);
        DockPanel.SetDock(saveEdit,Dock.Right);
        DockPanel.SetDock(preview,Dock.Right);
        DockPanel.SetDock(remove,Dock.Right);
        actionRow.Children.Add(add);
        actionRow.Children.Add(saveEdit);
        actionRow.Children.Add(preview);
        actionRow.Children.Add(remove);
        actionRow.Children.Add(leftControls);
        composerStack.Children.Add(actionRow);

        // Row 3: Exclusive model tag selector (通用 / Neon / Helium / Carbon / Hydrogen / Orch)
        var tagRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,8,0,0)};
        var tagLabel=new TextBlock{Text="专属",FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(2,0,6,0)};
        if(!SystemParameters.HighContrast)tagLabel.SetResourceReference(TextBlock.ForegroundProperty,"MenuMuted");
        var tagStack=new StackPanel{Orientation=Orientation.Horizontal};
        foreach(var pair in new[]{
            Tuple.Create((string)null,"通用"),
            Tuple.Create("Neon","Neon"),
            Tuple.Create("Helium","Helium"),
            Tuple.Create("Carbon","Carbon"),
            Tuple.Create("Hydrogen","Hydrogen"),
            Tuple.Create("Orchestrator","Orch")
        }){
            var b=MakeModelTagButton(pair.Item2,pair.Item1);
            modelTagButtons.Add(Tuple.Create(pair.Item1,b));
            tagStack.Children.Add(b);
        }
        var tagShell=new Border{CornerRadius=new CornerRadius(8),Padding=new Thickness(2),VerticalAlignment=VerticalAlignment.Center,Child=tagStack};
        if(!SystemParameters.HighContrast)tagShell.SetResourceReference(Border.BackgroundProperty,"UsageTrack");
        tagRow.Children.Add(tagLabel);
        tagRow.Children.Add(tagShell);
        composerStack.Children.Add(tagRow);

        composerCard.Child=composerStack;
        DockPanel.SetDock(composerCard,Dock.Bottom);
        panel.Children.Add(composerCard);
        panel.Children.Add(list);
        Content=panel;

        AutomationProperties.SetName(input,"新语录");
        AutomationProperties.SetName(list,"自动语录列表");

        UpdateSizeButtons();
        UpdateModelTagButtons();
        RefreshList(-1);
        UpdateActionState();

        input.TextChanged+=(s,e)=>UpdateActionState();
        weightBox.TextChanged+=(s,e)=>UpdateActionState();
        list.SelectionChanged+=(s,e)=>OnSelectionChanged();
        pickImage.Click+=(s,e)=>ChooseImage();
        clearImage.Click+=(s,e)=>{draftImage=null;UpdateImageChip();UpdateActionState();};
        preview.Click+=(s,e)=>{
            var draft=BuildDraftItem();
            if(draft!=null && onPreview!=null)onPreview(draft);
        };
        add.Click+=(s,e)=>AddItem();
        saveEdit.Click+=(s,e)=>SaveSelectedEdit();
        input.KeyDown+=(s,e)=>{
            if(e.Key==Key.Enter){
                e.Handled=true;
                if(list.SelectedIndex>=0 && saveEdit.IsEnabled)SaveSelectedEdit();
                else if(add.IsEnabled)AddItem();
            }
        };
        remove.Click+=(s,e)=>RemoveSelected();
    }

    Button MakeModelTagButton(string label,string tag){
        var b=new Button{Content=label,FontSize=11,Padding=new Thickness(7,2,7,2),MinHeight=23};
        b.Click+=(s,e)=>{draftModelTag=tag;UpdateModelTagButtons();};
        return b;
    }

    void UpdateModelTagButtons(){
        if(SystemParameters.HighContrast)return;
        foreach(var pair in modelTagButtons){
            bool active=string.Equals(draftModelTag,pair.Item1,StringComparison.OrdinalIgnoreCase);
            pair.Item2.SetResourceReference(StyleProperty,active?"SegmentActive":"SegmentInactive");
        }
    }

    Button MakeSizeButton(string label,QuoteSize size){
        var b=new Button{Content=label,FontSize=11.5,Padding=new Thickness(8,2,8,2),MinHeight=24};
        b.Click+=(s,e)=>{draftSize=size;UpdateSizeButtons();};
        return b;
    }

    void UpdateSizeButtons(){
        if(SystemParameters.HighContrast)return;
        btnSmall.SetResourceReference(StyleProperty,draftSize==QuoteSize.Small?"SegmentActive":"SegmentInactive");
        btnMedium.SetResourceReference(StyleProperty,draftSize==QuoteSize.Medium?"SegmentActive":"SegmentInactive");
        btnLarge.SetResourceReference(StyleProperty,draftSize==QuoteSize.Large?"SegmentActive":"SegmentInactive");
    }

    int ParseDraftWeight(){
        int w;
        if(!int.TryParse((weightBox.Text??"").Trim(),NumberStyles.Integer,CultureInfo.InvariantCulture,out w))return 10;
        return Math.Max(1,Math.Min(99,w));
    }

    QuoteItem BuildDraftItem(){
        string text=(input.Text??"").Replace('\r',' ').Replace('\n',' ').Trim();
        if(text.Length==0 && string.IsNullOrWhiteSpace(draftImage))return null;
        return new QuoteItem{
            Text=text,
            Weight=ParseDraftWeight(),
            Size=draftSize,
            Image=string.IsNullOrWhiteSpace(draftImage)?null:draftImage.Trim(),
            ModelTag=draftModelTag
        };
    }

    void UpdateImageChip(){
        if(string.IsNullOrWhiteSpace(draftImage)){
            imageTag.Visibility=Visibility.Collapsed;
            imageTagText.Text="";
        }else{
            string label=draftImage.StartsWith("user:",StringComparison.OrdinalIgnoreCase)?"已选贴图":Path.GetFileName(draftImage);
            imageTagText.Text="贴图: "+label;
            imageTag.ToolTip=draftImage;
            imageTag.Visibility=Visibility.Visible;
        }
    }

    void UpdateActionState(){
        bool hasDraft=!string.IsNullOrWhiteSpace(input.Text) || !string.IsNullOrWhiteSpace(draftImage);
        bool hasSel=list.SelectedIndex>=0 && list.SelectedIndex<book.Items.Count;
        add.IsEnabled=hasDraft;
        saveEdit.IsEnabled=hasDraft && hasSel;
        saveEdit.Visibility=hasSel?Visibility.Visible:Visibility.Collapsed;
        remove.IsEnabled=hasSel;
        preview.IsEnabled=hasDraft && onPreview!=null;
    }

    void OnSelectionChanged(){
        if(syncingSelection)return;
        int idx=list.SelectedIndex;
        if(idx>=0 && idx<book.Items.Count){
            var item=book.Items[idx];
            input.Text=item.Text??"";
            weightBox.Text=item.ClampedWeight.ToString(CultureInfo.InvariantCulture);
            draftSize=item.Size;
            draftImage=item.Image;
            draftModelTag=item.NormalizedModelTag;
            UpdateSizeButtons();
            UpdateModelTagButtons();
            UpdateImageChip();
        }
        UpdateActionState();
    }

    void ChooseImage(){
        var dialog=new OpenFileDialog{
            Title="选择语录表情/贴图",
            Filter="图片文件 (*.png;*.gif;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.gif;*.jpg;*.jpeg;*.webp;*.bmp"
        };
        if(dialog.ShowDialog(this)!=true)return;
        try{
            draftImage=book.ImportImage(dialog.FileName);
            UpdateImageChip();
            UpdateActionState();
        }catch(Exception ex){
            MessageBox.Show(this,ex.Message,Title,MessageBoxButton.OK,MessageBoxImage.Warning);
        }
    }

    UIElement BuildRowVisual(QuoteItem item){
        var row=new DockPanel{LastChildFill=true};

        // Right metadata pills: optional model tag + weight + size (or sticker badge)
        var badges=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
        if(!string.IsNullOrEmpty(item.NormalizedModelTag)){
            string tagText=item.NormalizedModelTag=="Orchestrator"?"Orch":item.NormalizedModelTag;
            var modelLabel=new TextBlock{Text=tagText,FontSize=10.5,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
            var modelPill=new Border{CornerRadius=new CornerRadius(5),Padding=new Thickness(6,1.5,6,1.5),Margin=new Thickness(0,0,4,0),VerticalAlignment=VerticalAlignment.Center,Child=modelLabel};
            if(!SystemParameters.HighContrast){
                modelPill.SetResourceReference(Border.BackgroundProperty,"EditorSelected");
                modelLabel.SetResourceReference(TextBlock.ForegroundProperty,"MenuAccent");
            }
            badges.Children.Add(modelPill);
        }
        var weightText=new TextBlock{Text="×"+item.ClampedWeight,FontSize=10.5,FontFamily=BalanceCard.NumberFont,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var weightPill=new Border{MinWidth=34,CornerRadius=new CornerRadius(5),Padding=new Thickness(6,1.5,6,1.5),VerticalAlignment=VerticalAlignment.Center,Child=weightText};
        var sizeText=new TextBlock{Text=item.IsImage?"贴图":item.SizeLabel,FontSize=10.5,VerticalAlignment=VerticalAlignment.Center};
        var sizePill=new Border{CornerRadius=new CornerRadius(5),Padding=new Thickness(5,1.5,5,1.5),Margin=new Thickness(4,0,0,0),VerticalAlignment=VerticalAlignment.Center,Child=sizeText};
        if(!SystemParameters.HighContrast){
            bool rare=item.ClampedWeight<=4;
            weightPill.SetResourceReference(Border.BackgroundProperty,rare?"EditorSelected":"UsageTrack");
            weightText.SetResourceReference(TextBlock.ForegroundProperty,rare?"MenuAccent":"MenuMuted");
            sizePill.SetResourceReference(Border.BackgroundProperty,item.IsImage?"EditorSelected":"UsageTrack");
            sizeText.SetResourceReference(TextBlock.ForegroundProperty,item.IsImage?"MenuAccent":"MenuMuted");
        }
        badges.Children.Add(weightPill);
        badges.Children.Add(sizePill);
        DockPanel.SetDock(badges,Dock.Right);
        row.Children.Add(badges);

        // Optional mini thumbnail on the left for sticker quotes
        if(item.IsImage){
            string resolved=book.ResolveImagePath(item.Image,assetsDir);
            if(!string.IsNullOrEmpty(resolved)){
                try{
                    var bmp=new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption=BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth=48;
                    bmp.UriSource=new Uri(resolved);
                    bmp.EndInit();
                    bmp.Freeze();
                    var thumb=new Image{Source=bmp,Width=24,Height=24,Stretch=Stretch.Uniform,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center};
                    RenderOptions.SetBitmapScalingMode(thumb,BitmapScalingMode.HighQuality);
                    DockPanel.SetDock(thumb,Dock.Left);
                    row.Children.Add(thumb);
                }catch(Exception){}
            }
        }

        string display=string.IsNullOrWhiteSpace(item.Text)?"[表情贴图]":item.Text;
        var text=new TextBlock{Text=display,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
        row.Children.Add(text);
        return row;
    }

    void RefreshList(int selectIndex){
        syncingSelection=true;
        try{
            list.Items.Clear();
            foreach(var item in book.Items)list.Items.Add(BuildRowVisual(item));
            countText.Text=book.Items.Count+" 条";
            if(selectIndex>=0 && selectIndex<list.Items.Count){
                list.SelectedIndex=selectIndex;
                list.ScrollIntoView(list.SelectedItem);
            }else{
                list.SelectedIndex=-1;
            }
        }finally{syncingSelection=false;}
        UpdateActionState();
    }

    void ResetComposer(){
        input.Clear();
        weightBox.Text="10";
        draftSize=QuoteSize.Medium;
        draftImage=null;
        draftModelTag=null;
        UpdateSizeButtons();
        UpdateModelTagButtons();
        UpdateImageChip();
    }

    void AddItem(){
        var draft=BuildDraftItem();
        if(draft==null)return;
        var updated=book.Items.Select(i=>i.Clone()).ToList();
        updated.Add(draft);
        if(Save(updated)){
            ResetComposer();
            RefreshList(updated.Count-1);
            input.Focus();
        }
    }

    void SaveSelectedEdit(){
        int idx=list.SelectedIndex;
        if(idx<0 || idx>=book.Items.Count)return;
        var draft=BuildDraftItem();
        if(draft==null)return;
        var updated=book.Items.Select(i=>i.Clone()).ToList();
        updated[idx]=draft;
        if(Save(updated))RefreshList(idx);
    }

    void RemoveSelected(){
        int idx=list.SelectedIndex;
        if(idx<0 || idx>=book.Items.Count)return;
        var updated=book.Items.Select(i=>i.Clone()).ToList();
        updated.RemoveAt(idx);
        if(Save(updated)){
            int next=updated.Count>0?Math.Min(idx,updated.Count-1):-1;
            if(next<0)ResetComposer();
            RefreshList(next);
            if(next>=0)OnSelectionChanged();
        }
    }

    void ResetBuiltIn(){
        var answer=MessageBox.Show(this,"确定恢复为内置哈基米梗库（含权重、变量与贴图彩蛋）吗？当前自定义列表将被替换。",Title,MessageBoxButton.YesNo,MessageBoxImage.Question);
        if(answer!=MessageBoxResult.Yes)return;
        try{
            book.ResetToBuiltIn();
            ResetComposer();
            RefreshList(-1);
        }catch(IOException){ShowSaveError();}
        catch(UnauthorizedAccessException){ShowSaveError();}
    }

    bool Save(List<QuoteItem> updated){
        try{book.SaveItems(updated);return true;}
        catch(IOException){}catch(UnauthorizedAccessException){}
        ShowSaveError();
        return false;
    }

    void ShowSaveError(){
        MessageBox.Show(this,"语录未能保存，请检查本地文件是否可写后重试。",Title,MessageBoxButton.OK,MessageBoxImage.Warning);
    }
}
