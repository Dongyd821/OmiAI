using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DesktopPet {
public static class ResponseStream {
    public static string Text(Dictionary<string,object> root) {
        if(root==null)return "";object output;var result=new StringBuilder();
        if(root.TryGetValue("output_text",out output) && output is string)return ((string)output).Trim();
        if(root.TryGetValue("output",out output) && output is object[])foreach(object entry in (object[])output) {
            var item=entry as Dictionary<string,object>;object content;if(item==null || !item.TryGetValue("content",out content) || !(content is object[]))continue;
            foreach(object part in (object[])content) {var chunk=part as Dictionary<string,object>;object type,text;if(chunk==null || !chunk.TryGetValue("type",out type))continue;if((string)type=="output_text" && chunk.TryGetValue("text",out text))result.AppendLine(text as string);else if((string)type=="refusal" && chunk.TryGetValue("refusal",out text))result.AppendLine(text as string);}
        }
        return result.ToString().Trim();
    }
    public static async Task<string> Read(TextReader reader,string secret,CancellationToken token,Action<string> onText=null) {
        var buffer=new StringBuilder();var data=new StringBuilder();bool completed=false;string final="";
        Action consume=()=> {
            string payload=data.ToString().Trim();data.Clear();if(payload=="")return;if(payload=="[DONE]") {completed=true;return;}
            var root=new JavaScriptSerializer {MaxJsonLength=4194304}.DeserializeObject(payload) as Dictionary<string,object>;object value;
            string type=root!=null && root.TryGetValue("type",out value)?value as string:"";
            if(type=="response.output_text.delta" || type=="response.refusal.delta") {if(root.TryGetValue("delta",out value) && value is string) {buffer.Append((string)value);if(onText!=null)onText(buffer.ToString());}}
            else if(type=="response.output_text.done" || type=="response.refusal.done") {if(buffer.Length==0 && root.TryGetValue(type=="response.refusal.done"?"refusal":"text",out value) && value is string) {buffer.Append((string)value);if(onText!=null)onText(buffer.ToString());}}
            else if(type=="response.completed") {completed=true;if(root.TryGetValue("response",out value))final=Text(value as Dictionary<string,object>);}
            else if(type=="error" || type=="response.failed" || type=="response.incomplete") {
                string error=payload;if(root.TryGetValue("response",out value) && value is Dictionary<string,object>)error=new JavaScriptSerializer().Serialize(value);
                string detail=Api.ErrorDetail(error,secret);throw new Exception(detail==""?"The service did not complete the reply. Please try again.":"Service error: "+detail);
            }
        };
        string line;while((line=await reader.ReadLineAsync())!=null) {
            token.ThrowIfCancellationRequested();
            if(line.Length==0) {consume();if(completed)break;continue;}
            if(line.StartsWith("data:",StringComparison.Ordinal)) {if(data.Length>0)data.Append('\n');data.Append(line.Substring(5).TrimStart(' '));}
        }
        if(data.Length>0)consume();token.ThrowIfCancellationRequested();
        if(!completed)throw new IOException("Reply interrupted before completion. Please try again.");
        string result=String.IsNullOrWhiteSpace(final)?buffer.ToString().Trim():final;
        if(String.IsNullOrWhiteSpace(result))throw new Exception("No text received. Check that the model supports Responses.");return result;
    }
}
}
