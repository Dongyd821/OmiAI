using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Speech.Synthesis;
using System.Speech.Recognition;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DesktopPet {
public partial class PetApp {
    SpeechSynthesizer speaker;
    SpeechRecognitionEngine listener;
    Button voiceInput;
    bool listening, speaking;
    string voiceError="";
    class VoicePackage {
        public string Name,Label;
        public override string ToString() {return Label;}
    }
    static List<VoicePackage> VoicePackages() {
        var result=new List<VoicePackage> {new VoicePackage {Name="",Label="Automatic - Prefer English Female"}};
        using(var probe=new SpeechSynthesizer())foreach(var installed in probe.GetInstalledVoices().Where(v=>v.Enabled)) {
            var v=installed.VoiceInfo;
            string gender=v.Gender==VoiceGender.Female?"Female":v.Gender==VoiceGender.Male?"Male":"Voice";
            result.Add(new VoicePackage {Name=v.Name,Label=v.Name+" · "+v.Culture.EnglishName+" · "+gender});
        }
        return result;
    }
    void VoiceNotice(string text) {voiceError=text;if(status!=null)status.Text=text;if(bubble!=null)bubble.Text=text;}
    static void ConfigureVoice(SpeechSynthesizer synth,Config cfg) {
        var voices=synth.GetInstalledVoices().Where(v=>v.Enabled).Select(v=>v.VoiceInfo).ToList();
        var selected=voices.FirstOrDefault(v=>v.Name==cfg.VoiceName) ?? voices.FirstOrDefault(v=>v.Culture.Name.StartsWith("en") && v.Gender==VoiceGender.Female) ?? voices.FirstOrDefault(v=>v.Culture.Name.StartsWith("en")) ?? voices.FirstOrDefault();
        if(selected==null)throw new InvalidOperationException("No Windows voice is available. Install a voice in Windows Settings.");
        synth.SelectVoice(selected.Name);synth.Rate=Math.Max(-5,Math.Min(5,cfg.VoiceRate));synth.Volume=Math.Max(0,Math.Min(100,cfg.VoiceVolume));
    }
    static string ChildVoiceSsml(SpeechSynthesizer synth,string text) {
        return "<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xml:lang=\""+synth.Voice.Culture.Name+"\"><voice name=\""+System.Security.SecurityElement.Escape(synth.Voice.Name)+"\"><prosody pitch=\"+25%\" rate=\"+12%\">"+System.Security.SecurityElement.Escape(text)+"</prosody></voice></speak>";
    }
    Action speechStarted;
    void Speak(string text,Action onStarted=null) {
        if(smoke || exiting || listening || !config.VoiceEnabled || String.IsNullOrWhiteSpace(text))return;
        try {
            voiceError="";
            StopSpeaking();
            speechStarted=onStarted;
            text=System.Text.RegularExpressions.Regex.Replace(text,@"https?://\S+", "link");
            text=text.Replace("♡","").Replace("✦","").Replace("*","").Replace("#","").Replace("`","");
            if(text.Length>2000)text=text.Substring(0,2000)+". This is a long reply. Read the rest in the chat window.";
            if(config.LocalReferenceVoice) {SpeakLocalVoice(text);return;}
            if(speaker==null) {
                speaker=new SpeechSynthesizer();speaker.SetOutputToDefaultAudioDevice();
                speaker.SpeakStarted+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=> {if(speaker!=null && !config.LocalReferenceVoice) {speaking=true;var started=speechStarted;speechStarted=null;if(started!=null)started();}}));
                speaker.SpeakCompleted+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=> {if(!exiting && speaker!=null && !config.LocalReferenceVoice)speaking=speaker.State==SynthesizerState.Speaking;}));
            }
            ConfigureVoice(speaker,config);
            if(config.ChildVoice)speaker.SpeakSsmlAsync(ChildVoiceSsml(speaker,text));else speaker.SpeakAsync(text);
        }catch {speaking=false;VoiceNotice("Speech is unavailable. Check Windows voices and the audio output device.");}
    }
    void StopSpeaking() {speechStarted=null;speaking=false;StopLocalVoice();if(speaker!=null)try {speaker.SpeakAsyncCancelAll();}catch {}}
    void StopListening() {
        var old=listener;listener=null;listening=false;if(voiceInput!=null)voiceInput.Content="Voice";
        if(old!=null) {try {old.RecognizeAsyncCancel();}catch {}try {old.Dispose();}catch {}}
    }
    void ToggleListening() {
        if(listening) {StopListening();VoiceNotice("Dictation stopped. Edit the text before sending.");return;}
        if(busy) {VoiceNotice("Wait for Omi to finish replying before dictating.");return;}
        StopSpeaking();
        try {
            var engine=SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r=>r.Culture.Name.StartsWith("en"));
            if(engine==null) {VoiceNotice("English speech recognition is not installed. Focus the input and press Win+H to dictate.");input.Focus();return;}
            var current=new SpeechRecognitionEngine(engine);listener=current;
            current.LoadGrammar(new DictationGrammar());current.SetInputToDefaultAudioDevice();
            current.InitialSilenceTimeout=TimeSpan.FromSeconds(10);current.BabbleTimeout=TimeSpan.FromSeconds(15);
            current.SpeechRecognized+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=> {
                if(exiting || listener!=current || !listening)return;
                if(e.Result==null || e.Result.Confidence<0.3) {VoiceNotice("Could not hear you clearly. Please try again.");return;}
                input.Text+=(input.Text.Length==0?"":" ")+e.Result.Text;input.CaretIndex=input.Text.Length;
                VoiceNotice("Text recognized. Review it before sending.");
            }));
            current.RecognizeCompleted+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=> {
                if(exiting || listener!=current)return;
                bool failed=e.Error!=null;StopListening();VoiceNotice(failed?"Dictation failed. Check microphone permissions and device.":"Dictation ended. Review the text before sending.");
            }));
            listening=true;voiceInput.Content="Stop";VoiceNotice("Listening... Speak now (click again to stop)");current.RecognizeAsync(RecognizeMode.Single);
        }catch {StopListening();VoiceNotice("Cannot use the microphone. Check the device and Windows permissions.");}
    }
    void DisposeVoice() {StopListening();StopSpeaking();if(localVoice!=null) {localVoice.Dispose();localVoice=null;}if(speaker!=null) {speaker.Dispose();speaker=null;}}
    void VoiceSettings() {
        StopListening();
        var w=new Window {Title="Omi - Voice Settings",Width=620,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen,Topmost=true};
        var panel=new StackPanel {Margin=new Thickness(22)};w.Content=panel;
        var enabled=new CheckBox {Content="Read AI replies and interaction lines aloud",IsChecked=config.VoiceEnabled,Margin=new Thickness(0,0,0,12)};panel.Children.Add(enabled);
        var child=new CheckBox {Content="Playful voice effect (pitch +25%, speed +12%)",IsChecked=config.ChildVoice,Margin=new Thickness(0,0,0,12)};panel.Children.Add(child);
        var reference=new CheckBox {Content="Local Reference Voice (Qwen3-TTS)",IsChecked=config.LocalReferenceVoice,Margin=new Thickness(0,0,0,8)};panel.Children.Add(reference);
        panel.Children.Add(new TextBlock {Text="Audio and synthesis stay on this computer. CPU loading and generation can be slow. Reads up to 300 characters per reply. Volume is adjustable; the model controls voice and pace.",TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,0,0,8)});
        var voices=new ComboBox {Margin=new Thickness(0,6,0,8)};
        panel.Children.Add(new TextBlock {Text="Installed Voices"});panel.Children.Add(voices);
        var packageStatus=new TextBlock {TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,0,0,8)};panel.Children.Add(packageStatus);
        Action<string> reload=selected=> {
            try {
                var packages=VoicePackages();voices.Items.Clear();foreach(var item in packages)voices.Items.Add(item);
                var chosen=packages.FirstOrDefault(v=>v.Name==selected);
                if(chosen==null) {chosen=new VoicePackage {Name=selected,Label=selected+" - Unavailable"};voices.Items.Add(chosen);}
                voices.SelectedItem=chosen;
                packageStatus.Text="Found "+(packages.Count-1)+" available voice(s). "+(packages.Count==1?"Install a Windows voice supported by desktop apps.":"Select a voice, save and preview.")+(packages.Any(v=>v.Name==selected)?"":"Selected voice unavailable; automatic voice will be used.");
            }catch {packageStatus.Text="Cannot list voices. Check Windows speech components.";}
        };reload(config.VoiceName);
        var packageButtons=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,8)};panel.Children.Add(packageButtons);
        packageButtons.Children.Add(Btn("Install More Voices",()=> {
            try {System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:speech") {UseShellExecute=true});}
            catch {packageStatus.Text="Open Windows Settings > Time & language > Speech > Manage voices to add a voice.";}
        }));
        packageButtons.Children.Add(Btn("Refresh List",()=> {
            string selected=voices.SelectedItem is VoicePackage?((VoicePackage)voices.SelectedItem).Name:config.VoiceName;
            StopSpeaking();if(speaker!=null) {speaker.Dispose();speaker=null;}reload(selected);
        }));
        panel.Children.Add(new TextBlock {Text="Speaking Rate (Slow to Fast)"});var rate=new Slider {Minimum=-5,Maximum=5,Value=config.VoiceRate,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,8,0,12)};panel.Children.Add(rate);
        panel.Children.Add(new TextBlock {Text="Volume"});var volume=new Slider {Minimum=0,Maximum=100,Value=config.VoiceVolume,Margin=new Thickness(0,8,0,12)};panel.Children.Add(volume);
        Action updateMode=()=> {bool local=reference.IsChecked==true;child.IsEnabled=!local;voices.IsEnabled=!local;rate.IsEnabled=!local;};reference.Checked+=(s,e)=>updateMode();reference.Unchecked+=(s,e)=>updateMode();updateMode();
        panel.Children.Add(new TextBlock {Text="Refresh after installing voices, or restart Omi. Only voices supported by the desktop speech engine are listed; some Windows natural voices are not compatible. Review dictated text and click Send.",TextWrapping=TextWrapping.Wrap,FontSize=12});
        Action apply=()=> {config.LocalReferenceVoice=reference.IsChecked==true;config.ChildVoice=!config.LocalReferenceVoice && child.IsChecked==true;config.VoiceEnabled=enabled.IsChecked==true;if(voices.SelectedItem is VoicePackage)config.VoiceName=((VoicePackage)voices.SelectedItem).Name;config.VoiceRate=(int)rate.Value;config.VoiceVolume=(int)volume.Value;StopSpeaking();SaveQuietly();};
        var buttons=new StackPanel {Orientation=Orientation.Horizontal};panel.Children.Add(buttons);
        buttons.Children.Add(Btn("Save and Preview",()=> {apply();Speak("Hello, I am Omi. It is lovely to keep you company.");}));buttons.Children.Add(Btn("Save",()=> {apply();w.Close();}));
        w.ShowDialog();
    }
    static void VoiceTest() {
        var log=new List<string>();string folder=AppDomain.CurrentDomain.BaseDirectory;
        try {
            using(var synth=new SpeechSynthesizer()) {
                foreach(var package in VoicePackages().Where(v=>v.Name!="")) {
                    ConfigureVoice(synth,new Config {VoiceName=package.Name});
                    if(synth.Voice.Name!=package.Name)throw new Exception("Voice package selection mismatch");
                    log.Add("PASS: selectable voice package "+package.Label);
                }
                ConfigureVoice(synth,new Config());log.Add("VOICE: "+synth.Voice.Name);
                string file=Path.Combine(folder,"voice-test.wav");synth.SetOutputToWaveFile(file);synth.Speak("你好，我是欧米。语音功能测试成功。");synth.SetOutputToNull();
                if(new FileInfo(file).Length<=44)throw new Exception("Empty audio");log.Add("PASS: Chinese speech rendered to WAV");
                string childFile=Path.Combine(folder,"child-voice-preview.wav");synth.SetOutputToWaveFile(childFile);synth.SpeakSsml(ChildVoiceSsml(synth,"你好呀，我是欧米。今天也要开开心心的，我会一直陪着你哦！"));synth.SetOutputToNull();
                if(new FileInfo(childFile).Length<=44)throw new Exception("Empty child voice audio");log.Add("PASS: higher-pitched, brisk voice SSML rendered to WAV");
            }
            var engines=SpeechRecognitionEngine.InstalledRecognizers();foreach(var engine in engines)log.Add("RECOGNIZER: "+engine.Culture.Name+" "+engine.Name);
            var chinese=engines.FirstOrDefault(r=>r.Culture.Name.StartsWith("en"));
            if(chinese!=null)using(var recognition=new SpeechRecognitionEngine(chinese)) {recognition.LoadGrammar(new DictationGrammar());log.Add("PASS: Chinese dictation grammar loaded (microphone not recorded)");}
            else log.Add("INFO: Chinese recognizer unavailable; UI offers Win+H dictation");
            var cfg=new Config {LocalReferenceVoice=true,ChildVoice=true,VoiceEnabled=false,VoiceName="test",VoiceRate=-2,VoiceVolume=40};
            var json=new System.Web.Script.Serialization.JavaScriptSerializer();var copy=json.Deserialize<Config>(json.Serialize(cfg));
            if(!copy.LocalReferenceVoice || !copy.ChildVoice || copy.VoiceEnabled || copy.VoiceName!="test" || copy.VoiceRate!=-2 || copy.VoiceVolume!=40)throw new Exception("Voice settings round trip");
            log.Add("PASS: voice settings serialization");
        }catch(Exception e) {log.Add("FAIL: "+e.Message);Environment.ExitCode=1;}
        File.WriteAllLines(Path.Combine(folder,"voice-test.txt"),log,System.Text.Encoding.UTF8);
    }
}
}
