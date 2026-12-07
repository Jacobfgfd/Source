// C# 5 / .NET Framework 4.8 / Windows x64
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Sixteen {
    // One route, because only one of them can be click-through across processes.
    //
    //   Glass (DwmExtendFrameIntoClientArea) keeps WPF on the GPU and looks best, but a
    //   non-layered topmost window is still a hit-test target: WS_EX_TRANSPARENT is a
    //   painting rule, and WM_NCHITTEST/HTTRANSPARENT only walks windows owned by the same
    //   thread. Every click aimed at the game landed on the overlay instead - the camera
    //   never turned because the game never saw the button.
    //
    //   The only OS-level pass-through for a window over another process is a layered window
    //   with a colour key: keyed pixels are skipped by hit testing, so the click reaches the
    //   game as real input, raw input included. WPF cannot create that window -
    //   AllowsTransparency moves the whole surface to the software rasterizer, and a layered
    //   bit written by SetWindowLong is reverted by the framework's style manager.
    //
    //   So the overlay is a WinForms form with TransparencyKey (layered + LWA_COLORKEY) and
    //   the WPF painter is hosted in an ElementHost. The painter keeps its D3D surface; the
    //   form only contributes the hole. Click-through is native, not forwarded.
    //
    //   The key is black, not magenta. Every partial alpha in the art blends toward the key,
    //   so a translucent fill or radar disc becomes a dark tint instead of a magenta slab,
    //   and anti-aliased edges get a dark fringe instead of a purple one.
    //
    //   Keyed pixels pass the hit test; painted pixels do not. The form's own surface is the
    //   key from edge to edge, but the WPF child window above it is a separate HWND and it
    //   answers WM_NCHITTEST for every pixel it covers, including the keyed ones. A drag that
    //   starts on a box outline therefore lands on the child and the game never sees the
    //   button. The child's window procedure is replaced so WM_NCHITTEST answers HTTRANSPARENT:
    //   the hit test then falls through to the form, whose entire surface is the key, and from
    //   there to the game. This is the difference between "the game is visible" and "the game
    //   is playable".
    sealed class OverlayForm : System.Windows.Forms.Form {
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override System.Windows.Forms.CreateParams CreateParams{
            get{
                System.Windows.Forms.CreateParams cp=base.CreateParams;
                cp.ExStyle|=0x00000020|0x00000080|0x08000000; // transparent | toolwindow | noactivate
                return cp;
            }
        }
    }
    class Overlay : IDisposable {
        public Art Drawing=new Art();
        public int Mode=2;
        public bool Hardware{get{return true;}}
        public bool KeyReady=true;
        public bool ForceAliased{get{return true;}}
        public string KeyError="";
        // Kept because three call sites set it; the route is colour key unconditionally now.
        public bool ForceColorKey=true;
        readonly OverlayForm form;
        readonly System.Windows.Forms.Integration.ElementHost host;
        readonly Grid root;
        // Children are separate HWNDs and answer WM_NCHITTEST themselves, so every painted pixel
        // would otherwise be a click target. HTTRANSPARENT hands the hit test back to the form,
        // whose whole surface is the key, and the key hands it to the game.
        static readonly System.Collections.Generic.Dictionary<IntPtr,IntPtr> ChildOld=new System.Collections.Generic.Dictionary<IntPtr,IntPtr>();
        static Native.WndProcDelegate childHook;
        static Native.EnumChildProc childScan;
        readonly System.Windows.Forms.Timer rehook;
        static IntPtr ChildProc(IntPtr hwnd,uint message,IntPtr wparam,IntPtr lparam){
            if(message==0x0084)return new IntPtr(-1);
            IntPtr old;
            lock(ChildOld){if(!ChildOld.TryGetValue(hwnd,out old))return IntPtr.Zero;}
            return Native.CallWindowProc(old,hwnd,message,wparam,lparam);
        }
        void HookChildren(){
            if(!form.IsHandleCreated)return;
            if(childHook==null)childHook=ChildProc;
            if(childScan==null)childScan=delegate(IntPtr hwnd,IntPtr param){
                lock(ChildOld){
                    if(ChildOld.ContainsKey(hwnd))return true;
                    IntPtr old=Native.SetWindowLongPtr(hwnd,-4,System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(childHook));
                    if(old!=IntPtr.Zero)ChildOld[hwnd]=old;
                }
                return true;
            };
            Native.EnumChildWindows(form.Handle,childScan,IntPtr.Zero);
        }
        public Overlay(bool hardware){
            form=new OverlayForm();
            form.FormBorderStyle=System.Windows.Forms.FormBorderStyle.None;
            form.StartPosition=System.Windows.Forms.FormStartPosition.Manual;
            form.ShowInTaskbar=false;
            form.TopMost=true;
            form.MinimizeBox=false;form.MaximizeBox=false;form.ControlBox=false;
            form.AutoScaleMode=System.Windows.Forms.AutoScaleMode.None;
            // The key is the hole. Every pixel the painter leaves at this colour is skipped by
            // the window manager's hit test, which is what makes the game clickable underneath.
            form.BackColor=System.Drawing.Color.Black;
            form.TransparencyKey=System.Drawing.Color.Black;
            root=new Grid();
            root.Background=new SolidColorBrush(Colors.Black);
            Drawing.HorizontalAlignment=HorizontalAlignment.Left;
            Drawing.VerticalAlignment=VerticalAlignment.Top;
            root.Children.Add(Drawing);
            host=new System.Windows.Forms.Integration.ElementHost();
            host.Dock=System.Windows.Forms.DockStyle.Fill;
            host.BackColor=System.Drawing.Color.Black;
            host.Child=root;
            form.Controls.Add(host);
            form.Size=new System.Drawing.Size(1,1);
            form.Location=new System.Drawing.Point(0,0);
            form.HandleCreated+=delegate{Apply();};
            rehook=new System.Windows.Forms.Timer();
            rehook.Interval=500;
            rehook.Tick+=delegate{HookChildren();};
            rehook.Start();
        }
        // The route needs no probing and cannot demote: the layered bit is the window's from
        // creation, not something written over it after the fact.
        public bool Apply(){return true;}
        public bool ApplyKey(){return true;}
        public IntPtr Handle{get{return form.IsHandleCreated?form.Handle:IntPtr.Zero;}}
        public int ExStyle{get{return Handle==IntPtr.Zero?0:Native.GetWindowLong(Handle,-20);}}
        public bool IsVisible{get{return form.Visible;}}
        public double Left{get{return form.Left;}set{form.Left=(int)Math.Round(value);}}
        public double Top{get{return form.Top;}set{form.Top=(int)Math.Round(value);}}
        public double Width{get{return form.Width;}set{form.Width=Math.Max(1,(int)Math.Round(value));}}
        public double Height{get{return form.Height;}set{form.Height=Math.Max(1,(int)Math.Round(value));}}
        public void Show(){if(!form.Visible)form.Show();HookChildren();}
        public void Hide(){if(form.Visible)form.Hide();}
        // A hide/show cycle drops a topmost window out of the topmost band; the re-raise is the
        // same one the glass route needed.
        public void Reveal(){
            Show();
            if(Handle!=IntPtr.Zero)Native.SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x0001|0x0002|0x0040);
            HookChildren();
        }
        public void Close(){rehook.Stop();rehook.Dispose();try{form.Close();}catch(ObjectDisposedException){}}
        public void Dispose(){rehook.Stop();rehook.Dispose();try{form.Dispose();}catch(ObjectDisposedException){}}
        public Overlay():this(true){}
    }
    class Controller : IDisposable {
        Window window; Engine engine; Settings settings; Art preview;Overlay overlay;DispatcherTimer timer;bool loading,capturing;DateTime armTime;string page="Aim";bool[] previousKeys=new bool[255];IntPtr hotkeyHandle;HwndSource hotkeySource;readonly Stopwatch clock=Stopwatch.StartNew();
        readonly string[] accents={"#D85C68","#9CDDE4","#E4C78B","#92CCAC","#F0EBDC"};
        readonly string[] extraChecks={"Outlines","HealthText","TeamColors","TargetHighlight","Offscreen","Crosshair","DistanceFade","EspTeamCheck","CameraOverride"};
        readonly string[] extraSliders={"TextSize","FillOpacity","CornerLength","MaxPlayers","MinHealth","CameraFov"};
        readonly string[] extraSelects={"HealthPosition","SnapStyle","NamePosition","AimPart","Priority"};
        T Get<T>(string name) where T:class {return window.FindName(name) as T;}
        TextBlock Label(string name){return Get<TextBlock>(name);}
        void Click(string name,Action action){Get<Button>(name).Click+=delegate{action();};}
        public Controller(Window w){window=w;try{settings=Settings.Load("last");}catch{settings=new Settings();}settings.Aim=false;settings.CameraOverride=false;if(!accents.Contains(settings.Accent))settings.Accent=accents[0];engine=new Engine();preview=new Art{Preview=true};Get<Border>("PreviewHost").Child=preview;overlay=new Overlay();overlay.Show();overlay.Hide();Get<ComboBox>("ProfileSlot").SelectedIndex=0;
            Click("Close",()=>window.Close());Click("Minimize",()=>window.WindowState=WindowState.Minimized);
            Get<Border>("TitleBar").MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){if(e.OriginalSource is TextBlock || e.OriginalSource is Border)window.DragMove();};
            foreach(string nav in new[]{"Aim","Esp","Camera","Profiles","System"}){string value=nav;Click("Nav"+nav,()=>Navigate(value));}
            string[] checks={"AimEnabled","EspEnabled","TeamCheck","Sticky","Fov","Boxes","Fill","Names","Health","Distance","Heads","Skeleton","Lines","Pause"};
            foreach(string name in checks){Get<CheckBox>(name).Checked+=delegate{Changed();};Get<CheckBox>(name).Unchecked+=delegate{Changed();};}
            foreach(string name in new[]{"Smoothing","Radius","Range","Thickness"})Get<Slider>(name).ValueChanged+=delegate{Changed();};
            foreach(string name in new[]{"AimMode","BoxStyle","LineOrigin","Palette","Rate"})Get<ComboBox>(name).SelectionChanged+=delegate{Changed();};
            foreach(string name in extraChecks){Get<CheckBox>(name).Checked+=delegate{Changed();};Get<CheckBox>(name).Unchecked+=delegate{Changed();};}
            foreach(string name in extraSliders)Get<Slider>(name).ValueChanged+=delegate{Changed();};
            foreach(string name in extraSelects)Get<ComboBox>(name).SelectionChanged+=delegate{Changed();};
            Get<Slider>("PreviewPitch").ValueChanged+=delegate{preview.PreviewPitch=Get<Slider>("PreviewPitch").Value;preview.InvalidateVisual();};Get<Slider>("PreviewYaw").ValueChanged+=delegate{preview.PreviewYaw=Get<Slider>("PreviewYaw").Value;preview.InvalidateVisual();};Click("ResetPreview",()=>{Get<Slider>("PreviewPitch").Value=10;Get<Slider>("PreviewYaw").Value=18;});
            Click("BindButton",()=>{capturing=true;armTime=DateTime.UtcNow.AddMilliseconds(400);for(int i=1;i<255;i++)previousKeys[i]=Native.Down(i);Get<Button>("BindButton").Content="Press a key or mouse buttonâ€¦";});
            Click("SaveProfile",()=>{try{settings.Save("profile"+(Get<ComboBox>("ProfileSlot").SelectedIndex+1));Label("ProfileResult").Text="Profile saved locally.";}catch(Exception ex){Label("ProfileResult").Text=ex.Message;}});
            Click("LoadProfile",()=>{try{settings=Settings.Load("profile"+(Get<ComboBox>("ProfileSlot").SelectedIndex+1));settings.Aim=false;settings.CameraOverride=false;Apply();Label("ProfileResult").Text="Loaded";}catch(Exception ex){Label("ProfileResult").Text="Could not load profile: "+ex.Message;}});
            Click("PresetClean",()=>{settings.Esp=true;settings.Boxes=true;settings.Names=true;settings.Health=true;settings.Lines=settings.Skeleton=settings.Fill=settings.Heads=settings.Distance=false;Apply();});
            Click("PresetDetailed",()=>{settings.Esp=settings.Boxes=settings.Names=settings.Health=settings.Lines=settings.Skeleton=settings.Heads=settings.Distance=true;Apply();});
            Click("Reset",()=>{settings=new Settings();Apply();});
            window.SourceInitialized+=delegate{hotkeyHandle=new WindowInteropHelper(window).Handle;hotkeySource=HwndSource.FromHwnd(hotkeyHandle);hotkeySource.AddHook(Hotkey);
                bool insertOk=Native.RegisterHotKey(hotkeyHandle,1,0x4000,45),pauseOk=Native.RegisterHotKey(hotkeyHandle,2,0x4000,119);
                if(!insertOk||!pauseOk)Label("BindHint").Text="A global shortcut is in use by another app. The panel and Connection pause switch still work.";
            };
            Apply();Navigate("Esp");timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(16)};timer.Tick+=Tick;timer.Start();CompositionTarget.Rendering+=Render;
        }
        void Navigate(string next){page=next;foreach(string key in new[]{"Aim","Esp","Camera","Profiles","System"}){Get<StackPanel>(key+"Page").Visibility=key==next?Visibility.Visible:Visibility.Collapsed;Get<Button>("Nav"+key).Background=(Brush)new BrushConverter().ConvertFromString(key==next?"#7B3C47":"#193226");}
            Label("PageTitle").Text=next=="Aim"?"Aimbot":next=="Esp"?"Visuals":next=="Camera"?"Camera & movement":next=="System"?"Settings":"Profiles";}
        bool Checked(string n){return Get<CheckBox>(n).IsChecked==true;}
        string Selected(string n){var item=Get<ComboBox>(n).SelectedItem as ComboBoxItem;return item==null?"":item.Content.ToString();}
        void Select(string name,string value){var c=Get<ComboBox>(name);foreach(ComboBoxItem i in c.Items)if(i.Content.ToString()==value)c.SelectedItem=i;}
        void Apply(){loading=true;
            foreach(string name in extraChecks)Get<CheckBox>(name).IsChecked=(bool)typeof(Settings).GetField(name).GetValue(settings);
            foreach(string name in extraSliders)Get<Slider>(name).Value=(int)typeof(Settings).GetField(name).GetValue(settings);
            foreach(string name in extraSelects)Select(name,(string)typeof(Settings).GetField(name).GetValue(settings));
            string[] names={"AimEnabled","EspEnabled","TeamCheck","Sticky","Fov","Boxes","Fill","Names","Health","Distance","Heads","Skeleton","Lines"};bool[] values={settings.Aim,settings.Esp,settings.TeamCheck,settings.Sticky,settings.Fov,settings.Boxes,settings.Fill,settings.Names,settings.Health,settings.Distance,settings.Heads,settings.Skeleton,settings.Lines};for(int i=0;i<names.Length;i++)Get<CheckBox>(names[i]).IsChecked=values[i];
            Get<Slider>("Smoothing").Value=settings.Smooth;Get<Slider>("Radius").Value=settings.Radius;Get<Slider>("Range").Value=settings.MaxDistance;Get<Slider>("Thickness").Value=settings.Thickness;
            Select("AimMode",settings.Mode);Select("BoxStyle",settings.BoxStyle);Select("LineOrigin",settings.LineOrigin);Select("Rate",settings.Rate.ToString());Get<ComboBox>("Palette").SelectedIndex=Math.Max(0,Array.IndexOf(accents,settings.Accent));Get<Button>("BindButton").Content=KeyName(settings.Bind)+"  Â·  click to change";loading=false;Changed();
        }
        void Changed(){if(loading)return;
            foreach(string name in extraChecks)typeof(Settings).GetField(name).SetValue(settings,Checked(name));
            foreach(string name in extraSliders){int value=(int)Get<Slider>(name).Value;typeof(Settings).GetField(name).SetValue(settings,value);Label(name+"Label").Text=(name=="CameraFov"?"Field of view":name=="FillOpacity"?"Fill opacity":name=="CornerLength"?"Corner length":name=="TextSize"?"Text size":name=="MaxPlayers"?"Player limit":"Minimum health")+"  /  "+value;}
            foreach(string name in extraSelects)typeof(Settings).GetField(name).SetValue(settings,Selected(name));
            settings.Aim=Checked("AimEnabled");settings.Esp=Checked("EspEnabled");settings.TeamCheck=Checked("TeamCheck");settings.Sticky=Checked("Sticky");settings.Fov=Checked("Fov");settings.Boxes=Checked("Boxes");settings.Fill=Checked("Fill");settings.Names=Checked("Names");settings.Health=Checked("Health");settings.Distance=Checked("Distance");settings.Heads=Checked("Heads");settings.Skeleton=Checked("Skeleton");settings.Lines=Checked("Lines");
            settings.Smooth=(int)Get<Slider>("Smoothing").Value;settings.Radius=(int)Get<Slider>("Radius").Value;settings.MaxDistance=(int)Get<Slider>("Range").Value;settings.Thickness=(int)Get<Slider>("Thickness").Value;settings.Mode=Selected("AimMode");settings.BoxStyle=Selected("BoxStyle");settings.LineOrigin=Selected("LineOrigin");int rate;if(int.TryParse(Selected("Rate"),out rate))settings.Rate=rate;int color=Get<ComboBox>("Palette").SelectedIndex;if(color>=0)settings.Accent=accents[color];settings.Normalize();
            engine.Config=settings.Copy();engine.Paused=Checked("Pause")||capturing;window.Resources["Accent"]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(settings.Accent));preview.Config=settings.Copy();preview.InvalidateVisual();
            Label("SmoothLabel").Text="Smoothing  /  "+settings.Smooth;Label("RadiusLabel").Text="FOV radius  /  "+settings.Radius+" px";Label("DistanceLabel").Text="Maximum distance  /  "+settings.MaxDistance+" studs";Label("ThicknessLabel").Text="Line weight  /  "+settings.Thickness+" px";Get<Slider>("Smoothing").IsEnabled=settings.Mode=="Smooth";
        }
        static string KeyName(int key){if(key==1)return "Mouse 1";if(key==2)return "Mouse 2";if(key==4)return "Mouse 3";if(key==5)return "Mouse side 1";if(key==6)return "Mouse side 2";return KeyInterop.KeyFromVirtualKey(key).ToString();}
        IntPtr Hotkey(IntPtr hwnd,int message,IntPtr wparam,IntPtr lparam,ref bool handled){if(message==0x312){handled=true;if(wparam.ToInt32()==2)Get<CheckBox>("Pause").IsChecked=!Checked("Pause");else if(wparam.ToInt32()==1&&!capturing){if(window.IsVisible&&window.WindowState!=WindowState.Minimized)window.Hide();else{window.Show();window.WindowState=WindowState.Normal;window.Activate();}}}return IntPtr.Zero;}
        double statusAt;
        void Tick(object sender,EventArgs args){
            if(capturing){engine.Paused=true;for(int i=1;i<255;i++){bool down=Native.Down(i);if(DateTime.UtcNow>armTime&&down&&!previousKeys[i]&&i!=45&&i!=119){if(i!=27)settings.Bind=i;capturing=false;Get<Button>("BindButton").Content=KeyName(settings.Bind)+"  Â·  click to change";Changed();break;}previousKeys[i]=down;}}
            // Twelve label writes a frame invalidates the whole panel's layout. When the panel is
            // hidden that work is invisible, and when it is open four updates a second reads the
            // same as sixty because none of these values change faster than that.
            if(!window.IsVisible)return;
            double now=clock.Elapsed.TotalSeconds;
            if(now-statusAt<.25)return;
            statusAt=now;
            Frame f=engine.Current;Label("StatusBadge").Text=engine.Paused?"PAUSED":f.Ready?"CONNECTED":"OFFLINE";Label("LiveStatus").Text=f.Status;Label("LiveRate").Text=f.Ready?f.Hz.ToString("F0")+" Hz":"â€” Hz";Label("CameraStatus").Text=f.CameraStatus+(f.CameraDegrees>0?" Â· "+f.CameraDegrees.ToString("F0")+"Â°":"");
            Label("EntityCount").Text=f.Ready?f.EntityCount.ToString():"-";var target=f.Entities.FirstOrDefault(e=>e.Id==f.Target);Label("TargetLabel").Text=target==null?"-":target.Name;
            Label("ConnectionDetail").Text=f.Detail;Label("BuildLabel").Text="Client: "+f.Build;Label("Performance").Text="Samples: "+f.Hz.ToString("F0")+" Hz / "+settings.Rate+" requested\nLast sample: "+f.ReadMs.ToString("F2")+" ms\nOverlay draws: "+(overlay.IsVisible?overlay.Drawing.RenderHz.ToString("F0"):"0")+" / second";
            Label("Footer").Text=engine.Paused?"OUTPUT PAUSED  /  F8 TO RESUME":f.Ready?"CONNECTED  /  "+(settings.Aim?"AIM ARMED":"AIM OFF"):"WAITING FOR ROBLOX  /  AUTO CONNECT";
        }
        long drawnStamp;double drawnLeft=double.NaN,drawnTop=double.NaN,drawnWidth=double.NaN,drawnHeight=double.NaN,drawnScale=double.NaN;
        // CompositionTarget.Rendering fires on the display's cadence, and assigning LayoutTransform,
        // Width, Height or Left unconditionally schedules a full layout pass on the overlay window
        // every tick even when nothing moved. That was the stutter: the painter was fine, the
        // layout pass was not. Each value is now compared before it is written, and the painter is
        // only invalidated when the attached frame actually changed.
        void Render(object sender,EventArgs e){
            Frame f=engine.Current;bool show=f.Ready&&f.Foreground&&!engine.Paused&&(settings.Esp||settings.Fov)&&(Stopwatch.GetTimestamp()-f.Stamp)/(double)Stopwatch.Frequency<0.25;
            if(!show){if(overlay.IsVisible)overlay.Hide();return;}
            var source=PresentationSource.FromVisual(window);double scale=source==null?1:source.CompositionTarget.TransformToDevice.M11;
            double left=f.X/scale,top=f.Y/scale,width=f.Width/scale,height=f.Height/scale;
            var drawing=overlay.Drawing;
            if(left!=drawnLeft||top!=drawnTop){drawnLeft=left;drawnTop=top;overlay.Left=left;overlay.Top=top;}
            bool resized=width!=drawnWidth||height!=drawnHeight||scale!=drawnScale;
            if(resized){
                drawnWidth=width;drawnHeight=height;drawnScale=scale;
                overlay.Width=width;overlay.Height=height;
                drawing.LayoutTransform=new ScaleTransform(1/scale,1/scale);
                drawing.Width=f.Width;drawing.Height=f.Height;
            }
            bool fresh=f.Stamp!=drawnStamp;
            drawing.Config=engine.Config;
            if(!overlay.IsVisible)overlay.Show();
            if(!fresh)return;
            drawnStamp=f.Stamp;
            drawing.Frame=f;
            drawing.InvalidateVisual();
        }
        public void Dispose(){timer.Stop();CompositionTarget.Rendering-=Render;if(hotkeyHandle!=IntPtr.Zero){Native.UnregisterHotKey(hotkeyHandle,1);Native.UnregisterHotKey(hotkeyHandle,2);}if(hotkeySource!=null)hotkeySource.RemoveHook(Hotkey);try{settings.Save("last");}catch{}overlay.Close();engine.Dispose();}
    }
    static class Program {
        [STAThread] static int Main(string[] args){
            Native.SetProcessDPIAware();
            if(args.Contains("--inspect-pointers"))return InspectPointers();
            if(args.Contains("--self-test"))return SelfTest();
            if(args.Contains("--offsets-test")){
                var log=new System.Text.StringBuilder();
                var started=DateTime.UtcNow;
                Offsets.Load();
                log.AppendLine("status: "+Off.Status);
                log.AppendLine("version: "+Off.Version);
                log.AppendLine("count: "+Off.Count);
                log.AppendLine("fresh: "+Off.Fresh);
                log.AppendLine("elapsed ms: "+(int)(DateTime.UtcNow-started).TotalMilliseconds);
                log.AppendLine("BasePart.Primitive: 0x"+Off.Primitive.ToString("X"));
                log.AppendLine("Primitive.Position: 0x"+Off.PrimitivePosition.ToString("X"));
                log.AppendLine("Primitive.Size: 0x"+Off.PrimitiveSize.ToString("X"));
                log.AppendLine("Instance.NameContainer: 0x"+Off.Name.ToString("X"));
                log.AppendLine("Instance.ChildrenStart: 0x"+Off.ChildrenStart.ToString("X"));
                log.AppendLine("Instance.ClassDescriptor: 0x"+Off.ClassDescriptor.ToString("X"));
                log.AppendLine("Camera.FieldOfView: 0x"+Off.FieldOfView.ToString("X"));
                log.AppendLine("Player.LocalPlayer: 0x"+Off.LocalPlayer.ToString("X"));
                log.AppendLine("Workspace.CurrentCamera: 0x"+Off.CurrentCamera.ToString("X"));
                log.AppendLine("Humanoid.Health: 0x"+Off.HumanoidHealth.ToString("X"));
                log.AppendLine("Humanoid.Walkspeed: 0x"+Off.HumanoidWalkspeed.ToString("X"));
                log.AppendLine("cache files: "+File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"offsets.json"))+","+File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"offsets.version")));
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"offsets-test.txt"),log.ToString());
                return 0;
            }
            if(args.Contains("--launcher-shot")){
                try{
                    var w=Launcher.Build();
                    var root=(FrameworkElement)w.Tag;
                    root.Measure(new Size(452,318));
                    root.Arrange(new Rect(0,0,452,318));
                    root.UpdateLayout();
                    var rtb=new RenderTargetBitmap(452,318,96,96,PixelFormats.Pbgra32);
                    rtb.Render(root);
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(rtb));
                    using(var f=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"launcher.png")))encoder.Save(f);
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"launcher-shot.txt"),"wrote launcher.png");
                }catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"launcher-shot.txt"),"FAIL: "+ex);}
                return 0;
            }
            if(args.Contains("--transport-test")){
                var log=new System.Text.StringBuilder();
                try{
                    int pid=Process.GetCurrentProcess().Id;
                    long imageBase=Process.GetCurrentProcess().MainModule.BaseAddress.ToInt64();
                    log.AppendLine("pid: "+pid);
                    log.AppendLine("image base: 0x"+imageBase.ToString("X"));
                    IntPtr handle=Native.NtOpen(pid,0x10);
                    log.AppendLine("NtOpenProcess: "+(handle!=IntPtr.Zero?"handle 0x"+handle.ToInt64().ToString("X"):"FAILED"));
                    if(handle!=IntPtr.Zero){
                        var header=new byte[2];
                        int got;
                        bool ok=Native.NtRead(handle,imageBase,header,2,out got);
                        log.AppendLine("NtReadVirtualMemory: "+(ok?"ok":"refused")+" bytes="+got+" magic="+(ok?new string(new[]{(char)header[0],(char)header[1]}):"?"));
                        log.AppendLine("result: "+(ok&&got==2&&header[0]==0x4D&&header[1]==0x5A?"PASS ntdll transport reads real memory":"FAIL"));
                        var wide=new byte[64];
                        bool bulk=Native.NtRead(handle,imageBase,wide,64,out got);
                        log.AppendLine("bulk read 64: "+(bulk&&got==64?"ok":"failed"));
                        Native.CloseHandle(handle);
                    }else{
                        log.AppendLine("result: FAIL NtOpenProcess returned nothing");
                    }
                }catch(Exception ex){log.AppendLine("FAIL: "+ex.Message);}
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"transport-test.txt"),log.ToString());
                return 0;
            }
            if(args.Contains("--kernel-test")){
                var report=new System.Text.StringBuilder();
                report.AppendLine("image: "+(Kdrv.DriverPresent?"present at "+Kdrv.DriverPath:"MISSING, run kernel\\build.ps1"));
                bool opened=Kdrv.Open();
                report.AppendLine("device: "+(opened?"open":"closed"));
                report.AppendLine("status: "+Kdrv.Status);
                report.AppendLine("detail: "+Kdrv.Detail);
                int pid=0;
                try{var list=Process.GetProcessesByName("RobloxPlayerBeta");if(list.Length>0)pid=list[0].Id;}catch{}
                report.AppendLine("game pid: "+(pid==0?"none":pid.ToString()));
                if(opened&&pid!=0)report.AppendLine("bind: "+(Kdrv.Bind(pid)?"attached":"failed, "+Kdrv.Detail));
                if(opened){
                    var probe=new byte[8];
                    bool read=Kdrv.Read(0,probe,8);
                    report.AppendLine("read probe: "+(read?"ok":"refused (expected for address 0)"));
                    Kdrv.Close();
                }
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"kernel-test.txt"),report.ToString());
                return 0;
            }
            if(args.Contains("--full-visual-bench")){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"full-visual-bench.txt"),Art.FullVisualBench());return 0;}
            if(args.Contains("--tracking-test")){try{Art.TrackingTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tracking-test.txt"),"PASS: stale-pose reanchor; skeleton and 3D-box translation; cached geometry offset; source snapshot unchanged; repeated camera projection preserves FOV/aspect; missing live read fallback.");return 0;}catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tracking-test.txt"),"FAIL: "+ex);return 1;}}
            if(args.Contains("--paint-bench")){string result=Art.PaintBench();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"paint-bench.txt"),result);return 0;}
            if(args.Contains("--tung-preview")){string result=Art.TungPreview();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tung-preview.txt"),result);return 0;}
            if(args.Contains("--lighting-test")){using(var engine=new Engine()){System.Threading.Thread.Sleep(3500);string result=engine.LightingTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"lighting-test.txt"),result);return result.StartsWith("PASS")?0:1;}}
            if(args.Contains("--camera-test")){using(var engine=new Engine()){System.Threading.Thread.Sleep(3500);var before=engine.Current;var configuration=new Settings{CameraOverride=true,CameraFov=(int)Math.Max(40,Math.Min(120,before.CameraDegrees+10))};engine.Config=configuration;System.Threading.Thread.Sleep(700);var applied=engine.Current;// Turning the override off is not the same as resetting the value: the FOV and zoom fields
// apply on their own now, so the test has to put them back to stock as well.
            configuration=configuration.Copy();configuration.CameraOverride=false;configuration.CameraFov=90;configuration.CameraZoom=100;engine.Config=configuration;System.Threading.Thread.Sleep(700);var restored=engine.Current;bool pass=before.Ready&&applied.CameraStatus=="Active"&&Math.Abs(restored.CameraDegrees-before.CameraDegrees)<.2;File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"camera-test.txt"),(pass?"PASS":"NOT VERIFIED")+"\r\nBefore="+before.CameraDegrees+" Applied="+applied.CameraDegrees+" Restored="+restored.CameraDegrees+"\r\n"+applied.CameraStatus);return pass?0:1;}}
            if(args.Contains("--diagnose")){using(var engine=new Engine()){System.Threading.Thread.Sleep(4500);Frame f=engine.Current;File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"diagnostic.txt"),DateTime.Now.ToString("O")+"\r\n"+f.Status+"\r\n"+f.Build+"\r\n"+f.Detail+"\r\nReady="+f.Ready+"; entities="+f.EntityCount+"; npcs="+f.NpcCount+"; Hz="+f.Hz.ToString("F1")+"; readMs="+f.ReadMs.ToString("F2")+"\r\nBounds vertices: "+string.Join(",",System.Linq.Enumerable.Take(f.Entities,f.EntityCount).Select(e=>e.Bounds==null?0:e.Bounds.Length))+"\r\nCamera="+f.CameraDegrees+" / "+f.CameraStatus+"\r\nExtra: "+engine.ExtraStatus());}return 0;}
            if(args.Contains("--mouse-service-test")){using(var engine=new Engine()){System.Threading.Thread.Sleep(2600);string result=engine.MouseServiceTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"mouse-service-test.txt"),result);return result.StartsWith("FAIL",StringComparison.Ordinal)?1:0;}}
            if(args.Contains("--mouse-pairs-test")){using(var engine=new Engine()){System.Threading.Thread.Sleep(2600);string result=engine.MousePairsTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"mouse-pairs-test.txt"),result);return 0;}}
            if(args.Contains("--exploit-test")){using(var engine=new Engine()){System.Threading.Thread.Sleep(3000);string result=engine.ExploitTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"exploit-test.txt"),result);return 0;}}
            if(args.Contains("--exploit-stick-test")){using(var engine=new Engine()){System.Threading.Thread.Sleep(3000);string result=engine.ExploitStickTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"exploit-stick-test.txt"),result);return 0;}}
            if(args.Contains("--wallbang-test")){using(var engine=new Engine()){System.Threading.Thread.Sleep(3200);string result=engine.WallbangTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wallbang-test.txt"),result);return 0;}}
            if(args.Contains("--tung-test")){using(var engine=new Engine()){System.Threading.Thread.Sleep(3200);string result=engine.TungTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tung-test.txt"),result);return 0;}}
            if(args.Contains("--tung-dump")){using(var engine=new Engine()){System.Threading.Thread.Sleep(3200);File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tung-dump.txt"),engine.TungDump());}return 0;}
            if(args.Contains("--esp-audit")){using(var engine=new Engine()){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"esp-audit.txt"),engine.EspAudit(8));}return 0;}
            if(args.Contains("--tung-hold")){using(var engine=new Engine()){engine.Config=new Settings{TungAvatar=true,TungArms=true,TungPose=true,TungWeapon=true,Esp=false,NpcEsp=false,ShowWatermark=false};System.Threading.Thread.Sleep(20000);File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tung-hold.txt"),engine.TungStatus());}return 0;}
            if(args.Contains("--overlay-bench"))return OverlayBench(60,20);
            if(args.Contains("--stress-bench"))return OverlayBench(100,200);
            if(args.Contains("--speed-hold-test")){using(var engine=new Engine()){System.Threading.Thread.Sleep(2600);string result=engine.SpeedHoldTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"speed-hold-test.txt"),result);return result.StartsWith("PASS",StringComparison.Ordinal)?0:1;}}
            if(args.Contains("--viewport-test")){using(var engine=new Engine()){System.Threading.Thread.Sleep(2600);string result=engine.ViewportSilentTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"viewport-test.txt"),result);return result.StartsWith("PASS",StringComparison.Ordinal)?0:1;}}
            if(args.Contains("--silent-click-test")){using(var engine=new Engine()){System.Threading.Thread.Sleep(2600);string result=engine.SilentClickTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"silent-click-test.txt"),result);return result.StartsWith("PASS",StringComparison.Ordinal)?0:1;}}
            if(args.Contains("--mouse-redirect-test")){using(var engine=new Engine()){System.Threading.Thread.Sleep(2600);string result=engine.MouseRedirectTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"mouse-redirect-test.txt"),result);return result.StartsWith("PASS",StringComparison.Ordinal)?0:1;}}
            if(args.Contains("--silent-mouse-test")){var client=Process.GetProcessesByName("RobloxPlayerBeta").FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero);if(client==null){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"silent-mouse-test.txt"),"FAIL: Roblox is not running");return 1;}using(var engine=new Engine()){engine.Config=new Settings{SilentAim=true,SilentMode="Mouse",AimNpcs=true,Radius=800};System.Threading.Thread.Sleep(1600);var deadline=DateTime.UtcNow.AddSeconds(6);while(DateTime.UtcNow<deadline&&Native.GetForegroundWindow()!=client.MainWindowHandle){try{Native.Focus(client.MainWindowHandle);}catch{}System.Threading.Thread.Sleep(150);}System.Threading.Thread.Sleep(1200);string result=engine.MouseSilentTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"silent-mouse-test.txt"),result);return result.StartsWith("PASS",StringComparison.Ordinal)?0:1;}}
            if(args.Contains("--hook-test")){using(var engine=new Engine()){engine.Config=new Settings{SilentAim=true,AimNpcs=false};System.Threading.Thread.Sleep(1800);string state=engine.ExtraStatus();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"hook-test.txt"),state);return state.IndexOf("silentHook=True",StringComparison.Ordinal)>=0?0:1;}}
            if(args.Contains("--silent-write-test")){var client=Process.GetProcessesByName("RobloxPlayerBeta").FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero);if(client==null){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"silent-write-test.txt"),"FAIL: Roblox is not running");return 1;}using(var engine=new Engine()){engine.Config=new Settings{SilentAim=true,AimNpcs=false,Radius=800};System.Threading.Thread.Sleep(1600);var deadline=DateTime.UtcNow.AddSeconds(6);while(DateTime.UtcNow<deadline&&Native.GetForegroundWindow()!=client.MainWindowHandle){try{Native.Focus(client.MainWindowHandle);}catch{}System.Threading.Thread.Sleep(150);}System.Threading.Thread.Sleep(1200);string result=engine.SilentWriteTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"silent-write-test.txt"),result);return result.StartsWith("PASS",StringComparison.Ordinal)?0:1;}}
            if(args.Contains("--silent-hold-test")){var client=Process.GetProcessesByName("RobloxPlayerBeta").FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero);if(client==null){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"silent-hold-test.txt"),"FAIL: Roblox is not running");return 1;}using(var engine=new Engine()){engine.Config=new Settings{SilentAim=true,SilentMode="Camera",AimNpcs=true,Radius=800};System.Threading.Thread.Sleep(1600);var deadline=DateTime.UtcNow.AddSeconds(6);while(DateTime.UtcNow<deadline&&Native.GetForegroundWindow()!=client.MainWindowHandle){try{Native.Focus(client.MainWindowHandle);}catch{}System.Threading.Thread.Sleep(150);}System.Threading.Thread.Sleep(1200);string result=engine.SilentHoldTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"silent-hold-test.txt"),result);return result.StartsWith("PASS",StringComparison.Ordinal)?0:1;}}
            if(args.Contains("--silent-persist-test")){var client=Process.GetProcessesByName("RobloxPlayerBeta").FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero);if(client==null){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"silent-persist-test.txt"),"FAIL: Roblox is not running");return 1;}using(var engine=new Engine()){engine.Config=new Settings{SilentAim=true,AimNpcs=false,Radius=800};System.Threading.Thread.Sleep(1600);var deadline=DateTime.UtcNow.AddSeconds(6);while(DateTime.UtcNow<deadline&&Native.GetForegroundWindow()!=client.MainWindowHandle){try{Native.Focus(client.MainWindowHandle);}catch{}System.Threading.Thread.Sleep(150);}System.Threading.Thread.Sleep(1200);string result=engine.SilentPersistTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"silent-persist-test.txt"),result);return result.StartsWith("PASS",StringComparison.Ordinal)?0:1;}}
            if(args.Contains("--aim-hold-test")){var client=Process.GetProcessesByName("RobloxPlayerBeta").FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero);if(client==null){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"aim-hold-test.txt"),"FAIL: Roblox is not running");return 1;}using(var engine=new Engine()){engine.Config=new Settings{Aim=true,Bind=0x10,Mode="Smooth",Smooth=45,AimNpcs=true,Esp=false};System.Threading.Thread.Sleep(1600);var deadline=DateTime.UtcNow.AddSeconds(6);while(DateTime.UtcNow<deadline&&Native.GetForegroundWindow()!=client.MainWindowHandle){try{Native.Focus(client.MainWindowHandle);}catch{}System.Threading.Thread.Sleep(150);}System.Threading.Thread.Sleep(600);Native.KeyState(0x10,true);string trace="";double worst=0;for(int i=0;i<16;i++){System.Threading.Thread.Sleep(200);string line=engine.AimTelemetry();trace+=line+"\r\n";double now=engine.AimError;if(now!=double.MaxValue&&now>worst)worst=now;}double error=engine.AimError;bool locked=engine.AimLocked;Native.KeyState(0x10,false);if(worst>0&&(double.IsInfinity(error)||error==double.MaxValue))error=worst;string result=(locked||error<12?"PASS":"FAIL")+": smooth hold error="+(double.IsNaN(error)||double.IsInfinity(error)?"none":error.ToString("F1")+" px")+"; worst="+worst.ToString("F1")+"; locked="+locked+"\r\n"+trace;File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"aim-hold-test.txt"),result);return result.StartsWith("PASS",StringComparison.Ordinal)?0:1;}}
            if(args.Contains("--camera-hold-test")){var client=Process.GetProcessesByName("RobloxPlayerBeta").FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero);if(client==null){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"camera-hold-test.txt"),"FAIL: Roblox is not running");return 1;}using(var engine=new Engine()){System.Threading.Thread.Sleep(1800);var deadline=DateTime.UtcNow.AddSeconds(6);while(DateTime.UtcNow<deadline&&Native.GetForegroundWindow()!=client.MainWindowHandle){try{Native.Focus(client.MainWindowHandle);}catch{}System.Threading.Thread.Sleep(150);}System.Threading.Thread.Sleep(700);string result=engine.CameraHoldTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"camera-hold-test.txt"),result);return result.StartsWith("PASS",StringComparison.Ordinal)?0:1;}}
            if(args.Contains("--camera-delta-test")){var client=Process.GetProcessesByName("RobloxPlayerBeta").FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero);if(client==null){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"camera-delta-test.txt"),"FAIL: Roblox is not running");return 1;}using(var engine=new Engine()){System.Threading.Thread.Sleep(1800);var deadline=DateTime.UtcNow.AddSeconds(6);while(DateTime.UtcNow<deadline&&Native.GetForegroundWindow()!=client.MainWindowHandle){try{Native.Focus(client.MainWindowHandle);}catch{}System.Threading.Thread.Sleep(150);}System.Threading.Thread.Sleep(900);string result=engine.CameraDeltaTest();File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"camera-delta-test.txt"),result);return result.StartsWith("FAIL",StringComparison.Ordinal)?1:0;}}
            if(args.Contains("--aim-test")){var client=Process.GetProcessesByName("RobloxPlayerBeta").FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero);if(client==null){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"aim-test.txt"),"FAIL: Roblox is not running");return 1;}using(var engine=new Engine()){var cfg=new Settings{RageAim=true,RageFov=800,RageAutoFire=false,AimNpcs=true,Esp=false};engine.Config=cfg;System.Threading.Thread.Sleep(1600);var deadline=DateTime.UtcNow.AddSeconds(6);while(DateTime.UtcNow<deadline&&Native.GetForegroundWindow()!=client.MainWindowHandle){try{Native.Focus(client.MainWindowHandle);}catch{}System.Threading.Thread.Sleep(150);}string trace="";for(int i=0;i<16;i++){System.Threading.Thread.Sleep(200);trace+=engine.AimTelemetry()+"\r\n";}double error=engine.AimError;bool locked=engine.AimLocked;string result=(locked||error<12?"PASS":"FAIL")+": rage lock error="+(double.IsNaN(error)?"none":error.ToString("F1")+" px")+"; locked="+locked+"; target seen="+(error!=double.MaxValue)+"\r\n"+trace;File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"aim-test.txt"),result);return result.StartsWith("PASS",StringComparison.Ordinal)?0:1;}}
            if(!args.Contains("--render-preview")&&!args.Contains("--legacy-ui")){bool owner;using(var mutex=new System.Threading.Mutex(true,"Local\\616WARE.ControlCenter",out owner)){if(!owner)return 0;
                // Real launches start the offset refresh here so its network time runs while WPF
                // and WebView2 come up. Test flags stay offline and deterministic.
                if(args.Length==0||(args.Length==1&&(args[0]=="--kernel-mode"||args[0]=="--usermode")))Offsets.Begin();
                var webApp=new Application();webApp.ShutdownMode=ShutdownMode.OnMainWindowClose;webApp.DispatcherUnhandledException+=delegate(object sender,DispatcherUnhandledExceptionEventArgs e){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"webview-error.txt"),e.Exception.ToString());e.Handled=true;webApp.Shutdown(1);};string mode=args.FirstOrDefault()??"";
                // No test flag means a normal launch: ask which transport before the panel opens.
                if(mode.Length==0){
                    webApp.ShutdownMode=ShutdownMode.OnExplicitShutdown;
                    int pick=Launcher.Choose();
                    if(pick<0){webApp.Shutdown();return 0;}
                    mode=pick==1?"--kernel-mode":"--usermode";
                    webApp.ShutdownMode=ShutdownMode.OnMainWindowClose;
                }
                return webApp.Run(new WebHost(mode));}}
            bool owned;using(var mutex=new System.Threading.Mutex(true,"Local\\616WARE.ControlCenter",out owned)){if(!owned)return 0;
                var app=new Application();app.ShutdownMode=ShutdownMode.OnMainWindowClose;
                app.DispatcherUnhandledException+=delegate(object sender,DispatcherUnhandledExceptionEventArgs e){Directory.CreateDirectory(Settings.Folder);File.WriteAllText(Path.Combine(Settings.Folder,"error.log"),e.Exception.ToString());MessageBox.Show(e.Exception.Message,"616WARE");e.Handled=true;app.Shutdown(1);};
                try{Window w;using(var stream=File.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Main.xaml")))w=(Window)XamlReader.Load(stream);app.MainWindow=w;
                    using(var control=new Controller(w)){if(args.Contains("--render-preview")){w.Loaded+=delegate{w.Dispatcher.BeginInvoke(new Action(()=>{w.UpdateLayout();var bitmap=new RenderTargetBitmap((int)w.ActualWidth,(int)w.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(w);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var f=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview.png")))encoder.Save(f);RenderAngles();w.Close();}),DispatcherPriority.ApplicationIdle);};}app.Run(w);}return 0;
                }catch(Exception ex){Directory.CreateDirectory(Settings.Folder);File.WriteAllText(Path.Combine(Settings.Folder,"error.log"),ex.ToString());MessageBox.Show(ex.Message,"616WARE startup");return 1;}
            }
        }
        // The layered overlay is the number that matters, and a RenderTargetBitmap is not it: an
        // empty 1920x1080 render costs most of a frame on its own, so RTB timings were measuring
        // the wrong machine. This bench shows the production window, feeds it a synthetic full
        // server at the real repaint cadence, and reports the intervals the compositor actually
        // delivered plus the painter's own RenderMs.
        static int OverlayBench(int players,int npcs){
            var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            // Bench the window the app actually ships. The software layered path is still
            // reachable through the setting, but a bench that measures it by default reports a
            // frame rate nobody runs.
            var overlay=new Overlay(true);
            int width=1920,height=1080;
            var frame=Art.BenchFrame(width,height,players,npcs,1400,616);
            var config=new Settings{NpcEsp=true,VisualChecks=true};
            overlay.Drawing.KeyMode=overlay.ForceAliased;
            overlay.Drawing.Config=config;overlay.Drawing.Frame=frame;
            overlay.Left=0;overlay.Top=0;overlay.Width=width;overlay.Height=height;
            overlay.Show();
            var intervals=new System.Collections.Generic.List<double>();
            long last=0;int ticks=0;bool done=false;
            var paint=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(4)};
            paint.Tick+=delegate{
                frame.Stamp=Stopwatch.GetTimestamp();
                overlay.Drawing.Frame=frame;
                overlay.Drawing.InvalidateVisual();
                if(++ticks>900)paint.Stop();
            };
            EventHandler onFrame=null;
            onFrame=delegate{
                long now=Stopwatch.GetTimestamp();
                if(last!=0)intervals.Add((now-last)*1000.0/Stopwatch.Frequency);
                last=now;
                if(intervals.Count<200||done)return;
                done=true;paint.Stop();
                CompositionTarget.Rendering-=onFrame;
                intervals.Sort();
                double sum=0;foreach(double value in intervals)sum+=value;
                double mean=sum/intervals.Count;
                string result="overlay "+width+"x"+height+" Â· "+players+" players + "+npcs+" NPCs + 1400 parts\r\n"+
                    "delivered frames   = "+intervals.Count+"\r\n"+
                    "route              = "+(overlay.Mode==1?"dwm glass":overlay.Mode==2?"colour key":"software layered")+"\r\n"+
                    "hardware           = "+(overlay.Hardware?"on":"off")+" key="+(overlay.KeyReady?"accepted":"rejected "+(overlay.KeyError.Length>0?overlay.KeyError:"unknown"))+"\r\n"+
                    "frame interval     = "+mean.ToString("F2")+" ms mean ("+(1000/mean).ToString("F1")+" fps), p50="+intervals[intervals.Count/2].ToString("F2")+" ms, p95="+intervals[(int)(intervals.Count*.95)].ToString("F2")+" ms\r\n"+
                    "painter RenderMs   = "+overlay.Drawing.RenderMs.ToString("F2")+" ms\r\n"+
                    "painter RenderHz   = "+overlay.Drawing.RenderHz.ToString("F1")+"\r\n"+
                    "drawn entities     = "+frame.EntityCount+" players + "+frame.NpcCount+" NPCs";
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,players>60?"stress-bench.txt":"overlay-bench.txt"),result);
                overlay.Close();
                app.Shutdown();
            };
            CompositionTarget.Rendering+=onFrame;
            paint.Start();
            app.Run();
            return 0;
        }
        static void RenderAngles(){var panel=new StackPanel{Orientation=Orientation.Horizontal,Width=1020,Height=430,Background=Brushes.Black};foreach(double pitch in new[]{-80.0,0,80}){var column=new StackPanel{Width=340};column.Children.Add(new TextBlock{Text="Pitch "+pitch+"Â°",Foreground=Brushes.White,Height=30,HorizontalAlignment=HorizontalAlignment.Center});column.Children.Add(new Art{Preview=true,PreviewPitch=pitch,Width=340,Height=400,Config=new Settings{Accent="#D85C68",Skeleton=true,Fill=true}});panel.Children.Add(column);}panel.Measure(new Size(1020,430));panel.Arrange(new Rect(0,0,1020,430));panel.UpdateLayout();var bitmap=new RenderTargetBitmap(1020,430,96,96,PixelFormats.Pbgra32);bitmap.Render(panel);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"angle-check.png")))encoder.Save(stream);}
        static int InspectPointers(){var log=new System.Text.StringBuilder();try{using(var p=Process.GetProcessesByName("RobloxPlayerBeta").First()){using(var m=new Memory(p.Id)){
            long baseAddress=p.MainModule.BaseAddress.ToInt64();log.AppendLine("Client: "+p.MainModule.FileName);long fake=m.Ptr(baseAddress+0x8f64f10),visual=m.Ptr(baseAddress+0x8a07518);log.AppendLine("Fake: 0x"+fake.ToString("X")+" Visual: 0x"+visual.ToString("X"));
            foreach(long parent in new[]{fake,visual}){for(int offset=0;offset<0xD00;offset+=8){try{long candidate=m.Ptr(parent+offset);if(candidate<0x10000||candidate>0x7FFFFFFFFFFF)continue;string cls=m.Class(candidate);if(cls.Length>0)log.AppendLine((parent==fake?"Fake":"Visual")+"+0x"+offset.ToString("X")+" class="+cls+" name="+m.Name(candidate)+" pointer=0x"+candidate.ToString("X"));}catch{}}}
            try{long vf=m.Ptr(visual+0xaf0);log.AppendLine("Visual fake=0x"+vf.ToString("X")+" real=0x"+m.Ptr(vf+0x1f8).ToString("X"));}catch(Exception ex){log.AppendLine(ex.Message);}
            foreach(int off in new[]{0x1e8,0x1f0,0x1f8,0x200,0x208}){try{long dm=m.Ptr(fake+off);log.AppendLine("fake+"+off.ToString("X")+" = 0x"+dm.ToString("X"));foreach(int field in new[]{0x18,0x60,0x68,0x70}){try{log.AppendLine("  dm+"+field.ToString("X")+" = 0x"+m.Ptr(dm+field).ToString("X"));}catch(Exception ex){log.AppendLine("  "+ex.Message);}}
                try{log.AppendLine("  class="+m.Class(dm)+" name="+m.Name(dm)+" children="+m.Children(dm).Count);}catch(Exception ex){log.AppendLine("  "+ex.Message);}
            }catch(Exception ex){log.AppendLine(ex.Message);}}
        }}}catch(Exception ex){log.AppendLine(ex.Message);}File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"pointer-check.txt"),log.ToString());return 0;}
        static int SelfTest(){try{
            float[] m={1,0,0,0,0,1,0,0,0,0,1,0,0,0,1,0};P2 p;
            if(!Engine.Project(new V3(0,0,5),m,1920,1080,out p)||p.X!=960||p.Y!=540)throw new Exception("Projection center failed");
            if(Engine.Project(new V3(0,0,-1),m,1920,1080,out p))throw new Exception("Behind-camera rejection failed");
            if(Engine.Project(new V3(float.NaN,0,1),m,1920,1080,out p))throw new Exception("Non-finite rejection failed");
            var corners=Engine.Corners(new V3(0,0,0),new V3(2,4,2),new float[]{1,0,0,0,1,0,0,0,1});if(corners.Length!=8||corners.Min(c=>c.Y)!=-2||corners.Max(c=>c.Y)!=2)throw new Exception("World-space bounds failed");
            foreach(double pitch in new[]{-80.0,0,80}){P2 min,max;var matrix=Art.PreviewMatrix(25,pitch,1000,800);if(!Engine.ScreenBounds(corners,matrix,1000,800,out min,out max)||max.X<=min.X||max.Y<=min.Y)throw new Exception("Steep-angle projection failed: "+pitch);}
            P2 firstMin,firstMax,secondMin,secondMax;var flat=Art.PreviewMatrix(0,0,1000,800);Engine.ScreenBounds(corners,flat,1000,800,out firstMin,out firstMax);var moved=Engine.Corners(new V3(2,0,0),new V3(2,4,2),new float[]{1,0,0,0,1,0,0,0,1});Engine.ScreenBounds(moved,flat,1000,800,out secondMin,out secondMax);if(secondMin.X<=firstMin.X)throw new Exception("Bounds did not follow target translation");
            if(Marshal.SizeOf(typeof(Native.Input))!=40)throw new Exception("x64 INPUT layout is incorrect");
            if(Math.Abs(Engine.FireInterval(18,1,60)-1.0/18)>1e-9||Math.Abs(Engine.FireInterval(30,10,60)-1.0/60)>1e-9||Engine.FireInterval(int.MaxValue,int.MaxValue,int.MaxValue)<1.0/120)throw new Exception("Fire pacing cap failed");
            var winter=new Settings{FireRateCap=999,RageDistance=-1,RagePriority="invalid",RagePart="invalid"};winter.Normalize();
            if(winter.FireRateCap!=120||winter.RageDistance!=50||winter.RagePriority!="Crosshair"||winter.RagePart!="Head")throw new Exception("Rage settings bounds failed");
            var rig=new Entity{Head=new V3(1,5,2),Root=new V3(1,1,2)};
            if(Engine.AimPoint(rig,true,new Settings{RagePart="Torso"}).Y!=3||Engine.AimPoint(rig,true,new Settings{RagePart="Root"}).Y!=1)throw new Exception("Rage part selection failed");
            double extent60=10,extent144=10;for(int i=0;i<60;i++)extent60=Art.SmoothExtent(extent60,20,1.0/60,100);for(int i=0;i<144;i++)extent144=Art.SmoothExtent(extent144,20,1.0/144,100);
            if(Math.Abs(extent60-extent144)>.00001||Art.SmoothExtent(10,20,.2,100)!=20||Art.SmoothExtent(10,20,.01,0)!=20)throw new Exception("Frame-independent ESP settling failed");
            var tungStandalone=new Settings{Esp=false,NpcEsp=false,Aim=false,RageAim=false,SilentAim=false,SoundEsp=false,TungNpcs=true};
            if(!tungStandalone.WantsNpcScan||!tungStandalone.WantsTungOverlay)throw new Exception("Standalone Tung wiring failed");
            tungStandalone.TungNpcs=false;tungStandalone.TungAvatar=true;
            if(!tungStandalone.WantsTungOverlay||tungStandalone.WantsNpcScan)throw new Exception("Local Tung dependencies failed");
            var lead=Engine.LimitedLead(new V3(10000,0,0),200,12);if(Math.Abs(lead.Length-12)>.001)throw new Exception("Prediction cap failed");
            if(Engine.LimitedLead(new V3(float.NaN,0,0),100,12).Length!=0)throw new Exception("Invalid prediction accepted");
            double gentle=Engine.Response(new Settings{AimCurve="Gentle"},.01,.05),responsive=Engine.Response(new Settings{AimCurve="Responsive"},.01,.05);
            if(gentle<=0||responsive>=1||gentle>=responsive)throw new Exception("Response curve failed");
            var fine=new Settings{AimHorizontal=-1,AimVertical=300,SilentPart="Root",SilentLead=999,SilentDistance=0};fine.Normalize();
            if(fine.AimHorizontal!=0||fine.AimVertical!=100||fine.SilentPart!="Root"||fine.SilentLead!=200||fine.SilentDistance!=50)throw new Exception("Fine control bounds failed");
            // Silent v2 and exploit v2 bounds, plus the config-file round trip the panel uses.
            var hex=new Settings{SilentFov=5000,SilentMode="Nonsense",SilentPart="Nonsense",SilentPriority="Nonsense",SilentPing=9999,SpeedMode="Nonsense",JumpMode="Nonsense",TeleportKey=45,TeleportDistance=999,UiTheme="Nonsense"};
            hex.Normalize();
            if(hex.SilentFov!=900||hex.SilentMode!="Mouse"||hex.SilentPart!="Head"||hex.SilentPriority!="Crosshair"||hex.SilentPing!=400||hex.SpeedMode!="Velocity"||hex.JumpMode!="Velocity"||hex.TeleportKey!=86||hex.TeleportDistance!=100||hex.UiTheme!="Hex")throw new Exception("Hex settings bounds failed");
            var voidBounds=new Settings{VoidDepth=9999,VoidHold=1,VoidInterval=1};voidBounds.Normalize();
            if(voidBounds.VoidDepth!=1500||voidBounds.VoidHold!=40||voidBounds.VoidInterval!=200)throw new Exception("Void bounds failed");
            string configProbePath=Path.Combine(Path.GetTempPath(),"616ware-config-probe.xml");
            var configSaved=new Settings{SilentFov=321,SilentMode="Auto",SpeedMode="Property",TeleportKey=70,AimAcquireMs=120};
            configSaved.SaveTo(configProbePath);
            var reloaded=Settings.LoadFrom(configProbePath);
            File.Delete(configProbePath);
            if(reloaded.SilentFov!=321||reloaded.SilentMode!="Auto"||reloaded.SpeedMode!="Property"||reloaded.TeleportKey!=70||reloaded.AimAcquireMs!=120)throw new Exception("Config file round trip failed: fov="+reloaded.SilentFov+" mode="+reloaded.SilentMode+" speed="+reloaded.SpeedMode+" key="+reloaded.TeleportKey+" acquire="+reloaded.AimAcquireMs);
            var probe=new Settings{HitboxScale=900,CameraType="Bogus",RaycastOrigin="Bogus",CpuPriority="Bogus",CameraZoom=900,JetpackForce=0,GravityV=900};probe.Normalize();
            if(probe.HitboxScale!=500||probe.CameraType!="Custom"||probe.RaycastOrigin!="Camera"||probe.CpuPriority!="Default"||probe.CameraZoom!=250||probe.JetpackForce!=5||probe.GravityV!=500)throw new Exception("Extended settings bounds failed");
            V3 ragePoint=Engine.AimPoint(new Entity{Head=new V3(1,5,2),HeadTop=6,Root=new V3(1,0,2)},true,new Settings{RageOffset=1,RageHeight=3});
            if(Math.Abs(ragePoint.Y-5)>1e-3||Math.Abs(ragePoint.X-1)>1e-3)throw new Exception("Rage aim point is not above the head");
            byte[] anchor=Engine.RotationBytes(new V3(0,0,-1)),current=Engine.RotationBytes(new V3(1,0,0));if(anchor==null||current==null)throw new Exception("Camera rotation build failed");double yawDelta=Engine.Heading(current)-Engine.Heading(anchor);while(yawDelta>Math.PI)yawDelta-=Math.PI*2;while(yawDelta< -Math.PI)yawDelta+=Math.PI*2;byte[] tracked=(byte[])anchor.Clone();Engine.RotateY(tracked,yawDelta*180/Math.PI);if(Math.Abs(Engine.Heading(tracked)-Engine.Heading(current))>1e-3||Math.Abs(BitConverter.ToSingle(tracked,16)-1)>1e-4)throw new Exception("Anti-recoil yaw tracking failed");
            if(!Engine.ValidRotation(Engine.RotationBytes(new V3(0,0,-1)))||!Engine.ValidRotation(tracked))throw new Exception("CFrame orthonormal guard rejected a valid rotation");
            byte[] sheared=(byte[])anchor.Clone();Buffer.BlockCopy(BitConverter.GetBytes(2f),0,sheared,0,4);if(Engine.ValidRotation(sheared))throw new Exception("CFrame orthonormal guard accepted a sheared rotation");
            var smooth=new Settings{Mode="Smooth",Smooth=65};double residual=0,error=250;for(int i=0;i<1800;i++){int step=Engine.Correction(error,smooth,1.0/360,ref residual);if(Math.Abs(residual)>.501||Math.Abs(step)>smooth.AimStepLimit)throw new Exception("Correction boundedness failed");error-=step;if(error< -smooth.AimDeadzone)throw new Exception("Correction overshoot");}if(Math.Abs(error)>smooth.AimDeadzone)throw new Exception("Smooth convergence failed");residual=.4;if(Engine.Correction(1,smooth,.02,ref residual)!=0||residual!=0)throw new Exception("Dead-zone reset failed");for(int i=0;i<100;i++)Engine.Correction(100000,smooth,.02,ref residual);if(Math.Abs(residual)>.501)throw new Exception("Residual accumulated under saturation");
            var settings=new Settings{Rate=9999,Bind=119,Radius=-20};settings.Normalize();if(settings.Rate!=240||settings.Bind!=2||settings.Radius!=25)throw new Exception("Settings bounds failed");
            if(settings.MaxDistance!=1000||settings.SilentHold<2||settings.SilentMode!="Mouse")throw new Exception("New settings defaults failed");
            var mode=new Settings{SilentMode="Nonsense"};mode.Normalize();if(mode.SilentMode!="Mouse")throw new Exception("Silent mode bounds failed");
            var viewportMode=new Settings{SilentMode="Viewport"};viewportMode.Normalize();if(viewportMode.SilentMode!="Viewport")throw new Exception("Viewport selection was not preserved");
            var wall=new MapPart{Center=new V3(0,0,5),Half=new V3(2,2,.5f),Ax0=1,Ax4=1,Ax8=1};
            var sight=new Frame{Eye=new V3(0,0,0),Map=new MapData{Parts=new[]{wall},Count=1}};
            if(Engine.HasLineOfSight(sight,new V3(0,0,10)))throw new Exception("Visibility accepted a wall");
            if(!Engine.HasLineOfSight(sight,new V3(10,0,10)))throw new Exception("Visibility rejected a clear ray");
            // Indeterminate map data is deliberately permissive: "cannot check" must not read as
            // "blocked", or every visibility gate refuses everything until the first scan lands.
            sight.Map=new MapData();if(!Engine.HasLineOfSight(sight,new V3(0,0,10)))throw new Exception("Visibility rejected an unavailable map");
            using(var luaEngine=new Engine()){string output,luaError;bool ok=luaEngine.RunLua("local t={2,3,4} local n=0 for _,v in ipairs(t) do n=n+math.floor(v/2) end log('sum='..n) local count=0 for _ in ipairs(players()) do count=count+1 end log('players='..count)",out output,out luaError);if(!ok||output.IndexOf("sum=4",StringComparison.Ordinal)<0||output.IndexOf("players=",StringComparison.Ordinal)<0)throw new Exception("Lua bridge failed: "+luaError+" "+output);}
            var serializer=new System.Xml.Serialization.XmlSerializer(typeof(Settings));using(var stream=new MemoryStream()){serializer.Serialize(stream,settings);stream.Position=0;var restored=(Settings)serializer.Deserialize(stream);if(restored.Rate!=240||restored.Bind!=2)throw new Exception("Profile serialization failed");}
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"self-test.txt"),"PASS: Tung standalone dependencies; bounded prediction; response curves; fine-control bounds; fire pacing; rage body selection; projection center; behind-camera rejection; invalid coordinates; 8-corner world bounds; +/-80-degree views; target translation; smooth-controller convergence; dead-zone reset; bounded corrections; no residual windup; x64 INPUT ABI; camera yaw tracking; CFrame orthonormal guard; settings bounds; silent mode bounds; new defaults; Lua bridge; profile round-trip.");return 0;
        }catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"self-test.txt"),"FAIL: "+ex);return 1;}}
    }
}


