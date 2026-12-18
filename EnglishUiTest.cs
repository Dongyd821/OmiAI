using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DesktopPet {
public partial class PetApp {
    static bool englishUiTest;
    static void CheckEnglishTree(DependencyObject node,List<string> labels) {
        string value=null;
        var text=node as TextBlock;if(text!=null)value=text.Text;
        var content=node as ContentControl;if(content!=null && content.Content is string)value=(string)content.Content;
        var header=node as HeaderedItemsControl;if(header!=null && header.Header is string)value=(string)header.Header;
        if(value!=null) {if(System.Text.RegularExpressions.Regex.IsMatch(value,@"[\p{IsCJKUnifiedIdeographs}]"))throw new Exception("Untranslated UI: "+value);labels.Add(value);}
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)CheckEnglishTree(VisualTreeHelper.GetChild(node,i),labels);
    }
    void EnglishScreenshot(Window window,string name,List<string> labels) {
        window.UpdateLayout();CheckEnglishTree(window,labels);
        if(System.Text.RegularExpressions.Regex.IsMatch(window.Title,@"[\p{IsCJKUnifiedIdeographs}]"))throw new Exception("Untranslated title");
        var surface=(FrameworkElement)window.Content;surface.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)surface.ActualWidth,(int)surface.ActualHeight,96,96,PixelFormats.Pbgra32);
        var visual=new DrawingVisual();using(var dc=visual.RenderOpen()) {dc.DrawRectangle(Brushes.White,null,new Rect(0,0,surface.ActualWidth,surface.ActualHeight));dc.DrawRectangle(new VisualBrush(surface) {Stretch=Stretch.Fill},null,new Rect(0,0,surface.ActualWidth,surface.ActualHeight));}bitmap.Render(visual);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"english-"+name+".png")))encoder.Save(stream);
    }
    void EnglishUiTest() {
        var labels=new List<string>();string folder=AppDomain.CurrentDomain.BaseDirectory;
        try {
            config=new Config {FollowDesktop=false,SyncClient=false,VoiceEnabled=false};
            ShowChat();EnglishScreenshot(chat,"chat",labels);
            foreach(object entry in pet.ContextMenu.Items) {var item=entry as MenuItem;if(item==null)continue;string label=item.Header as string;if(label!=null) {if(System.Text.RegularExpressions.Regex.IsMatch(label,@"[\p{IsCJKUnifiedIdeographs}]"))throw new Exception("Untranslated menu: "+label);labels.Add(label);}}
            OnDesktopUpdate(new DesktopUpdate {state="working",title="Test conversation",text="Working on your task."});ShowDesktopProgress();EnglishScreenshot(desktopWindow,"progress",labels);
            Exception failure=null;
            foreach(var entry in new [] {new KeyValuePair<string,Action>("appearance",AppearanceSettings),new KeyValuePair<string,Action>("voice",VoiceSettings),new KeyValuePair<string,Action>("connection",Settings)}) {
                var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(350)};
                timer.Tick+=(s,e)=> {timer.Stop();Window modal=null;foreach(Window candidate in Windows)if(candidate!=pet && candidate!=chat && candidate!=desktopWindow && candidate.IsVisible)modal=candidate;
                    try {if(modal==null)throw new Exception("Modal was not opened");EnglishScreenshot(modal,entry.Key,labels);}catch(Exception ex) {failure=ex;}finally {if(modal!=null)modal.Close();}};
                timer.Start();entry.Value();if(failure!=null)throw failure;
            }
            File.WriteAllLines(Path.Combine(folder,"english-ui-labels.txt"),labels);
            var phrases=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<string[]>(File.ReadAllText(Path.Combine(LocalVoiceEngine.Root(),"interaction-cache","manifest.json")));
            if(phrases.Length!=11)throw new Exception("English interaction cache is incomplete");
            foreach(string phrase in phrases)foreach(string segment in VoiceSegments(phrase))if(LocalVoiceEngine.CachedAudio(segment)==null)throw new Exception("Uncached English phrase: "+phrase);
            File.WriteAllText(Path.Combine(folder,"english-ui-test.txt"),"PASS: English chat, appearance, voice, connection settings, task progress, menu labels, dialog titles and screenshots; visible text labels="+labels.Count);
        }catch(Exception e) {File.WriteAllText(Path.Combine(folder,"english-ui-test.txt"),"FAIL: "+e);Environment.ExitCode=1;}
        finally {exiting=true;DisposeVoice();timer.Stop();tray.Dispose();Shutdown();}
    }
}
}
