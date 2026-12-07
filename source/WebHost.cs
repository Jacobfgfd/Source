using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Sixteen {
    sealed class WebHost : Window {
        WebView2 view=new WebView2();Engine engine=new Engine();Overlay overlay;Settings config;Art preview=new Art{Preview=true,Width=320,Height=430};JavaScriptSerializer json=new JavaScriptSerializer();DispatcherTimer timer,paintTimer;HwndSource source;IntPtr handle;bool ready,previewDirty=true,closing,capturing,luaBusy,fontsSent;int slot=1,menuKey=45,panicKey;double appliedZoom=1;DateTime lastPreview=DateTime.MinValue;string testMode;
        static readonly Dictionary<string,string> Map=new Dictionary<string,string>{{"aim.on","Aim"},{"aim.response","Mode"},{"aim.smooth","Smooth"},{"aim.part","AimPart"},{"aim.key","Bind"},{"aim.sticky","Sticky"},{"aim.team","TeamCheck"},{"aim.priority","Priority"},{"aim.minHp","MinHealth"},{"aim.circle","Fov"},{"aim.fov","Radius"},{"aim.dist","MaxDistance"},{"esp.on","Esp"},{"esp.box","Boxes"},{"esp.shape","BoxStyle"},{"esp.outline","Outlines"},{"esp.fill","Fill"},{"esp.fillA","FillOpacity"},{"esp.corner","CornerLength"},{"esp.line","Thickness"},{"esp.name","Names"},{"esp.namePos","NamePosition"},{"esp.distance","Distance"},{"esp.bar","Health"},{"esp.hp","HealthText"},{"esp.hpPos","HealthPosition"},{"esp.text","TextSize"},{"cam.override","CameraOverride"},{"cam.fov","CameraFov"},{"ui.accent","Accent"}};
        // The panel used to be a layered window so the transparent HTML could show its own
        // silhouette. A layered window never hands hit testing to the WebView2 child HWND, so
        // every click landed on nothing — that is why the panel could not be used. The window is
        // opaque now and the hexagon is cut with a real window region, which the OS hit-tests.
        public WebHost(string mode){testMode=mode;Title="616WARE";Topmost=true;Width=880;Height=Math.Round(SystemParameters.WorkArea.Height*0.95);MinWidth=720;MinHeight=760;WindowStartupLocation=WindowStartupLocation.CenterScreen;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanResize;
            Background=new SolidColorBrush(Color.FromRgb(0x07,0x0d,0x0c));Content=view;UseLayoutRounding=true;SnapsToDevicePixels=true;
            // Real launches refresh the offset table first, so every read below uses the
            // values for the client that is actually installed. The fetch was started in Main
            // before WPF came up, so this usually returns immediately. Harnesses skip it.
            if(testMode.Length==0||testMode=="--kernel-mode"||testMode=="--usermode"){Offsets.Begin();Offsets.Wait(5000);}
            config=LoadActive();
            // The launcher's pick wins over whatever the saved config said, so the transport on
            // screen is the one that was chosen this run.
            if(testMode=="--kernel-mode"){config.KernelMode=true;config.KernelAutoLoad=true;}
            else if(testMode=="--usermode"){config.KernelMode=false;config.KernelAutoLoad=false;}
            config.Aim=false;config.CameraOverride=config.SpeedEnabled=config.FlyEnabled=config.NoclipEnabled=false;Neutralize(config);config.Normalize();engine.Config=config.Copy();
            overlay=new Overlay(true){ForceColorKey=true};overlay.Drawing.KeyMode=true;overlay.Drawing.FreshTracking=engine.Tracking;overlay.Drawing.FreshMatrix=engine.FreshMatrix;
            if(GameRunning())ShowActivated=false;
            // "Kernel option when it loads": the saved config decides, so a session that was
            // left on kernel mode comes back up on kernel mode.
            try{
                if(config.KernelAutoLoad){
                    if(Kdrv.Open()){
                        int pid=0;
                        try{
                            var found=Process.GetProcessesByName("RobloxPlayerBeta");
                            var pick=found.FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero);
                            if(pick==null&&found.Length>0)pick=found[0];
                            if(pick!=null)pid=pick.Id;
                        }catch{}
                        if(pid!=0&&config.KernelMode)Kdrv.Bind(pid);
                    }
                }
            }catch{}
            PreviewMouseDown+=delegate{if(!IsActive)Activate();};
            engine.Toast+=delegate(string text){if(Dispatcher.CheckAccess())Post(new{type="toast",text=text});else Dispatcher.Invoke(new Action(()=>Post(new{type="toast",text=text})));};
            SourceInitialized+=delegate{handle=new WindowInteropHelper(this).Handle;source=HwndSource.FromHwnd(handle);source.AddHook(Hook);ApplyRegion();RegisterMenu(45);RegisterPanic(config.PanicKey);Native.RegisterHotKey(handle,2,0x4000,119);Dispatcher.BeginInvoke(new Action(StartOverlay));};
            SizeChanged+=delegate{ApplyRegion();};
            DpiChanged+=delegate{Dispatcher.BeginInvoke(new Action(ApplyRegion));};
            Loaded+=delegate{EnsureMenu();};StateChanged+=delegate{ApplyRegion();EnsureMenu();};
            Closing+=delegate{if(closing)return;closing=true;if(timer!=null)timer.Stop();if(paintTimer!=null)paintTimer.Stop();CompositionTarget.Rendering-=Render;Native.UnregisterHotKey(handle,1);Native.UnregisterHotKey(handle,2);try{SaveActive();}catch{}engine.Dispose();overlay.Close();view.Dispose();};
        }
        // Rounded rectangle, matching the panel's 10 px CSS radius. Coordinates are physical
        // pixels from GetWindowRect, so a DPI change only needs another call.
        void ApplyRegion(){
            if(handle==IntPtr.Zero)return;
            Native.Rect r;
            if(!Native.GetWindowRect(handle,out r))return;
            int width=r.Right-r.Left,height=r.Bottom-r.Top;
            if(width<64||height<64)return;
            int radius=Math.Max(10,Math.Min(34,(int)Math.Round(Math.Min(width,height)*0.024)));
            IntPtr region=Native.CreateRoundRectRgn(0,0,width+1,height+1,radius*2,radius*2);
            // SetWindowRgn takes ownership on success; a failed call leaves the old shape alone.
            if(region!=IntPtr.Zero)Native.SetWindowRgn(handle,region,true);
        }
        bool webStarted;
        async void EnsureMenu(){if(webStarted||!IsLoaded||WindowState==WindowState.Minimized)return;webStarted=true;await Initialize();}
        // A new ui.html behind an old disk cache is a panel that looks unchanged. Wipe the
        // profile whenever the page file moves, and only then.
        static void BustUiCache(){
            try{
                string cache=Path.Combine(Settings.Folder,"webview");
                string page=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ui.html");
                if(!File.Exists(page))return;
                string stamp=File.GetLastWriteTimeUtc(page).Ticks.ToString(CultureInfo.InvariantCulture);
                string marker=Path.Combine(cache,"ui-stamp.txt");
                string previous=File.Exists(marker)?File.ReadAllText(marker):"";
                if(previous==stamp)return;
                try{Directory.Delete(cache,true);}catch{}
                Directory.CreateDirectory(cache);
                File.WriteAllText(marker,stamp);
            }catch{}
        }
        async Task Initialize(){try{BustUiCache();var environment=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Settings.Folder,"webview"));await view.EnsureCoreWebView2Async(environment);
            try{view.DefaultBackgroundColor=System.Drawing.Color.Transparent;}catch{}
            view.CoreWebView2.WebMessageReceived+=Message;view.CoreWebView2.NewWindowRequested+=delegate(object s,CoreWebView2NewWindowRequestedEventArgs e){e.Handled=true;};view.CoreWebView2.NavigationStarting+=delegate(object s,CoreWebView2NavigationStartingEventArgs e){if(!e.Uri.StartsWith("https://616ware.local/",StringComparison.OrdinalIgnoreCase))e.Cancel=true;};view.CoreWebView2.SetVirtualHostNameToFolderMapping("616ware.local",AppDomain.CurrentDomain.BaseDirectory,CoreWebView2HostResourceAccessKind.DenyCors);
            view.Source=new Uri("https://616ware.local/ui.html?v="+DateTime.UtcNow.Ticks);}catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"webview-error.txt"),ex.ToString());MessageBox.Show(ex.Message,"616WARE");Close();}}
        void StartOverlay(){overlay.Drawing.LocalBox=engine.LiveLocalBounds;overlay.Drawing.Hand=engine.TungHand;overlay.Drawing.LocalReformed=engine.LocalReformed;overlay.Show();overlay.Hide();
            overlay.Drawing.KeyMode=overlay.ForceAliased;

            // 60 Hz fallback. The overlay is normally driven by the frame stamp below, so a
            // tick that finds no new frame costs one comparison instead of a full repaint.
            paintTimer=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(16)};
            paintTimer.Tick+=delegate{Render(null,EventArgs.Empty);};
            paintTimer.Start();timer=new DispatcherTimer(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(100)};timer.Tick+=Tick;timer.Start();}
        void Post(object message){if(ready&&!closing)view.CoreWebView2.PostWebMessageAsJson(json.Serialize(message));}
        // --- Kernel bridge -----------------------------------------------------
        int GamePid(){
            try{
                var list=Process.GetProcessesByName("RobloxPlayerBeta");
                var pick=list.FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero)??list.FirstOrDefault();
                return pick==null?0:pick.Id;
            }catch{return 0;}
        }
        void PostKernel(string note){
            Post(new{type="kernel",live=Kdrv.Live,status=Kdrv.Status,detail=Kdrv.Detail,pid=Kdrv.Pid,
                     image=Kdrv.DriverPresent,path=Kdrv.DriverPath,summary=Kdrv.Summary(),note=note??""});
        }
        void HandleKernel(string id){
            string note="";
            try{
                if(id=="kernel.status"){PostKernel("");return;}
                if(id=="kernel.install"){
                    string message;
                    bool ok=Kdrv.Install(out message);
                    note=message;
                    if(ok){int pid=GamePid();if(pid!=0)Kdrv.Bind(pid);}
                }else if(id=="kernel.uninstall"){
                    string message;Kdrv.Uninstall(out message);note=message;
                }else if(id=="kernel.attach"){
                    if(!Kdrv.Open())note=Kdrv.Detail;
                    else{
                        int pid=GamePid();
                        if(pid==0)note="No game process found. Start the client first.";
                        else if(Kdrv.Bind(pid))note="Kernel reads are live on pid "+pid+".";
                        else note=Kdrv.Detail;
                    }
                }else if(id=="kernel.detach"){
                    Kdrv.Close();note="Kernel bridge closed. Back on user-mode reads.";
                }else if(id=="kernel.elevate"){
                    var psi=new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,"--kernel-elevated");
                    psi.UseShellExecute=true;psi.Verb="runas";
                    Process.Start(psi);
                    Close();return;
                }
            }catch(Exception ex){note=ex.Message;}
            PostKernel(note);
        }
        // --- Config library -------------------------------------------------
        // Unlimited named configs, one file each, plus an active.txt pointer so the panel
        // reopens on the config that was last used. Nothing here is capped at three slots.
        string activeConfig="default";
        static string SafeConfigName(string name){
            if(string.IsNullOrEmpty(name))return "";
            var text=new StringBuilder();
            foreach(char c in name.Trim()){
                if(char.IsLetterOrDigit(c)||c=='-'||c=='_'||c==' '||c=='.')text.Append(c);
                if(text.Length>=48)break;
            }
            return text.ToString().Trim().Trim('.');
        }
        static string ConfigPath(string name){return Path.Combine(Settings.ConfigFolder,SafeConfigName(name)+".xml");}
        static string[] ListConfigs(){
            try{
                var names=new List<string>();
                foreach(string file in Directory.GetFiles(Settings.ConfigFolder,"*.xml"))names.Add(Path.GetFileNameWithoutExtension(file));
                names.Sort(StringComparer.OrdinalIgnoreCase);
                if(!names.Contains("default"))names.Insert(0,"default");
                return names.ToArray();
            }catch{return new[]{"default"};}
        }
        static string ActiveFile{get{return Path.Combine(Settings.Folder,"active.txt");}}
        Settings LoadActive(){
            try{activeConfig=SafeConfigName(File.ReadAllText(ActiveFile));}catch{activeConfig="";}
            if(activeConfig.Length==0)activeConfig="default";
            try{return Settings.LoadFrom(ConfigPath(activeConfig));}catch{}
            // First run on this machine, or the file was removed: fall back to the legacy
            // last.xml so upgrading does not silently reset every setting.
            try{return Settings.Load("last");}catch{return new Settings();}
        }
        void SaveActive(){
            Directory.CreateDirectory(Settings.ConfigFolder);
            config.SaveTo(ConfigPath(activeConfig));
            File.WriteAllText(ActiveFile,activeConfig);
        }
        void SaveConfig(string name){
            string safe=SafeConfigName(name);
            if(safe.Length==0)throw new InvalidOperationException("Config name is empty.");
            config.Normalize();config.SaveTo(ConfigPath(safe));
            if(string.Equals(safe,activeConfig,StringComparison.OrdinalIgnoreCase))File.WriteAllText(ActiveFile,activeConfig);
            Post(new{type="configs",names=ListConfigs(),active=activeConfig});
        }
        void LoadConfig(string name){
            Settings loaded=Settings.LoadFrom(ConfigPath(name));
            loaded.Normalize();
            // Loading never arms anything that writes into the client. Same rule the old
            // profile path had; a config file must not be able to start movement on load.
            loaded.Aim=false;loaded.CameraOverride=false;loaded.SpeedEnabled=loaded.FlyEnabled=loaded.NoclipEnabled=false;
            Neutralize(loaded);
            config=loaded;activeConfig=SafeConfigName(name);
            engine.Config=config.Copy();
            RegisterPanic(config.PanicKey);
            File.WriteAllText(ActiveFile,activeConfig);
            Sync();
            Post(new{type="configs",names=ListConfigs(),active=activeConfig});
            Post(new{type="toast",text="Loaded "+activeConfig});
        }
        void Sync(){var values=new Dictionary<string,object>();foreach(var pair in Map){object value=typeof(Settings).GetField(pair.Value).GetValue(config);values[pair.Key]=pair.Value=="Bind"?KeyName(config.Bind):value;}foreach(var f in typeof(Settings).GetFields(BindingFlags.Public|BindingFlags.Instance)){
                object value=f.GetValue(config);
                // Every key bind travels as a virtual-key name so the panel can render it and
                // hand it back; sending the raw integer would render as "86" next to "KeyV".
                if(f.FieldType==typeof(int)&&f.Name.EndsWith("Key",StringComparison.Ordinal))value=(int)value==0?"Off":KeyName((int)value);
                values["opt."+f.Name]=value;
            }
            values["opt.Rate"]=config.Rate.ToString();values["ui.menuKey"]=KeyName(menuKey);values["config.active"]=activeConfig;values["configs"]=ListConfigs();Post(new{type="settings",values=values});if(!fontsSent){fontsSent=true;try{var fonts=Fonts.SystemFontFamilies.Select(f=>f.Source).Distinct().OrderBy(f=>f).Take(400).ToArray();Post(new{type="fonts",values=fonts});}catch{}}ApplyZoom();previewDirty=true;}
        void ApplyZoom(){double wanted=Math.Max(.75,Math.Min(1.5,config.DpiScale/100.0));if(Math.Abs(wanted-appliedZoom)<.001)return;appliedZoom=wanted;try{view.ZoomFactor=wanted;}catch{}}
        async Task TestWinterControls(){
            string result=await view.ExecuteScriptAsync(@"(()=>{
                const checks={},oldTab=tab,oldQuery=query;
                const studio=Object.fromEntries(Object.entries(items).filter(([id])=>id.startsWith('local.')).map(([id,i])=>[id,i.v]));
                try{
                    checks.items=Object.keys(items).length>250;
                    checks.tabs=document.querySelectorAll('#tabs .tab').length>=12;
                    checks.switches=[...document.querySelectorAll('main .sw')].every(x=>x.getAttribute('role')==='switch'&&x.hasAttribute('aria-checked'));
                    checks.rows=document.querySelectorAll('main .row,main .slide').length>10;
                    checks.cards=document.querySelectorAll('main .card').length>=2;
                    checks.overflow=$('#main').scrollWidth<=$('#main').clientWidth+1;
                    checks.tabFit=$('#tabs').scrollWidth<=$('#tabs').clientWidth+1;
                    checks.configs=Array.isArray(configs)&&configs.length>=1;
                    checks.actions=document.querySelectorAll('.card .act button').length>0;
                    checks.brand=!!document.querySelector('.brand b');
                    tab='Movement';query='';render();
                    checks.moveCards=document.querySelectorAll('main .card').length>=4;
                    query='silent';render();
                    checks.search=$('#main').textContent.toLowerCase().includes('silent');
                    query='';
                    items['local.compact'].v=true;applySkin();checks.compact=document.body.classList.contains('compact');
                    checks.all=Object.values(checks).every(Boolean);
                    return JSON.stringify(checks);
                }finally{
                    for(const [id,v] of Object.entries(studio))items[id].v=v;
                    items['local.compact'].v=false;applySkin();
                    tab=oldTab;query=oldQuery;render();
                }
            })()");
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"winter-ui-test.txt"),result);
        }
        async Task TestAndCapture(){
            await TestWinterControls();
            var original=config.Copy();
            await view.ExecuteScriptAsync("set(items['opt.BoxPadding'],13);set(items['opt.HeadMarkerStyle'],'Dot');");
            await Task.Delay(250);
            bool bridge=config.BoxPadding==13&&config.HeadMarkerStyle=="Dot";
            config=original;engine.Config=config.Copy();Sync();await Task.Delay(700);
            string result=await view.ExecuteScriptAsync("JSON.stringify({settings:Object.keys(items).length,extra:Object.keys(items).filter(k=>k.startsWith('opt.')).length,panels:[...document.querySelectorAll('#tabs .tab span')].map(x=>x.textContent),configs:configs.length,horizontalOverflow:document.querySelector('main').scrollWidth>document.querySelector('main').clientWidth+1,fonts:[document.fonts.check('12px Inter'),document.fonts.check('12px \"Space Grotesk\"')]})");
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"web-test.txt"),"Native setting bridge: "+(bridge?"PASS":"FAIL")+Environment.NewLine+result);
            using(var stream=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"web-ui.png")))await view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
            if(testMode=="--web-test")Close();
        }
        static bool GameRunning(){
            try{
                foreach(Process p in Process.GetProcessesByName("RobloxPlayerBeta"))
                    if(p.MainWindowHandle!=IntPtr.Zero)return true;
            }catch{}
            return false;
        }
        static string KeyName(int key){if(key==1)return "MouseLeft";if(key==2)return "MouseRight";if(key==4)return "MouseMiddle";if(key==5)return "Mouse4";if(key==6)return "Mouse5";if(key==45)return "Insert";if(key>=65&&key<=90)return "Key"+(char)key;if(key>=48&&key<=57)return "Digit"+(char)key;return System.Windows.Input.KeyInterop.KeyFromVirtualKey(key).ToString();}
        static int KeyCode(string name){if(name=="MouseLeft")return 1;if(name=="MouseRight")return 2;if(name=="MouseMiddle")return 4;if(name=="Mouse4")return 5;if(name=="Mouse5")return 6;if(name.StartsWith("Key")&&name.Length==4)return (int)name[3];if(name.StartsWith("Digit")&&name.Length==6)return (int)name[5];if(name=="ControlLeft"||name=="ControlRight")return 17;if(name=="ShiftLeft"||name=="ShiftRight")return 16;if(name=="AltLeft"||name=="AltRight")return 18;System.Windows.Input.Key key;if(Enum.TryParse<System.Windows.Input.Key>(name,out key))return System.Windows.Input.KeyInterop.VirtualKeyFromKey(key);return 0;}
        void RegisterMenu(int key){if(key<1||key==119)throw new InvalidOperationException("Choose a different menu key.");Native.UnregisterHotKey(handle,1);if(!Native.RegisterHotKey(handle,1,0x4000,(uint)key)){Native.RegisterHotKey(handle,1,0x4000,(uint)menuKey);throw new InvalidOperationException("That menu key is unavailable.");}menuKey=key;}
        void RegisterPanic(int key){if(handle==IntPtr.Zero)return;Native.UnregisterHotKey(handle,3);panicKey=key;if(key>0&&key!=menuKey&&key!=119){if(!Native.RegisterHotKey(handle,3,0x4000,(uint)key)){panicKey=0;Post(new{type="toast",text="Panic key unavailable"});}}}
        long lastMenuToggle;
        const int HitTest=0x84;
        // A borderless window has no resize frame, so the edge zones are answered here. Six CSS
        // pixels of tolerance feels right at every DPI because the values are already physical.
        int ResizeCode(IntPtr lparam){
            Native.Rect window;
            if(!Native.GetWindowRect(handle,out window))return 0;
            long packed=lparam.ToInt64();
            int x=(short)(packed&0xFFFF),y=(short)((packed>>16)&0xFFFF);
            int edge=6;
            bool left=x>=window.Left&&x<window.Left+edge,right=x<=window.Right&&x>window.Right-edge;
            bool top=y>=window.Top&&y<window.Top+edge,bottom=y<=window.Bottom&&y>window.Bottom-edge;
            if(top&&left)return 13;
            if(top&&right)return 14;
            if(bottom&&left)return 16;
            if(bottom&&right)return 17;
            if(left)return 10;
            if(right)return 11;
            if(top)return 12;
            if(bottom)return 15;
            return 0;
        }
        IntPtr Hook(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
            if(message==HitTest&&!capturing){int code=ResizeCode(lp);if(code!=0){handled=true;return new IntPtr(code);}}
            if(message==0x312){handled=true;if(wp.ToInt32()==1&&!capturing){long now=Stopwatch.GetTimestamp();if(lastMenuToggle!=0&&(now-lastMenuToggle)/(double)Stopwatch.Frequency<.4)return IntPtr.Zero;lastMenuToggle=now;if(IsVisible&&WindowState!=WindowState.Minimized){Hide();ReturnFocus();}else{Show();WindowState=WindowState.Normal;Topmost=true;Activate();}}else if(wp.ToInt32()==2){engine.Paused=!engine.Paused;Post(new{type="toast",text=engine.Paused?"Paused":"Resumed"});}else if(wp.ToInt32()==3){Close();}}return IntPtr.Zero;}
        void ReturnFocus(){
            try{
                IntPtr game=engine.Current.Window;
                if(game!=IntPtr.Zero&&Native.GetForegroundWindow()!=game)Native.Focus(game);
            }catch(Exception){}
        }
        async void Message(object sender,CoreWebView2WebMessageReceivedEventArgs e){if(!e.Source.StartsWith("https://616ware.local/",StringComparison.OrdinalIgnoreCase))return;try{var data=json.Deserialize<Dictionary<string,object>>(e.WebMessageAsJson);string id=Convert.ToString(data["id"]);object value=data.ContainsKey("value")?data["value"]:null;
            if(id=="ready"){ready=true;Sync();if(testMode=="--menu-test"){
                    // The lifecycle under test is the hotkey, not whatever the saved config had
                    // armed, so ESP is switched off and the window is guaranteed visible first.
                    config.Esp=false;config.NpcEsp=false;config.Fov=false;config.Crosshair=false;engine.Config=config.Copy();
                    if(!IsVisible)Show();
                    await Task.Delay(700);
                    // A timeline is written every run. WPF publishes IsVisible a dispatcher turn
                    // after Show, so the reopen is polled instead of sampled once.
                    var log=new System.Text.StringBuilder();
                    log.AppendLine("start visible="+IsVisible+" state="+WindowState);
                    bool handled=false;
                    Hook(handle,0x312,new IntPtr(1),IntPtr.Zero,ref handled);
                    bool hidden=!IsVisible;log.AppendLine("toggle 1 visible="+IsVisible);
                    Hook(handle,0x312,new IntPtr(1),IntPtr.Zero,ref handled);
                    bool debounced=!IsVisible;log.AppendLine("toggle 2 visible="+IsVisible);
                    await Task.Delay(500);
                    Hook(handle,0x312,new IntPtr(1),IntPtr.Zero,ref handled);
                    log.AppendLine("toggle 3 visible="+IsVisible+" state="+WindowState);
                    bool visible=false;
                    for(int i=0;i<30&&!visible;i++){await Task.Delay(100);visible=IsVisible;}
                    log.AppendLine("settled visible="+visible+" topmost="+Topmost+" overlay="+overlay.IsVisible+" state="+WindowState);
                    bool passed=hidden&&debounced&&visible&&Topmost&&!overlay.IsVisible;
                    log.AppendLine(passed?"PASS":"FAIL");
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"menu-test.txt"),log.ToString());
                    Close();return;}if(testMode=="--web-test"||testMode=="--capture-ui"){await Task.Delay(1000);await TestAndCapture();}return;}
            if(id=="window.close"){Close();return;}if(id=="window.minimize"){WindowState=WindowState.Minimized;return;}if(id=="window.drag"){Native.ReleaseCapture();Native.SendMessage(handle,0xA1,new IntPtr(2),IntPtr.Zero);return;}
            if(id=="ui.unload"){Close();return;}
            if(id.StartsWith("kernel.")){HandleKernel(id);return;}
            if(id=="capture"){capturing=Convert.ToBoolean(value);return;}if(id=="preview"){previewDirty=true;return;}if(id=="preview.pitch"){preview.PreviewPitch=Math.Max(-80,Math.Min(80,Convert.ToDouble(value)));previewDirty=true;return;}if(id=="preview.yaw"){preview.PreviewYaw=Math.Max(-180,Math.Min(180,Convert.ToDouble(value)));previewDirty=true;return;}
            if(id=="ui.error"){File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ui-errors.txt"),Convert.ToString(value)+Environment.NewLine);return;}
            if(id=="lua.run"){
                string code=Convert.ToString(value);
                if(luaBusy){Post(new{type="toast",text="Lua is still running"});return;}
                luaBusy=true;
                Task luaTask=Task.Run(delegate{
                    string output,error;bool ok=engine.RunLua(code,out output,out error);
                    Dispatcher.Invoke(new Action(delegate{luaBusy=false;Post(new{type="lua",ok=ok,output=output,error=error});}));
                });
                return;
            }
            // --- Config library ---------------------------------------------
            if(id=="config.list"){Post(new{type="configs",names=ListConfigs(),active=activeConfig});return;}
            if(id=="config.save"){
                string name=SafeConfigName(Convert.ToString(value));
                if(name.Length==0)throw new InvalidOperationException("Give the config a name first.");
                SaveConfig(name);
                Post(new{type="toast",text="Saved "+activeConfig});
                return;
            }
            if(id=="config.saveas"){
                string name=SafeConfigName(Convert.ToString(value));
                if(name.Length==0)throw new InvalidOperationException("Give the config a name first.");
                SaveActive();activeConfig=name;SaveConfig(name);
                Post(new{type="toast",text="Saved as "+name});
                return;
            }
            if(id=="config.load"){LoadConfig(Convert.ToString(value));return;}
            if(id=="config.delete"){
                string name=SafeConfigName(Convert.ToString(value));
                if(string.Equals(name,"default",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("The default config cannot be deleted.");
                try{File.Delete(ConfigPath(name));}catch{}
                if(string.Equals(name,activeConfig,StringComparison.OrdinalIgnoreCase)){activeConfig="default";try{config=Settings.LoadFrom(ConfigPath("default"));}catch{config=new Settings();}engine.Config=config.Copy();SaveActive();Sync();}
                Post(new{type="configs",names=ListConfigs(),active=activeConfig});
                Post(new{type="toast",text="Deleted "+name});
                return;
            }
            if(id=="config.duplicate"){
                string from=SafeConfigName(Convert.ToString(value));
                string target=from+" copy";int n=2;
                var existing=new List<string>(ListConfigs());
                while(existing.Exists(delegate(string name){return string.Equals(name,target,StringComparison.OrdinalIgnoreCase);})){target=from+" copy "+n++;if(n>99)break;}
                if(string.Equals(from,activeConfig,StringComparison.OrdinalIgnoreCase))SaveConfig(target);
                else{Settings source=Settings.LoadFrom(ConfigPath(from));source.SaveTo(ConfigPath(target));}
                Post(new{type="configs",names=ListConfigs(),active=activeConfig});
                Post(new{type="toast",text="Duplicated to "+target});
                return;
            }
            if(id=="config.rename"){
                string[] parts=Convert.ToString(value).Split(new[]{'|'},2);
                string from=SafeConfigName(parts[0]),to=SafeConfigName(parts.Length>1?parts[1]:"");
                if(to.Length==0)throw new InvalidOperationException("New name is empty.");
                if(string.Equals(from,"default",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("The default config cannot be renamed.");
                File.Move(ConfigPath(from),ConfigPath(to));
                if(string.Equals(from,activeConfig,StringComparison.OrdinalIgnoreCase)){activeConfig=to;SaveActive();}
                Post(new{type="configs",names=ListConfigs(),active=activeConfig});
                Post(new{type="toast",text="Renamed to "+to});
                return;
            }
            if(id=="config.openFolder"){try{Process.Start("explorer.exe",Settings.ConfigFolder);}catch{}return;}
            if(id=="profile.slot"){slot=Math.Max(1,Math.Min(3,int.Parse(Convert.ToString(value).Last().ToString())));return;}if(id=="profile.save"){config.Save("profile"+slot);Post(new{type="toast",text="Config saved"});return;}if(id=="profile.load"){config=Settings.Load("profile"+slot);config.Aim=false;config.CameraOverride=config.SpeedEnabled=config.FlyEnabled=config.NoclipEnabled=false;Neutralize(config);engine.Config=config.Copy();Sync();Post(new{type="toast",text="Config loaded"});return;}
            if(id.StartsWith("preset.")){if(id=="preset.reset")config=new Settings();else if(id=="preset.minimal"){config=new Settings();config.Esp=config.Boxes=config.Names=config.Health=config.Distance=true;config.HealthText=config.Skeleton=config.Lines=config.Heads=false;}else if(id=="preset.tactical"){config=new Settings();config.BoxStyle="Corners";config.CornerTicks=true;config.BoxShadow=true;config.HealthSegments=4;config.TextOutline="Outline";config.Uppercase=true;config.PillTags=true;config.BoxGradient=true;config.BoxGradientColor="#7DFFA8";config.Accent="#7DFFA8";}else if(id=="preset.neon"){config=new Settings();config.Accent="#22D3EE";config.Rainbow=true;config.BoxGlow=true;config.Chams=true;config.SkeletonGradient=true;config.GlowStrength=9;}else if(id=="preset.contrast"){config=new Settings();config.Accent="#FFFFFF";config.TextSize=13;config.Thickness=3;config.BoxShadow=true;config.TextOutline="Outline";config.BoxOpacity=100;}else{bool detailed=id=="preset.detailed";config.Esp=config.Boxes=config.Names=config.Health=true;config.Skeleton=config.Lines=config.Heads=config.Distance=config.HealthText=detailed;}config.Aim=false;engine.Config=config.Copy();Sync();return;}
            if(id=="ui.menuKey"){RegisterMenu(KeyCode(Convert.ToString(value)));Sync();return;}
            if(id=="ui.panicKey"){int code=Convert.ToString(value)=="Off"?0:KeyCode(Convert.ToString(value));RegisterPanic(code);config.PanicKey=code;engine.Config=config.Copy();Sync();return;}
            if(id=="config.export"){Post(new{type="config",text=ExportConfig()});return;}
            if(id=="config.import"){
                try{var imported=ImportConfig(Convert.ToString(value));if(imported==null)throw new InvalidOperationException("Config text is not valid.");imported.Normalize();config=imported;config.Aim=false;config.CameraOverride=config.SpeedEnabled=config.FlyEnabled=config.NoclipEnabled=false;Neutralize(config);engine.Config=config.Copy();RegisterPanic(config.PanicKey);Sync();Post(new{type="toast",text="Config imported"});}
                catch(Exception ex){Post(new{type="toast",text=ex.Message});}
                return;
            }
            if(id=="ui.accentSync"){
                string accent=config.Accent;
                config.BoxGradientColor=accent;config.ChamsColor=accent;config.SkeletonColor2=accent;config.TargetColor=accent;config.TeammateColor=accent;config.NpcColor=accent;
                config.VisibleColor=accent;config.OccludedColor=accent;config.FriendColor=accent;
                engine.Config=config.Copy();Sync();Post(new{type="toast",text="Accent applied across all colors"});return;
            }
            if(id=="preview.state"){preview.PreviewState=Convert.ToString(value);previewDirty=true;return;}
            if(id=="preview.zoom"){config.PreviewZoom=Math.Max(50,Math.Min(200,Convert.ToInt32(value)));previewDirty=true;return;}
            if(id=="preview.bg"){config.PreviewBg=Convert.ToString(value);config.Normalize();previewDirty=true;return;}
            string field;if(id.StartsWith("opt."))field=id.Substring(4);else if(!Map.TryGetValue(id,out field))return;var property=typeof(Settings).GetField(field,BindingFlags.Public|BindingFlags.Instance);if(property==null)return;
            // Any int field named *Key is a bind. One path, so a new bind cannot silently
            // become a string-to-int conversion error the way TeleportKey used to.
            bool isKey=property.FieldType==typeof(int)&&field.EndsWith("Key",StringComparison.Ordinal);
            if(isKey){
                string name=Convert.ToString(value);
                int code=name=="Off"||name=="None"?0:KeyCode(name);
                if(name!="Off"&&name!="None"&&code==0)throw new InvalidOperationException("That key is not supported.");
                if(code!=0&&(code==menuKey||code==119))throw new InvalidOperationException("That key is reserved by the panel.");
                if(field=="Bind"&&code==0)throw new InvalidOperationException("The aim key cannot be Off.");
                property.SetValue(config,code);
                if(field=="PanicKey")RegisterPanic(code);
            }
            else property.SetValue(config,Convert.ChangeType(value,property.FieldType,CultureInfo.InvariantCulture));config.Normalize();engine.Config=config.Copy();ApplyZoom();previewDirty=true;
        }catch(Exception ex){Post(new{type="toast",text=ex.Message});Sync();}}
        string ExportConfig(){using(var stream=new MemoryStream()){new XmlSerializer(typeof(Settings)).Serialize(stream,config);return Convert.ToBase64String(stream.ToArray());}}
        Settings ImportConfig(string text){if(string.IsNullOrWhiteSpace(text))return null;byte[] data=Convert.FromBase64String(text.Trim());using(var stream=new MemoryStream(data))return (Settings)new XmlSerializer(typeof(Settings)).Deserialize(stream);}
        static void Neutralize(Settings s){
            foreach(string name in new[]{"RageFly","RageTp","TungPose","TungArms","TungWeapon","TungAvatar","TungEveryone","TungFace","Spider","JumpPowerOn","HipHeightOn","Bunnyhop","InfiniteJump","AntiAfk","NoKnockback","GravityOn","PlatformStand","NoJumpCooldown","Jetpack","Underground","SlowFall","InstantFall","QuickStop","LongNeck","FreecamTeleport","LightingOverride","Fullbright","TeleportToCursor","FreezeLocal","AntiVoid","AntiFling","Freecam","OrbitTarget","HitboxExpander","VisualizeHitboxes","FreezePlayers"})typeof(Settings).GetField(name).SetValue(s,false);
            s.SilentAim=false;s.RageAim=false;s.RageAutoFire=false;s.RageTeleport=false;s.TriggerBot=false;s.AntiRecoil=false;s.Spinbot=false;s.VoidSpam=false;s.AntiAim=false;s.SpeedEnabled=false;s.FlyEnabled=false;s.NoclipEnabled=false;
        }
        bool liveLogged;
        void Tick(object sender,EventArgs e){overlay.Apply();ApplyZoom();var f=engine.Current;
            if(++topTicks>=30){topTicks=0;if(overlay.IsVisible)overlay.Reveal();}
            if(overlay.Handle!=IntPtr.Zero&&Native.GetForegroundWindow()==overlay.Handle&&f.Window!=IntPtr.Zero)Native.Focus(f.Window);
            string status=(engine.Paused?"Paused":f.Ready?f.EntityCount+"P/"+f.NpcCount+"N":"Offline")+" / "+f.Hz.ToString("F0")+" Hz / "+overlay.Drawing.RenderHz.ToString("F0")+" fps / "+overlay.Drawing.RenderMs.ToString("F1")+" ms";
            if(ready&&IsVisible&&WindowState!=WindowState.Minimized)Post(new{type="status",text=status,tung=engine.TungStatus(),ready=f.Ready,detail=f.Detail,aim=config.Aim,silent=config.SilentAim,kernel=Kdrv.Summary(),klive=Kdrv.Live,over=Off.Version,ocount=Off.Count,ofresh=Off.Fresh,ostatus=Off.Status});
            if(testMode=="--live-log"){
                try{
                    string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"live-log.txt");
                    if(!liveLogged){liveLogged=true;File.Delete(path);}
                    var pose=engine.Tracking();double poseAge=(Stopwatch.GetTimestamp()-pose.Stamp)*1000.0/Stopwatch.Frequency;double age=(Stopwatch.GetTimestamp()-f.Stamp)/(double)Stopwatch.Frequency*1000;
                    string blocks="";for(int b=0;b<16;b++)if(f.BlockMs[b]>=1)blocks+=" "+b+"="+f.BlockMs[b].ToString("F0");
                    File.AppendAllText(path,DateTime.Now.ToString("HH:mm:ss.fff")+" visible="+(overlay.IsVisible?1:0)+" sampler="+f.Hz.ToString("F0")+" paint="+overlay.Drawing.RenderHz.ToString("F0")+" paintMs="+overlay.Drawing.RenderMs.ToString("F1")+" poseMs="+pose.ReadMs.ToString("F1")+" poseAge="+poseAge.ToString("F1")+" readMs="+f.ReadMs.ToString("F1")+" frameAge="+age.ToString("F0")+" entities="+f.EntityCount+"+"+f.NpcCount+" rend="+renderCount+" fg="+(f.Foreground?1:0)+"\r\n");
                }catch(IOException){}
            }
            if(previewDirty&&IsVisible&&(DateTime.UtcNow-lastPreview).TotalMilliseconds>=250){lastPreview=DateTime.UtcNow;previewDirty=false;preview.Config=config.Copy();preview.Measure(new Size(320,430));preview.Arrange(new Rect(0,0,320,430));preview.InvalidateVisual();preview.UpdateLayout();var bitmap=new RenderTargetBitmap(320,430,96,96,PixelFormats.Pbgra32);bitmap.Render(preview);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=new MemoryStream()){png.Save(stream);Post(new{type="preview",image="data:image/png;base64,"+Convert.ToBase64String(stream.ToArray())});}}}
        void Render(object sender,EventArgs e){
            renderCount++;if(IsVisible&&WindowState!=WindowState.Minimized){if(overlay.IsVisible)overlay.Hide();return;}
            var f=engine.Current;var cfg=config;
            bool wanted=cfg.WantsTungOverlay||cfg.Esp||cfg.NpcEsp||cfg.Fov||cfg.Crosshair||cfg.Sonar||cfg.ShowWatermark||cfg.Hitmarker||cfg.KeybindList;
            bool fresh=f.Ready&&!engine.Paused&&(f.Foreground||cfg.ShowHidden)&&wanted&&(Stopwatch.GetTimestamp()-f.Stamp)/(double)Stopwatch.Frequency<.25;
            if(!fresh){if(overlay.IsVisible)overlay.Hide();return;}
            // One repaint per new frame, plus a slow tick so a frozen game still reacts to a
            // config change. Without this the 60 Hz timer repainted the whole visual tree
            // several times per frame and ate the machine.
            long nowTicks=Stopwatch.GetTimestamp();
            bool stale=f.Stamp==lastStamp&&(nowTicks-lastPaintTick)*1000.0/Stopwatch.Frequency<120;
            if(stale&&overlay.IsVisible)return;
            lastStamp=f.Stamp;lastPaintTick=nowTicks;
            if(cfg.AntiCapture!=captureApplied){
                captureApplied=cfg.AntiCapture;
                uint affinity=cfg.AntiCapture?Native.AffinityExcludeCapture:0;
                IntPtr targetHandle=overlay.Handle;
                if(targetHandle!=IntPtr.Zero)Native.SetWindowDisplayAffinity(targetHandle,affinity);
                if(handle!=IntPtr.Zero)Native.SetWindowDisplayAffinity(handle,affinity);
            }
            var source=PresentationSource.FromVisual(this);double scale=source==null?1:source.CompositionTarget.TransformToDevice.M11;
            double left=f.X/scale,top=f.Y/scale,width=f.Width/scale,height=f.Height/scale;
            if(!overlay.IsVisible||Math.Abs(overlay.Left-left)>.5||Math.Abs(overlay.Top-top)>.5||Math.Abs(overlay.Width-width)>.5||Math.Abs(overlay.Height-height)>.5||Math.Abs(overlayScale-scale)>1e-4){
                overlay.Left=left;overlay.Top=top;overlay.Width=width;overlay.Height=height;overlayScale=scale;
                overlay.Drawing.LayoutTransform=new ScaleTransform(1/scale,1/scale);
                overlay.Drawing.Width=f.Width;overlay.Drawing.Height=f.Height;
            }
            overlay.Drawing.Config=engine.Config;
            overlay.Drawing.Frame=f;
            if(!overlay.IsVisible)overlay.Reveal();
            if(overlay.Hardware&&!overlay.KeyReady){overlay.Apply();overlay.Drawing.KeyMode=overlay.ForceAliased;}
            overlay.Drawing.InvalidateVisual();
        }
        double overlayScale=1;bool captureApplied;long renderCount,lastStamp,lastPaintTick;int topTicks;
    }
}
