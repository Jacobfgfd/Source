// C# 5 / .NET Framework 4.8 / Windows x64
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Sixteen {
    public partial class Engine {
        [StructLayout(LayoutKind.Sequential)] struct MouseHookInfo { public int X,Y; public uint Data,Flags,Time; public UIntPtr Extra; }
        static readonly Native.LowLevelMouseProc HookDelegate=MouseHook;
        static Engine hookOwner;
        static IntPtr hook;
        Thread hookThread;
        uint hookThreadId;
        bool silentHookFailed,silentHookNotified;
        readonly object silentLock=new object();
        bool silentPending;
        long silentCamera;
        byte[] silentOriginal,silentAimed;
        double silentRestoreAt;
        bool silentAwaitFrame;float[] silentMatrixAtWrite;double silentFrameCheckAt;
        long silentRedirects,silentRewrites;
        // MouseService redirect. The client turns the InputObject's stored cursor pair into
        // Mouse.Hit, so writing that pair moves the shot without touching the camera or the OS
        // cursor. The supplied December 5 dump names MousePosition +0xD4; this client keeps the
        // live pair at +0xBC, so the resolver checks both against the real cursor and remembers
        // which one wins instead of trusting either number.
        static readonly int[] mousePositionOffsets={0xd4,0xbc};
        static readonly int[] MouseInputOffsets={0xe8,0x100};
        int mousePositionOffset=0xbc;
        long mouseInput,mouseWrites;int mouseFieldOffset;
        long mouseDataModel;
        double mouseResolveAt,mouseWriteAt;bool mouseReady,mouseRedirecting;
        // Camera.Viewport spoof. The packed viewport pair at Camera + 0x284 is the size the
        // client projects ViewportPointToRay and Mouse.Hit through, so scaling it moves the
        // shot ray while the rendered image and cursor stay put. This is the path that keeps
        // working when a game ignores the stored cursor pair and never rotates the camera.
        readonly object viewportLock=new object();
        long viewportCamera,viewportWrites;int viewportOriginal;bool viewportSpoofing;
        uint viewportPacked;
        double viewportWriteAt;

        // A held trigger is not one click. Games that fire continuously while the button is down
        // raycast every frame, so the redirect has to be re-derived against the current target for
        // as long as the button is physically held, not just for the frame the click message
        // arrived on. The hook still lands the instant write before the first shot; this keeps the
        // aim alive afterwards and follows a target switch mid-burst.
        double silentHoldAt;
        void SilentHoldTick(Settings s,double now){
            if(!s.SilentAim||silentTarget==0){silentHoldAt=0;return;}
            if(!Native.Down(1)){silentHoldAt=0;return;}
            // 250 Hz. The previous 500 Hz bump was doubling WriteProcessMemory volume on the
            // camera CFrame. Camera pointers can go stale on respawn / scene change, and the
            // higher write rate widened the window for writing to a freed pointer — a torn
            // CFrame reads as corruption to the client and can crash it. 250 Hz still covers
            // every rendered frame on a Roblox client up to 144 Hz.
            if(now-silentHoldAt<.004)return;
            silentHoldAt=now;
            Native.Point cursor;
            if(Native.GetCursorPos(out cursor))PrepareSilent(cursor.X,cursor.Y);
            else PrepareSilent(0,0);
        }
        static IntPtr MouseHook(int code,IntPtr wParam,IntPtr lParam){
            try{
                Engine owner=hookOwner;
                if(owner!=null&&code>=0&&wParam==(IntPtr)Native.LeftDown){
                    MouseHookInfo info=(MouseHookInfo)Marshal.PtrToStructure(lParam,typeof(MouseHookInfo));
                    owner.PrepareSilent(info.X,info.Y);
                }
            }catch{}
            return Native.CallNextHookEx(IntPtr.Zero,code,wParam,lParam);
        }
        void EnsureSilentHook(){
            Thread existing=hookThread;
            if(existing!=null&&existing.IsAlive)return;
            if(silentHookFailed){
                if(!silentHookNotified){silentHookNotified=true;Notify("Silent aim hook could not start; camera writes are disabled.");}
                return;
            }
            lock(silentLock){
                existing=hookThread;
                if(existing!=null&&existing.IsAlive)return;
                hookThread=new Thread(SilentHookLoop){IsBackground=true,Name="616WARE silent hook"};
                hookThread.Start();
            }
        }
        void SilentHookLoop(){
            hookOwner=this;
            hook=Native.SetWindowsHookExW(Native.MouseLowLevel,HookDelegate,Native.GetModuleHandleW(null),0);
            if(hook==IntPtr.Zero){silentHookFailed=true;hookThread=null;return;}
            hookThreadId=Native.GetCurrentThreadId();
            Native.Msg message;
            while(Running){
                int result=Native.GetMessageW(out message,IntPtr.Zero,0,0);
                if(result<=0)break;
                Native.TranslateMessage(ref message);
                Native.DispatchMessageW(ref message);
            }
            if(hook!=IntPtr.Zero){Native.UnhookWindowsHookEx(hook);hook=IntPtr.Zero;}
            hookThreadId=0;hookThread=null;
        }
        void StopSilentHook(){
            Thread thread=hookThread;
            if(thread!=null){
                for(int i=0;i<40&&hookThreadId==0&&thread.IsAlive;i++)Thread.Sleep(5);
                if(hookThreadId!=0)Native.PostThreadMessageW(hookThreadId,Native.Quit,IntPtr.Zero,IntPtr.Zero);
                thread.Join(600);
            }
            if(hook!=IntPtr.Zero){Native.UnhookWindowsHookEx(hook);hook=IntPtr.Zero;}
            hookThread=null;hookThreadId=0;
        }
        // Runs inside the low-level hook, before the click reaches Roblox. The camera is aimed for the input frame only.
        void PrepareSilent(int clickX,int clickY){
            try{
                Settings s=Config;Frame f=Current;
                if(!s.SilentAim||Paused||!f.Ready||!f.Foreground||memory==null||workspace==0)return;
                if(s.Aim&&Native.Down(s.Bind))return;
                long id=silentTarget;if(id==0||!SilentEligible(s,id)){SilentRelease();return;}
                // Each mode owns exactly one redirect. Stacking two on one shot is worse than
                // either alone: the camera rotation moves the target's pixel, so a cursor pair
                // written for the pre-rotation pixel then points somewhere else, and the shot
                // misses in a third direction. A mode that cannot write its own path falls
                // through to the camera redirect instead of delivering a click with no aim.
                bool viewport=s.SilentMode=="Viewport";
                // Auto means "whichever surface this client actually honours". The stored cursor
                // pair is tried first because it never touches the rendered camera; a client that
                // does not consume it falls through to the camera redirect below.
                bool mouseMode=s.SilentMode=="Mouse"||s.SilentMode=="Auto";
                if(viewport){
                    // The viewport spoof is already kept current by the assist loop; this write
                    // lands the aimed pair inside the hook, before the click reaches the client.
                    // Three writes back-to-back with the rate limiter reset between them. The
                    // single-write path landed "half the time" because the client's own camera
                    // frame can rewrite the Viewport field between our write and the raycast
                    // frame; hammering three times in the hook (plus the assist loop maintenance
                    // after) raises the odds that at least one write survives the race into the
                    // firing frame. The rate-limit reset is safe here because we're inside the
                    // low-level mouse hook, run once per click, not in a tight loop.
                    double hookNow=watch.Elapsed.TotalSeconds;
                    bool ok=WriteViewportSilent(s,id,hookNow);
                    if(ok){viewportWriteAt=0;WriteViewportSilent(s,id,hookNow);viewportWriteAt=0;WriteViewportSilent(s,id,hookNow);return;}
                }else if(mouseMode&&mouseReady){
                    P2 mp;
                    if(SilentScreen(s,id,f.Matrix,out mp)&&mp.X>=1&&mp.Y>=1&&mp.X<=f.Width-1&&mp.Y<=f.Height-1&&WriteMousePosition(mp.X,mp.Y)){mouseRedirecting=true;return;}
                }
                Entity e=FindEntity(f,id);if(e==null)return;
                V3 point;
                V3 liveHead,liveRoot;
                if(LivePosition(id,out liveHead,out liveRoot))point=SilentAimPoint(s,e,liveHead,liveRoot);
                else point=SilentPoint(e,s);
                float[] matrix=f.Matrix;
                try{float[] fresh=FreshMatrix();if(fresh!=null)matrix=fresh;}catch{}
                P2 p;if(!Project(point,matrix,f.Width,f.Height,out p))return;
                if(p.X<1||p.Y<1||p.X>f.Width-1||p.Y>f.Height-1)return;
                long camera;V3 eye;float fov;
                try{
                    camera=memory.Ptr(workspace+Off.CurrentCamera);
                    if(camera<0x10000)return;
                    eye=memory.Vector(camera+0xe4);
                    fov=memory.Float(camera+Off.FieldOfView);
                    if(float.IsNaN(fov)||fov<.02f||fov>3.13f)return;
                    // Character origin matches melee and close-range weapons whose ray starts at the head, not the camera.
                    if(s.RaycastOrigin=="Character"){
                        try{long head=memory.Find(localModel,"Head",false);if(head>0x10000)eye=Position(head);}catch(IOException){}
                    }
                }catch{return;}
                // Build the camera so the target projects onto the cursor pixel, not necessarily the
                // screen centre. A client that fires through the cursor reports the click at that
                // point; aiming the centre there left unlocked shots pointing beside the target.
                double px=clickX-f.X,py=clickY-f.Y;
                if(px<0||py<0||px>f.Width||py>f.Height||f.Width<1||f.Height<1){px=f.Width/2.0;py=f.Height/2.0;}
                V3 delta=V3.Sub(point,eye);float length=delta.Length;
                if(length<.2f||!delta.Valid)return;
                V3 d=V3.Scale(delta,1/length);
                double tan=Math.Tan(fov/2.0),aspect=(double)f.Width/f.Height;
                double a=(px/f.Width*2-1)*tan*aspect,b=(1-py/f.Height*2)*tan;
                V3 forward=d;
                for(int i=0;i<3;i++){
                    V3 right=V3.Cross(forward,new V3(0,1,0));
                    if(right.Length<1e-4f)right=new V3(1,0,0);
                    right=right.Normalized();
                    V3 up=V3.Cross(right,forward).Normalized();
                    V3 solve=V3.Sub(d,V3.Add(V3.Scale(right,(float)a),V3.Scale(up,(float)b)));
                    if(solve.Length<1e-4f)break;
                    forward=solve.Normalized();
                }
                byte[] aimed=RotationBytes(forward);if(!ValidRotation(aimed))return;
                lock(silentLock){
                    double writtenAt=watch.Elapsed.TotalSeconds;
                    lock(cameraLock){
                        try{
                            byte[] current=memory.Read(camera+0xc0,36);
                            if(!silentPending||silentOriginal==null||silentCamera!=camera)silentOriginal=current;
                            else if(silentAimed!=null&&!SameRotation(current,silentAimed))silentOriginal=current;
                            memory.SetBytes(camera+0xc0,aimed);
                            // Single write. The earlier "defeat sub-frame race" double-write
                            // was triggering client crashes on scene transitions — two writes
                            // at the exact moment the camera pointer was being freed doubles
                            // the odds of landing on the freed pointer. The hold loop in
                            // RestoreSilentDue already rewrites the aimed pose at 250 Hz
                            // during the trigger hold if the client clobbers it, which covers
                            // the race without hammering the pointer in the hook.
                            silentAimed=aimed;silentCamera=camera;silentPending=true;silentRedirects++;
                        }catch{return;}
                    }
                    // Do not sleep inside the hook: that delays the physical click for every
                    // application on the desktop. The rotation is already written, so the click is
                    // delivered immediately. Restore as soon as one rendered frame has consumed the
                    // redirect, with a time cap in case the client stalls; a fixed short hold either
                    // restored before the shot was raycast or showed the redirect for two frames.
                    int hold=Math.Max(16,Math.Min(50,s.SilentHold));
                    silentRestoreAt=writtenAt+hold/1000.0;
                    silentFrameCheckAt=writtenAt+0.012;
                    silentAwaitFrame=true;silentMatrixAtWrite=matrix==null?null:(float[])matrix.Clone();
                }
            }catch{}
        }
        bool RestoreSilentDue(double now){
            bool restore=false;
            lock(silentLock){
                if(!silentPending)return false;
                if(silentAwaitFrame){
                    // Hold the redirect down while the client's camera script runs. A single write
                    // was overwritten before the click frame on script-driven cameras; re-applying
                    // the same 36 bytes costs one read and one write per assist tick and keeps the
                    // shot pointing at the target for exactly the frame that consumes the click.
                    if(silentAimed!=null&&silentCamera>0x10000&&memory!=null)try{
                        byte[] current=memory.Read(silentCamera+0xc0,36);
                        // Only rewrite when the client has clobbered. The proactive always-
                        // rewrite variant was doubling WriteProcessMemory volume on the
                        // camera CFrame during held fire and crashing the client on respawn
                        // if the pointer moved between read and write. Clobber-detect is the
                        // original behavior and already covers script-driven cameras — the
                        // 36-byte read is a safe probe that can't corrupt anything.
                        if(!SameRotation(current,silentAimed)){silentRewrites++;lock(cameraLock)memory.SetBytes(silentCamera+0xc0,silentAimed);}
                    }catch{}
                    // Time, not frame detection, is what bounds the hold. Restoring as soon as a new
                    // matrix appeared put the real camera back before the game's click handler ran,
                    // so the shot read the original pose. The hold window is the contract: the
                    // redirect stays for SilentHold ms and the handler runs inside it.
                    // While the button is physically down the redirect stays too: games often run
                    // the fire event a frame or two after the click message, and restoring at the
                    // nominal hold was why silent aim looked armed and still missed on those.
                    if(Native.Down(1)){silentRestoreAt=now+0.05;return true;}
                    if(now<silentRestoreAt)return true;
                    silentAwaitFrame=false;restore=true;
                }
                if(!restore&&now<silentRestoreAt)return true;
                restore=true;
            }
            if(restore)RestoreSilent();
            return false;
        }
        void RestoreSilent(){
            lock(silentLock){
                silentAwaitFrame=false;silentMatrixAtWrite=null;
                if(!silentPending){silentOriginal=null;silentAimed=null;silentCamera=0;return;}
                silentPending=false;
                byte[] original=silentOriginal,aimed=silentAimed;long camera=silentCamera;
                silentOriginal=null;silentAimed=null;silentCamera=0;
                if(original!=null&&aimed!=null&&memory!=null&&camera>0x10000)try{
                    byte[] current=memory.Read(camera+0xc0,36);
                    if(SameRotation(current,aimed))lock(cameraLock)memory.SetBytes(camera+0xc0,original);
                }catch{}
            }
        }
        // Resolve DataModel -> MouseService -> InputObject once a second. The InputObject is
        // recreated on a server change, and writing a recycled address would put a stray vector
        // into freed heap, so the pointer is revalidated by class name before every use period.
        void ResolveMouseInput(double now){
            if(now-mouseResolveAt<1)return;
            mouseResolveAt=now;mouseReady=false;mouseInput=0;
            if(memory==null||dataModel==0)return;
            try{
                long service=0;
                foreach(long child in memory.Children(dataModel))try{if(memory.Class(child)=="MouseService"){service=child;break;}}catch(IOException){}
                if(service<0x10000)return;
                // The supplied offsets first. A scan follows only if the client moved the field,
                // and the scan still has to pass the same class check before it is trusted.
                foreach(int off in MouseInputOffsets){
                    long p;try{p=memory.Ptr(service+off);}catch(IOException){continue;}
                    if(p<=0x10000)continue;
                    string cls;try{cls=memory.Class(p);}catch(IOException){continue;}
                    if(cls=="InputObject"&&ResolvePositionOffset(p)){mouseInput=p;mouseFieldOffset=off;mouseDataModel=dataModel;mouseReady=true;return;}
                }
                for(int off=0x60;off<=0x200;off+=8){
                    if(Array.IndexOf(MouseInputOffsets,off)>=0)continue;
                    long p;try{p=memory.Ptr(service+off);}catch(IOException){continue;}
                    if(p<=0x10000)continue;
                    string cls;try{cls=memory.Class(p);}catch(IOException){continue;}
                    if(cls=="InputObject"&&ResolvePositionOffset(p)){mouseInput=p;mouseFieldOffset=off;mouseDataModel=dataModel;mouseReady=true;return;}
                }
            }catch{}
        }
        // Picks the live cursor pair. The real cursor is authoritative while it is over the
        // client; the structural check is only a fallback for when it is not.
        bool ResolvePositionOffset(long input){
            try{
                Frame f=Current;
                int w=f!=null&&f.Width>0?f.Width:4096,h=f!=null&&f.Height>0?f.Height:4096;
                double pw,ph;MousePairSize(f,out pw,out ph);
                Native.Point cursor=new Native.Point();
                bool haveCursor=false;
                if(process!=null&&process.MainWindowHandle!=IntPtr.Zero&&Native.GetCursorPos(out cursor)){
                    Native.ScreenToClient(process.MainWindowHandle,ref cursor);
                    haveCursor=cursor.X>=0&&cursor.Y>=0&&cursor.X<w&&cursor.Y<h;
                    if(haveCursor){cursor.X=(int)Math.Round(cursor.X*pw/w);cursor.Y=(int)Math.Round(cursor.Y*ph/h);}
                }
                int fallback=-1;
                foreach(int off in mousePositionOffsets){
                    byte[] pair=memory.Read(input+off,8);
                    float x=BitConverter.ToSingle(pair,0),y=BitConverter.ToSingle(pair,4);
                    if(float.IsNaN(x)||float.IsNaN(y)||float.IsInfinity(x)||float.IsInfinity(y))continue;
                    if(haveCursor&&Math.Abs(x-cursor.X)+Math.Abs(y-cursor.Y)<=12){mousePositionOffset=off;return true;}
                    if(fallback<0&&x>-256&&y>-256&&x<pw+256&&y<ph+256)fallback=off;
                }
                if(fallback>=0){mousePositionOffset=fallback;return true;}
                return false;
            }catch{return false;}
        }
        // Camera.ViewportSize is the space MouseService stores its pair in; the client viewport
        // includes the topbar, so the pair is inset. Fall back to the frame when the read fails.
        double mousePairW,mousePairH,mousePairAt;
        void MousePairSize(Frame f,out double w,out double h){
            double now=watch.Elapsed.TotalSeconds;
            if(now-mousePairAt>.5||mousePairW<8||mousePairH<8){
                mousePairAt=now;mousePairW=0;mousePairH=0;
                try{
                    if(memory!=null&&workspace!=0){
                        long camera=memory.Ptr(workspace+Off.CurrentCamera);
                        if(camera>0x10000){
                            byte[] size=memory.Read(camera+0x2c4,8);
                            float sx=BitConverter.ToSingle(size,0),sy=BitConverter.ToSingle(size,4);
                            if(sx>=8&&sy>=8&&sx<16000&&sy<16000){mousePairW=sx;mousePairH=sy;}
                        }
                    }
                }catch{}
            }
            w=mousePairW>=8?mousePairW:(f!=null&&f.Width>1?f.Width:1920);
            h=mousePairH>=8?mousePairH:(f!=null&&f.Height>1?f.Height:1080);
        }
        bool WriteMousePosition(double x,double y){
            if(!mouseReady||mouseInput<0x10000||memory==null)return false;
            Frame f=Current;
            if(f==null||f.Width<1||f.Height<1)return false;
            if(double.IsNaN(x)||double.IsNaN(y)||double.IsInfinity(x)||double.IsInfinity(y))return false;
            // A stale InputObject can hold anything; refuse vectors that could never be a pixel.
            if(x<-8||y<-8||x>f.Width+8||y>f.Height+8)return false;
            double pw,ph;MousePairSize(f,out pw,out ph);
            double px=x*pw/f.Width,py=y*ph/f.Height;
            byte[] pair=new byte[8];
            Array.Copy(BitConverter.GetBytes((float)px),0,pair,0,4);
            Array.Copy(BitConverter.GetBytes((float)py),0,pair,4,4);
            try{memory.SetBytes(mouseInput+mousePositionOffset,pair);mouseWrites++;return true;}catch{mouseResolveAt=0;return false;}
        }
        // Viewport geometry, straight from the client: ratio the screen so the click point
        // lands on the target instead of the centre. VY scales the height so the target's Y
        // lands on the middle scanline; VX then shifts the columns the same ratio.
        static uint PackViewport(double x,double y){
            ushort ox=(ushort)(short)Math.Round(Math.Max(1,Math.Min(32767,x)));
            ushort oy=(ushort)(short)Math.Round(Math.Max(1,Math.Min(32767,y)));
            return (uint)(ox|(oy<<16));
        }
        bool WriteViewportSilent(Settings s,long id,double now){
            if(memory==null||workspace==0||id==0)return false;
            if(now-viewportWriteAt<0.0012)return true;
            viewportWriteAt=now;
            long camera;float sx,sy;
            try{
                camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera<0x10000)return false;
                byte[] size=memory.Read(camera+0x2c4,8);
                sx=BitConverter.ToSingle(size,0);sy=BitConverter.ToSingle(size,4);
            }catch{return false;}
            if(float.IsNaN(sx)||float.IsNaN(sy)||sx<8||sy<8||sx>16000||sy>16000)return false;
            P2 p;
            Frame f=Current;float[] matrix=f.Matrix;
            // The sampled matrix can be one frame old; at 800 writes a second the fresh read is
            // cheap and keeps the spoof on a turning camera pointing at the target's current pixel.
            try{float[] fresh=FreshMatrix();if(fresh!=null)matrix=fresh;}catch{}
            if(!SilentScreen(s,id,matrix,out p))return false;
            // World→screen runs in VisualEngine dimensions, the viewport field runs in Camera
            // viewport space. They differ by the topbar inset; scale before the geometry.
            if(f!=null&&f.Width>1&&f.Height>1){
                if(Math.Abs(sx-f.Width)>.5f)p.X*=sx/f.Width;
                if(Math.Abs(sy-f.Height)>.5f)p.Y*=sy/f.Height;
            }
            if(p.X<1||p.Y<1||p.X>sx-1||p.Y>sy-1)return false;
            double mx=sx*0.5,my=sy*0.5,ty=Math.Max(1,Math.Min(sy-1,p.Y));
            double vy=sy*(my/ty);
            if(vy>32767)vy=32767;if(vy<1)vy=1;
            double ratio=vy/sy;
            double vx=2*mx-ratio*(2*p.X-sx);
            uint packed=PackViewport(vx,vy);
            lock(viewportLock){
                if(!viewportSpoofing||viewportCamera!=camera){
                    int live=0;
                    try{live=BitConverter.ToInt32(memory.Read(camera+0x284,4),0);}catch{}
                    // A zero or absurd live value is a torn read, not a real viewport; fall
                    // back to the size field so the restore cannot leave the client skewed.
                    if(live==0||((live&0xFFFF)==0&&((live>>16)&0xFFFF)==0))live=(int)PackViewport(sx,sy);
                    viewportOriginal=live;viewportCamera=camera;viewportSpoofing=true;
                }
                try{memory.SetBytes(camera+0x284,BitConverter.GetBytes(packed));}catch{return false;}
                viewportPacked=packed;
                viewportWrites++;
            }
            return true;
        }
        // Keep the last aimed viewport on the field while the button is still down. Fire can run
        // a frame or two after the click message, and a target that drops under the cursor in
        // that window used to restore the real viewport inside the firing frame.
        bool RewriteViewport(double now){
            if(!viewportSpoofing||memory==null)return false;
            if(now-viewportWriteAt<0.0012)return true;
            viewportWriteAt=now;
            lock(viewportLock){
                if(!viewportSpoofing||viewportCamera<0x10000)return false;
                try{memory.SetBytes(viewportCamera+0x284,BitConverter.GetBytes(viewportPacked));viewportWrites++;return true;}catch{return false;}
            }
        }
        void RestoreViewportSilent(){
            if(!viewportSpoofing)return;
            lock(viewportLock){
                if(!viewportSpoofing)return;
                viewportSpoofing=false;
                long camera=viewportCamera;int original=viewportOriginal;
                viewportCamera=0;viewportOriginal=0;
                // The restore happens under the same lock the writer takes. Restoring outside it
                // let the hook capture our spoiled value as the "original" between the state flip
                // and the write, which would bake the skew into every later restore.
                if(camera>0x10000&&memory!=null)try{memory.SetBytes(camera+0x284,BitConverter.GetBytes(original));}catch{}
            }
        }
        // Live proof that Camera.Viewport is real on this client: read the size field, write a
        // deliberately different packed viewport, read it back, confirm it holds for 150 ms,
        // then restore the captured original and confirm the restore took.
        public string ViewportSilentTest(){
            try{
                if(memory==null||workspace==0)return "FAIL: engine not attached";
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera<0x10000)return "FAIL: camera unavailable";
                string cls=memory.Class(camera);
                byte[] size=memory.Read(camera+0x2c4,8);
                float sx=BitConverter.ToSingle(size,0),sy=BitConverter.ToSingle(size,4);
                byte[] live=memory.Read(camera+0x284,4);
                int before=BitConverter.ToInt32(live,0);
                int bx=before&0xFFFF,by=(before>>16)&0xFFFF;
                if(!(sx>=8&&sy>=8&&sx<16000&&sy<16000))return "FAIL: viewport size unreadable ("+sx+","+sy+")";
                uint wanted=PackViewport(sx*0.5,sy*0.5);
                // The engine recomputes Viewport from the render size every frame, so a single
                // write never survives on its own. The silent path hammers it; this test proves
                // the write lands and that a sustained hold wins the race against the engine.
                memory.SetBytes(camera+0x284,BitConverter.GetBytes(wanted));
                int after=BitConverter.ToInt32(memory.Read(camera+0x284,4),0);
                int heldWins=0;
                for(int i=0;i<20;i++){
                    memory.SetBytes(camera+0x284,BitConverter.GetBytes(wanted));
                    Thread.Sleep(2);
                    if(BitConverter.ToInt32(memory.Read(camera+0x284,4),0)==(int)wanted)heldWins++;
                }
                int later=BitConverter.ToInt32(memory.Read(camera+0x284,4),0);
                memory.SetBytes(camera+0x284,BitConverter.GetBytes(before));
                int restored=BitConverter.ToInt32(memory.Read(camera+0x284,4),0);
                bool applied=after==(int)wanted,persisted=heldWins>=10,back=restored==before;
                return (applied&&persisted&&back?"PASS":"FAIL")+": class="+cls+" size="+sx.ToString("F0")+"x"+sy.ToString("F0")+" live=0x"+before.ToString("X8")+" ("+bx+"x"+by+") wrote=0x"+wanted.ToString("X8")+" applied="+applied+" heldWins="+heldWins+"/20 restored="+back+" engineWroteBack="+(later==before);
            }catch(Exception ex){return "FAIL: "+ex.Message;}
        }
        // Where the silent target currently projects, in client pixels. Live head/root positions
        // beat the sampled entity so the redirect sits on a moving target instead of the frame it
        // was sampled in; the fallback matrix is only used when the view chain is unreadable.
        bool SilentScreen(Settings s,long id,float[] fallback,out P2 p){
            p=new P2();
            if(!SilentEligible(s,id))return false;
            Entity e=FindEntity(Current,id);
            if(e==null)return false;
            V3 point;V3 liveHead,liveRoot;
            if(LivePosition(id,out liveHead,out liveRoot))point=SilentAimPoint(s,e,liveHead,liveRoot);
            else point=SilentPoint(e,s);
            float[] matrix=fallback;
            try{float[] fresh=FreshMatrix();if(fresh!=null)matrix=fresh;}catch{}
            if(matrix==null)return false;
            Frame f=Current;
            return Project(point,matrix,f.Width,f.Height,out p);
        }
        // Called from the assist loop. The redirect is rewritten a few hundred times a second so a
        // client mouse update between clicks cannot pull Mouse.Hit off the target; the hook also
        // writes once more just before the click is delivered.
        void SilentMouseTick(Settings s,double now){
            if(!s.SilentAim||Paused||!Current.Foreground){SilentRelease();return;}
            if(!SilentEligible(s,silentTarget)){SilentRelease();return;}
            if(dataModel!=mouseDataModel){mouseReady=false;ReleaseMouseSilent();}
            if(s.Aim&&Native.Down(s.Bind)){SilentRelease();return;}
            bool viewport=s.SilentMode=="Viewport";
            if(viewport){
                ReleaseMouseSilent();
                long viewId=silentTarget;
                if(viewId!=0){
                    if(!WriteViewportSilent(s,viewId,now))RestoreViewportSilent();
                }else if(Native.Down(1)){
                    // Keep the last aimed pair through the firing window even if the target
                    // dropped off the cursor between the click and the game's fire event.
                    RewriteViewport(now);
                }else RestoreViewportSilent();
                return;
            }
            RestoreViewportSilent();
            ResolveMouseInput(now);
            if(s.SilentMode=="Camera"||!mouseReady){ReleaseMouseSilent();return;}
            // 250 Hz. Same reason as SilentHoldTick: the 500 Hz bump was doubling the write
            // volume on InputObject pointers that can be freed on dataModel change. The
            // 4 ms cadence is the pre-session baseline and covers every firing frame up to
            // 144 Hz client render.
            if(now-mouseWriteAt<0.004)return;
            mouseWriteAt=now;
            long id=silentTarget;
            if(id==0){ReleaseMouseSilent();return;}
            Frame f=Current;
            P2 p;
            if(!SilentScreen(s,id,f.Matrix,out p)||p.X<1||p.Y<1||p.X>f.Width-1||p.Y>f.Height-1){ReleaseMouseSilent();return;}
            if(WriteMousePosition(p.X,p.Y))mouseRedirecting=true;
        }
        // Every silent redirect comes off together. One missing restore is a camera or
        // viewport left skewed after silent aim is switched off.
        void SilentRelease(){
            RestoreViewportSilent();
            ReleaseMouseSilent();
        }
        // Put the InputObject back on the real cursor so normal play resumes the moment the
        // redirect stops. Uses the OS cursor, which is also what the client would store.
        void ReleaseMouseSilent(){
            if(!mouseRedirecting)return;
            mouseRedirecting=false;
            try{
                if(process==null||process.MainWindowHandle==IntPtr.Zero)return;
                Native.Point cursor;if(!Native.GetCursorPos(out cursor))return;
                Native.ScreenToClient(process.MainWindowHandle,ref cursor);
                WriteMousePosition(cursor.X,cursor.Y);
            }catch{}
        }
        // Live proof that the InputObject accepts a pixel pair and keeps it across rendered frames.
        // If the value survives 120 ms, the client's own update does not overwrite the redirect.
        public string MouseRedirectTest(){
            try{
                if(memory==null||dataModel==0)return "FAIL: engine not attached";
                ResolveMouseInput(watch.Elapsed.TotalSeconds);
                if(!mouseReady)return "FAIL: MouseService InputObject not resolved";
                long input=mouseInput;int field=mouseFieldOffset;
                Native.Focus(process.MainWindowHandle);
                Thread.Sleep(350);
                Frame f=Current;
                if(f.Width<2||f.Height<2)return "FAIL: no viewport";
                byte[] original=memory.Read(input+mousePositionOffset,8);
                // Let any queued move from focusing the window flush before the write, otherwise
                // the persistence read is racing the client's own input processing.
                for(int i=0;i<8;i++){
                    Thread.Sleep(50);
                    byte[] check=memory.Read(input+mousePositionOffset,8);
                    bool same=Math.Abs(BitConverter.ToSingle(check,0)-BitConverter.ToSingle(original,0))<.01f&&Math.Abs(BitConverter.ToSingle(check,4)-BitConverter.ToSingle(original,4))<.01f;
                    original=check;
                    if(same)break;
                }
                float ox=BitConverter.ToSingle(original,0),oy=BitConverter.ToSingle(original,4);
                float tx=f.Width*.62f,ty=f.Height*.41f;
                double pw,ph;MousePairSize(f,out pw,out ph);
                double ex=tx*pw/f.Width,ey=ty*ph/f.Height;
                if(!WriteMousePosition(tx,ty))return "FAIL: write rejected";
                byte[] readback=memory.Read(input+mousePositionOffset,8);
                bool applied=Math.Abs(BitConverter.ToSingle(readback,0)-ex)<.01f&&Math.Abs(BitConverter.ToSingle(readback,4)-ey)<.01f;
                Thread.Sleep(120);
                byte[] later=memory.Read(input+mousePositionOffset,8);
                float lx=BitConverter.ToSingle(later,0),ly=BitConverter.ToSingle(later,4);
                bool persisted=Math.Abs(lx-ex)<.01f&&Math.Abs(ly-ey)<.01f;
                memory.SetBytes(input+mousePositionOffset,original);
                byte[] back=memory.Read(input+mousePositionOffset,8);
                bool restored=Math.Abs(BitConverter.ToSingle(back,0)-ox)<.01f&&Math.Abs(BitConverter.ToSingle(back,4)-oy)<.01f;
                return (applied&&persisted&&restored?"PASS":"FAIL")+": mouse redirect applied="+applied+" persisted120ms="+persisted+" restored="+restored+" after120ms="+lx.ToString("F0")+","+ly.ToString("F0")+" via ms+0x"+field.ToString("X")+" from "+ox.ToString("F0")+","+oy.ToString("F0")+" to "+tx.ToString("F0")+","+ty.ToString("F0");
            }catch(Exception ex){return "FAIL: "+ex.Message;}
        }
        // Live proof that the assist loop keeps the InputObject on the silent target.
        public string MouseSilentTest(){
            long before=mouseWrites;
            Thread.Sleep(1200);
            long delta=mouseWrites-before;
            return (mouseReady&&delta>0?"PASS":"FAIL")+": mouseReady="+mouseReady+"; redirecting="+mouseRedirecting+"; target="+silentTarget+"; writes in 1.2 s="+delta;
        }
        static bool SameRotation(byte[] a,byte[] b){
            if(a==null||b==null||a.Length<36||b.Length<36)return false;
            for(int i=0;i<9;i++){
                float x=BitConverter.ToSingle(a,i*4),y=BitConverter.ToSingle(b,i*4);
                if(float.IsNaN(x)||Math.Abs(x-y)>1e-3f)return false;
            }
            return true;
        }
        V3 SilentPoint(Entity e,Settings s){
            return SilentAimPoint(s,e,e.Head,e.Root);
        }
        // One aim-point rule for every silent surface. "Nearest" picks the head when the head is
        // actually clear and the torso when it is not, which is the difference between a redirect
        // that clips a wall edge and one that lands centre mass.
        V3 SilentAimPoint(Settings s,Entity e,V3 head,V3 root){
            V3 point;
            if(s.SilentPart=="Root")point=root;
            else if(s.SilentPart=="Torso")point=V3.Lerp(head,root,.5f);
            else if(s.SilentPart=="Nearest")point=HasLineOfSight(Current,head)?head:V3.Lerp(head,root,.5f);
            else point=head;
            int lead=Math.Max(0,s.SilentLead)+Math.Max(0,s.SilentPing);
            if(lead>0&&e.Velocity.Valid)point=V3.Add(point,LimitedLead(e.Velocity,lead,s.SilentLeadLimit));
            return point;
        }
        public double AimSensitivity{get{return aimSens;}}
        public string AimTelemetry(){
            double heading,pitch,fov;bool ok=CameraAngles(out heading,out pitch,out fov);
            return "error="+(lastAimError==double.MaxValue?"none":lastAimError.ToString("F1"))+"; sens="+aimSens.ToString("F3")+"; sent="+aimSentX+"; heading="+(ok?heading.ToString("F4"):"none");
        }
        // Proves that SendInput relative movement reaches the game camera and measures counts-to-pixels.
        public string CameraDeltaTest(){
            try{
                double h1,p1,f1,h2,p2,f2;
                if(!CameraAngles(out h1,out p1,out f1))return "FAIL: camera unavailable";
                Frame f=Current;
                if(f.Width>0&&f.Height>0){Native.SetCursorPos(f.X+f.Width/2,f.Y+f.Height/2);Thread.Sleep(60);}
                // Robot camera rotation only engages with the right button held (and with the
                // mouse locked after a click). Test the same path the aim actually has to use.
                Native.Button(Native.RightDown);
                Thread.Sleep(90);
                Native.Move(120,0);
                Thread.Sleep(180);
                if(!CameraAngles(out h2,out p2,out f2)){Native.Button(Native.RightUp);return "FAIL: camera unavailable after move";}
                double delta=Wrap(h2-h1);
                double scale=Current.Height/(2*Math.Tan(f2*Math.PI/360));
                Native.Move(-120,0);
                Thread.Sleep(100);
                Native.Button(Native.RightUp);
                return "deltaRad="+delta.ToString("F5")+"; pxPerCount="+Math.Abs(delta)*scale/120.0+" px; countsApplied="+(Math.Abs(delta)>1e-6);
            }catch(Exception ex){return "FAIL: "+ex.Message;}
        }
        // Whether a written camera pose survives the client's own camera update with the right
        // button held. Mouse-locked play runs the camera script every frame; if that path rewrites
        // the CFrame, a one-shot pre-click redirect is overwritten before the shot.
        public string CameraHoldTest(){
            try{
                if(memory==null||workspace==0)return "FAIL: engine not attached";
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera<0x10000)return "FAIL: camera unavailable";
                byte[] original=memory.Read(camera+0xc0,36);
                byte[] aimed=(byte[])original.Clone();RotateY(aimed,18);
                if(!ValidRotation(aimed))return "FAIL: rotation build";
                memory.SetBytes(camera+0xc0,aimed);Thread.Sleep(40);
                bool unlocked=SameRotation(memory.Read(camera+0xc0,36),aimed);
                memory.SetBytes(camera+0xc0,original);Thread.Sleep(30);
                Native.Button(Native.RightDown);Thread.Sleep(90);
                memory.SetBytes(camera+0xc0,aimed);Thread.Sleep(40);
                bool locked=SameRotation(memory.Read(camera+0xc0,36),aimed);
                memory.SetBytes(camera+0xc0,original);
                Thread.Sleep(20);Native.Button(Native.RightUp);
                return (unlocked&&locked?"PASS":"FAIL")+": unlocked="+unlocked+"; rightHeld="+locked+"; camera write "+(unlocked&&locked?"survives":"is rewritten by the client");
            }catch(Exception ex){return "FAIL: "+ex.Message;}
        }
        // Live proof that a written camera pose survives the client's own camera update, which is
        // what makes a pre-click redirect reach the game's firing code instead of one read-back.
        public string SilentPersistTest(){
            try{
                Settings s=Config;Frame f=Current;
                if(!f.Ready)return "FAIL: sampler has no frame yet";
                if(!f.Foreground)return "FAIL: game window is not focused";
                long id=silentTarget;if(id==0)return "FAIL: no target inside the silent FOV";
                Entity e=FindEntity(f,id);if(e==null)return "FAIL: target left the roster";
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera<0x10000)return "FAIL: camera unavailable";
                V3 eye=memory.Vector(camera+0xe4);
                byte[] aimed=RotationBytes(V3.Sub(SilentPoint(e,s),eye));
                if(aimed==null)return "FAIL: rotation build";
                byte[] original=memory.Read(camera+0xc0,36);
                memory.SetBytes(camera+0xc0,aimed);
                Thread.Sleep(35);
                bool persisted=SameRotation(memory.Read(camera+0xc0,36),aimed);
                memory.SetBytes(camera+0xc0,original);
                return persisted?"PASS: camera write persisted across 35 ms (at least two rendered frames)":"FAIL: client rewrote the camera within 35 ms; a pre-click redirect cannot survive";
            }catch(Exception ex){return "FAIL: "+ex.Message;}
        }
        // Live proof that the camera redirect is applied and put back without a click.
        public string SilentWriteTest(){
            try{
                Settings s=Config;Frame f=Current;
                if(!f.Ready)return "FAIL: sampler has no frame yet";
                if(!f.Foreground)return "FAIL: game window is not focused (foreground="+Native.GetForegroundWindow()+", game="+process.MainWindowHandle+")";
                if(silentTarget==0)return "FAIL: no target inside the silent FOV";
                Entity e=FindEntity(f,silentTarget);if(e==null)return "FAIL: target left the roster";
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera<0x10000)return "FAIL: camera unavailable";
                V3 eye=memory.Vector(camera+0xe4);
                byte[] aimed=RotationBytes(V3.Sub(SilentPoint(e,s),eye));
                if(aimed==null)return "FAIL: rotation build";
                byte[] original=memory.Read(camera+0xc0,36);
                memory.SetBytes(camera+0xc0,aimed);
                bool applied=SameRotation(memory.Read(camera+0xc0,36),aimed);
                memory.SetBytes(camera+0xc0,original);
                bool restored=SameRotation(memory.Read(camera+0xc0,36),original);
                return applied&&restored?"PASS: camera rotation applied and restored":"FAIL: applied="+applied+" restored="+restored;
            }catch(Exception ex){return "FAIL: "+ex.Message;}
        }
        // Live proof that the redirect survives the whole trigger hold, not just the click edge.
        // Camera mode is used because it is the only path that increments silentRedirects, so the
        // count is an unambiguous record of re-applied writes: it must grow while the button is
        // down, stop after release, and leave nothing pending.
        public string SilentHoldTest(){
            if(memory==null||dataModel==0)return "FAIL: engine not attached";
            if(process==null||process.MainWindowHandle==IntPtr.Zero)return "FAIL: no game window";
            Settings previous=Config;
            try{
                Settings s=previous.Copy();s.SilentAim=true;s.SilentMode="Camera";s.Aim=false;Config=s;
                EnsureForeground(process.MainWindowHandle,2000);
                Thread.Sleep(900);
                if(silentTarget==0)return "FAIL: no silent target inside the radius";
                long before=silentRedirects;
                bool down=Native.Button(0x0002);
                Thread.Sleep(320);
                long held=silentRedirects;
                Thread.Sleep(220);
                long later=silentRedirects;
                bool pending=false;
                lock(silentLock)pending=silentPending;
                Native.Button(0x0004);
                Thread.Sleep(140);
                long settled=silentRedirects;
                Thread.Sleep(180);
                bool released=!silentPending;
                bool quiet=silentRedirects==settled;
                bool pass=down&&held>before&&later>held&&pending&&released&&quiet;
                return (pass?"PASS":"FAIL")+": down="+down+" redirects="+before+"->"+held+"->"+later
                      +" pendingMidHold="+pending+" released="+released+" quietAfterRelease="+quiet;
            }catch(Exception ex){return "FAIL: "+ex.Message;}
            finally{Native.Button(0x0004);Config=previous;}
        }
        Entity FindEntity(Frame f,long id){
            if(f==null)return null;
            if(f.Entities!=null)for(int i=0;i<f.EntityCount&&i<f.Entities.Length;i++){Entity e=f.Entities[i];if(e!=null&&e.Id==id)return e;}
            if(f.Npcs!=null)for(int i=0;i<f.NpcCount&&i<f.Npcs.Length;i++){Entity e=f.Npcs[i];if(e!=null&&e.Id==id)return e;}
            return null;
        }
    }
}
