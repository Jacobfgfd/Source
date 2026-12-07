// C# 5 / .NET Framework 4.8 / Windows x64
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Sixteen {
    public partial class Engine {
        // Team pointer location on the Player object varies across Roblox client builds. 0x300 is
        // the supplied offset for the Dec 05 dump; older or forked clients park it at 0x2f8,
        // 0x2e8 or 0x308. The team-check reports "not working" whenever the supplied offset
        // doesn't match the live client — every player reads a null team pointer, so the equality
        // check Team==localTeam becomes 0==0 (true for everyone) and no actor is filtered.
        // We try the supplied offset first for zero cost on the right client; on a mismatch we
        // fall through to the alternates and cache the first offset whose pointer resolves to
        // something that reads as a Team instance. After that the per-actor read is a single
        // pointer load like before.
        static readonly int[] teamPointerOffsets={0x300,0x2f8,0x308,0x2e8,0x2f0,0x310};
        int teamPointerOffset=-1;
        long ResolveTeamPointer(long player){
            if(player<0x10000||memory==null)return 0;
            if(teamPointerOffset>=0)try{return memory.Ptr(player+teamPointerOffset);}catch(IOException){return 0;}
            foreach(int off in teamPointerOffsets){
                long candidate;
                try{candidate=memory.Ptr(player+off);}catch(IOException){continue;}
                if(candidate==0){
                    // Zero at the supplied offset is plausible (player is on no team). Lock the
                    // offset in on the first zero we see at the primary location only — later
                    // offsets with zero would mean nothing, and locking them would hide a real
                    // team pointer at the primary slot once the player actually joins a team.
                    if(off==teamPointerOffsets[0]){teamPointerOffset=off;return 0;}
                    continue;
                }
                string cls;
                try{cls=memory.Class(candidate);}catch(IOException){continue;}
                if(cls=="Team"){teamPointerOffset=off;return candidate;}
            }
            return 0;
        }
        // Read each primitive once for bounds, wireframe, capsules and head geometry.
        // The former AABB pass resolved every part again and then the hull pass repeated it.
        bool RefreshShape(Actor a,V3 root,long headPrimitive,double now,out V3 min,out V3 max){
            min=new V3(float.MaxValue,float.MaxValue,float.MaxValue);
            max=new V3(float.MinValue,float.MinValue,float.MinValue);
            var boxes=new List<V3[]>();var flat=new List<V3>();V3[] head=null;
            if(a.Parts==null)return false;
            foreach(long primitive in a.Parts){
                if(boxes.Count>=24)break;
                try{
                    V3[] corners=PartCorners(primitive);
                    // Reject detached accessories and stale part pointers.
                    if(V3.Distance(corners[0],root)>35)continue;
                    boxes.Add(corners);flat.AddRange(corners);
                    if(primitive==headPrimitive)head=corners;
                    foreach(V3 p in corners){
                        min.X=Math.Min(min.X,p.X);min.Y=Math.Min(min.Y,p.Y);min.Z=Math.Min(min.Z,p.Z);
                        max.X=Math.Max(max.X,p.X);max.Y=Math.Max(max.Y,p.Y);max.Z=Math.Max(max.Z,p.Z);
                    }
                }catch(IOException){}
            }
            if(boxes.Count==0)return false;
            if(head==null)try{if(headPrimitive>0x10000)head=PartCorners(headPrimitive);}catch(IOException){}
            a.PartBoxes=boxes.ToArray();a.Bounds=flat.ToArray();a.HeadBounds=head;
            a.HeadSize=Size(head);a.GeometryRoot=root;a.GeometryAt=now;
            return true;
        }
        Entity Describe(Actor a,bool npc,Settings s,Frame f,int slot,bool hasLocal,V3 localPosition,long localTeam,double now) {
            if(now-a.HealthAt>=0.15){
                try{float health=memory.Float(a.Humanoid+0x184),max=memory.Float(a.Humanoid+0x1a0);if(!float.IsNaN(health)&&!float.IsNaN(max)&&max>0&&max<1000000){a.Health=health;a.MaxHealth=max;a.HealthOk=health>0&&health<=1000000;}else a.HealthOk=false;}catch(IOException){}
                if(!npc)a.Team=ResolveTeamPointer(a.Player);
                a.HealthAt=now;
            }
            // ForceField refresh at 250 ms cadence. The roster scan only captures Protected at
            // actor birth; a player who walks out of the spawn shield (ForceField removed by the
            // game) stays flagged Protected until the next full roster rebuild — and the ragebot
            // wait-safe gate reads this field live, so it must reflect the current ForceField
            // state. One Find per actor per 250 ms is cheap enough to run every describe pass.
            if(!npc && a.Model>0x10000 && (a.ProtectedAt<=0 || now-a.ProtectedAt>=0.25)){
                try{a.Protected=memory.Find(a.Model,"ForceField",true)!=0;a.ProtectedAt=now;}catch(IOException){}
            }
            bool dead=!a.HealthOk;
            bool deadChams=npc?s.NpcChams:s.DeadChams;
            if(dead&&!(s.DeadChams&&deadChams))return null;
            V3 head,root;
            // Near actors are re-read every sample; far actors walk a coarser cadence. The world
            // AABB below is rebuilt from those same live reads, so a box is never a smoothed or
            // cached screen point: it is position ± size/2 folded into one min/max pair.
            double posAge=a.PosOk?now-a.PosAt:1.0;
            double approx=a.PosOk&&hasLocal?V3.Distance(a.CachedRoot,localPosition):-1;
            double posInterval=approx<0?0.008:approx<100?0.008:approx<200?0.016:approx<350?0.028:0.05;
            // A dummy that stands still does not need a 125 Hz position stream. NPC reads are
            // half the sampler's budget on a range server and none of that detail reaches the
            // screen, so they refresh at 30 Hz while players keep their full cadence.
            if(npc&&posInterval<0.033)posInterval=0.033;
            bool fresh=false;
            if(!a.PosOk||posAge>=posInterval){
                try{head=Position(a.Head);root=Position(a.Root);}catch(IOException){return null;}
                a.CachedHead=head;a.CachedRoot=root;a.PosAt=now;a.PosOk=true;fresh=true;
            }else{head=a.CachedHead;root=a.CachedRoot;}
            long headPrimitive=a.CachedHeadPrimitive;
            if(a.HeadPrimitiveFor!=a.Head||now-a.HeadPrimitiveAt>=0.25){
                try{headPrimitive=a.Head>0x10000?memory.Ptr(a.Head+Off.Primitive):0;}catch(IOException){headPrimitive=0;}
                a.CachedHeadPrimitive=headPrimitive;a.HeadPrimitiveFor=a.Head;a.HeadPrimitiveAt=now;
            }
            double distance=hasLocal?V3.Distance(root,localPosition):-1;
            double limit=npc?s.NpcDistance:s.MaxDistance;
            if(distance>=0&&distance>limit)return null;
            // The box needs two things: the root this cycle and the rig's shape around it.
            // Rebuilding every part centre at the position cadence starved the sampler - a full
            // lobby dropped to nine cycles a second, which is the lag that was showing as a box
            // trailing its character. Shape now refreshes on its own slower clock and the root
            // translates the cached shape every sample, so the outline moves at the sampler rate.
            bool onScreen=true;
            if(f.Matrix!=null&&f.Matrix.Length==16){
                P2 probe;
                if(Project(root,f.Matrix,f.Width,f.Height,out probe))onScreen=probe.X>-180&&probe.X<f.Width+180&&probe.Y>-180&&probe.Y<f.Height+180;
                else onScreen=false;
            }
            double shapeInterval;
            if(npc) shapeInterval=!onScreen?.5:distance<50?.08:distance<150?.12:.2;
            else shapeInterval=!onScreen?.35:distance<20?.035:distance<70?.05:distance<160?.08:.14;
            if(!a.LiveBoxOk||now-a.LiveAt>=shapeInterval){
                V3 lmin,lmax;
                if(RefreshShape(a,root,headPrimitive,now,out lmin,out lmax)){
                    a.LiveMinOffset=new V3(lmin.X-root.X,lmin.Y-root.Y,lmin.Z-root.Z);
                    a.LiveMaxOffset=new V3(lmax.X-root.X,lmax.Y-root.Y,lmax.Z-root.Z);
                    a.LiveBoxOk=true;
                    a.LiveAt=now;
                }else a.LiveAt=now-.02;
            }
            if(a.LiveBoxOk){
                float cx=root.X+(a.LiveMinOffset.X+a.LiveMaxOffset.X)*.5f;
                float cy=root.Y+(a.LiveMinOffset.Y+a.LiveMaxOffset.Y)*.5f;
                float cz=root.Z+(a.LiveMinOffset.Z+a.LiveMaxOffset.Z)*.5f;
                a.LiveBounds=Corners(new V3(cx,cy,cz),
                                     new V3(a.LiveMaxOffset.X-a.LiveMinOffset.X,a.LiveMaxOffset.Y-a.LiveMinOffset.Y,a.LiveMaxOffset.Z-a.LiveMinOffset.Z),
                                     new float[]{1,0,0,0,1,0,0,0,1});
            }else if(a.LiveBounds==null){
                // No readable part this tick: hold the head and root volume, never the whole screen.
                float x0=Math.Min(head.X,root.X)-1,y0=root.Y-2.6f,z0=Math.Min(head.Z,root.Z)-1;
                float x1=Math.Max(head.X,root.X)+1,y1=head.Y+.8f,z1=Math.Max(head.Z,root.Z)+1;
                a.LiveBounds=Corners(new V3((x0+x1)*.5f,(y0+y1)*.5f,(z0+z1)*.5f),new V3(x1-x0,y1-y0,z1-z0),new float[]{1,0,0,0,1,0,0,0,1});
                a.LiveAt=now;
            }
            V3 velocity=new V3();
            if(fresh&&a.LastRootAt>0&&now>a.LastRootAt){
                double dt=now-a.LastRootAt;
                if(dt>0.0005){
                    float vx=(root.X-a.LastRoot.X)/(float)dt,vy=(root.Y-a.LastRoot.Y)/(float)dt,vz=(root.Z-a.LastRoot.Z)/(float)dt;
                    vx=Math.Max(-250,Math.Min(250,vx));vy=Math.Max(-250,Math.Min(250,vy));vz=Math.Max(-250,Math.Min(250,vz));
                    velocity=new V3(vx,vy,vz);
                }
            }
            // Raw velocity is a two-sample derivative; at 300+ Hz the position noise dominates and
            // makes every prediction lead shiver. A time-constant filter removes the noise without
            // lagging a strafe: 60 ms tracks a direction change within about one rendered frame.
            if(fresh&&velocity.Valid){
                if(!a.SmoothVelocity.Valid||a.SmoothVelocity.Length<.001f)a.SmoothVelocity=velocity;
                else{
                    float alpha=(float)(1-Math.Exp(-Math.Max(.0005,Math.Min(.05,now-a.LastRootAt))/.06));
                    a.SmoothVelocity=V3.Add(a.SmoothVelocity,V3.Scale(V3.Sub(velocity,a.SmoothVelocity),alpha));
                }
                velocity=a.SmoothVelocity;
            }else if(!fresh&&a.SmoothVelocity.Valid)velocity=a.SmoothVelocity;
            if(fresh){a.LastRoot=root;a.LastRootAt=now;}
            // The tool scan walks every child of the character model and resolves each class name.
            // On a full server that was 160 model walks a second whether or not a weapon label was
            // ever drawn. It only feeds the Weapon label and the weapon anchor, so it runs for the
            // settings that read it and stays cached otherwise.
            if((s.Weapon||s.WeaponAnchor)&&now-a.WeaponAt>=0.5){
                a.WeaponAt=now;
                try{
                    string found="";
                    foreach(long child in memory.Children(a.Model)){
                        string cls=memory.Class(child);
                        if(cls=="Tool"||cls=="HopperBin"){found=memory.Name(child);break;}
                    }
                    a.Weapon=found;
                }catch(IOException){}
            }
            V3 look=new V3();
            bool wantLook=s.LookTracer||s.BackTurned||s.AimAlert;
            if(wantLook&&!npc&&now-a.LookAt>=0.05&&headPrimitive>0x10000){
                a.LookAt=now;
                try{
                    byte[] r=memory.Pool(headPrimitive+0xb0,36);
                    look=new V3(-BitConverter.ToSingle(r,8),-BitConverter.ToSingle(r,20),-BitConverter.ToSingle(r,32)).Normalized();
                    a.Look=look;
                }catch(IOException){}
            }else look=a.Look;
            V3[] bones=null;
            if(!npc&&(s.Skeleton||s.BoneBox)&&a.Bones!=null){
                double boneInterval=distance<220?0.02:distance<450?0.04:0.08;
                bool boneFacing=true;
                float[] priorMatrix=f.Matrix;
                if(priorMatrix!=null&&priorMatrix.Length==16&&f.Width>1&&f.Height>1){P2 hp;boneFacing=Project(head,priorMatrix,f.Width,f.Height,out hp);}
                double bonePhase=(a.Player&7)*boneInterval*0.125;
                if(a.BonePoints==null||(boneFacing&&now-a.BonesAt>=boneInterval+bonePhase)){
                    var points=new V3[5];
                    for(int j=0;j<5;j++){try{points[j]=a.Bones[j]>0x10000?Position(a.Bones[j]):root;}catch(IOException){points[j]=root;}}
                    a.BonePoints=points;a.BonesAt=now;a.BonesRoot=root;
                    if(s.BoneBox)a.BoneBox=BoneBounds(points,root,head,a.HeadSize);
                }
                bones=Entity.Translate(a.BonePoints,V3.Sub(root,a.BonesRoot));
            }else if(!s.BoneBox)a.BoneBox=null;
            V3 offset=a.GeometryAt>0?V3.Sub(root,a.GeometryRoot):new V3();
            if(!offset.Valid)offset=new V3();
            float headHeight=a.HeadSize.Y>0.01f?a.HeadSize.Y:1.4f;
            bool team=!npc&&localTeam!=0&&a.Team==localTeam;
            Entity e=new Entity();e.RootPart=a.Root;
            e.Id=a.Player;e.ModelId=a.Model;e.HeadPrimitive=headPrimitive;e.Name=a.Name;e.Head=head;e.Root=root;e.Velocity=velocity;e.Offset=offset;e.HeadSize=a.HeadSize;e.HeadTop=head.Y+headHeight*.5f;e.Look=look;
            e.Health=a.Health;e.MaxHealth=a.MaxHealth;e.Distance=distance;e.Team=team;e.Npc=npc;e.Dead=dead;e.Weapon=a.Weapon??"";e.Protected=a.Protected;
            e.Bones=bones;e.Bounds=a.LiveBounds;e.BoxBounds=Entity.Translate(a.BoneBox,V3.Sub(root,a.BonesRoot));e.HeadBounds=a.HeadBounds;e.PartBoxes=a.PartBoxes;e.OnScreen=true;
            return e;
        }
        static V3[] BoneBounds(V3[] points,V3 root,V3 head,V3 headSize){
            float minX=float.MaxValue,minY=float.MaxValue,minZ=float.MaxValue,maxX=float.MinValue,maxY=float.MinValue,maxZ=float.MinValue;
            float headHeight=headSize.Y>0.01f?headSize.Y:1.4f;
            for(int i=0;i<points.Length;i++){V3 p=points[i];if(!p.Valid)continue;minX=Math.Min(minX,p.X);minY=Math.Min(minY,p.Y);minZ=Math.Min(minZ,p.Z);maxX=Math.Max(maxX,p.X);maxY=Math.Max(maxY,p.Y);maxZ=Math.Max(maxZ,p.Z);}
            if(minX==float.MaxValue)return null;
            minX=Math.Min(minX,head.X)-.42f;maxX=Math.Max(maxX,head.X)+.42f;
            minZ=Math.Min(minZ,head.Z)-.42f;maxZ=Math.Max(maxZ,head.Z)+.42f;
            minY=Math.Min(minY,root.Y)-.35f;maxY=Math.Max(maxY,head.Y+headHeight*.5f);
            return Corners(new V3((minX+maxX)*.5f,(minY+maxY)*.5f,(minZ+maxZ)*.5f),new V3(maxX-minX,maxY-minY,maxZ-minZ),new float[]{1,0,0,0,1,0,0,0,1});
        }
        static V3 Size(V3[] corners){
            if(corners==null||corners.Length<8)return new V3();
            float minX=float.MaxValue,minY=float.MaxValue,minZ=float.MaxValue,maxX=float.MinValue,maxY=float.MinValue,maxZ=float.MinValue;
            foreach(V3 p in corners){minX=Math.Min(minX,p.X);minY=Math.Min(minY,p.Y);minZ=Math.Min(minZ,p.Z);maxX=Math.Max(maxX,p.X);maxY=Math.Max(maxY,p.Y);maxZ=Math.Max(maxZ,p.Z);}
            return new V3(maxX-minX,maxY-minY,maxZ-minZ);
        }
        Frame Sample(Settings settings,double now,int slot) {
            // Published frames are never recycled while the UI may still be painting them.
            Frame f=new Frame();f.Matrix=Current.Matrix;
            f.Window=process.MainWindowHandle; f.Build=Path.GetFileName(Path.GetDirectoryName(process.MainModule.FileName));
            Native.Rect rect; Native.Point origin=new Native.Point();
            if(f.Window==IntPtr.Zero||Native.IsIconic(f.Window)||!Native.GetClientRect(f.Window,out rect)||!Native.ClientToScreen(f.Window,ref origin))throw new IOException("Roblox window is not available.");
            f.Width=rect.Right;f.Height=rect.Bottom;f.X=origin.X;f.Y=origin.Y;if(f.Width<1||f.Height<1)throw new IOException("Roblox is minimized.");
            // Foreground is a process question, not a window-handle question. Roblox can put a
            // child or a fresh top-level window in front (loading screen, fullscreen transition)
            // while the game is still the thing the user is playing; comparing handles alone made
            // the overlay drop out for the whole match.
            IntPtr foreground=Native.GetForegroundWindow();
            f.Foreground=foreground==f.Window;
            if(!f.Foreground&&foreground!=IntPtr.Zero){
                uint foregroundProcess;
                Native.GetWindowThreadProcessId(foreground,out foregroundProcess);
                f.Foreground=foregroundProcess==(uint)process.Id;
            }
            V3 localPosition=new V3();bool hasLocal=false;try{if(localRoot!=0){localPosition=Position(localRoot);hasLocal=true;}}catch(IOException){}
            f.Local=localPosition;
            long localTeam=local!=0?ResolveTeamPointer(local):0;
            f.EntityCount=0;
            long tDesc=Stopwatch.GetTimestamp();
            Actor[] playerList=actorsView;
            foreach(var actor in playerList){
                Entity e=Describe(actor,false,settings,f,slot,hasLocal,localPosition,localTeam,now);
                if(e!=null&&f.EntityCount<f.Entities.Length){e.Index=f.EntityCount;f.Entities[f.EntityCount++]=e;}
            }
            f.NpcCount=0;
            bool wantNpcs=settings.WantsNpcScan;
            if(wantNpcs){
                Actor[] npcList=npcsView;
                foreach(var actor in npcList){
                    Entity e=Describe(actor,true,settings,f,slot,hasLocal,localPosition,localTeam,now);
                    if(e!=null&&f.NpcCount<f.Npcs.Length){e.Index=f.NpcCount;f.Npcs[f.NpcCount++]=e;}
                }
            }
            // The camera is read after every world position. That ordering is what keeps the boxes glued while the mouse moves.
            long tMatrix=Stopwatch.GetTimestamp();
            f.Matrix=ReadMatrix(memory,visual);
            f.MatrixMs=(Stopwatch.GetTimestamp()-tMatrix)*1000.0/Stopwatch.Frequency;
            f.DescMs=(tMatrix-tDesc)*1000.0/Stopwatch.Frequency;
            if(f.Matrix==null)throw new IOException("View matrix validation failed.");
            try{f.Eye=FreshEye();}catch{f.Eye=new V3();}
            f.Map=mapData;
            f.SampledAt=now;f.Ready=true;
            long tAim=Stopwatch.GetTimestamp();
            AimSelect(f,settings);
            f.AimMs=(Stopwatch.GetTimestamp()-tAim)*1000.0/Stopwatch.Frequency;
            f.Status=Paused?"Paused":(f.Foreground?"Connected":"Connected · game unfocused");
            f.Detail=f.EntityCount==0?"No eligible player characters; roster="+playerList.Length+"; local character="+(localModel!=0)+".":f.EntityCount+" players · "+f.NpcCount+" NPCs · view matrix read last";
            long tCam=Stopwatch.GetTimestamp();
            Camera(f,settings);Movement(f,settings);
            f.CamMs=(Stopwatch.GetTimestamp()-tCam)*1000.0/Stopwatch.Frequency;
            long tExtra=Stopwatch.GetTimestamp();
            ExtraFrame(f,settings,now);
            f.ExtraMs=(Stopwatch.GetTimestamp()-tExtra)*1000.0/Stopwatch.Frequency;
            f.HitmarkerAt=hitmarkerStamp;
            f.Stamp=Stopwatch.GetTimestamp();
            return f;
        }
        void Camera(Frame f,Settings s){
            try{
                long camera=workspace==0?0:memory.Ptr(workspace+Off.CurrentCamera);
                if(camera==0||memory.Class(camera)!="Camera")throw new IOException("Unavailable");
                float current=memory.Float(camera+Off.FieldOfView);
                if(float.IsNaN(current)||current<.02||current>3.13)throw new IOException("Unavailable");
                // The FOV write is wanted when the master is on or when the user moved either
                // value away from stock. One switch used to gate the whole tab.
                bool cameraWanted=s.CameraOverride||s.CameraZoom!=100||Math.Abs(s.CameraFov-90)>.01;
                if(!cameraWanted||Paused){RestoreCamera();f.CameraDegrees=memory.Float(camera+Off.FieldOfView)*180/(float)Math.PI;f.CameraStatus=cameraWanted?"Standby":"Off";return;}
                if(cameraSaved!=camera){RestoreCamera();cameraSaved=camera;originalFov=current;}
                float zoom=Math.Max(.25f,Math.Min(4f,s.CameraZoom/100f));
                lastFov=s.CameraFov*(float)Math.PI/180/zoom;
                if(Math.Abs(current-lastFov)>.001)memory.SetFloat(camera+Off.FieldOfView,lastFov);
                f.CameraDegrees=memory.Float(camera+Off.FieldOfView)*180/(float)Math.PI;
                f.CameraStatus=Math.Abs(f.CameraDegrees-(s.CameraFov/zoom))<.1?"Active":"Unavailable";
            }catch(Exception ex){RestoreCamera();f.CameraStatus=ex.Message;}
        }
        void RestoreCamera(){if(cameraSaved!=0&&memory!=null)try{if(memory.Class(cameraSaved)=="Camera"&&Math.Abs(memory.Float(cameraSaved+Off.FieldOfView)-lastFov)<0.001)memory.SetFloat(cameraSaved+Off.FieldOfView,originalFov);}catch{}cameraSaved=0;}
        void RestoreSpeed(){if(speedSaved!=0&&memory!=null)try{if(memory.Class(speedSaved)=="Humanoid"&&Math.Abs(memory.Float(speedSaved+0x1c8)-writtenSpeed)<.01)memory.SetFloat(speedSaved+0x1c8,originalSpeed);}catch{}speedSaved=0;}
        void WriteVelocity(long primitive,V3 v){byte[] data=new byte[12];Buffer.BlockCopy(BitConverter.GetBytes(v.X),0,data,0,4);Buffer.BlockCopy(BitConverter.GetBytes(v.Y),0,data,4,4);Buffer.BlockCopy(BitConverter.GetBytes(v.Z),0,data,8,4);memory.SetBytes(primitive+0xe0,data);}
        void RestoreFly(){if(flyPart!=0&&memory!=null)try{if(memory.Ptr(flyPart+Off.Primitive)==flyPrimitive&&V3.Distance(memory.Vector(flyPrimitive+0xe0),lastVelocity)<10)WriteVelocity(flyPrimitive,originalVelocity);}catch{}flyPart=flyPrimitive=0;}
        void RestoreCollision(){if(memory!=null)foreach(var saved in collisionSaved)try{if(memory.Ptr(saved.Item1+Off.Primitive)==saved.Item2){byte current=memory.Read(saved.Item2+0x1be,1)[0];memory.SetBytes(saved.Item2+0x1be,new[]{(byte)((current&~8)|(saved.Item3&8))});}}catch{}collisionSaved.Clear();}
        // CanQuery is the flag the engine's raycasts obey by default; CanCollide is what a raycast
        // that sets RespectCanCollide reads instead. Clearing both on the scanned world parts
        // makes the shot pass through walls under either raycast mode. The flag byte is captured
        // before the first clear so turning noclip off restores every part exactly once.
        readonly Dictionary<long,byte> querySaved=new Dictionary<long,byte>();
        double noclipBulletsAt;
        void ApplyNoclipBullets(bool on){
            if(!on){RestoreNoclipBullets();return;}
            if(memory==null||watch.Elapsed.TotalSeconds-noclipBulletsAt<.5)return;
            noclipBulletsAt=watch.Elapsed.TotalSeconds;
            MapData map=mapData;
            if(map==null||map.Parts==null)return;
            for(int i=0;i<map.Parts.Length;i++){
                long primitive=map.Parts[i].Primitive;
                if(primitive<0x10000)continue;
                try{
                    byte flags=memory.Read(primitive+0x1be,1)[0];
                    if(!querySaved.ContainsKey(primitive))querySaved[primitive]=flags;
                    if((flags&0x28)==0)continue;
                    memory.SetBytes(primitive+0x1be,new[]{(byte)(flags&~0x28)});
                }catch(IOException){}
            }
        }
        void RestoreNoclipBullets(){
            if(querySaved.Count==0)return;
            // Only the two bits this feature clears are restored. Wall parts are not ours: a door
            // or platform can legitimately change Anchored/CanTouch while noclip is on, and a
            // whole-byte restore would put those bits back to their pre-noclip state.
            if(memory!=null)foreach(var pair in querySaved)try{
                byte current=memory.Read(pair.Key,1)[0];
                byte merged=(byte)((current&~0x28)|(pair.Value&0x28));
                if(current!=merged)memory.SetBytes(pair.Key,new[]{merged});
            }catch(IOException){}
            querySaved.Clear();
        }
        void RestoreMovement(){RestoreSpeed();RestoreFly();RestoreCollision();RestoreNoclipBullets();speedVelocityMode=false;speedReverts=0;movementStatus="Off";}
        // Walkspeed fallback. When the property is enforced, movement in the camera-relative key
        // direction is written straight to the assembly. The vertical component is left alone so
        // this never fights a jump or a fall; only the horizontal velocity is replaced.
        void SpeedVelocity(Settings s){
            float forward=(Native.Down(87)?1:0)-(Native.Down(83)?1:0),side=(Native.Down(68)?1:0)-(Native.Down(65)?1:0);
            if((forward==0&&side==0)||localRoot<0x10000||workspace==0)return;
            try{
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera<0x10000||memory.Class(camera)!="Camera")return;
                byte[] r=memory.Pool(camera+0xc0,36);
                float fx=-BitConverter.ToSingle(r,8),fz=-BitConverter.ToSingle(r,32);
                float length=(float)Math.Sqrt(fx*fx+fz*fz);
                if(length<.01f)return;
                fx/=length;fz/=length;
                float dx=fx*forward-fz*side,dz=fz*forward+fx*side;
                float norm=(float)Math.Sqrt(dx*dx+dz*dz);
                if(norm<.001f)return;
                V3 velocity=LocalVelocity();
                if(!velocity.Valid||Math.Abs(velocity.Y)>400)return;
                ClampLocalVelocity(new V3(dx/norm*s.MoveSpeed,velocity.Y,dz/norm*s.MoveSpeed));
            }catch(IOException){}
        }
        void Movement(Frame f,Settings s){
            // Same rule as the exploit pass: focus belongs to whatever the user is clicking,
            // not to whether movement is wanted. Pausing or losing the client is the off switch.
            if(Paused||(!s.SpeedEnabled&&!s.FlyEnabled&&!s.NoclipEnabled)){RestoreMovement();f.MovementStatus="Off";return;}
            if(watch.Elapsed.TotalSeconds-movementAt<.02){f.MovementStatus=movementStatus;return;}
            movementAt=watch.Elapsed.TotalSeconds;
            try{
                if(localModel<0x10000||localHumanoid<0x10000||localRoot<0x10000)throw new IOException("Character unavailable");
                if(s.SpeedEnabled){
                    if(s.SpeedMode=="Velocity"){
                        // Velocity mode is the reliable one: the client owns WalkSpeed and
                        // rewrites it from its own state every frame, so the assembly is the only
                        // surface that actually reaches the physics step. The property is still
                        // captured so turning speed off can restore a value the game never saw.
                        if(speedSaved!=localHumanoid){RestoreSpeed();try{originalSpeed=memory.Float(localHumanoid+0x1c8);}catch(IOException){originalSpeed=16;}speedSaved=localHumanoid;}
                        writtenSpeed=s.MoveSpeed;speedVelocityMode=true;speedReverts=0;
                        // Assembly drives the physics step, but a game that reads WalkSpeed for its
                        // own movement controller needs the property too. Writing both costs one
                        // store and covers both kinds of client.
                        try{if(Math.Abs(memory.Float(localHumanoid+0x1c8)-writtenSpeed)>.001f)memory.SetFloat(localHumanoid+0x1c8,writtenSpeed);}catch(IOException){}
                        SpeedVelocity(s);
                    }else{
                        float current=memory.Float(localHumanoid+0x1c8);if(float.IsNaN(current)||current<0||current>1000)throw new IOException("Speed layout unavailable");if(speedSaved!=localHumanoid){RestoreSpeed();originalSpeed=current;speedSaved=localHumanoid;speedReverts=0;speedVelocityMode=false;}writtenSpeed=s.MoveSpeed;
                        if(!speedVelocityMode){
                            if(Math.Abs(current-writtenSpeed)>.001f)memory.SetFloat(localHumanoid+0x1c8,writtenSpeed);
                            // A property reverted to the authored value between two ticks means
                            // the game enforces WalkSpeed. Eight sightings and the assembly is
                            // driven directly instead, which is the same write fly proves works.
                            if(Math.Abs(current-writtenSpeed)>.5f)speedReverts++;else if(speedReverts>0)speedReverts--;
                            if(speedReverts>=8)speedVelocityMode=true;
                        }
                        if(speedVelocityMode)SpeedVelocity(s);
                    }
                }else{speedVelocityMode=false;speedReverts=0;RestoreSpeed();}
                if(s.FlyEnabled){
                    long primitive=memory.Ptr(localRoot+Off.Primitive);
                    if(flyPart!=localRoot||flyPrimitive!=primitive){RestoreFly();originalVelocity=memory.Vector(primitive+0xe0);flyPart=localRoot;flyPrimitive=primitive;}
                    long camera=memory.Ptr(workspace+Off.CurrentCamera);if(memory.Class(camera)!="Camera")throw new IOException("Camera unavailable");
                    byte[] r=memory.Pool(camera+0xc0,36);float fx=-BitConverter.ToSingle(r,8),fz=-BitConverter.ToSingle(r,32),length=(float)Math.Sqrt(fx*fx+fz*fz);if(length<.01)length=1;fx/=length;fz/=length;
                    float forward=(Native.Down(87)?1:0)-(Native.Down(83)?1:0),side=(Native.Down(68)?1:0)-(Native.Down(65)?1:0),vertical=(Native.Down(32)?1:0)-(Native.Down(17)?1:0);
                    V3 velocity=new V3(fx*forward-fz*side,vertical,fz*forward+fx*side);
                    float norm=(float)Math.Sqrt(velocity.X*velocity.X+velocity.Y*velocity.Y+velocity.Z*velocity.Z);
                    if(norm>0){velocity.X=velocity.X/norm*s.FlySpeed;velocity.Y=velocity.Y/norm*s.FlySpeed;velocity.Z=velocity.Z/norm*s.FlySpeed;}
                    if(!velocity.Valid)throw new IOException("Invalid velocity");WriteVelocity(primitive,velocity);lastVelocity=velocity;
                }else RestoreFly();
                if(s.NoclipEnabled){if(collisionSaved.Count==0)foreach(long part in memory.Children(localModel))try{string cls=memory.Class(part);if(cls!="Part"&&cls!="MeshPart"&&cls!="UnionOperation")continue;long primitive=memory.Ptr(part+Off.Primitive);collisionSaved.Add(Tuple.Create(part,primitive,memory.Read(primitive+0x1be,1)[0]));}catch(IOException){}if(watch.Elapsed.TotalSeconds-noclipAt>=.1){noclipAt=watch.Elapsed.TotalSeconds;foreach(var entry in collisionSaved){if(memory.Ptr(entry.Item1+Off.Primitive)!=entry.Item2)continue;try{byte flags=memory.Read(entry.Item2+0x1be,1)[0];if((flags&8)!=0)memory.SetBytes(entry.Item2+0x1be,new[]{(byte)(flags&~8)});}catch(IOException){}}}}else RestoreCollision();
                // Bullets travel through the same geometry the body does. Clearing CanQuery on the
                // scanned world parts makes every client raycast ignore them, which is what a
                // wall-penetrating shot is: the same collision decision, one flag over.
                ApplyNoclipBullets(s.NoclipEnabled&&s.NoclipBullets);
                movementStatus="Experimental";
            }catch(Exception ex){RestoreMovement();movementStatus=ex.Message;}
            f.MovementStatus=movementStatus;
        }
        void Loop() {
            // The sampler is a guest on the game's machine. BelowNormal keeps the client's
            // render thread ahead of every read this loop issues; at Normal priority a busy
            // lobby let the sampler compete with the frame the player is looking at.
            Thread.CurrentThread.Priority=ThreadPriority.BelowNormal;
            double previous=watch.Elapsed.TotalSeconds;
            IntPtr timer=Native.CreateWaitableTimerEx(IntPtr.Zero,null,2,0x1F0003);
            while(Running){
                double start=watch.Elapsed.TotalSeconds;Settings s=Config;
                try {
                    if(memory==null)Attach(start);
                    if(memory!=null){
                        if(process.HasExited){Disconnect();Current=new Frame();}
                        else{
                            if(start-rosterAt>1){Roster();rosterAt=start;}
                            if(s.SilentAim)EnsureSilentHook();else{StopSilentHook();RestoreSilent();SilentRelease();}
                            int slot=1-frameSlot;
                            Frame frame=Sample(s,start,slot);samples++;
                            if(start-measureAt>=1){hz=samples/(start-measureAt);samples=0;measureAt=start;}
                            frame.Hz=hz;frame.ReadMs=(watch.Elapsed.TotalSeconds-start)*1000;
                            // Publish is a single reference swap; the render thread never takes a lock.
                            Current=frame;frameSlot=slot;
                        }
                    }
                }catch(Exception ex){string build=Current.Build;Disconnect();Current=new Frame{Status="Connection unavailable",Build=build,Detail=ex.Message};}
                previous=start;
                // Rate is a ceiling, not a promise. The old loop honoured 240/s literally and
                // read the client 190+ times a second. Every read takes the target's address
                // locking, and the game pays for each one; 90/s sits above the compositor's
                // present rate and below the point where reads start costing frames. Unfocused
                // or paused drops to 20/s - there is nothing on screen to keep up with.
                double ceiling=Math.Min(s.Rate,60);
                double targetInterval=memory==null?0.1:(Current.Foreground&&!Paused?1.0/ceiling:1.0/10);
                double cost=Math.Max(0.0,watch.Elapsed.TotalSeconds-start);
                // A rate the machine cannot service is not a rate. When one sample costs more than
                // 1/Rate the old loop never waited at all: it went straight from the sample into the
                // fine-phase spin and back, holding a full core at 100% for the whole session. That
                // core belongs to the game and to the compositor. Demand no more than the sample
                // costs, with a tenth of the interval left over as idle time.
                if(cost>0.0004)targetInterval=Math.Max(targetInterval,cost*1.15);
                // A sample that took 6 ms or more is the client's address space under pressure,
                // not a slow loop. Chasing that with another read at the same rate is how the ESP
                // lags the game it is drawn over, so the loop backs off proportionally until the
                // reads get cheap again. Recovery is automatic: the interval collapses as soon as
                // cost does.
                if(cost>0.006)targetInterval=Math.Max(targetInterval,cost*1.8);
                double remaining=targetInterval-cost;
                if(remaining>0.0002){
                    long due=-(long)(Math.Min(remaining,0.1)*10000000);
                    if(timer!=IntPtr.Zero&&Native.SetWaitableTimer(timer,ref due,0,IntPtr.Zero,IntPtr.Zero,false))Native.WaitForSingleObject(timer,200);
                    else Thread.Sleep(Math.Max(1,(int)Math.Ceiling(remaining*1000)));
                }
                // The timer is created with CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, so it lands on
                // the deadline within half a millisecond. A hand-rolled SpinWait here bought the
                // same accuracy for a whole core; eight yields catch the last instant instead.
                double deadline=start+targetInterval;int guard=0;
                while(watch.Elapsed.TotalSeconds<deadline&&guard++<8)Thread.Yield();
            }
            if(timer!=IntPtr.Zero)Native.CloseHandle(timer);Disconnect();
        }
    }
}
