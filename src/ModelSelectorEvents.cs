using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Automation;

internal sealed class ModelSelectorEvents {
    static readonly Regex ModelPrefix=new Regex(
        @"^(?:Select\s+model\s*[,，]\s*current|选择模型\s*[,，]\s*当前|選取模型\s*[,，]\s*目前|選擇模型\s*[,，]\s*目前)\s*[:：]\s*",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    // The UI dispatcher queues host changes. Register and unregister serially on
    // the thread pool so a provider call cannot stall dragging or rendering.
    Task changes=Task.FromResult(0);
    AutomationElement root;
    AutomationPropertyChangedEventHandler handler;
    int watchVersion;
    internal Action<AutomationElement,AutomationPropertyChangedEventHandler> TestRemoveHandler { get; set; }
    internal Func<IntPtr,AutomationElement> TestFromHandle { get; set; }
    internal Action<AutomationElement,TreeScope,AutomationPropertyChangedEventHandler,AutomationProperty> TestAddHandler { get; set; }

    internal static string ModelName(string label){
        if(string.IsNullOrWhiteSpace(label))return null;
        var match=ModelPrefix.Match(label.TrimStart());
        if(!match.Success)return null;
        string rest=label.TrimStart().Substring(match.Length).Trim();
        // Strip trailing host hint sentences (English ". " or CJK "。") while keeping decimal versions like "5.5".
        int dotSpace=rest.IndexOf(". ",StringComparison.Ordinal);
        int cjkPeriod=rest.IndexOf('。');
        int sentenceEnd=-1;
        if(dotSpace>0 && cjkPeriod>0)sentenceEnd=Math.Min(dotSpace,cjkPeriod);
        else if(dotSpace>0)sentenceEnd=dotSpace;
        else if(cjkPeriod>0)sentenceEnd=cjkPeriod;
        if(sentenceEnd>0)rest=rest.Substring(0,sentenceEnd).Trim();
        else if(rest.EndsWith(".",StringComparison.Ordinal) || rest.EndsWith("。",StringComparison.Ordinal))
            rest=rest.Substring(0,rest.Length-1).Trim();
        return rest.Length>0?rest:null;
    }
    internal Task Watch(IntPtr window,Action<string> changed){
        int myVersion=System.Threading.Interlocked.Increment(ref watchVersion);
        changes=changes.ContinueWith(previous=>{
            if(root!=null){
                try{
                    var remover=TestRemoveHandler;
                    if(remover!=null)remover(root,handler);
                    else Automation.RemoveAutomationPropertyChangedEventHandler(root,handler);
                }catch(ElementNotAvailableException){}
                catch(InvalidOperationException){}
                catch(ArgumentException){}
                catch(COMException){}
                catch(Exception ex){ErrorLog.Write("ModelSelectorEvents.Unwatch",ex);}
                finally{root=null;handler=null;}
            }
            if(window==IntPtr.Zero || myVersion!=System.Threading.Volatile.Read(ref watchVersion))return;
            try{
                var fromHandle=TestFromHandle;
                var target=fromHandle!=null?fromHandle(window):AutomationElement.FromHandle(window);
                if(target==null || myVersion!=System.Threading.Volatile.Read(ref watchVersion))return;
                AutomationPropertyChangedEventHandler listener=(sender,e)=>{
                    if(myVersion!=System.Threading.Volatile.Read(ref watchVersion))return;
                    string name=ModelName(e.NewValue as string);
                    if(string.IsNullOrWhiteSpace(name))return;
                    var button=sender as AutomationElement;
                    if(button==null)return;
                    try{
                        var props=button.Current;
                        if(props.ControlType==ControlType.Button && props.IsEnabled && !props.IsOffscreen)changed(name);
                    }catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}
                };
                // Avoid attaching a CacheRequest to a full-subtree NameProperty listener:
                // otherwise UIA marshals 3 extra properties across COM for every unrelated DOM text change.
                var adder=TestAddHandler;
                if(adder!=null)adder(target,TreeScope.Descendants,listener,AutomationElement.NameProperty);
                else Automation.AddAutomationPropertyChangedEventHandler(target,
                    TreeScope.Descendants,listener,AutomationElement.NameProperty);
                root=target;handler=listener;
            }catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(ArgumentException){}catch(COMException){}
            catch(Exception ex){ErrorLog.Write("ModelSelectorEvents.Watch",ex);}
        },TaskScheduler.Default);
        return changes;
    }
}
