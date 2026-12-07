// C# 5 / .NET Framework 4.8 / Windows x64
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Sixteen {
    public partial class Engine : IDisposable {
        public volatile Settings Config=new Settings();
        public volatile Frame Current=new Frame();
        public volatile bool Running=true,Paused;
        public event Action<string> Toast;
        Thread thread,assist,scanner,voidThread,mapThread,trackingThread;
        volatile TrackingFrame tracking=new TrackingFrame();
        public TrackingFrame Tracking(){return tracking;}
        void TrackLoop(){
            Thread.CurrentThread.Priority=ThreadPriority.BelowNormal;
            var primitives=new Dictionary<long,long>();Memory prior=null;long cachedAt=0,seenStamp=0;
            while(Running){
                long started=Stopwatch.GetTimestamp();
                try{
                    Memory reader=memory;Frame frame=Current;
                    if(reader==null||!frame.Ready||!frame.Foreground||Paused){Thread.Sleep(20);continue;}
                    // The sampler already publishes a fresh frame on its own schedule. Walking the
                    // roster again between publishes just doubles the remote reads for data the
                    // render thread will read once anyway.
                    if(frame.Stamp==seenStamp){Thread.Sleep(4);continue;}
                    seenStamp=frame.Stamp;
                    if(reader!=prior||(started-cachedAt)/(double)Stopwatch.Frequency>1){primitives.Clear();prior=reader;cachedAt=started;}
                    var next=new TrackingFrame();
                    for(int group=0;group<2;group++){
                        Entity[] list=group==0?frame.Entities:frame.Npcs;
                        int count=group==0?frame.EntityCount:frame.NpcCount;
                        for(int i=0;i<count;i++){
                            Entity e=list[i];if(e==null||e.RootPart<0x10000)continue;
                            try{
                                long primitive;
                                if(!primitives.TryGetValue(e.RootPart,out primitive)){
                                    primitive=reader.Ptr(e.RootPart+Off.Primitive);primitives[e.RootPart]=primitive;
                                }
                                next.Roots[e.RootPart]=reader.Vector(primitive+Off.PrimitivePosition);
                            }catch(IOException){primitives.Remove(e.RootPart);}
                        }
                    }
                    next.Matrix=ReadMatrix(reader,visual);
                    next.Stamp=Stopwatch.GetTimestamp();next.ReadMs=(next.Stamp-started)*1000.0/Stopwatch.Frequency;
                    tracking=next;
                }catch{}
                // Never queue paints or hold the dispatcher on a remote-memory read.
                double elapsed=(Stopwatch.GetTimestamp()-started)*1000.0/Stopwatch.Frequency;
                Thread.Sleep(Math.Max(1,(int)Math.Ceiling(8-elapsed)));
            }
        }
        Process process;
        Memory memory;
        readonly Frame[] frameSlots={new Frame(),new Frame()};
        int frameSlot;
        volatile MapData mapData=new MapData();
        long module,visual,players,local,localRoot,workspace,dataModel,cameraSaved,localModel,localHumanoid,speedSaved,flyPart,flyPrimitive;
        float originalFov,lastFov,originalSpeed,writtenSpeed;
        V3 originalVelocity,lastVelocity;
        List<Tuple<long,long,byte>> collisionSaved=new List<Tuple<long,long,byte>>();
        // The scanner publishes immutable snapshots. Only the sampler touches Actor frame state.
        static readonly Actor[] NoActors=new Actor[0];
        volatile Actor[] actorsView=NoActors,npcsView=NoActors;
        double rosterAt=-10,attachAt=-10,measureAt;
        int samples;
        double hz;
        long target;
        long silentTarget,rageTarget;
        double remainderX,remainderY;
        double lastSpin,lastClick,lastVoid;
        string pendingChat;double pendingChatAt;
        double movementAt,noclipAt;int speedReverts;bool speedVelocityMode;
        string movementStatus="Off";
        readonly object cameraLock=new object();
        readonly object chatLock=new object();
        bool assistWrote;
        long assistCamera;
        byte[] assistOriginal;
        readonly Stopwatch watch=Stopwatch.StartNew();
        readonly LuaHost lua;
        long scanLocalModel,scanPlayers;
        static readonly string[] BoneNames={"UpperTorso","LeftHand","RightHand","LeftFoot","RightFoot"};
        static readonly string[] FallbackBones={"Torso","Left Arm","Right Arm","Left Leg","Right Leg"};
        static readonly HashSet<string> BodyNames=new HashSet<string>(new[]{"Head","HumanoidRootPart","Torso","UpperTorso","LowerTorso","Left Arm","Right Arm","Left Leg","Right Leg","LeftUpperArm","LeftLowerArm","LeftHand","RightUpperArm","RightLowerArm","RightHand","LeftUpperLeg","LeftLowerLeg","LeftFoot","RightUpperLeg","RightLowerLeg","RightFoot"});
        sealed class RosterResult { public Actor[] Actors; public HashSet<long> Models; }
        public Engine(){
            lua=new LuaHost(this);
            thread=new Thread(Loop){IsBackground=true,Name="616WARE sampler"};
            assist=new Thread(AssistLoop){IsBackground=true,Name="616WARE assist"};
            scanner=new Thread(ScanLoop){IsBackground=true,Name="616WARE roster"};
            voidThread=new Thread(VoidLoop){IsBackground=true,Name="616WARE chat"};
            mapThread=new Thread(MapLoop){IsBackground=true,Name="616WARE map"};
            trackingThread=new Thread(TrackLoop){IsBackground=true,Name="616WARE pose"};
            Native.timeBeginPeriod(1);
            thread.Start();
            assist.Start();
            scanner.Start();
            voidThread.Start();
            mapThread.Start();
            trackingThread.Start();
        }
        public static bool Project(V3 p,float[] m,int w,int h,out P2 result) {
            result=new P2(); if(m==null||m.Length!=16||!p.Valid)return false;
            double depth=p.X*m[12]+p.Y*m[13]+p.Z*m[14]+m[15]; if(double.IsNaN(depth)||depth<0.05)return false;
            double x=p.X*m[0]+p.Y*m[1]+p.Z*m[2]+m[3],y=p.X*m[4]+p.Y*m[5]+p.Z*m[6]+m[7];
            result=new P2((1+x/depth)*w/2,(1-y/depth)*h/2);
            return !double.IsNaN(result.X)&&!double.IsNaN(result.Y)&&Math.Abs(result.X)<w*10&&Math.Abs(result.Y)<h*10;
        }
        public static bool ValidMatrix(float[] m){if(m==null||m.Length!=16)return false;bool any=false;foreach(float value in m){if(float.IsNaN(value)||float.IsInfinity(value)||Math.Abs(value)>1000000)return false;if(value!=0)any=true;}return any;}
        static float[] ReadMatrix(Memory m,long visual){
            if(m==null||visual==0)return null;
            byte[] data=m.Read(visual+0x1b0,64);
            float[] matrix=new float[16];Buffer.BlockCopy(data,0,matrix,0,64);
            return ValidMatrix(matrix)?matrix:null;
        }
        // Called from the render thread. This is the camera read that happens last, immediately before drawing.
        public float[] FreshMatrix(){
            try{return ReadMatrix(memory,visual);}catch{return null;}
        }
        public V3? FreshRoot(long part){
            try{return part>0x10000?(V3?)Position(part):null;}catch{return null;}
        }
        void Attach(double now) {
            if(now-attachAt<2)return;attachAt=now;
            var processes=Process.GetProcessesByName("RobloxPlayerBeta");
            if(processes.Length==0){Current=new Frame();return;}
            process=processes.FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero)??processes[0];
            foreach(var p in processes)if(p!=process)p.Dispose();
            module=process.MainModule.BaseAddress.ToInt64(); Current=new Frame{Build=Path.GetFileName(Path.GetDirectoryName(process.MainModule.FileName)),Status="Checking client pointers",Detail="Process detected; validating the supplied offset chains."}; memory=new Memory(process.Id);
            // Kernel mode binds the pid before the first read, so the whole session runs through
            // MmCopyVirtualMemory and no handle is opened in the game at all.
            if(Config!=null&&Config.KernelMode)Kdrv.Bind(process.Id);
            rosterAt=-10;measureAt=now;
        }
        void Disconnect(){
            try{RestoreTung();}catch{}
            RestoreMovement();RestoreCamera();RestoreAssist();RestoreSilent();ReleaseMouseSilent();
            if(memory!=null)memory.Dispose();memory=null;
            if(process!=null)process.Dispose();process=null;
            tracking=new TrackingFrame();mapData=new MapData();visual=players=workspace=dataModel=local=localRoot=localModel=localHumanoid=0;actorsView=NoActors;npcsView=NoActors;target=0;silentTarget=0;rageTarget=0;hz=0;samples=0;
        }
        void Roster() {
            // Supplied version-a6be0dc9d0dd480e offsets. Every chain is validated before use.
            visual=memory.Ptr(module+0x8a07518);long dm=0;
            foreach(long location in new[]{module+0x8f87688,visual+0xaf0,module+0x8f64f10})try{
                long candidate=memory.Ptr(memory.Ptr(location)+0x1f8);
                if(memory.Class(candidate)=="DataModel"&&memory.Find(candidate,"Workspace",true)!=0){dm=candidate;break;}
            }catch(IOException){}
            if(dm==0)throw new IOException("No supplied DataModel chain resolved to a live DataModel in this session.");
            dataModel=dm;
            workspace=memory.Find(dm,"Workspace",true);
            players=memory.Find(dm,"Players",true);if(players==0)throw new IOException("Players service was not found with the supplied offsets.");
            local=memory.Ptr(players+Off.LocalPlayer);long localCharacter=Character(memory,local);
            localRoot=localCharacter>0x10000?RigRoot(memory,localCharacter):0;
            if(localModel!=localCharacter){RestoreMovement();localModel=localCharacter;}localHumanoid=localCharacter>0x10000?memory.Find(localCharacter,"Humanoid",true):0;
            scanPlayers=players;scanLocalModel=localCharacter;
        }
        void ScanLoop(){
            Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
            Actor[] previousPlayers=NoActors,previousNpcs=NoActors;
            double nextRoster=0,nextNpc=0;
            long lastPlayers=0,lastLocal=0;
            while(Running){
                try{
                    Memory m=memory;long pl=players,ws=workspace,lm=localModel,lo=local;Settings s=Config;
                    if(m==null||pl==0||ws==0){Thread.Sleep(180);continue;}
                    double now=watch.Elapsed.TotalSeconds;
                    bool wantsNpc=s.WantsNpcScan;
                    if(now>=nextRoster||pl!=lastPlayers||lm!=lastLocal){
                        RosterResult built=BuildRoster(m,pl,lo,lm,previousPlayers);
                        previousPlayers=built.Actors;actorsView=built.Actors;lastPlayers=pl;lastLocal=lm;nextRoster=now+0.75;
                        if(wantsNpc){
                            previousNpcs=ScanNpcs(m,ws,built.Models,lm,s.NpcMax,previousNpcs);
                            npcsView=previousNpcs;nextNpc=now+4.0;
                        }else{npcsView=NoActors;previousNpcs=NoActors;}
                    }else if(wantsNpc&&now>=nextNpc){
                        previousNpcs=ScanNpcs(m,ws,PlayerModels(previousPlayers,lm),lm,s.NpcMax,previousNpcs);
                        npcsView=previousNpcs;nextNpc=now+4.0;
                    }else if(!wantsNpc&&npcsView.Length!=0){npcsView=NoActors;previousNpcs=NoActors;}
                    Thread.Sleep(70);
                }catch{Thread.Sleep(180);}
            }
        }
        static HashSet<long> PlayerModels(Actor[] list,long localModel){
            var set=new HashSet<long>();if(localModel>0x10000)set.Add(localModel);
            if(list!=null)foreach(Actor actor in list)if(actor.Model>0x10000)set.Add(actor.Model);
            return set;
        }
        RosterResult BuildRoster(Memory m,long players,long local,long localModel,Actor[] previous){
            var models=new HashSet<long>();if(localModel>0x10000)models.Add(localModel);
            var cache=new Dictionary<long,Actor>();if(previous!=null)foreach(Actor actor in previous)cache[actor.Player]=actor;
            var list=new List<Actor>();
            foreach(long player in m.Children(players)){
                if(player==local)continue;
                if(list.Count>=200)break;
                try{
                    if(m.Class(player)!="Player")continue;
                    long model=Character(m,player);if(model<0x10000)continue;
                    long root=RigRoot(m,model),head=RigHead(m,model,root),hum=m.Find(model,"Humanoid",true);
                    if(head==0||root==0||hum==0)continue;
                    models.Add(model);
                    Actor prior;cache.TryGetValue(player,out prior);
                    if(prior!=null&&prior.Model!=model)prior=null;
                    list.Add(MakeActor(m,player,model,head,root,hum,m.Name(player),m.Ptr(player+0x300),false,prior));
                }catch(IOException){}
            }
            return new RosterResult{Actors=list.ToArray(),Models=models};
        }
        Actor[] ScanNpcs(Memory m,long workspace,HashSet<long> models,long localModel,int max,Actor[] previous){
            var result=new List<Actor>();if(m==null||workspace==0)return NoActors;
            var seen=new HashSet<long>();if(localModel>0x10000)seen.Add(localModel);
            var cache=new Dictionary<long,Actor>();if(previous!=null)foreach(Actor actor in previous)cache[actor.Player]=actor;
            var nodes=new Queue<Tuple<long,int>>();nodes.Enqueue(Tuple.Create(workspace,0));
            int scanned=0;
            // A map with a couple of thousand loose parts used to eat the whole budget on the
            // first level and never reach the folder the NPCs live in. Six thousand class reads
            // every two seconds is a few milliseconds on the scanner thread and clears the maps
            // that were shipping with an empty NPC roster.
            while(nodes.Count>0&&scanned<6000&&result.Count<max){
                var node=nodes.Dequeue();
                try{
                    foreach(long child in m.Children(node.Item1)){
                        if(++scanned>6000||result.Count>=max)break;
                        if(models.Contains(child)||!seen.Add(child))continue;
                        string cls=m.Class(child);long hum=0;
                        if(cls=="Model")try{hum=m.Find(child,"Humanoid",true);}catch(IOException){}
                        if(hum!=0){
                            long root=RigRoot(m,child),head=RigHead(m,child,root);
                            if(head!=0&&root!=0){
                                Actor prior;cache.TryGetValue(child,out prior);
                                if(prior!=null&&prior.Model!=child)prior=null;
                                result.Add(MakeActor(m,child,child,head,root,hum,m.Name(child),0,true,prior));
                            }
                        }else if(node.Item2<3&&(cls=="Model"||cls=="Folder")){
                            nodes.Enqueue(Tuple.Create(child,node.Item2+1));
                        }
                    }
                }catch(IOException){}
            }
            return result.ToArray();
        }
        Actor MakeActor(Memory m,long id,long model,long head,long root,long hum,string name,long team,bool npc,Actor prior) {
            if(prior!=null&&prior.Model==model){
                return new Actor{Player=id,Model=model,Name=name,Head=head,Root=root,Humanoid=hum,Team=team,Bones=prior.Bones,Parts=prior.Parts,Npc=npc,Protected=prior.Protected,
                    LastRoot=prior.LastRoot,LastRootAt=prior.LastRootAt,GeometryAt=prior.GeometryAt,Bounds=prior.Bounds,HeadBounds=prior.HeadBounds,PartBoxes=prior.PartBoxes,GeometryRoot=prior.GeometryRoot,HeadSize=prior.HeadSize,Look=prior.Look,LookAt=prior.LookAt,BoneBox=prior.BoneBox,
                    CachedHead=prior.CachedHead,CachedRoot=prior.CachedRoot,PosAt=prior.PosAt,PosOk=prior.PosOk,
                    BonesAt=prior.BonesAt,BonesRoot=prior.BonesRoot,SmoothVelocity=prior.SmoothVelocity,BonePoints=prior.BonePoints,Health=prior.Health,MaxHealth=prior.MaxHealth,HealthOk=prior.HealthOk,HealthAt=prior.HealthAt,Weapon=prior.Weapon,WeaponAt=prior.WeaponAt,ViewA=prior.ViewA,ViewB=prior.ViewB,
                    PartList=prior.PartList,LiveBounds=prior.LiveBounds,LiveAt=prior.LiveAt,LiveMinOffset=prior.LiveMinOffset,LiveMaxOffset=prior.LiveMaxOffset,LiveBoxOk=prior.LiveBoxOk};
            }
            long[] bones=new long[5];
            for(int j=0;j<5;j++){try{bones[j]=m.Find(model,BoneNames[j],false);if(bones[j]==0)bones[j]=m.Find(model,FallbackBones[j],false);}catch(IOException){bones[j]=0;}}
            var parts=new List<long>();
            try{
                foreach(long part in m.Children(model)){
                    if(parts.Count>=32)break;
                    try{string cls=m.Class(part);if((cls=="Part"||cls=="MeshPart"||cls=="UnionOperation")&&BodyNames.Contains(m.Name(part)))parts.Add(m.Ptr(part+Off.Primitive));}catch(IOException){}
                }
            }catch(IOException){}
            V3 rootPosition=new V3();
            try{if(root>0x10000)rootPosition=Position(root);}catch(IOException){}
            long[] partList=CollectPartList(m,model,rootPosition);
            bool shield=false;
            try{shield=m.Find(model,"ForceField",true)!=0;}catch(IOException){}
            return new Actor{Player=id,Model=model,Name=name,Head=head,Root=root,Humanoid=hum,Team=team,Bones=bones,Parts=parts.ToArray(),PartList=partList,Npc=npc,Protected=shield};
        }
        // BasePart handles under a character: direct body parts, accessory handles and an equipped
        // Tool's parts, capped and validated once per roster. The per-frame AABB walks only this
        // list, so a map part reparented under a character can never widen a box.
        long[] CollectPartList(Memory m,long model,V3 root){
            var list=new List<long>();var seen=new HashSet<long>();
            var queue=new Queue<Tuple<long,int>>();
            try{foreach(long child in m.Children(model))queue.Enqueue(Tuple.Create(child,0));}catch(IOException){return list.ToArray();}
            while(queue.Count>0&&list.Count<48){
                var node=queue.Dequeue();string cls;
                try{cls=m.Class(node.Item1);}catch(IOException){continue;}
                if(IsPart(cls)){AddPart(m,list,seen,node.Item1,root);continue;}
                if(node.Item2>=2)continue;
                if(cls=="Accessory"||cls=="Tool"||cls=="Model"||cls=="Folder"||cls=="Humanoid"){
                    try{foreach(long child in m.Children(node.Item1))queue.Enqueue(Tuple.Create(child,node.Item2+1));}catch(IOException){}
                }
            }
            return list.ToArray();
        }
        // A part is admitted only if its primitive reads a finite centre, a real size and a
        // position within 25 studs of the character root. Those are the same guards the native
        // reference uses; they are what stop a decal or a humanoid child from blowing the AABB
        // out to a two-thousand-pixel box.
        void AddPart(Memory m,List<long> list,HashSet<long> seen,long part,V3 root){
            if(!seen.Add(part))return;
            try{
                long primitive=m.Ptr(part+Off.Primitive);
                if(primitive<0x10000)return;
                byte[] b=m.Pool(primitive+Off.PrimitivePosition,0x100);
                float x=BitConverter.ToSingle(b,0),y=BitConverter.ToSingle(b,4),z=BitConverter.ToSingle(b,8);
                float sx=BitConverter.ToSingle(b,0xf0),sy=BitConverter.ToSingle(b,0xf4),sz=BitConverter.ToSingle(b,0xf8);
                if(!Plausible(x)||!Plausible(y)||!Plausible(z)||!Plausible(sx)||!Plausible(sy)||!Plausible(sz))return;
                if(sx<.01f||sy<.01f||sz<.01f||sx>30||sy>30||sz>30)return;
                if(root.Valid){
                    float dx=x-root.X,dy=y-root.Y,dz=z-root.Z;
                    if(dx*dx+dy*dy+dz*dz>625)return;
                }
                list.Add(part);
            }catch(IOException){}
        }
        static bool Plausible(float value){return !float.IsNaN(value)&&!float.IsInfinity(value)&&Math.Abs(value)<1000000;}
        // World AABB of the live parts: position ± size/2, folded into one min/max pair. One
        // 0x100-byte read per part covers both fields. No rotation-inflated hull, no cached screen
        // point; the caller projects the eight corners through the matrix from the same sample.
        bool PartAabb(long[] parts,V3 root,out V3 min,out V3 max){
            min=new V3(float.MaxValue,float.MaxValue,float.MaxValue);
            max=new V3(float.MinValue,float.MinValue,float.MinValue);
            if(memory==null||parts==null)return false;
            int valid=0;
            foreach(long part in parts){
                try{
                    long primitive=memory.Ptr(part+Off.Primitive);
                    if(primitive<0x10000)continue;
                    byte[] b=memory.Pool(primitive+Off.PrimitivePosition,0x100);
                    float x=BitConverter.ToSingle(b,0),y=BitConverter.ToSingle(b,4),z=BitConverter.ToSingle(b,8);
                    float sx=BitConverter.ToSingle(b,0xf0),sy=BitConverter.ToSingle(b,0xf4),sz=BitConverter.ToSingle(b,0xf8);
                    if(!Plausible(x)||!Plausible(y)||!Plausible(z)||!Plausible(sx)||!Plausible(sy)||!Plausible(sz))continue;
                    if(sx<.01f||sy<.01f||sz<.01f||sx>30||sy>30||sz>30)continue;
                    if(root.Valid){
                        float dx=x-root.X,dy=y-root.Y,dz=z-root.Z;
                        if(dx*dx+dy*dy+dz*dz>625)continue;
                    }
                    float hx=sx*.5f,hy=sy*.5f,hz=sz*.5f;
                    if(x-hx<min.X)min.X=x-hx;if(y-hy<min.Y)min.Y=y-hy;if(z-hz<min.Z)min.Z=z-hz;
                    if(x+hx>max.X)max.X=x+hx;if(y+hy>max.Y)max.Y=y+hy;if(z+hz>max.Z)max.Z=z+hz;
                    valid++;
                }catch(IOException){}
            }
            return valid>0;
        }
        // Local rig uses the same walk; the part handles are refreshed twice a second because the
        // character can respawn under a stable player object.
        long[] localPartList;long localPartModel;double localPartAt;
        public bool LiveLocalBounds(out V3 min,out V3 max){
            min=max=new V3();
            if(memory==null||localModel<0x10000)return false;
            double now=watch.Elapsed.TotalSeconds;
            V3 root=new V3();
            try{if(localRoot>0x10000)root=Position(localRoot);}catch(IOException){}
            if(localPartList==null||localPartModel!=localModel||now-localPartAt>=.5){
                localPartList=CollectPartList(memory,localModel,root);localPartModel=localModel;localPartAt=now;
            }
            return PartAabb(localPartList,root,out min,out max);
        }
        static long RigRoot(Memory m,long model){
            foreach(string name in new[]{"HumanoidRootPart","Torso","LowerTorso","UpperTorso"}){
                long part=m.Find(model,name,false);
                if(part>0x10000){string cls=m.Class(part);if(cls=="Part"||cls=="MeshPart"||cls=="UnionOperation")return part;}
            }
            return 0;
        }
        static long RigHead(Memory m,long model,long root){
            long head=m.Find(model,"Head",false);
            if(head>0x10000){string cls=m.Class(head);if(cls=="Part"||cls=="MeshPart"||cls=="UnionOperation")return head;}
            return root;
        }
        long Character(Memory m,long player){foreach(long offset in new long[]{0x2c0,0x2a0})try{long model=m.Ptr(player+offset);if(m.Class(model)=="Model"&&RigRoot(m,model)!=0&&m.Find(model,"Humanoid",true)!=0)return model;}catch(IOException){}return 0;}
        V3 Position(long part) { return memory.Vector(memory.Ptr(part+Off.Primitive)+Off.PrimitivePosition); }
        V3[] PartCorners(long primitive){byte[] b=memory.Pool(primitive+0xb0,0x120);var r=new float[9];Buffer.BlockCopy(b,0,r,0,36);V3 center=new V3(BitConverter.ToSingle(b,36),BitConverter.ToSingle(b,40),BitConverter.ToSingle(b,44)),size=new V3(BitConverter.ToSingle(b,0x114),BitConverter.ToSingle(b,0x118),BitConverter.ToSingle(b,0x11c));if(!center.Valid||!size.Valid||size.X<=0||size.Y<=0||size.Z<=0||size.X>100||size.Y>100||size.Z>100||r.Any(v=>float.IsNaN(v)||Math.Abs(v)>1.01))throw new IOException("Invalid character geometry.");return Corners(center,size,r);}
        public static V3[] Corners(V3 center,V3 size,float[] r){var result=new V3[8];for(int i=0;i<8;i++){float x=size.X*((i&1)==0?-.5f:.5f),y=size.Y*((i&2)==0?-.5f:.5f),z=size.Z*((i&4)==0?-.5f:.5f);result[i]=new V3(center.X+r[0]*x+r[1]*y+r[2]*z,center.Y+r[3]*x+r[4]*y+r[5]*z,center.Z+r[6]*x+r[7]*y+r[8]*z);}return result;}
        public static bool ScreenBounds(V3[] corners,float[] matrix,int width,int height,out P2 min,out P2 max){return ScreenBounds(corners,new V3(),matrix,width,height,out min,out max);}
        public static bool ScreenBounds(V3[] corners,V3 shift,float[] matrix,int width,int height,out P2 min,out P2 max){min=new P2(double.MaxValue,double.MaxValue);max=new P2(double.MinValue,double.MinValue);if(corners==null||corners.Length<8)return false;int valid=0;foreach(V3 corner in corners){P2 p;if(!Project(new V3(corner.X+shift.X,corner.Y+shift.Y,corner.Z+shift.Z),matrix,width,height,out p))continue;valid++;min.X=Math.Min(min.X,p.X);min.Y=Math.Min(min.Y,p.Y);max.X=Math.Max(max.X,p.X);max.Y=Math.Max(max.Y,p.Y);}if(valid<2)return false;
            // A target directly in front of the camera projects to a box wider than the screen. That
            // used to be thrown away, so the box vanished at knife range; the clip rectangle already
            // handles the overflow, so only a runaway corner set is rejected.
            return max.X-min.X>=2&&max.Y-min.Y>=2&&max.X-min.X<width*8&&max.Y-min.Y<height*8;}
        public void Notify(string text){var handler=Toast;if(handler!=null)try{handler(text);}catch{}}
        public bool RunLua(string code,out string output,out string error){return lua.Run(code,out output,out error);}
        public Entity[] SnapshotPlayers(){Frame f=Current;int n=f.EntityCount;var list=new Entity[n];if(n>0)Array.Copy(f.Entities,list,n);return list;}
        public Entity[] SnapshotNpcs(){Frame f=Current;int n=f.NpcCount;var list=new Entity[n];if(n>0)Array.Copy(f.Npcs,list,n);return list;}
        // Position at paint time. The sampler can be a couple of milliseconds old; the overlay
        // painter calls this immediately before projecting, so the box is anchored to the same
        // world state as the fresh matrix and does not trail the character while it moves.
        public bool LivePosition(long id,out V3 head,out V3 root){
            head=root=new V3();
            if(memory==null||id==0)return false;
            try{
                Actor[] players=actorsView;
                for(int i=0;i<players.Length;i++){
                    Actor a=players[i];
                    if(a==null||a.Player!=id)continue;
                    head=Position(a.Head);root=Position(a.Root);
                    return head.Valid&&root.Valid;
                }
                Actor[] npcs=npcsView;
                for(int i=0;i<npcs.Length;i++){
                    Actor a=npcs[i];
                    if(a==null||a.Player!=id)continue;
                    head=Position(a.Head);root=Position(a.Root);
                    return head.Valid&&root.Valid;
                }
            }catch(IOException){}
            return false;
        }
        public V3 LocalPosition(){try{return localRoot>0x10000?Position(localRoot):new V3();}catch{return new V3();}}
        public bool Teleport(V3 p){
            if(memory==null||localRoot<0x10000||!p.Valid)return false;
            try{
                long primitive=memory.Ptr(localRoot+Off.Primitive);
                byte[] data=new byte[12];Buffer.BlockCopy(BitConverter.GetBytes(p.X),0,data,0,4);Buffer.BlockCopy(BitConverter.GetBytes(p.Y),0,data,4,4);Buffer.BlockCopy(BitConverter.GetBytes(p.Z),0,data,8,4);
                memory.SetBytes(primitive+Off.PrimitivePosition,data);
                memory.SetBytes(primitive+0xe0,new byte[12]);
                return true;
            }catch{return false;}
        }
        public bool SetWalkSpeed(float value){
            if(memory==null||localHumanoid<0x10000||value<0||value>500)return false;
            try{memory.SetFloat(localHumanoid+0x1c8,value);Config.MoveSpeed=Math.Max(1,Math.Min(150,(int)Math.Round(value)));return true;}catch{return false;}
        }
        public bool CameraLook(double yawDegrees,double pitchDegrees){
            if(memory==null||workspace==0)return false;
            try{
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera==0||memory.Class(camera)!="Camera")return false;
                double yaw=yawDegrees*Math.PI/180,pitch=pitchDegrees*Math.PI/180;
                V3 forward=new V3((float)(-Math.Sin(yaw)*Math.Cos(pitch)),(float)Math.Sin(pitch),(float)(-Math.Cos(yaw)*Math.Cos(pitch)));
                byte[] rotation=RotationBytes(forward);
                if(rotation==null)return false;
                lock(cameraLock)memory.SetBytes(camera+0xc0,rotation);
                return true;
            }catch{return false;}
        }
        public bool Chat(string text){
            if(string.IsNullOrEmpty(text)||memory==null)return false;
            if(Current.Foreground){try{lock(chatLock)Native.Chat(text,true);return true;}catch{return false;}}
            // The panel owns focus while Lua runs; deliver once the game is active again.
            pendingChat=text;pendingChatAt=watch.Elapsed.TotalSeconds;return true;
        }
        public void Dispose(){Running=false;if(trackingThread!=null)trackingThread.Join(1200);StopSilentHook();if(scanner!=null)scanner.Join(1200);if(mapThread!=null)mapThread.Join(900);if(thread!=null)thread.Join(1500);if(assist!=null)assist.Join(1500);if(voidThread!=null)voidThread.Join(800);Disconnect();}
    }
}
