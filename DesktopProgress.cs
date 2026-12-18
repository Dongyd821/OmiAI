using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DesktopPet {
public class DesktopUpdate {
    public string state,title,text;
    public string result="",turnId="";
    public bool notify;
    public DateTime startedAt;
}
public class ProgressState {
    readonly List<string> updates=new List<string>();
    public string State="ready",Result="",Title="Current desktop conversation";
    public DateTime StartedAt;
    string lastMessage="",turnId="";
    static string Value(Dictionary<string,object> item,string key) {object v;return item!=null && item.TryGetValue(key,out v)?v as string??"":"";}
    static Dictionary<string,object> Object(Dictionary<string,object> item,string key) {object v;return item!=null && item.TryGetValue(key,out v)?v as Dictionary<string,object>:null;}
    static string Text(object content) {
        if(content is string)return (string)content;
        var buffer=new StringBuilder();var parts=content as System.Collections.IEnumerable;if(parts!=null)foreach(object part in parts) {var item=part as Dictionary<string,object>;string type=Value(item,"type");if(String.Equals(type,"text",StringComparison.OrdinalIgnoreCase) || type=="output_text")buffer.Append(Value(item,"text"));}return buffer.ToString();
    }
    public bool Apply(string line) {
        Dictionary<string,object> root;try {root=new JavaScriptSerializer {MaxJsonLength=16777216}.Deserialize<Dictionary<string,object>>(line);}catch{return false;}
        // Never consume reasoning, tool arguments, tool results, credentials or user messages.
        if(Value(root,"type")!="event_msg")return false;var data=Object(root,"payload");string type=Value(data,"type");
        if(type=="task_started") {
            State="working";Result="";updates.Clear();lastMessage="";turnId=Value(data,"root_turn_id");if(turnId=="")turnId=Value(data,"turn_id");
            DateTime stamp;if(DateTime.TryParse(Value(data,"started_at"),out stamp) || DateTime.TryParse(Value(root,"timestamp"),out stamp))StartedAt=stamp.ToLocalTime();else StartedAt=DateTime.Now;return true;
        }
        if(type=="item_completed") {
            var item=Object(data,"item");if(Value(item,"type")!="AgentMessage")return false;
            string phase=Value(item,"phase");if(phase!="commentary" && phase!="final_answer" && phase!="final")return false;
            object content;if(item==null || !item.TryGetValue("content",out content))return false;
            string text=Text(content).Trim();if(text=="" || text==lastMessage)return false;lastMessage=text;
            if(phase=="commentary") {State="working";updates.Add(text);if(updates.Count>30)updates.RemoveAt(0);}else {State="completed";Result=text;}
            return true;
        }
        if(type=="task_complete") {
            string completed=Value(data,"root_turn_id");if(completed=="")completed=Value(data,"turn_id");if(turnId!="" && completed!="" && completed!=turnId)return false;
            object content;if(data.TryGetValue("last_agent_message",out content)) {string text=Text(content).Trim();if(text!="")Result=text;}
            State="completed";return true;
        }
        if(type=="turn_aborted" || type=="task_aborted") {State="stopped";return true;}
        return false;
    }
    public DesktopUpdate Snapshot(bool notify=false) {
        string text=updates.Count==0?"No public progress updates yet.":String.Join("\n\n",updates.ToArray());
        if(Result!="")text+="\n\n-------- Final Result --------\n\n"+Result;
        return new DesktopUpdate {state=State,title=Title,text=text,result=Result,turnId=turnId,notify=notify,startedAt=StartedAt};
    }
}
public sealed class DesktopProgress : IDisposable {
    readonly string file;readonly Action<DesktopUpdate> receive;ProgressState state=new ProgressState();
    Timer timer;long offset;byte[] pending=new byte[0];bool initialized,reportedError;volatile bool disposed;int polling,failures;
    public DesktopProgress(string path,string title,Action<DesktopUpdate> callback) {
        file=ValidatePath(path);state.Title=title;receive=callback;timer=new Timer(Poll,null,0,1000);
    }
    public static string ValidatePath(string path) {
        string root=Path.GetFullPath(Path.Combine(ClientSync.Home,"sessions"))+Path.DirectorySeparatorChar;
        string full=Path.GetFullPath(path??"");if(!full.StartsWith(root,StringComparison.OrdinalIgnoreCase) || Path.GetExtension(full)!=".jsonl" || !File.Exists(full))throw new Exception("Select a conversation log from the current client sessions folder.");return full;
    }
    void Poll(object ignored) {
        if(disposed)return;
        if(Interlocked.Exchange(ref polling,1)!=0)return;
        try {
            bool changed=false;string old=state.State;
            using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                if(stream.Length<offset) {offset=0;pending=new byte[0];state=new ProgressState {Title=state.Title};initialized=false;}
                if(!initialized && stream.Length>2097152) {stream.Seek(-2097152,SeekOrigin.End);int b;while((b=stream.ReadByte())>=0 && b!=10){}offset=stream.Position;}
                stream.Position=offset;long remaining=stream.Length-offset;if(remaining>16777216)throw new IOException("Log batch too large");
                var bytes=new byte[pending.Length+(int)remaining];Buffer.BlockCopy(pending,0,bytes,0,pending.Length);int count=pending.Length;
                while(count<bytes.Length) {int n=stream.Read(bytes,count,bytes.Length-count);if(n==0)break;count+=n;}offset=stream.Position;
                int begin=0;for(int i=0;i<count;i++)if(bytes[i]==10) {if(i>begin)changed=state.Apply(Encoding.UTF8.GetString(bytes,begin,i-begin))||changed;begin=i+1;}
                pending=new byte[count-begin];Buffer.BlockCopy(bytes,begin,pending,0,pending.Length);
            }
            failures=0;if(!disposed && (changed || !initialized || reportedError))receive(state.Snapshot(initialized && old!="completed" && state.State=="completed"));initialized=true;reportedError=false;
        }catch {failures++;if(!disposed && (!initialized || failures>=3) && !reportedError) {reportedError=true;try {receive(new DesktopUpdate {state="error",title=state.Title,text="Cannot read the desktop conversation. Check the sync source.\n\n"+state.Snapshot().text});}catch {}}}
        finally {Interlocked.Exchange(ref polling,0);}
    }
    public void Dispose() {disposed=true;if(timer!=null)timer.Dispose();}
}
}
