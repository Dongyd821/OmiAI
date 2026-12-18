using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;

namespace DesktopPet {
public partial class PetApp {
    static string AppearanceFile {get {return Path.Combine(Config.Folder,"appearance.png");}}
    static BitmapSource PrepareAppearance(string file) {
        if(new FileInfo(file).Length>30*1024*1024)throw new Exception("Choose an image smaller than 30 MB.");
        BitmapSource image;
        using(var stream=File.OpenRead(file)) {
            var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            var frame=decoder.Frames[0];
            if(frame.PixelWidth<32 || frame.PixelHeight<32 || (long)frame.PixelWidth*frame.PixelHeight>40000000)throw new Exception("Images must be at least 32 x 32 and no larger than 40 million pixels.");
            image=frame;image.Freeze();
        }
        // Normalize to the character stage without cropping or stretching the supplied picture.
        var visual=new DrawingVisual();
        double scale=Math.Min(720.0/image.Width,900.0/image.Height);
        double width=image.Width*scale,height=image.Height*scale;
        using(var dc=visual.RenderOpen())dc.DrawImage(image,new Rect((720-width)/2,(900-height)/2,width,height));
        var result=new RenderTargetBitmap(720,900,96,96,PixelFormats.Pbgra32);result.Render(visual);result.Freeze();return result;
    }
    void LoadSavedAppearance() {
        try {SetPortrait(pet,File.Exists(AppearanceFile)?PrepareAppearance(AppearanceFile):null);}
        catch {SetPortrait(pet);}
    }
    static void SaveAppearance(BitmapSource image) {
        Directory.CreateDirectory(Config.Folder);
        string temporary=AppearanceFile+".tmp";
        try {
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
            using(var stream=File.Create(temporary))encoder.Save(stream);
            if(File.Exists(AppearanceFile))File.Replace(temporary,AppearanceFile,null);else File.Move(temporary,AppearanceFile);
        }finally {if(File.Exists(temporary))File.Delete(temporary);}
    }
    void AppearanceSettings() {
        var window=new Window {Title="Omi - Change Appearance",Width=540,Height=660,MinWidth=500,MinHeight=500,Topmost=true,WindowStartupLocation=WindowStartupLocation.CenterScreen,FontFamily=new FontFamily("Segoe UI")};
        var panel=new DockPanel {Margin=new Thickness(20)};window.Content=panel;
        var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
        top.Children.Add(new TextBlock {Text="Choose a Picture for Your Companion",FontSize=20,Margin=new Thickness(0,0,0,12)});
        top.Children.Add(new TextBlock {Text="PNG, JPG, BMP and the first GIF frame are supported. Images fit without cropping or stretching. Transparent PNG works best; photos keep their backgrounds. Saved locally and applied immediately.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
        var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);panel.Children.Add(bottom);
        var notice=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)};bottom.Children.Add(notice);
        var buttons=new WrapPanel();bottom.Children.Add(buttons);
        var preview=new Image {Stretch=Stretch.Uniform,Margin=new Thickness(8)};
        panel.Children.Add(new Border {Background=new SolidColorBrush(Color.FromRgb(242,239,246)),Child=preview,CornerRadius=new CornerRadius(14)});
        BitmapSource selected=null;bool reset=false;
        preview.Source=((Image)pet.FindName("Portrait")).Source;
        buttons.Children.Add(Btn("Choose Image",()=> {
            var dialog=new Microsoft.Win32.OpenFileDialog {Title="Choose Omi's Appearance",Filter="Images (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif",CheckFileExists=true};
            if(dialog.ShowDialog(window)!=true)return;
            try {selected=PrepareAppearance(dialog.FileName);preview.Source=selected;reset=false;notice.Text="Preview updated. Click Save to apply.";}
            catch(Exception) {notice.Text="Cannot read this image. Choose a valid image (at least 32 x 32; up to 30 MB / 40 million pixels).";}
        }));
        buttons.Children.Add(Btn("Restore Default",()=> {using(var stream=typeof(PetApp).Assembly.GetManifestResourceStream("Portrait.png")) {var bitmap=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);bitmap.Freeze();preview.Source=bitmap;}selected=null;reset=true;notice.Text="Default preview. Click Save to apply.";}));
        buttons.Children.Add(Btn("Save",()=> {
            if(selected==null && !reset) {notice.Text="Choose an image or Restore Default first.";return;}
            try {if(reset) {if(File.Exists(AppearanceFile))File.Delete(AppearanceFile);}else SaveAppearance(selected);
                StopSpeaking();SetPortrait(pet,reset?null:selected);manualYaw=manualPitch=0;SetZoom(zoom);bubble.Text="New appearance saved! ♡";window.Close();
            }catch {notice.Text="Cannot save the image. Check write access to your user folder.";}
        }));
        buttons.Children.Add(Btn("Cancel",()=>window.Close()));window.ShowDialog();
    }
    static void AppearanceTest() {
        string folder=AppDomain.CurrentDomain.BaseDirectory,report=Path.Combine(folder,"appearance-test.txt");
        try {
            string file=Path.Combine(folder,"appearance-fixture.png");
            var pixels=new byte[200*100*4];for(int i=0;i<pixels.Length;i+=4) {pixels[i+2]=200;pixels[i+3]=255;}
            var source=BitmapSource.Create(200,100,96,96,PixelFormats.Bgra32,null,pixels,800);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(source));using(var stream=File.Create(file))encoder.Save(stream);
            var custom=PrepareAppearance(file);var data=new byte[720*900*4];custom.CopyPixels(data,720*4,0);
            if(data[3]!=0 || data[(450*720+360)*4+3]!=255)throw new Exception("Aspect fit or transparency failed");
            Window preview;using(var stream=typeof(PetApp).Assembly.GetManifestResourceStream("Pet.xaml"))preview=(Window)XamlReader.Load(stream);
            SetPortrait(preview,custom);SetPortrait(preview,custom);
            if(((Viewport3D)preview.FindName("Stage")).Children.Count!=1 || ((Image)preview.FindName("CastShadow")).Visibility!=Visibility.Hidden)throw new Exception("Custom scene rebuild failed");
            SetPortrait(preview);if(((Image)preview.FindName("CastShadow")).Visibility!=Visibility.Visible)throw new Exception("Default restore failed");
            var content=(FrameworkElement)preview.Content;content.Measure(new Size(preview.Width,preview.Height));content.Arrange(new Rect(0,0,preview.Width,preview.Height));SetPortrait(preview,custom);
            var render=new RenderTargetBitmap(380,450,96,96,PixelFormats.Pbgra32);render.Render(content);encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(render));using(var stream=File.Create(Path.Combine(folder,"appearance-preview.png")))encoder.Save(stream);
            preview.Close();File.Delete(file);
            File.WriteAllText(report,"PASS: image decode, aspect-fit, transparent margins, mesh replacement without duplicates, custom shadow disabled, default restore, custom render");
        }catch(Exception e) {File.WriteAllText(report,"FAIL: "+e);Environment.ExitCode=1;}
    }
}
}
