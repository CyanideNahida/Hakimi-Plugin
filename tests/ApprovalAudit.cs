using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

internal static class ApprovalAudit {
    internal static void Run(){
        if(ApprovalPrompt.ActionKind("Allow (notifications)")!=0 || ApprovalPrompt.ActionKind("Allow once (Alt+Enter)")!=1 ||
           ApprovalPrompt.ActionKind("拒绝（Esc）")!=-1 || ApprovalPrompt.ActionKind("Allow for this project")!=1)
            throw new Exception("Approval actions must distinguish shortcuts from ordinary button descriptions");
        if(ApprovalPrompt.QuestionActionKind("Submit (Enter)")!=1 || ApprovalPrompt.QuestionActionKind("提交回答")!=1 ||
           ApprovalPrompt.QuestionActionKind("Skip (Esc)")!=-1 || ApprovalPrompt.QuestionActionKind("跳过")!=-1 ||
           ApprovalPrompt.QuestionActionKind("Cancel")!=0 || ApprovalPrompt.QuestionActionKind("Save")!=0)
            throw new Exception("Question actions must recognize Submit/Skip pairs without false-matching ordinary Cancel/Save buttons");
        if(ModelSelectorEvents.ModelName("Select model, current: Gemini 4 Neon High. Applies to /btw and messages sent after this turn")!="Gemini 4 Neon High")
            throw new Exception("ModelName must strip trailing host notice sentences");
        if(ModelSelectorEvents.ModelName("Select model, current: Claude Opus 5.5 Medium. Applies to next turn")!="Claude Opus 5.5 Medium")
            throw new Exception("ModelName must preserve decimal version numbers while stripping trailing sentences");
        if(ModelSelectorEvents.ModelName("选择模型，当前：Gemini Neon 高. 适用于 /btw 和此轮次之后发送的消息")!="Gemini Neon 高")
            throw new Exception("ModelName must parse localized Chinese model selector labels with ASCII period");
        if(ModelSelectorEvents.ModelName("选择模型，当前：Orchestrator Gemini Helium 超高。适用于 /btw 和此轮次之后发送的消息")!="Orchestrator Gemini Helium 超高")
            throw new Exception("ModelName must parse localized Chinese model selector labels with CJK period");
        if(ModelSelectorEvents.ModelName("選取模型，目前：Claude Opus 5.5 中。適用於後續訊息")!="Claude Opus 5.5 中")
            throw new Exception("ModelName must parse Traditional Chinese model selector labels");

        var actions=new Canvas();
        var allow=new Button{Content="Allow",Width=72,Height=25};
        var deny=new Button{Content="Deny",Width=72,Height=25};
        // The Allow half of a split control can have an extra accessible parent.
        var splitControl=new GroupBox{Content=allow};
        actions.Children.Add(splitControl);actions.Children.Add(deny);
        Canvas.SetLeft(splitControl,5);Canvas.SetLeft(deny,98);
        var window=new Window{Content=new GroupBox{Header="Actions",Content=actions},Title="Quota Buddy approval audit",
            Width=280,Height=230,ShowInTaskbar=false,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        try{
            window.Show();
            CheckModelEvent(window,allow);
            foreach(int denyRow in new[]{0,145}){
                Canvas.SetTop(deny,denyRow);
                window.UpdateLayout();
                var handle=new WindowInteropHelper(window).Handle;
                var task=Task.Run(()=>ApprovalPrompt.IsWaiting(handle));
                var limit=Stopwatch.StartNew();
                while(!task.IsCompleted && limit.ElapsedMilliseconds<5000){
                    var frame=new DispatcherFrame();
                    var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
                    timer.Tick+=(s,e)=>{timer.Stop();frame.Continue=false;};
                    timer.Start();Dispatcher.PushFrame(frame);
                }
                if(!task.IsCompleted || task.GetAwaiter().GetResult()!=(denyRow==0))
                    throw new Exception("Approval buttons in distant rows must not be paired through a shared group");
            }
            // Verify multiple-choice question card detection even when Submit is initially disabled before selection.
            actions.Children.Clear();
            var submit=new Button{Content="Submit",Width=72,Height=25,IsEnabled=false};
            var skip=new Button{Content="Skip",Width=72,Height=25,IsEnabled=true};
            actions.Children.Add(submit);actions.Children.Add(skip);
            Canvas.SetLeft(submit,5);Canvas.SetTop(submit,10);
            Canvas.SetLeft(skip,92);Canvas.SetTop(skip,10);
            window.UpdateLayout();
            var qHandle=new WindowInteropHelper(window).Handle;
            var qTask=Task.Run(()=>ApprovalPrompt.ReadWindow(qHandle));
            var qLimit=Stopwatch.StartNew();
            while(!qTask.IsCompleted && qLimit.ElapsedMilliseconds<5000){
                var frame=new DispatcherFrame();
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
                timer.Tick+=(s,e)=>{timer.Stop();frame.Continue=false;};
                timer.Start();Dispatcher.PushFrame(frame);
            }
            var qState=qTask.GetAwaiter().GetResult();
            if(!qState.Waiting || qState.Kind!=ApprovalPrompt.PromptKind.Question)
                throw new Exception("Question card with disabled Submit + enabled Skip must be detected as PromptKind.Question");
        }finally{window.Close();}
    }
    static void WaitFor(Task task){
        var limit=Stopwatch.StartNew();
        while(!task.IsCompleted && limit.ElapsedMilliseconds<5000){
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(15)};
            timer.Tick+=(s,e)=>{timer.Stop();frame.Continue=false;};
            timer.Start();Dispatcher.PushFrame(frame);
        }
        if(!task.IsCompleted)throw new Exception("Timed out waiting for model selector event");
        task.GetAwaiter().GetResult();
    }
    static void CheckModelEvent(Window window,Button button){
        var events=new ModelSelectorEvents();
        var received=new TaskCompletionSource<string>();
        try{
            WaitFor(events.Watch(new WindowInteropHelper(window).Handle,model=>received.TrySetResult(model)));
            const string label="Select model, current: Gemini 4 Hydrogen Medium";
            var peer=System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(button);
            System.Windows.Automation.AutomationProperties.SetName(button,label);
            peer.RaisePropertyChangedEvent(System.Windows.Automation.AutomationElementIdentifiers.NameProperty,"Allow",label);
            WaitFor(received.Task);
            if(received.Task.Result!="Gemini 4 Hydrogen Medium")throw new Exception("Wrong model event");
        }finally{
            WaitFor(events.Watch(IntPtr.Zero,null));
            button.ClearValue(System.Windows.Automation.AutomationProperties.NameProperty);
        }
    }
}
