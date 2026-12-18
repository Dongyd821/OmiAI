using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace DesktopPet {
public class Config {
    public string Endpoint = "https://api.openai.com/v1";
    public string Model = "gpt-4.1-mini";
    public string ProtectedKey = "";
    public string WireApi="chat",ReasoningEffort="";
    public bool SyncClient=false;
    public bool FollowDesktop=false;
    public string DesktopSessionFile="",DesktopThreadTitle="Current desktop conversation";
    public bool Topmost = true;
    public bool VoiceEnabled = true;
    public string VoiceName = "";
    public bool ChildVoice = false;
    public bool LocalReferenceVoice = false;
    public int VoiceRate = 0, VoiceVolume = 85;
    public double X = -1, Y = -1;
    public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XiaoBanPet"); } }
    public static Config Load() {
        try { return new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(Path.Combine(Folder,"settings.json"))) ?? new Config(); }
        catch { return new Config(); }
    }
    public void Save() { Directory.CreateDirectory(Folder); File.WriteAllText(Path.Combine(Folder,"settings.json"),new JavaScriptSerializer().Serialize(this),Encoding.UTF8); }
    public string Key() {
        if (String.IsNullOrEmpty(ProtectedKey)) return "";
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedKey),null,DataProtectionScope.CurrentUser));
    }
    public void SetKey(string value) { ProtectedKey = String.IsNullOrWhiteSpace(value) ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value.Trim()),null,DataProtectionScope.CurrentUser)); }
}
public class Message { public string role; public string content; public Message(string r,string c) { role=r;content=c; } }
public static class Api {
    public static string ErrorDetail(string body,string secret) {
        string detail="";
        try {var root=new JavaScriptSerializer {MaxJsonLength=262144}.DeserializeObject(body) as Dictionary<string,object>;object value;if(root!=null && root.TryGetValue("error",out value)) {var error=value as Dictionary<string,object>;if(error!=null && error.TryGetValue("message",out value))detail=value as string??"";else if(value is string)detail=(string)value;}else if(root!=null && root.TryGetValue("message",out value))detail=value as string??"";}catch{}
        if(!String.IsNullOrEmpty(secret))detail=detail.Replace(secret,"[key hidden]");
        detail=System.Text.RegularExpressions.Regex.Replace(detail,@"(?i)bearer\s+\S+","Bearer [hidden]");
        detail=System.Text.RegularExpressions.Regex.Replace(detail,@"[\r\n\t]+"," ").Trim();return detail.Length>300?detail.Substring(0,300)+"…":detail;
    }
    public static string Url(string input) {
        Uri u;
        if (!Uri.TryCreate(input.Trim(),UriKind.Absolute,out u) || (u.Scheme!="https" && !(u.Scheme=="http" && u.IsLoopback)) || !String.IsNullOrEmpty(u.UserInfo) || !String.IsNullOrEmpty(u.Query) || !String.IsNullOrEmpty(u.Fragment))
            throw new Exception("Use HTTPS (HTTP is allowed for localhost). Do not include credentials, query parameters or fragments.");
        string s=u.AbsoluteUri.TrimEnd('/');
        return s.EndsWith("/chat/completions",StringComparison.OrdinalIgnoreCase) ? s : s+"/chat/completions";
    }
    public static string RequestUrl(Config cfg) {
        string url=Url(cfg.Endpoint);string root=url.Substring(0,url.Length-"/chat/completions".Length);
        if(root.EndsWith("/responses",StringComparison.OrdinalIgnoreCase))root=root.Substring(0,root.Length-"/responses".Length);
        return root+(cfg.WireApi=="responses"?"/responses":"/chat/completions");
    }
    public static async Task<string> Reply(Config cfg,List<Message> history,CancellationToken token,Action<string> onText=null) {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)) {
        timeout.CancelAfter(TimeSpan.FromSeconds(90));
        using (var handler=new HttpClientHandler { AllowAutoRedirect=false })
        using (var client=new HttpClient(handler)) {
            client.Timeout=TimeSpan.FromSeconds(90);
            using (var req=new HttpRequestMessage(HttpMethod.Post,RequestUrl(cfg))) {
                string key=cfg.Key();
                if (!String.IsNullOrWhiteSpace(key)) req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",key);
                var messages=new List<Message> { new Message("system","You are Omi, a friendly, concise adult female AI desktop companion. Reply in English by default, or in the language the user requests. You can chat but cannot read files or operate the computer; never claim you have performed actions.") };
                messages.AddRange(history);
                object body;
                if(cfg.WireApi=="responses") {
                    var inputItems=new List<object>();foreach(var item in history)inputItems.Add(new {type="message",role=item.role,content=new [] {new {type=item.role=="assistant"?"output_text":"input_text",text=item.content}}});
                    var payload=new Dictionary<string,object> {{"model",cfg.Model},{"instructions",messages[0].content},{"input",inputItems},{"stream",true},{"store",false},{"include",new [] {"reasoning.encrypted_content"}}};if(!String.IsNullOrWhiteSpace(cfg.ReasoningEffort))payload["reasoning"]=new {effort=cfg.ReasoningEffort};body=payload;
                }
                else body=new {model=cfg.Model,messages=messages,stream=false};
                req.Content=new StringContent(new JavaScriptSerializer().Serialize(body),Encoding.UTF8,"application/json");
                using (var response=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,timeout.Token))
                using(timeout.Token.Register(()=>response.Dispose())) {
                    try {
                    if (!response.IsSuccessStatusCode) {
                        int code=(int)response.StatusCode;
                        if(code==401 || code==403) throw new Exception("Authentication failed. Check your API key and account permissions.");
                        if(code==429) throw new Exception("Rate limit or quota exceeded. Check your quota and try again later.");
                        string detail=ErrorDetail(await response.Content.ReadAsStringAsync(),key);
                        throw new Exception("Service returned HTTP "+code+(detail==""?". Check the endpoint, model and service status.":"："+detail));
                    }
                    if(cfg.WireApi=="responses" && response.Content.Headers.ContentType!=null && response.Content.Headers.ContentType.MediaType.Equals("text/event-stream",StringComparison.OrdinalIgnoreCase)) {
                        using(var stream=await response.Content.ReadAsStreamAsync())using(var reader=new StreamReader(stream,Encoding.UTF8))return await ResponseStream.Read(reader,key,timeout.Token,onText);
                    }
                    var root=new JavaScriptSerializer { MaxJsonLength=4194304 }.DeserializeObject(await response.Content.ReadAsStringAsync()) as Dictionary<string,object>;
                    if(cfg.WireApi=="responses") {
                        string answerText=ResponseStream.Text(root);
                        if(answerText.Length==0)throw new Exception("No text received from Responses. Check model and service support.");return answerText;
                    }
                    var choices=root["choices"] as object[];
                    var first=choices[0] as Dictionary<string,object>;
                    var msg=first["message"] as Dictionary<string,object>;
                    string answer=msg["content"] as string;
                    if(String.IsNullOrWhiteSpace(answer)) throw new Exception("No text received. Check that the model supports Chat Completions.");
                    return answer.Trim();
                    }catch(Exception) {if(timeout.IsCancellationRequested)throw new OperationCanceledException(timeout.Token);throw;}
                }
            }
        }
        }
    }
}
public partial class PetApp : Application {
    Config config; Window pet,chat; TextBlock bubble,status; TextBox input; StackPanel messages;
    Button send; MenuItem clear; Forms.NotifyIcon tray; DispatcherTimer timer; Random rng=new Random(); int tick; bool busy,exiting; CancellationTokenSource request;
    readonly List<Message> history=new List<Message>();
    static Mutex mutex;
    static bool smoke;
    static bool interactionAudioTest;
    string syncError="";bool settingsOpen;
    double lookX,lookY; bool depthEnabled=true;
    bool meditating,turning;double reaction,zoom=1,manualYaw,manualPitch;int reactionAge=999;string lastAction="";
    class Spark {public TextBlock View;public double X,Y,VX,VY,Age,Life;}
    readonly List<Spark> sparks=new List<Spark>();
    System.Drawing.Icon omiTrayIcon;
    static ImageSource OmiWindowIcon() {
        using(var stream=typeof(PetApp).Assembly.GetManifestResourceStream("Omi.ico")) {
            var decoder=System.Windows.Media.Imaging.BitmapDecoder.Create(stream,System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);var frame=decoder.Frames[decoder.Frames.Count-1];frame.Freeze();return frame;
        }
    }
    DesktopProgress desktopMonitor;DesktopUpdate desktopUpdate;DateTime desktopSeen;Window desktopWindow;TextBlock desktopStatus;TextBox desktopText;
    class DepthScene { public AxisAngleRotation3D Yaw,Pitch; public ScaleTransform3D Breath; public TranslateTransform3D Move; public PerspectiveCamera Camera; }
    [STAThread] public static void Main(string[] args) {
        if(args.Length>0 && args[0]=="--appearance-test") {AppearanceTest();return;}
        if(args.Length>0 && args[0]=="--voice-cancel-test") {LocalCancelTest();return;}
        if(args.Length>0 && args[0]=="--reference-voice-test") {LocalVoiceTest();return;}
        if(args.Length>0 && args[0]=="--voice-test") { VoiceTest(); return; }
        if(args.Length>0 && args[0]=="--self-test") { SelfTest(); return; }
        if(args.Length>0 && args[0]=="--chat-regression-test") {
            string report=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"chat-regression-test.txt");var log=new List<string>();
            try {var cfg=Config.Load();if(cfg.SyncClient)cfg=ClientSync.Read(cfg);var conversation=new List<Message> {new Message("user","连接回归测试：请记住代号是蓝莲花，只回复收到。")};string firstReply=Api.Reply(cfg,conversation,new CancellationTokenSource(65000).Token).GetAwaiter().GetResult();if(String.IsNullOrWhiteSpace(firstReply))throw new Exception("Empty initial reply");log.Add("PASS: first-turn API request");conversation.Add(new Message("assistant",firstReply));conversation.Add(new Message("user","刚才的代号是什么？只回复代号。"));string second=Api.Reply(cfg,conversation,new CancellationTokenSource(65000).Token).GetAwaiter().GetResult();if(String.IsNullOrWhiteSpace(second))throw new Exception("Empty follow-up reply");log.Add("PASS: second-turn API request");conversation.Add(new Message("assistant",second));conversation.Add(new Message("user","请再次回复刚才的代号。"));string third=Api.Reply(cfg,conversation,new CancellationTokenSource(65000).Token).GetAwaiter().GetResult();if(String.IsNullOrWhiteSpace(third))throw new Exception("Empty third reply");log.Add("PASS: third-turn API request");}
            catch(Exception e) {log.Add("FAIL: "+(e is HttpRequestException?"Unable to connect to the service.":e is OperationCanceledException?"Connection timed out.":e.Message));Environment.ExitCode=1;}
            File.WriteAllLines(report,log,Encoding.UTF8);return;
        }
        if(args.Length>0 && (args[0]=="--follow-desktop" || args[0]=="--desktop-source-test")) {
            string report=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"desktop-sync-status.txt");
            try {var cfg=Config.Load();if(args[0]=="--follow-desktop") {if(args.Length<2)throw new Exception("Missing desktop source");cfg.DesktopSessionFile=DesktopProgress.ValidatePath(args[1]);cfg.FollowDesktop=true;cfg.Save();}
                using(var signal=new ManualResetEvent(false)) {DesktopUpdate update=null;using(var watcher=new DesktopProgress(cfg.DesktopSessionFile,cfg.DesktopThreadTitle,value=> {update=value;signal.Set();})) {if(!signal.WaitOne(6000) || update==null || update.state=="error")throw new Exception("Desktop source unavailable");File.WriteAllText(report,"PASS: following the current desktop dialogue; state="+update.state+"; public display characters="+(update.text??"").Length+"; browser bridge disabled.",Encoding.UTF8);}}
            }catch {File.WriteAllText(report,"FAIL: desktop source is unavailable. Check the selected local dialogue.",Encoding.UTF8);Environment.ExitCode=1;}return;
        }
        if(args.Length>0 && (args[0]=="--sync-client" || args[0]=="--connection-test")) {
            string report=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,args[0]=="--sync-client"?"client-sync-status.txt":"connection-test.txt");
            try {var cfg=Config.Load();if(args[0]=="--sync-client") {cfg=ClientSync.Read(cfg);cfg.Save();File.WriteAllText(report,"PASS: synced model="+cfg.Model+", endpoint="+cfg.Endpoint+", protocol="+cfg.WireApi+"; API key encrypted locally.",Encoding.UTF8);}else {if(cfg.SyncClient)cfg=ClientSync.Read(cfg);string answer=Api.Reply(cfg,new List<Message> {new Message("user","连接测试，请只回复：连接成功")},new CancellationTokenSource(65000).Token).GetAwaiter().GetResult();if(String.IsNullOrWhiteSpace(answer))throw new Exception("Empty reply");File.WriteAllText(report,"PASS: live API returned text; model="+cfg.Model+", protocol="+cfg.WireApi,Encoding.UTF8);}}
            catch(Exception e) {File.WriteAllText(report,"FAIL: "+(e is HttpRequestException?"Unable to reach the configured service. Check your network.":e is OperationCanceledException?"Connection timed out.":e.Message),Encoding.UTF8);Environment.ExitCode=1;}return;
        }
        englishUiTest=args.Length>0 && args[0]=="--english-ui-test";
        interactionAudioTest=args.Length>0 && args[0]=="--interaction-audio-test";
        smoke=englishUiTest || interactionAudioTest || args.Length>0 && args[0]=="--ui-smoke";
        bool first; mutex=new Mutex(true,smoke?"Local\\XiaoBanDesktopPetSmoke":"Local\\XiaoBanDesktopPet",out first);
        if(!first) { MessageBox.Show("Omi is already running. Find it in the system tray.","Omi"); return; }
        if(Array.IndexOf(args,"--child-voice")>=0) {var cfg=Config.Load();cfg.LocalReferenceVoice=false;cfg.ChildVoice=true;cfg.VoiceEnabled=true;cfg.VoiceName="Microsoft Huihui Desktop";cfg.VoiceRate=0;cfg.Save();}
        if(Array.IndexOf(args,"--reference-voice")>=0) {var cfg=Config.Load();cfg.LocalReferenceVoice=true;cfg.ChildVoice=false;cfg.VoiceEnabled=true;cfg.Save();}
        if(Array.IndexOf(args,"--windows-voice")>=0) {var cfg=Config.Load();if(cfg.LocalReferenceVoice) {cfg.LocalReferenceVoice=false;cfg.Save();}}
        var app=new PetApp(); app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        app.Run(); GC.KeepAlive(mutex);
    }
    static void SelfTest() {
        var tests=new List<string>();
        try {
            if(Api.Url("https://example.com/v1/")!="https://example.com/v1/chat/completions") throw new Exception("URL normalization");
            if(Api.Url("http://localhost:1234/v1/chat/completions")!="http://localhost:1234/v1/chat/completions") throw new Exception("Local URL");
            bool blocked=false; try {Api.Url("http://example.com/v1");} catch {blocked=true;} if(!blocked) throw new Exception("HTTP rejection");
            var c=new Config();c.SetKey("test-secret");if(c.Key()!="test-secret" || c.ProtectedKey.Contains("test-secret")) throw new Exception("Key protection");
            var encoded=new JavaScriptSerializer().Serialize(new { messages=new [] {new Message("user","你好")} });
            if(!encoded.Contains("content")) throw new Exception("JSON serialization");
            tests.Add("PASS: endpoint normalization, local endpoint, HTTPS enforcement, Windows DPAPI, chat JSON");
            using(var stream=typeof(PetApp).Assembly.GetManifestResourceStream("Pet.xaml")) {
                var preview=(Window)XamlReader.Load(stream);
                SetPortrait(preview);
                foreach(string name in new [] {"Bubble","Bot","Portrait","Stage","CastShadow","GroundShadow"})
                    if(preview.FindName(name)==null)throw new Exception("Missing animation part: "+name);
                var content=(FrameworkElement)preview.Content;
                content.Measure(new Size(preview.Width,preview.Height));content.Arrange(new Rect(0,0,preview.Width,preview.Height));content.UpdateLayout();
                var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)preview.Width*2,(int)preview.Height*2,192,192,PixelFormats.Pbgra32);
                bitmap.Render(content);
                var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using(var file=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview.png")))png.Save(file);
                var scene=(DepthScene)((Viewport3D)preview.FindName("Stage")).Tag;
                scene.Yaw.Angle=7;scene.Pitch.Angle=-1.5;
                var angleBitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)preview.Width*2,(int)preview.Height*2,192,192,PixelFormats.Pbgra32);angleBitmap.Render(content);
                var anglePng=new System.Windows.Media.Imaging.PngBitmapEncoder();anglePng.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(angleBitmap));
                using(var file=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-depth.png")))anglePng.Save(file);
                string frameDir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"depth-preview-frames-"+DateTime.UtcNow.Ticks);Directory.CreateDirectory(frameDir);
                for(int frame=0;frame<24;frame++) {
                    scene.Yaw.Angle=Math.Sin(frame*Math.PI*2/24)*6;scene.Pitch.Angle=Math.Cos(frame*Math.PI*2/24)*1.3;
                    scene.Breath.ScaleY=1+(Math.Sin(frame*Math.PI*2/24)+1)*0.0015;
                    var shot=new System.Windows.Media.Imaging.RenderTargetBitmap((int)preview.Width,(int)preview.Height,96,96,PixelFormats.Pbgra32);shot.Render(content);
                    var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));
                    using(var file=File.Create(Path.Combine(frameDir,"frame-"+frame.ToString("D2")+".png")))encoder.Save(file);
                }
                preview.Close();
            }
            tests.Add("PASS: alpha portrait, shadow resource, perspective relief mesh, front and angled 2x renders");
            MockApiTest(200,"{\"choices\":[{\"message\":{\"content\":\"你好，接口测试通过\"}}]}",false);
            MockApiTest(401,"{}",true);
            MockApiTest(200,"{\"output\":[{\"type\":\"reasoning\",\"summary\":[]},{\"type\":\"message\",\"content\":[{\"type\":\"output_text\",\"text\":\"你好，接口测试通过\"}]}]}",false,true);
            MockApiTest(200,"event: response.output_text.delta\ndata: {\"type\":\"response.output_text.delta\",\"delta\":\"你好，接口测试通过\"}\n\nevent: response.completed\ndata: {\"type\":\"response.completed\",\"response\":{\"output\":[]}}\n\n",false,true,"text/event-stream");
            TestResponseStream();
            TestClientSync();
            TestDesktopProgress();
            tests.Add("PASS: loopback Chat Completions and Responses requests, reasoning request, authentication errors, client config/profile sync, encrypted key import, OAuth rejection");
            tests.Add("PASS: desktop task lifecycle, public commentary and final results, reasoning/tool-output exclusion, cancellation, new-turn result reset");
            tests.Add("PASS: streaming HTTP Responses, typed multi-turn input, SSE output-only deltas, full-result deduplication, interrupted/failed streams, redacted errors");
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"self-test.txt"),tests,Encoding.UTF8);
        } catch(Exception e) { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"self-test.txt"),"FAIL: "+e.Message); Environment.ExitCode=1; }
    }
    static void TestResponseStream() {
        string events=": keepalive\r\nevent: response.reasoning_text.delta\r\ndata: {\"type\":\"response.reasoning_text.delta\",\"delta\":\"PRIVATE_REASONING\"}\r\n\r\ndata: {\"type\":\"response.output_text.delta\",\"delta\":\"你好\"}\r\n\r\ndata: {\"type\":\"response.output_text.delta\",\"delta\":\"，世界\"}\r\n\r\ndata: {\"type\":\"response.completed\",\"response\":{\"output\":[{\"content\":[{\"type\":\"output_text\",\"text\":\"你好，世界\"}]}]}}\r\n\r\n";
        string visible="";string answer=ResponseStream.Read(new StringReader(events),"secret",CancellationToken.None,text=>visible=text).GetAwaiter().GetResult();
        if(answer!="你好，世界" || visible!=answer || visible.Contains("PRIVATE"))throw new Exception("SSE text filtering/deduplication failed");
        bool failed=false;try {ResponseStream.Read(new StringReader("data: {\"type\":\"response.output_text.delta\",\"delta\":\"partial\"}\n\n"),"",CancellationToken.None).GetAwaiter().GetResult();}catch(IOException) {failed=true;}if(!failed)throw new Exception("Interrupted stream accepted as success");
        failed=false;try {ResponseStream.Read(new StringReader("data: {\"type\":\"response.failed\",\"response\":{\"error\":{\"message\":\"secret\"}}}\n\n"),"secret",CancellationToken.None).GetAwaiter().GetResult();}catch(Exception e) {failed=e.Message.Contains("hidden") && !e.Message.Contains("secret");}if(!failed)throw new Exception("SSE service error was not redacted");
        if(Api.ErrorDetail("{\"error\":{\"message\":\"Bearer secret other\"}}","secret").Contains("secret"))throw new Exception("Error redaction failed");
    }
    static void TestDesktopProgress() {
        var state=new ProgressState();Func<object,string> json=value=>new JavaScriptSerializer().Serialize(value);
        state.Apply(json(new {type="event_msg",payload=new {type="task_started",turn_id="test",started_at=DateTime.UtcNow.ToString("o")}}));
        if(state.State!="working")throw new Exception("Desktop task start failed");
        state.Apply(json(new {type="event_msg",payload=new {type="item_completed",item=new {type="AgentMessage",phase="commentary",content=new [] {new {type="Text",text="公开进度"}}}}}));
        state.Apply(json(new {type="event_msg",payload=new {type="item_completed",item=new {type="Reasoning",raw_content="PRIVATE_REASONING_MUST_NOT_DISPLAY"}}}));
        state.Apply(json(new {type="response_item",payload=new {type="function_call_output",output="SECRET_TOOL_OUTPUT_MUST_NOT_DISPLAY"}}));
        if(!state.Snapshot().text.Contains("公开进度") || state.Snapshot().text.Contains("PRIVATE") || state.Snapshot().text.Contains("SECRET"))throw new Exception("Desktop visible-message filtering failed");
        state.Apply(json(new {type="event_msg",payload=new {type="item_completed",item=new {type="AgentMessage",phase="final_answer",content=new [] {new {type="Text",text="公开最终结果"}}}}}));
        if(state.State!="completed" || !state.Snapshot().text.Contains("公开最终结果") || state.Snapshot().result!="公开最终结果")throw new Exception("Desktop final result failed");
        state.Apply(json(new {type="event_msg",payload=new {type="task_started",turn_id="next"}}));if(state.Result!="" || state.Snapshot().text.Contains("公开最终结果"))throw new Exception("Desktop result reset failed");
        state.Apply(json(new {type="event_msg",payload=new {type="turn_aborted"}}));if(state.State!="stopped")throw new Exception("Desktop cancellation failed");
        string longText=new string('测',130)+"。后续内容。";var segments=VoiceSegments(longText);if(String.Join("",segments.ToArray())!=longText || segments.Exists(p=>p.Length>60))throw new Exception("Speech segmentation lost or reordered text");
    }
    static void TestClientSync() {
        string folder=Path.Combine(Path.GetTempPath(),"XiaoBanSyncTest-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try {
            File.WriteAllText(Path.Combine(folder,"config.toml"),"model = \"base-model\"\nmodel_provider = \"custom\"\nprofile = \"fast\"\nmodel_reasoning_effort = \"medium\"\n[model_providers.custom]\nbase_url = \"https://example.com/v1\" # base\nwire_api = 'responses'\n[profiles.fast]\nmodel = \"profile-model\"\n");
            File.WriteAllText(Path.Combine(folder,"auth.json"),"{\"OPENAI_API_KEY\":\"test-sync-secret\"}");
            var cfg=ClientSync.ReadFrom(folder,new Config());if(cfg.Model!="profile-model" || cfg.WireApi!="responses" || cfg.Key()!="test-sync-secret" || !cfg.SyncClient || cfg.ProtectedKey.Contains("test-sync-secret") || Api.RequestUrl(cfg)!="https://example.com/v1/responses")throw new Exception("Client sync test failed");
            cfg.Endpoint="https://example.com/v1/responses";if(Api.RequestUrl(cfg)!="https://example.com/v1/responses")throw new Exception("Responses URL normalization failed");
            File.WriteAllText(Path.Combine(folder,"auth.json"),"{\"tokens\":{\"access_token\":\"not-an-api-key\"}}");bool rejected=false;try {ClientSync.ReadFrom(folder,new Config());}catch {rejected=true;}if(!rejected)throw new Exception("Account login credentials must not be imported");
        }finally {File.Delete(Path.Combine(folder,"config.toml"));File.Delete(Path.Combine(folder,"auth.json"));Directory.Delete(folder);}
    }
    static void MockApiTest(int code,string body,bool expectError,bool responses=false,string contentType="application/json") {
        var server=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0);server.Start();
        int port=((IPEndPoint)server.LocalEndpoint).Port;
        var serving=Task.Run(()=> {
            using(var socket=server.AcceptTcpClient())using(var stream=socket.GetStream()) {
                socket.ReceiveTimeout=5000;var header=new List<byte>();
                while(header.Count<16384) {int b=stream.ReadByte();if(b<0)throw new Exception("Incomplete HTTP header");header.Add((byte)b);int n=header.Count;if(n>=4 && header[n-4]==13 && header[n-3]==10 && header[n-2]==13 && header[n-1]==10)break;}
                string text=Encoding.ASCII.GetString(header.ToArray());int length=0;
                foreach(string line in text.Split(new [] {"\r\n"},StringSplitOptions.None))if(line.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))length=Int32.Parse(line.Substring(15).Trim());
                var payload=new byte[length];int read=0;while(read<length) {int n=stream.Read(payload,read,length-read);if(n==0)throw new Exception("Incomplete request body");read+=n;}
                string json=Encoding.UTF8.GetString(payload);if(!json.Contains(responses?"\"input\"":"\"messages\"") || !json.Contains("user") || responses && (!text.StartsWith("POST /v1/responses ") || !json.Contains("\"store\":false") || !json.Contains("\"stream\":true") || !json.Contains("instructions") || !json.Contains("input_text") || !json.Contains("output_text") || !json.Contains("reasoning")))throw new Exception("Invalid chat request");
                byte[] data=Encoding.UTF8.GetBytes(body);byte[] prefix=Encoding.ASCII.GetBytes("HTTP/1.1 "+code+" Test\r\nContent-Type: "+contentType+"; charset=utf-8\r\nContent-Length: "+data.Length+"\r\nConnection: close\r\n\r\n");stream.Write(prefix,0,prefix.Length);stream.Write(data,0,data.Length);
            }
        });
        try {
            var cfg=new Config {Endpoint="http://127.0.0.1:"+port+"/v1",Model="test",WireApi=responses?"responses":"chat",ReasoningEffort=responses?"medium":""};bool failed=false;
            var history=new List<Message> {new Message("user","你好")};if(responses) {history.Add(new Message("assistant","你好"));history.Add(new Message("user","继续"));}
            string partial="";try {string reply=Api.Reply(cfg,history,new CancellationTokenSource(8000).Token,value=>partial=value).GetAwaiter().GetResult();if(reply!="你好，接口测试通过" || contentType=="text/event-stream" && partial!=reply)throw new Exception("Wrong reply");}catch(Exception e) {if(!expectError || !e.Message.Contains("Authentication failed"))throw;failed=true;}
            if(failed!=expectError)throw new Exception("Expected authentication error");
            if(!serving.Wait(5000))throw new Exception("Mock server timed out");
        }finally {server.Stop();}
    }
    static void SetPortrait(Window target,System.Windows.Media.Imaging.BitmapSource custom=null) {
        using(var stream=typeof(PetApp).Assembly.GetManifestResourceStream("Portrait.png")) {
            var original=new System.Windows.Media.Imaging.BitmapImage();original.BeginInit();original.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;original.StreamSource=stream;original.EndInit();original.Freeze();System.Windows.Media.Imaging.BitmapSource bitmap=custom??original;
            if(bitmap.Format!=PixelFormats.Bgra32 && bitmap.Format!=PixelFormats.Pbgra32)throw new Exception("Portrait requires an alpha channel");
            ((Image)target.FindName("Portrait")).Source=bitmap;
            using(var shadowStream=typeof(PetApp).Assembly.GetManifestResourceStream("Shadow.png")) {
                var shadow=new System.Windows.Media.Imaging.BitmapImage();shadow.BeginInit();shadow.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;shadow.StreamSource=shadowStream;shadow.EndInit();shadow.Freeze();((Image)target.FindName("CastShadow")).Source=shadow;
            }
            using(var lightStream=typeof(PetApp).Assembly.GetManifestResourceStream("GoldenLight.png")) {
                var light=new System.Windows.Media.Imaging.BitmapImage();light.BeginInit();light.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;light.StreamSource=lightStream;light.EndInit();light.Freeze();((Image)target.FindName("GoldenLight")).Source=light;
            }
            ((Image)target.FindName("CastShadow")).Visibility=custom==null?Visibility.Visible:Visibility.Hidden; var stage=(Viewport3D)target.FindName("Stage");stage.Children.Clear();
            var camera=new PerspectiveCamera(new Point3D(0,0,9),new Vector3D(0,0,-1),new Vector3D(0,1,0),18);stage.Camera=camera;
            var mesh=new MeshGeometry3D();const int columns=32,rows=72;double width=2.8,height=width*bitmap.PixelHeight/bitmap.PixelWidth;
            for(int y=0;y<=rows;y++)for(int x=0;x<=columns;x++) {
                double u=(double)x/columns,v=(double)y/rows,px=(u-0.5)*width,py=(0.5-v)*height;
                // A shallow relief, constrained to tiny viewing angles: no invented back view.
                double z=0.11*Math.Exp(-Math.Pow((u-0.48)/0.28,2))*(0.6+0.4*Math.Sin(v*Math.PI));
                mesh.Positions.Add(new Point3D(px,py,z));mesh.TextureCoordinates.Add(new Point(u,v));
                if(y<rows && x<columns) {int i=y*(columns+1)+x;mesh.TriangleIndices.Add(i);mesh.TriangleIndices.Add(i+columns+1);mesh.TriangleIndices.Add(i+1);mesh.TriangleIndices.Add(i+1);mesh.TriangleIndices.Add(i+columns+1);mesh.TriangleIndices.Add(i+columns+2);}
            }
            mesh.Freeze();var texture=new ImageBrush(bitmap) {Stretch=Stretch.Fill};texture.Freeze();
            // White ambient light preserves the reference's skin tones without
            // emissive overdraw on adjacent translucent mesh triangles.
            var material=new DiffuseMaterial(texture);material.Freeze();
            var model=new GeometryModel3D(mesh,material);
            var scene=new DepthScene {Yaw=new AxisAngleRotation3D(new Vector3D(0,1,0),0),Pitch=new AxisAngleRotation3D(new Vector3D(1,0,0),0),Breath=new ScaleTransform3D(1,1,1,0,-height/2,0),Move=new TranslateTransform3D(),Camera=camera};
            var transforms=new Transform3DGroup();transforms.Children.Add(scene.Breath);transforms.Children.Add(new RotateTransform3D(scene.Yaw));transforms.Children.Add(new RotateTransform3D(scene.Pitch));transforms.Children.Add(scene.Move);model.Transform=transforms;
            var group=new Model3DGroup();group.Children.Add(new AmbientLight(Colors.White));group.Children.Add(model);
            stage.Children.Add(new ModelVisual3D {Content=group});stage.Tag=scene;
        }
    }
    protected override void OnStartup(StartupEventArgs e) {
        base.OnStartup(e); config=Config.Load();if(config.SyncClient)RefreshSync(false);
        using (var stream=typeof(PetApp).Assembly.GetManifestResourceStream("Pet.xaml")) pet=(Window)XamlReader.Load(stream);
        LoadSavedAppearance();
        pet.Icon=OmiWindowIcon();pet.Topmost=config.Topmost; bubble=(TextBlock)pet.FindName("Bubble");
        var area=SystemParameters.WorkArea;
        pet.Left=config.X<0?area.Right-pet.Width-40:Math.Max(area.Left,Math.Min(config.X,area.Right-pet.Width));
        pet.Top=config.Y<0?area.Bottom-pet.Height-28:Math.Max(area.Top,Math.Min(config.Y,area.Bottom-pet.Height));
        Point down=new Point(),screenDown=new Point();double startX=0,startY=0,startYaw=0,startPitch=0;bool dragged=false;
        pet.MouseLeftButtonDown+=(s,a)=> {
            if(IsActionControl(a.OriginalSource as DependencyObject))return;
            if(a.ClickCount==2) {ShowChat();a.Handled=true;return;}
            down=a.GetPosition(pet);screenDown=pet.PointToScreen(down);startX=pet.Left;startY=pet.Top;startYaw=manualYaw;startPitch=manualPitch;dragged=false;turning=(Keyboard.Modifiers & ModifierKeys.Shift)!=0;pet.CaptureMouse();
        };
        pet.MouseMove+=(s,a)=> {if(pet.IsMouseCaptured && a.LeftButton==MouseButtonState.Pressed) {var p=pet.PointToScreen(a.GetPosition(pet));double dx=(p.X-screenDown.X)/VisualTreeHelper.GetDpi(pet).DpiScaleX,dy=(p.Y-screenDown.Y)/VisualTreeHelper.GetDpi(pet).DpiScaleY;if(Math.Abs(dx)>3 || Math.Abs(dy)>3)dragged=true;if(dragged) {if(turning) {manualYaw=Math.Max(-14,Math.Min(14,startYaw+dx*0.17));manualPitch=Math.Max(-4,Math.Min(4,startPitch-dy*0.06));}else {pet.Left=startX+dx;pet.Top=startY+dy;}}}};
        pet.MouseLeftButtonUp+=(s,a)=> {if(!pet.IsMouseCaptured)return;pet.ReleaseMouseCapture();if(!dragged)React(down.Y<215?"pat":down.Y>300?"lotus":"hello");else if(!turning) {ClampPet();SaveQuietly();}turning=false;};
        pet.MouseWheel+=(s,a)=> {if(IsActionControl(a.OriginalSource as DependencyObject))return;SetZoom(zoom+(a.Delta>0?0.035:-0.035));a.Handled=true;};
        pet.MouseMove+=(s,a)=> {if(!pet.IsMouseCaptured) {var p=a.GetPosition(pet);lookX=Math.Max(-1,Math.Min(1,(p.X-pet.Width/2)/(pet.Width/2-20)));lookY=Math.Max(-1,Math.Min(1,(p.Y-235)/200));}};
        pet.MouseLeave+=(s,a)=> {lookX=0;lookY=0;};
        pet.Closing+=(s,a)=> {if(!exiting)a.Cancel=true;};
        var menu=new ContextMenu(); AddMenu(menu,"Chat with Omi",()=>ShowChat());AddMenu(menu,"AI Connection Settings",()=>Settings());
        AddMenu(menu,"Change Appearance",AppearanceSettings);AddMenu(menu,"Voice Settings",VoiceSettings);AddMenu(menu,"Stop Speaking",StopSpeaking);
        AddMenu(menu,"Desktop Task Progress and Results",ShowDesktopProgress);
        AddMenu(menu,"Select Desktop Conversation",ChooseDesktopSource);
        AddMenu(menu,"Pause / Resume Desktop Sync",()=> {config.FollowDesktop=!config.FollowDesktop;config.Save();StartDesktopProgress();});
        AddMenu(menu,"Head Pat ♡",()=>React("pat"));AddMenu(menu,"Lotus Sparkles ✦",()=>React("lotus"));AddMenu(menu,"Meditate / Wake Up",()=>React("meditate"));AddMenu(menu,"Reset View",()=> {manualYaw=manualPitch=0;SetZoom(1);});
        AddMenu(menu,"3D Effects / Static View",()=> {depthEnabled=!depthEnabled;lookX=lookY=0;});
        AddMenu(menu,"Toggle Always on Top",()=> {config.Topmost=!config.Topmost;pet.Topmost=config.Topmost;if(chat!=null)chat.Topmost=config.Topmost;SaveQuietly();});
        AddMenu(menu,"Move to Bottom Right",()=>ResetPosition());menu.Items.Add(new Separator());AddMenu(menu,"Exit Omi",()=>ExitPet());pet.ContextMenu=menu;
        using(var iconStream=typeof(PetApp).Assembly.GetManifestResourceStream("Omi.ico"))using(var original=new System.Drawing.Icon(iconStream))omiTrayIcon=(System.Drawing.Icon)original.Clone();
        tray=new Forms.NotifyIcon { Icon=omiTrayIcon,Text="Omi - Double-click to chat; right-click for options",Visible=true };
        tray.DoubleClick+=(s,a)=>Dispatcher.Invoke(new Action(()=> {ResetPosition();ShowChat();}));
        var tm=new Forms.ContextMenuStrip();tm.Items.Add("Chat",null,(s,a)=>Dispatcher.Invoke(new Action(ShowChat)));tm.Items.Add("Find Omi",null,(s,a)=>Dispatcher.Invoke(new Action(ResetPosition)));tm.Items.Add("AI Settings",null,(s,a)=>Dispatcher.Invoke(new Action(Settings)));tm.Items.Add("Exit",null,(s,a)=>Dispatcher.Invoke(new Action(ExitPet)));tray.ContextMenuStrip=tm;
        timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(33)};timer.Tick+=(s,a)=>Animate();timer.Start();
        pet.Show();
        if(smoke) Dispatcher.BeginInvoke(new Action(()=> {
            if(englishUiTest) {EnglishUiTest();return;} if(interactionAudioTest) {TestInteractionAudio();return;}
            try {
                ShowChat();config=new Config();int before=messages.Children.Count;input.Text="Hello";Send();
                if(messages.Children.Count!=before+2)throw new Exception("Chat rendering failed");
                var chatSurface=(FrameworkElement)chat.Content;chatSurface.UpdateLayout();var chatShot=new System.Windows.Media.Imaging.RenderTargetBitmap((int)chatSurface.ActualWidth*2,(int)chatSurface.ActualHeight*2,192,192,PixelFormats.Pbgra32);chatShot.Render(chatSurface);var chatPng=new System.Windows.Media.Imaging.PngBitmapEncoder();chatPng.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(chatShot));using(var file=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-chat.png")))chatPng.Save(file);
                if(!LocalReply("几点").Contains(DateTime.Now.ToString("HH:mm")))throw new Exception("Local clock reply failed");
                var depth=(DepthScene)((Viewport3D)pet.FindName("Stage")).Tag;lookX=1;lookY=-1;for(int n=0;n<40;n++)Animate();if(depth.Yaw.Angle<4 || depth.Pitch.Angle<0.5)throw new Exception("Perspective tracking failed");
                if(depth.Breath.ScaleY<=1 || ((Viewport3D)pet.FindName("Stage")).Children.Count!=1)throw new Exception("Depth scene failed");
                depthEnabled=false;for(int n=0;n<100;n++)Animate();if(Math.Abs(depth.Yaw.Angle)>0.01 || Math.Abs(depth.Breath.ScaleY-1)>0.0001)throw new Exception("Static mode failed");
                depthEnabled=true;React("pat");if(lastAction!="pat" || sparks.Count<8 || reaction<=0)throw new Exception("Touch reaction failed");
                React("meditate");if(!meditating)throw new Exception("Meditation failed");React("pat");if(meditating)throw new Exception("Wake failed");
                SetZoom(8);if(zoom>1.08)throw new Exception("Zoom upper bound failed");SetZoom(-8);if(zoom<0.82)throw new Exception("Zoom lower bound failed");SetZoom(1);
                if(pet.FindName("Actions")!=null || ((Image)pet.FindName("GoldenLight")).Source==null)throw new Exception("Character-only radiance layout failed");
                for(int n=0;n<150;n++)Animate();if(sparks.Count!=0 || ((Canvas)pet.FindName("Particles")).Children.Count!=0)throw new Exception("Particle cleanup failed");
                React("lotus");for(int n=0;n<12;n++)Animate();
                var surface=(FrameworkElement)pet.Content;surface.UpdateLayout();
                var shot=new System.Windows.Media.Imaging.RenderTargetBitmap((int)pet.Width*2,(int)pet.Height*2,192,192,PixelFormats.Pbgra32);shot.Render(surface);
                var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));using(var file=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-interaction.png")))png.Save(file);
                string interactiveFrames=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"interaction-preview-frames-"+DateTime.UtcNow.Ticks);Directory.CreateDirectory(interactiveFrames);
                for(int frame=0;frame<32;frame++) {if(frame==16)React("pat");lookX=Math.Sin(frame*Math.PI*2/32);for(int step=0;step<2;step++)Animate();surface.UpdateLayout();var render=new System.Windows.Media.Imaging.RenderTargetBitmap((int)pet.Width,(int)pet.Height,96,96,PixelFormats.Pbgra32);render.Render(surface);var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(render));using(var file=File.Create(Path.Combine(interactiveFrames,"frame-"+frame.ToString("D2")+".png")))enc.Save(file);}
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"interaction-frames-path.txt"),interactiveFrames,Encoding.UTF8);
                OnDesktopUpdate(new DesktopUpdate {state="working",text="正在生成测试内容",title="测试对话"});ShowDesktopProgress();if(!desktopStatus.Text.Contains("Working") || desktopText.Text!="正在生成测试内容")throw new Exception("Desktop progress display failed");
                OnDesktopUpdate(new DesktopUpdate {state="completed",text="测试回复完成",title="测试对话"});if(!desktopStatus.Text.Contains("Reply complete") || desktopText.Text!="测试回复完成")throw new Exception("Desktop result display failed");
                OnDesktopUpdate(new DesktopUpdate {state="stopped",text="",title="已停止"});if(desktopText.Text!="测试回复完成")throw new Exception("Stopped result retention failed");
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ui-smoke.txt"),"PASS: startup, chat, clock, relief, tracking, interaction, zoom, particles, golden radiance, desktop working/result windows, stopped result retention",Encoding.UTF8);
            }catch(Exception error) {File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ui-smoke.txt"),"FAIL: "+error.ToString(),Encoding.UTF8);Environment.ExitCode=1;}
            finally {exiting=true;DisposeVoice();timer.Stop();tray.Dispose();Shutdown();}
        }),DispatcherPriority.ApplicationIdle);
        else {
            StartDesktopProgress();
            if(!File.Exists(Path.Combine(Config.Folder,"settings.json")))ShowChat();
        }
    }
    void AddMenu(ContextMenu menu,string text,Action action) {var m=new MenuItem {Header=text};m.Click+=(s,e)=>action();menu.Items.Add(m);}
    void ClampPet() { var a=SystemParameters.WorkArea;pet.Left=Math.Max(a.Left,Math.Min(pet.Left,a.Right-pet.Width));pet.Top=Math.Max(a.Top,Math.Min(pet.Top,a.Bottom-pet.Height)); }
    void ResetPosition() {var a=SystemParameters.WorkArea;pet.Left=a.Right-pet.Width-40;pet.Top=a.Bottom-pet.Height-28;pet.Show();SaveQuietly();}
    void SaveQuietly() {try {config.X=pet.Left;config.Y=pet.Top;config.Save();}catch {bubble.Text="Unable to save settings.";}}
    void StartDesktopProgress() {
        if(desktopMonitor!=null) {desktopMonitor.Dispose();desktopMonitor=null;}
        if(!config.FollowDesktop) {OnDesktopUpdate(new DesktopUpdate {state="stopped",title="Desktop sync paused",text=desktopUpdate==null?"":desktopUpdate.text});return;}
        try {desktopMonitor=new DesktopProgress(config.DesktopSessionFile,config.DesktopThreadTitle,update=> {if(!exiting)Dispatcher.BeginInvoke(new Action(()=>OnDesktopUpdate(update)));});}
        catch {OnDesktopUpdate(new DesktopUpdate {state="error",title="Desktop source unavailable",text="Right-click Omi and choose Select Desktop Conversation to connect a local conversation."});}
    }
    void ChooseDesktopSource() {
        var dialog=new Microsoft.Win32.OpenFileDialog {Title="Select a Desktop Conversation Log",Filter="Conversation logs (*.jsonl)|*.jsonl",InitialDirectory=Path.Combine(ClientSync.Home,"sessions")};
        if(dialog.ShowDialog()!=true)return;
        try {config.DesktopSessionFile=DesktopProgress.ValidatePath(dialog.FileName);config.DesktopThreadTitle="Selected desktop conversation";config.FollowDesktop=true;config.Save();StartDesktopProgress();}
        catch {MessageBox.Show("Choose a conversation log from the current client sessions folder.","Omi");}
    }
    bool RefreshSync(bool announce) {
        if(!config.SyncClient)return true;
        try {
            var next=ClientSync.Read(config);bool sameKey=false;try {sameKey=next.Key()==config.Key();}catch{}bool changed=next.Endpoint!=config.Endpoint || next.Model!=config.Model || next.WireApi!=config.WireApi || next.ReasoningEffort!=config.ReasoningEffort || !sameKey;
            if(changed) {next.Save();config=next;history.Clear();if(announce && messages!=null)AddMessage("Connection Notice","Model and API settings updated from the client. Conversation context was reset.",false);}
            syncError="";if(status!=null)status.Text=ModeText();return true;
        }catch {syncError="Client configuration sync failed. Check settings; no message was sent.";if(status!=null)status.Text=syncError;return false;}
    }
    bool IsActionControl(DependencyObject source) {
        while(source!=null) {if(source is Button)return true;source=(source is Visual || source is Visual3D)?VisualTreeHelper.GetParent(source):LogicalTreeHelper.GetParent(source);}return false;
    }
    void SetZoom(double value) {zoom=Math.Max(0.82,Math.Min(1.08,value));((DepthScene)((Viewport3D)pet.FindName("Stage")).Tag).Camera.Position=new Point3D(0,0,9/zoom);}
    void React(string action) {
        if(action=="meditate") {meditating=!meditating;action=meditating?"meditate":"wake";}else if(meditating) {meditating=false;action="wake";}

        string[] words=action=="pat"?new [] {"Thanks for the head pat! ♡","Thanks for keeping me company! ♡","Take good care of yourself today."}:action=="lotus"?new [] {"A little lotus for you! ✦","May your day be bright! ✦","Sending a little luck your way."}:action=="meditate"?new [] {"I am here. Let us enjoy a quiet moment."}:action=="wake"?new [] {"I am awake! You are here! ♡"}:new [] {"Hello! I am right here with you. ♡","What would you like to talk about?","Double-click me to chat!"};
        string text=words[rng.Next(words.Length)];
        if(!busy && !smoke && config.VoiceEnabled && !listening) {
            bubble.Text="Getting ready to speak...";
            string selectedAction=action;
            Speak(text,()=>PlayReaction(selectedAction,text));
            return;
        }
        PlayReaction(action,text);
    }
    void PlayReaction(string action,string text) {
        lastAction=action;reaction=1;reactionAge=0;
        if(!busy)bubble.Text=text;
        var overlay=(Canvas)pet.FindName("Particles");
        while(sparks.Count>42) {overlay.Children.Remove(sparks[0].View);sparks.RemoveAt(0);}
        for(int i=0;i<12;i++) {
            bool lotus=action=="lotus";var view=new TextBlock {Text=lotus?"✦":action=="meditate"?"·":"♡",FontSize=lotus?13+rng.Next(8):12+rng.Next(6),Foreground=new SolidColorBrush(lotus?Color.FromRgb(236,178,87):Color.FromRgb(234,136,172)),IsHitTestVisible=false};
            var spark=new Spark {View=view,X=pet.Width/2+(rng.NextDouble()-0.5)*(lotus?210:90),Y=(lotus?354:178)+(rng.NextDouble()-0.5)*35,VX=(rng.NextDouble()-0.5)*1.5,VY=-0.65-rng.NextDouble()*0.9,Age=0,Life=42+rng.Next(25)};
            Canvas.SetLeft(view,spark.X);Canvas.SetTop(view,spark.Y);sparks.Add(spark);overlay.Children.Add(view);
        }
    }
    void UpdateSparks() {
        var overlay=(Canvas)pet.FindName("Particles");for(int i=sparks.Count-1;i>=0;i--) {var p=sparks[i];p.Age++;if(p.Age>=p.Life) {overlay.Children.Remove(p.View);sparks.RemoveAt(i);continue;}p.X+=p.VX;p.Y+=p.VY;Canvas.SetLeft(p.View,p.X);Canvas.SetTop(p.View,p.Y);p.View.Opacity=Math.Sin(p.Age/p.Life*Math.PI)*0.9;}
    }
    void Animate() {
        tick++;double phase=tick*0.033;var scene=(DepthScene)((Viewport3D)pet.FindName("Stage")).Tag;
        if(tick%30==0 && desktopUpdate!=null && desktopUpdate.state=="working")UpdateDesktopView();
        if(tick%900==0 && !busy && !settingsOpen && config.SyncClient)RefreshSync(true);
        reactionAge++;reaction*=0.94;double bounce=Math.Sin(reactionAge*0.24)*reaction;
        double yaw=depthEnabled?(meditating?Math.Sin(phase*0.45)*0.4:manualYaw+lookX*6+Math.Sin(phase*0.45)*0.7):0,pitch=depthEnabled?(meditating?1.8:manualPitch-lookY*1.6+bounce*2):0;
        scene.Yaw.Angle+=(yaw-scene.Yaw.Angle)*0.09;scene.Pitch.Angle+=(pitch-scene.Pitch.Angle)*0.09;
        scene.Breath.ScaleY=depthEnabled?1+(Math.Sin(phase*(meditating?0.8:1.55))+1)*0.0015+bounce*0.006:1;
        scene.Breath.ScaleX=depthEnabled?1+(Math.Sin(phase*1.55)+1)*0.0006-bounce*0.003:1;
        scene.Move.OffsetX=scene.Yaw.Angle*0.0025;
        scene.Move.OffsetY=depthEnabled?Math.Sin(phase*(meditating?0.8:1.1))*0.012+bounce*0.03:0;
        if(depthEnabled && speaking && !meditating) {scene.Pitch.Angle+=Math.Sin(phase*7)*0.12;scene.Move.OffsetY+=Math.Sin(phase*7)*0.003;}
        ((Image)pet.FindName("GoldenLight")).Opacity=depthEnabled?0.86+Math.Sin(phase*0.8)*0.08+reaction*0.12:0.9;
        var ground=(System.Windows.Shapes.Ellipse)pet.FindName("GroundShadow");ground.Opacity=0.8+Math.Sin(phase*1.1)*0.12;
        var cast=(Image)pet.FindName("CastShadow");Canvas.SetLeft(cast,30-scene.Yaw.Angle*0.4);cast.Opacity=depthEnabled?0.1+Math.Abs(scene.Yaw.Angle)*0.002:0.1;
        UpdateSparks();
        if(tick%780==0 && !busy && !meditating && (desktopUpdate==null || desktopUpdate.state!="working")) {string[] words={"Come and chat with me! ♡","Try a little head pat!","Take good care of yourself today.","May your day be bright! ✦"};bubble.Text=words[rng.Next(words.Length)];}
    }
    static Style ButtonStyle() {return (Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Setter Property='Padding' Value='13,7'/><Setter Property='Margin' Value='4'/><Setter Property='Background' Value='#F5E9F0'/><Setter Property='Foreground' Value='#6C5065'/><Setter Property='BorderThickness' Value='0'/><Setter Property='Cursor' Value='Hand'/></Style>");}
    static Button Btn(string label,Action action) { var b=new Button {Content=label,Style=ButtonStyle()};b.Click+=(s,e)=>action();return b; }
    void OnDesktopUpdate(DesktopUpdate update) {
        var previous=desktopUpdate;
        if(update.state=="working" && (previous==null || previous.state!="working" || previous.turnId!=update.turnId))StopSpeaking();
        if(update.state=="stopped" || update.state=="error")StopSpeaking();
        desktopSeen=DateTime.Now;
        if(update.state=="stopped" && desktopUpdate!=null && String.IsNullOrEmpty(update.text))update.text=desktopUpdate.text;
        desktopUpdate=update;
        if(!busy && speechStarted==null && !speaking)bubble.Text=update.state=="working"?"Desktop task in progress...":update.state=="completed"?"Task complete. Right-click for results.":update.state=="ready"?"Desktop connected. Waiting for a task.":update.state=="stopped"?"Desktop sync stopped":"Desktop sync needs attention.";
        UpdateDesktopView();
        if(update.state=="completed" && update.notify && !String.IsNullOrWhiteSpace(update.result) && !busy)Speak(update.result);
        if(update.state=="completed" && update.notify && tray!=null) {tray.BalloonTipTitle="Desktop Task Completed";tray.BalloonTipText="Right-click Omi and choose Desktop Task Progress and Results.";tray.ShowBalloonTip(7000);}
    }
    void UpdateDesktopView() {
        if(desktopText==null)return;
        if(desktopUpdate==null) {desktopStatus.Text="No desktop connection. Check the conversation source.";return;}
        string elapsed="";if(desktopUpdate.state=="working" && desktopUpdate.startedAt!=default(DateTime)) {var duration=DateTime.Now-desktopUpdate.startedAt;if(duration.TotalSeconds>=0)elapsed=" - Elapsed: "+(int)duration.TotalMinutes+"m "+duration.Seconds+"s";}
        desktopStatus.Text=(desktopUpdate.state=="working"?"Working (percentage unavailable)":desktopUpdate.state=="completed"?"Reply complete":desktopUpdate.state=="ready"?"Waiting for a desktop task":desktopUpdate.state=="stopped"?"Sync stopped - previous result retained":"Sync error")+elapsed+" · "+desktopSeen.ToString("HH:mm:ss")+"\n"+desktopUpdate.title;
        if(desktopText.Text!=desktopUpdate.text)desktopText.Text=desktopUpdate.text??"";
    }
    void ShowDesktopProgress() {
        if(desktopWindow!=null) {desktopWindow.Show();desktopWindow.Activate();UpdateDesktopView();return;}
        desktopWindow=new Window {Title="Omi - Desktop Task Progress and Results",Icon=OmiWindowIcon(),Width=590,Height=650,MinWidth=440,MinHeight=400,Topmost=config.Topmost,Background=new SolidColorBrush(Color.FromRgb(251,247,252)),FontFamily=new FontFamily("Segoe UI"),FontSize=14,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        var grid=new Grid {Margin=new Thickness(20)};grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});grid.RowDefinitions.Add(new RowDefinition());grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});desktopWindow.Content=grid;
        grid.Children.Add(new TextBlock {Text="Desktop Task Sync",FontSize=22,Margin=new Thickness(0,0,0,12)});
        desktopStatus=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.SlateGray,FontSize=12,Margin=new Thickness(0,0,0,12)};Grid.SetRow(desktopStatus,1);grid.Children.Add(desktopStatus);
        desktopText=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(12),BorderBrush=Brushes.Lavender};Grid.SetRow(desktopText,2);grid.Children.Add(desktopText);
        var buttons=new StackPanel {Orientation=Orientation.Horizontal};buttons.Children.Add(Btn("Copy Result",()=> {if(!String.IsNullOrEmpty(desktopText.Text))try {Clipboard.SetText(desktopText.Text);}catch{}}));buttons.Children.Add(Btn("Clear Display",()=> {desktopUpdate=null;desktopText.Clear();UpdateDesktopView();}));Grid.SetRow(buttons,3);grid.Children.Add(buttons);
        desktopWindow.Closing+=(s,e)=> {if(!exiting) {e.Cancel=true;desktopWindow.Hide();}};UpdateDesktopView();desktopWindow.Show();
    }
    void ShowChat() {
        if(chat!=null) {chat.Show();chat.WindowState=WindowState.Normal;chat.Activate();input.Focus();return;}
        chat=new Window {Title="Omi",Icon=OmiWindowIcon(),Width=480,Height=540,MinWidth=420,MinHeight=350,Background=new SolidColorBrush(Color.FromRgb(251,249,252)),Topmost=config.Topmost,WindowStartupLocation=WindowStartupLocation.CenterScreen,FontFamily=new FontFamily("Segoe UI"),FontSize=14};
        var layout=new Grid {Margin=new Thickness(16,8,16,16)};layout.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});layout.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});layout.RowDefinitions.Add(new RowDefinition());layout.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});chat.Content=layout;
        var header=new DockPanel();var options=Btn("···",()=>{});options.FontSize=20;options.Padding=new Thickness(10,0,10,2);options.Background=Brushes.Transparent;options.ToolTip="More";var menu=new ContextMenu();
        clear=new MenuItem {Header="New Conversation"};clear.Click+=(s,e)=> {StopListening();StopSpeaking();history.Clear();messages.Children.Clear();AddMessage("Omi","What would you like to talk about?",false);};menu.Items.Add(clear);
        AddMenu(menu,"Change Appearance",AppearanceSettings);AddMenu(menu,"Voice Settings",VoiceSettings);AddMenu(menu,"Stop Speaking",StopSpeaking);
        AddMenu(menu,"Connection Settings",Settings);AddMenu(menu,"Desktop Progress",ShowDesktopProgress);options.ContextMenu=menu;options.Click+=(s,e)=> {menu.PlacementTarget=options;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;};
        DockPanel.SetDock(options,Dock.Right);header.Children.Add(options);header.Children.Add(new TextBlock {Text="Omi",FontSize=16,FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Color.FromRgb(98,74,93)),VerticalAlignment=VerticalAlignment.Center});layout.Children.Add(header);
        status=new TextBlock {Text=ModeText(),Margin=new Thickness(0,0,0,8),FontSize=11,Foreground=Brushes.SlateGray,TextTrimming=TextTrimming.CharacterEllipsis};Grid.SetRow(status,1);layout.Children.Add(status);
        messages=new StackPanel();var scroll=new ScrollViewer {Content=messages,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};messages.SizeChanged+=(s,e)=>scroll.ScrollToEnd();Grid.SetRow(scroll,2);layout.Children.Add(scroll);
        var composer=new Grid {Margin=new Thickness(0,12,0,0)};composer.ColumnDefinitions.Add(new ColumnDefinition());composer.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});Grid.SetRow(composer,3);layout.Children.Add(composer);
        input=new TextBox {AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=62,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(10),BorderThickness=new Thickness(0),Background=Brushes.White};
        composer.Children.Add(new Border {Child=input,CornerRadius=new CornerRadius(12),Background=Brushes.White,Padding=new Thickness(2)});input.ToolTip="Enter to send; Shift+Enter for a new line";
        input.PreviewKeyDown+=(s,e)=> {if(e.Key==Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift)==0) {e.Handled=true;Send();}};
        var composeButtons=new StackPanel {Margin=new Thickness(4,0,0,0)};Grid.SetColumn(composeButtons,1);composer.Children.Add(composeButtons);
        voiceInput=Btn("Voice",ToggleListening);voiceInput.ToolTip="Dictate, review the text, then click Send";composeButtons.Children.Add(voiceInput);
        send=Btn("Send",Send);composeButtons.Children.Add(send);
        chat.Closing+=(s,e)=> {StopListening();StopSpeaking();if(!exiting) {e.Cancel=true;chat.Hide();}};
        AddMessage("Omi","I am here. What would you like to talk about?",false);
        chat.Show();input.Focus();
    }
    string ModeText() {if(syncError!="")return syncError;return String.IsNullOrWhiteSpace(config.Model) || String.IsNullOrWhiteSpace(config.ProtectedKey) && !IsLocal(config.Endpoint)?"Local Mode":"Online";}
    static bool IsLocal(string endpoint) {Uri u;return Uri.TryCreate(endpoint,UriKind.Absolute,out u) && u.IsLoopback;}
    TextBox AddMessage(string who,string text,bool mine) {
        var body=new StackPanel();
        var content=new TextBox {Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=new SolidColorBrush(Color.FromRgb(38,54,78)),Padding=new Thickness(0)};body.Children.Add(content);
        messages.Children.Add(new Border {Child=body,Background=mine?new SolidColorBrush(Color.FromRgb(223,244,237)):Brushes.White,CornerRadius=new CornerRadius(14),Padding=new Thickness(13),Margin=mine?new Thickness(38,5,0,5):new Thickness(0,5,24,5)});return content;
    }
    string LocalReply(string text) {
        string value=text.ToLowerInvariant();
        if(value.Contains("time") || text.Contains("几点") || text.Contains("时间"))return "The time is "+DateTime.Now.ToString("HH:mm")+".";
        if(value.Contains("date") || value.Contains("day") || text.Contains("日期"))return "Today is "+DateTime.Now.ToString("dddd, MMMM d, yyyy",System.Globalization.CultureInfo.GetCultureInfo("en-US"))+".";
        if(value.Contains("hello") || value.Contains("hi") || text.Contains("你好"))return "Hello! It is lovely to keep you company. Take a break and stretch!";
        if(value.Contains("tired") || value.Contains("upset"))return "Relax your shoulders and have some water. Let us take things one small step at a time.";
        return "I am in local mode, with greetings and time/date replies. Open More > Connection Settings to connect an AI service for a full conversation.";
    }
    async void Send() {
        if(busy || String.IsNullOrWhiteSpace(input.Text))return;string text=input.Text.Trim();if(text.Length>12000) {status.Text="Keep each message under 12,000 characters.";return;}
        if(config.SyncClient && !RefreshSync(true))return;
        StopListening();StopSpeaking();
        input.Clear();AddMessage("You",text,true);
        if(String.IsNullOrWhiteSpace(config.Model) || String.IsNullOrWhiteSpace(config.ProtectedKey) && !IsLocal(config.Endpoint)) {string local=LocalReply(text);AddMessage("Omi - Local Mode",local,false);Speak(local);return;}
        busy=true;send.IsEnabled=false;clear.IsEnabled=false;bubble.Text="Let me think...";status.Text="Preparing a reply...";request=new CancellationTokenSource();
        history.Add(new Message("user",text));while(history.Count>21)history.RemoveRange(0,2);
        TextBox liveReply=null;DateTime lastPaint=DateTime.MinValue;
        try {string answer=await Api.Reply(config,new List<Message>(history),request.Token,partial=> {if(exiting)return;if(liveReply!=null && (DateTime.UtcNow-lastPaint).TotalMilliseconds<50)return;if(liveReply==null)liveReply=AddMessage("Omi",partial,false);else liveReply.Text=partial;lastPaint=DateTime.UtcNow;status.Text="Receiving reply - "+partial.Length+" characters";bubble.Text="Replying to you...";});history.Add(new Message("assistant",answer));if(liveReply==null)AddMessage("Omi",answer,false);else liveReply.Text=answer;bubble.Text="Your reply is ready! ✦";Speak(answer);}
        catch(OperationCanceledException) {if(!exiting) {if(liveReply!=null)liveReply.Text+="\n\n[Reply incomplete]";AddMessage("Connection Notice","Request cancelled or timed out. Please try again.",false);}history.RemoveAt(history.Count-1);}
        catch(Exception e) {history.RemoveAt(history.Count-1);if(!exiting) {if(liveReply!=null)liveReply.Text+="\n\n[Reply incomplete]";string msg=e is HttpRequestException?"Unable to connect. Check your network and endpoint.":e is CryptographicException?"Unable to decrypt the API key. Please save your settings again.":e is KeyNotFoundException || e is IndexOutOfRangeException || e is NullReferenceException || e is InvalidCastException?"Incompatible response format. Check the API protocol and model support.":e.Message;AddMessage("Connection Notice",msg,false);bubble.Text="Connection needs attention.";}}
        finally {busy=false;if(request!=null){request.Dispose();request=null;}send.IsEnabled=true;clear.IsEnabled=true;status.Text=voiceError!=""?voiceError:ModeText();if(!exiting)input.Focus();}
    }
    void Settings() {
        if(busy) {MessageBox.Show("Wait for the current reply before changing connection settings.","Omi");return;}
        var w=new Window {Title="Omi - AI Connection Settings",Icon=OmiWindowIcon(),Width=540,Height=670,ResizeMode=ResizeMode.CanResize,MinWidth=480,MinHeight=450,WindowStartupLocation=WindowStartupLocation.CenterScreen,Topmost=true,Background=new SolidColorBrush(Color.FromRgb(245,248,253)),FontFamily=new FontFamily("Segoe UI"),FontSize=14};
        var panel=new StackPanel {Margin=new Thickness(24)};w.Content=new ScrollViewer {Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        panel.Children.Add(new TextBlock {Text="Connect Your AI",FontSize=23,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)});
        panel.Children.Add(new TextBlock {Text="Supports Responses and Chat Completions. Chat text is sent to the configured service. Client sync uses Codex configuration; ChatGPT login credentials are not an API key.",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.SlateGray,FontSize=12,Margin=new Thickness(0,0,0,12)});
        var follow=new CheckBox {Content="Follow model and API settings from Codex",IsChecked=config.SyncClient,Margin=new Thickness(0,0,0,8)};panel.Children.Add(follow);
        panel.Children.Add(new TextBlock {Text="API base URL (include /v1 if required)"});var url=new TextBox {Text=config.Endpoint,Padding=new Thickness(7),Margin=new Thickness(0,5,0,12)};panel.Children.Add(url);
        panel.Children.Add(new TextBlock {Text="Model name"});var model=new TextBox {Text=config.Model,Padding=new Thickness(7),Margin=new Thickness(0,5,0,12)};panel.Children.Add(model);
        panel.Children.Add(new TextBlock {Text="API protocol"});var wire=new ComboBox {Margin=new Thickness(0,5,0,12),Padding=new Thickness(7)};wire.Items.Add("Chat Completions");wire.Items.Add("Responses");wire.SelectedIndex=config.WireApi=="responses"?1:0;panel.Children.Add(wire);
        panel.Children.Add(new TextBlock {Text="API key (optional for localhost)"});var key=new PasswordBox {Padding=new Thickness(7),Margin=new Thickness(0,5,0,10)};try{key.Password=config.Key();}catch{}panel.Children.Add(key);
        panel.Children.Add(new TextBlock {Text="Keys are encrypted for the current Windows user. Clear the key to use local mode.",FontSize=11,Foreground=Brushes.SlateGray,TextWrapping=TextWrapping.Wrap});
        var error=new TextBlock {Foreground=Brushes.Firebrick,TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,8,0,0)};panel.Children.Add(error);
        Action lockFields=()=> {bool enabled=follow.IsChecked!=true;url.IsEnabled=enabled;model.IsEnabled=enabled;wire.IsEnabled=enabled;key.IsEnabled=enabled;};follow.Checked+=(s,e)=>lockFields();follow.Unchecked+=(s,e)=>lockFields();lockFields();
        panel.Children.Add(Btn("Read Client Configuration",()=> {try {var next=ClientSync.Read(config);url.Text=next.Endpoint;model.Text=next.Model;wire.SelectedIndex=next.WireApi=="responses"?1:0;key.Password=next.Key();follow.IsChecked=true;error.Foreground=Brushes.SeaGreen;error.Text="Configuration loaded. Save to apply. Updates are checked every 30 seconds and before sending.";}catch(Exception ex) {error.Foreground=Brushes.Firebrick;error.Text=ex.Message;} }));
        panel.Children.Add(Btn("Save Settings",()=> {try {Config next;if(follow.IsChecked==true)next=ClientSync.Read(config);else {Api.Url(url.Text);if(String.IsNullOrWhiteSpace(model.Text))throw new Exception("Enter a model name.");next=new Config {Endpoint=url.Text.Trim(),Model=model.Text.Trim(),WireApi=wire.SelectedIndex==1?"responses":"chat",SyncClient=false,Topmost=config.Topmost};next.SetKey(key.Password);}next.LocalReferenceVoice=config.LocalReferenceVoice;next.ChildVoice=config.ChildVoice;next.VoiceEnabled=config.VoiceEnabled;next.VoiceName=config.VoiceName;next.VoiceRate=config.VoiceRate;next.VoiceVolume=config.VoiceVolume;next.FollowDesktop=config.FollowDesktop;next.DesktopSessionFile=config.DesktopSessionFile;next.DesktopThreadTitle=config.DesktopThreadTitle;next.X=pet.Left;next.Y=pet.Top;next.Save();config=next;syncError="";history.Clear();if(status!=null) {status.Text=ModeText();AddMessage("Connection Notice","Connection updated. AI conversation context was reset.",false);}bubble.Text="Settings saved! ✦";w.Close();}catch(Exception ex){error.Foreground=Brushes.Firebrick;error.Text=ex.Message;} }));
        settingsOpen=true;try {w.ShowDialog();}finally {settingsOpen=false;}
    }
    void ExitPet() {if(exiting)return;exiting=true;DisposeVoice();if(request!=null)request.Cancel();if(desktopMonitor!=null)desktopMonitor.Dispose();SaveQuietly();timer.Stop();tray.Visible=false;tray.Dispose();Shutdown();}
}
}









