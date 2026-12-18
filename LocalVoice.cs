using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace DesktopPet {
sealed class LocalVoiceEngine : IDisposable {
    Process worker; bool disposed; volatile bool generating;
    readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
    public static string CachedAudio(string text) {
        text=text.Trim();
        using(var sha=System.Security.Cryptography.SHA256.Create()) {
            string key=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();
            string file=Path.Combine(Root(),"interaction-cache",key+".wav");return File.Exists(file)?file:null;
        }
    }
    public static string Root() {
        var dir=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        for(int i=0;i<5 && dir!=null;i++,dir=dir.Parent) {string candidate=Path.Combine(dir.FullName,"local-voice");if(File.Exists(Path.Combine(candidate,"worker.py")))return candidate;}
        throw new IOException("Local voice model folder not found. Keep the local-voice folder with Omi.");
    }
    async Task<Dictionary<string,object>> ReadResult() {
        string line;while(true) {
            var read=worker.StandardOutput.ReadLineAsync();
            if(await Task.WhenAny(read,Task.Delay(TimeSpan.FromMinutes(10)))!=read) {try {worker.Kill();}catch {}throw new IOException("Local speech timed out. Shorten the text and try again.");}
            line=await read;if(line==null)break;
            if(line.StartsWith("@@OMI@@")) {
            var value=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(line.Substring(7));
            object error;if(value.TryGetValue("error",out error))throw new IOException("Local speech generation failed: "+error);
            return value;
            }
        }
        throw new IOException("Local voice process exited. Check model files and runtime.");
    }
    public async Task<string> Generate(string text,Func<bool> current) {
        await gate.WaitAsync();
        try {
            if(disposed || !current())return null;
            generating=true;
            if(worker==null || worker.HasExited) {
                if(worker!=null)worker.Dispose();
                string root=Root(),python=Path.Combine(root,"runtime","python.exe");
                if(!File.Exists(python))python=Path.Combine(root,".venv","Scripts","python.exe");
                if(!File.Exists(python))throw new IOException("The local voice runtime is not installed.");
                worker=new Process {StartInfo=new ProcessStartInfo(python,"-u \""+Path.Combine(root,"worker.py")+"\"") {WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true}};
                worker.ErrorDataReceived+=(s,e)=>{};
                worker.Start();worker.BeginErrorReadLine();
                try {await ReadResult();}catch {if(!worker.HasExited)worker.Kill();throw;}
            }
            if(disposed || !current())return null;
            await worker.StandardInput.WriteLineAsync(new JavaScriptSerializer().Serialize(new {text=text}));await worker.StandardInput.FlushAsync();
            var result=await ReadResult();string file=(string)result["path"];
            string allowed=Path.GetFullPath(Path.Combine(Root(),"generated"))+Path.DirectorySeparatorChar;
            if(!Path.GetFullPath(file).StartsWith(allowed,StringComparison.OrdinalIgnoreCase) || !File.Exists(file))throw new IOException("Local audio file is unavailable.");
            if(!current()) {try {File.Delete(file);}catch {}return null;}return file;
        }finally {generating=false;gate.Release();}
    }
    static void KillWorker(Process process) {
        try {if(process!=null && !process.HasExited)using(var killer=Process.Start(new ProcessStartInfo("taskkill.exe","/PID "+process.Id+" /T /F") {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true})) {killer.WaitForExit(3000);}}catch {}
    }
    public void CancelCurrent() {if(generating)KillWorker(worker);}
    public void Dispose() {disposed=true;if(worker!=null) {KillWorker(worker);worker.Dispose();}}
}
public partial class PetApp {
    async void TestInteractionAudio() {
        string report=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"interaction-audio-test.txt");
        try {
            smoke=false;config=new Config {LocalReferenceVoice=true,VoiceEnabled=true};
            reaction=0;React("pat");
            if(reaction!=0)throw new Exception("Animation started before audio opened");
            var clock=Stopwatch.StartNew();
            while(!speaking && clock.Elapsed.TotalSeconds<8)await Task.Delay(20);
            if(!speaking || lastAction!="pat" || reaction<=0 || localPlayer==null)throw new Exception("Audio start did not trigger matching interaction");
            double delay=clock.Elapsed.TotalMilliseconds;
            await Task.Delay(180);
            if(localPlayer==null || localPlayer.Position.TotalMilliseconds<=0)throw new Exception("Audio playback clock did not advance");
            StopSpeaking();reaction=0;React("lotus");StopSpeaking();
            await Task.Delay(200);
            if(reaction!=0 || speaking)throw new Exception("Cancelled interaction still animated or spoke");
            File.WriteAllText(report,"PASS: cached reference voice, animation deferred to MediaOpened, playback clock advanced, cancelled callbacks suppressed; cached start ms="+delay.ToString("F0"));
        }catch(Exception e) {File.WriteAllText(report,"FAIL: "+e.Message);Environment.ExitCode=1;}
        finally {exiting=true;DisposeVoice();timer.Stop();tray.Dispose();Shutdown();}
    }
    static void LocalCancelTest() {
        string report=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice-cancel-test.txt");
        try {using(var engine=new LocalVoiceEngine()) {
            var old=engine.Generate("这是一条应被取消的旧回复。",()=>true);
            Thread.Sleep(4000);engine.CancelCurrent();
            try {old.GetAwaiter().GetResult();throw new Exception("Cancelled synthesis completed unexpectedly");}catch(IOException) {}
            string file=engine.Generate("这是最新回复。",()=>true).GetAwaiter().GetResult();
            if(file==null || new FileInfo(file).Length<=44)throw new IOException("New reply audio missing");File.Delete(file);
            File.WriteAllText(report,"PASS: cancelled old worker process tree; new reply synthesized successfully without stale output");
        }}catch(Exception e) {File.WriteAllText(report,"FAIL: "+e.Message);Environment.ExitCode=1;}
    }
    static void LocalVoiceTest() {
        string report=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"reference-voice-test.txt");
        try {
            var clock=Stopwatch.StartNew();
            using(var engine=new LocalVoiceEngine()) {
                string file=engine.Generate("你好，我是欧米。今天也要开开心心的。",()=>true).GetAwaiter().GetResult();
                if(file==null || new FileInfo(file).Length<=44)throw new IOException("No valid audio was generated.");
                string preview=Path.Combine(LocalVoiceEngine.Root(),"reference-voice-preview.wav");File.Copy(file,preview,true);File.Delete(file);
                File.WriteAllText(report,"PASS: C# to offline Python worker, reference MP3 embedding, new Chinese speech, local WAV output; elapsed seconds="+clock.Elapsed.TotalSeconds.ToString("F1"));
            }
        }catch(Exception e) {File.WriteAllText(report,"FAIL: "+e.Message);Environment.ExitCode=1;}
    }
    LocalVoiceEngine localVoice;
    MediaPlayer localPlayer;
    string localPlayingFile;
    TaskCompletionSource<bool> localPlayback;
    int voiceGeneration;
    void StopLocalVoice() {
        voiceGeneration++;
        if(localVoice!=null)localVoice.CancelCurrent();
        if(localPlayback!=null) {localPlayback.TrySetResult(false);localPlayback=null;}
        if(localPlayer!=null) {localPlayer.Close();localPlayer=null;}
        if(localPlayingFile!=null) {try {File.Delete(localPlayingFile);}catch {}localPlayingFile=null;}
    }
    async void SpeakLocalVoice(string text) {
        int generation=voiceGeneration;
        try {
            if(localVoice==null)localVoice=new LocalVoiceEngine();
            if(status!=null)status.Text="Generating reference-voice audio locally...";
            if(text.Length>300)text=text.Substring(0,299)+"。";
            foreach(string segment in VoiceSegments(text)) {
            if(exiting || generation!=voiceGeneration)return;
            if(status!=null)status.Text="Generating reference-voice audio locally...";
            string cached=CachedAudioForPlayback(segment);
            string file=cached??await localVoice.Generate(segment,()=>!exiting && generation==voiceGeneration);
            if(file==null || exiting || generation!=voiceGeneration)return;
            localPlayingFile=file;var player=new MediaPlayer();localPlayer=player;player.Volume=Math.Max(0,Math.Min(100,config.VoiceVolume))/100.0;
            var playback=new TaskCompletionSource<bool>();localPlayback=playback;
            player.MediaOpened+=(s,e)=> {if(localPlayer==player && generation==voiceGeneration) {speaking=true;var started=speechStarted;speechStarted=null;if(started!=null)started();if(status!=null)status.Text="Speaking - Local Reference Voice";}};
            player.MediaEnded+=(s,e)=> {if(localPlayer==player)playback.TrySetResult(true);};
            player.MediaFailed+=(s,e)=> {if(localPlayer==player)playback.TrySetException(new IOException("Audio playback failed. Check your output device."));};
            player.Open(new Uri(file));player.Play();
            bool completed=await playback.Task;
            if(!completed || generation!=voiceGeneration)return;
            player.Close();localPlayer=null;localPlayback=null;speaking=false;
            try {File.Delete(file);}catch {}localPlayingFile=null;
            }
            if(status!=null)status.Text=ModeText();
        }catch(Exception e) {if(!exiting && generation==voiceGeneration) {speaking=false;VoiceNotice(e.Message);}}
    }
    static string CachedAudioForPlayback(string text) {
        string cached=LocalVoiceEngine.CachedAudio(text);if(cached==null)return null;
        string folder=Path.Combine(LocalVoiceEngine.Root(),"generated");Directory.CreateDirectory(folder);
        string copy=Path.Combine(folder,Guid.NewGuid().ToString("N")+".wav");File.Copy(cached,copy);return copy;
    }
    internal static List<string> VoiceSegments(string text) {
        text=text.Trim();
        var parts=new List<string>();
        while(text.Length>0) {
            int length=Math.Min(60,text.Length);
            int end=text.IndexOfAny(new [] {'.','!','?','。','！','？','\n'},Math.Min(12,text.Length-1));
            if(end>=0 && end<length)length=end+1;
            if(length<text.Length && !Char.IsWhiteSpace(text[length]) && Char.IsLetter(text[length-1])) {int space=text.LastIndexOf(' ',length-1,length);if(space>12)length=space+1;} parts.Add(text.Substring(0,length));text=text.Substring(length);
        }
        return parts;
    }
}
}
