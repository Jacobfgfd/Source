// C# 5 / .NET Framework 4.8 / Windows x64
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Sixteen {
    public partial class Engine {
        long lighting,world;bool fullbrightApplied;
        readonly Dictionary<long,byte[]> lightingSaved=new Dictionary<long,byte[]>();
        readonly Dictionary<long,byte[]> hitboxSaved=new Dictionary<long,byte[]>();
        readonly Dictionary<long,float> freezeSaved=new Dictionary<long,float>();
        readonly Dictionary<long,byte[]> humanoidSaved=new Dictionary<long,byte[]>();
        double extraAt,afkAt,rageTpAt,freezeAt,hitboxAt,undergroundAt;
        bool prevFreecamTp,prevPlatform,undergroundArmed;
        V3 undergroundOrigin;
        long hitTarget;double hitAt;float hitHealth;bool hitArmed;
        long hitmarkerStamp;
        long gravityAddress;float gravityOriginal;bool gravityCaptured;
        long freecamCamera;byte[] freecamOriginal;V3 freecamPos;double freecamAt;
        long orbitCamera;byte[] orbitOriginal;
        float antiApplied;
        long neckPart;byte[] neckSaved;
        long cameraTypeSaved;int cameraTypeOriginal;bool cameraTypeCaptured;
        // Exploit v2 state. Jump edge, blink pacing, anti-void anchor, freeze hold.
        bool jumpHeld;V3 safeSpot;bool safeOk;double safeAt,voidAt,teleportAt;
        // Void spam state. The anchor is the spot the rig came from, so every cycle ends where
        // the player actually was standing.
        bool voidArmed,voidPhase,voidHealthOk;V3 voidAnchor;double voidCycleAt;float voidHealth;

        bool ResolveLighting(){
            if(memory==null||dataModel==0)return false;
            if(lighting>0x10000)return true;
            try{lighting=memory.Find(dataModel,"Lighting",true);}catch(IOException){lighting=0;}
            return lighting>0x10000;
        }
        bool ResolveWorld(){
            if(memory==null||workspace==0)return false;
            if(world>0x10000)return true;
            long candidate=0;
            try{candidate=memory.Ptr(workspace+0x3f8);}catch(IOException){candidate=0;}
            if(ValidWorld(candidate)){world=candidate;return true;}
            // A world can sit one hop further when Workspace carries a shared_ptr-like wrapper at
            // the same offset. Try the second slot before giving up on the chain.
            try{candidate=memory.Ptr(workspace+0x400);}catch(IOException){candidate=0;}
            if(ValidWorld(candidate)){world=candidate;return true;}
            world=0;return false;
        }
        // A pointer at Workspace+0x3F8 is only the physics world if its gravity field holds a
        // believable acceleration. That one read rejects every stale or unrelated pointer the
        // chain can hand back after a server hop.
        bool ValidWorld(long w){
            if(w<=0x10000)return false;
            try{
                float g=memory.Float(w+0x218);
                return !float.IsNaN(g)&&!float.IsInfinity(g)&&g>=0&&g<=1000;
            }catch(IOException){return false;}
        }
        long GravityAddress(){
            if(ResolveWorld())return world+0x218;
            // Workspace also publishes gravity directly. It is the same float the physics step
            // reads, so writing it is the fallback when the World chain does not resolve.
            if(memory!=null&&workspace>0x10000)try{
                float g=memory.Float(workspace+0x9f8);
                if(!float.IsNaN(g)&&!float.IsInfinity(g)&&g>=0&&g<=1000)return workspace+0x9f8;
            }catch(IOException){}
            return 0;
        }
        void ApplyGravity(Settings s){
            if(memory==null)return;
            if(!s.GravityOn){
                if(gravityCaptured)try{memory.SetFloat(gravityAddress,gravityOriginal);}catch(IOException){}
                gravityCaptured=false;return;
            }
            long address=GravityAddress();
            if(address==0)return;
            try{
                if(!gravityCaptured||gravityAddress!=address){gravityAddress=address;gravityOriginal=memory.Float(address);gravityCaptured=true;}
                memory.SetFloat(address,s.GravityV);
            }catch(IOException){}
        }
        static byte[] ColorBytes(string hex){
            if(hex==null||hex.Length<7)return null;
            int r=Convert.ToInt32(hex.Substring(1,2),16),g=Convert.ToInt32(hex.Substring(3,2),16),b=Convert.ToInt32(hex.Substring(5,2),16);
            float[] values={r/255f,g/255f,b/255f};
            byte[] data=new byte[12];Buffer.BlockCopy(values,0,data,0,12);return data;
        }
        void SaveLighting(long address,int size){
            if(lightingSaved.ContainsKey(address))return;
            try{lightingSaved[address]=memory.Read(address,size);}catch(IOException){}
        }
        void ColorField(long address,bool on,string hex){
            if(!on)return;
            byte[] data=ColorBytes(hex);if(data==null)return;
            SaveLighting(address,12);
            try{
                // A write costs milliseconds against this client; a read costs microseconds.
                // Lighting values only need to land when they differ from what is already there,
                // so a steady scene performs twelve reads per tick instead of twelve writes.
                byte[] live=memory.Read(address,12);
                bool same=true;for(int i=0;i<12;i++)if(live[i]!=data[i]){same=false;break;}
                if(!same)memory.SetBytes(address,data);
            }catch(IOException){}
        }
        void FloatField(long address,bool on,float value){
            if(!on)return;
            SaveLighting(address,4);
            try{
                float live=memory.Float(address);
                if(live!=value)memory.SetBytes(address,BitConverter.GetBytes(value));
            }catch(IOException){}
        }
        void ApplyLighting(Settings s){
            // Toggling Fullbright off while a manual override is still on must not leave the
            // preset's white ambient behind. Restore everything once, then the manual fields
            // below re-save and reapply on this same tick.
            if(!s.Fullbright&&fullbrightApplied){RestoreLighting();fullbrightApplied=false;}
            // Every switch owns its own field. The master toggle is a convenience, not a gate:
            // turning on "Ambient colour" while "Lighting override" was off used to run this
            // straight into the restore branch, which read as the whole tab being dead.
            bool any=s.LightingOverride||s.Fullbright||s.AmbientOn||s.OutdoorOn||s.ShiftOn
                ||s.BrightnessOn||s.ExposureOn||s.ClockOn||s.ShadowOn||s.FogOn
                ||s.DiffuseOn||s.SpecularOn;
            if(!any){RestoreLighting();return;}
            if(!ResolveLighting())return;
            if(s.Fullbright)fullbrightApplied=true;
            // Fullbright is a one-switch preset on top of the per-field overrides. It runs after
            // them so the preset wins when both are enabled, and its fields save originals
            // through the same dictionary as everything else.
            if(s.Fullbright){
                ColorField(lighting+0xb8,true,"#FFFFFF");
                ColorField(lighting+0xe8,true,"#FFFFFF");
                FloatField(lighting+0x100,true,2f);
                FloatField(lighting+0x10c,true,.4f);
                FloatField(lighting+0x118,true,100000);
                FloatField(lighting+0x114,true,100000);
            }
            ColorField(lighting+0xb8,s.AmbientOn,s.AmbientColor);
            ColorField(lighting+0xe8,s.OutdoorOn,s.OutdoorColor);
            ColorField(lighting+0xd0,s.ShiftOn,s.ShiftTopColor);
            ColorField(lighting+0xc4,s.ShiftOn,s.ShiftBottomColor);
            ColorField(lighting+0xdc,s.FogOn,s.FogColorU);
            FloatField(lighting+0x100,s.BrightnessOn,s.BrightnessV/100f);
            FloatField(lighting+0x10c,s.ExposureOn,s.ExposureV/100f);
            FloatField(lighting+0xb0,s.ClockOn,s.ClockV);
            FloatField(lighting+0x8e,s.ShadowOn,s.ShadowSoftnessV/100f);
            FloatField(lighting+0x118,s.FogOn,s.FogStartV);
            FloatField(lighting+0x114,s.FogOn,s.FogEndV);
            FloatField(lighting+0x104,s.DiffuseOn,s.DiffuseScaleV/100f);
            FloatField(lighting+0x108,s.SpecularOn,s.SpecularScaleV/100f);
        }
        void RestoreLighting(){
            if(lightingSaved.Count==0)return;
            if(memory!=null)foreach(var pair in lightingSaved)try{memory.SetBytes(pair.Key,pair.Value);}catch(IOException){}
            lightingSaved.Clear();
        }
        void ApplyCameraType(Settings s,bool active){
            if(memory==null||workspace==0)return;
            long camera=0;
            try{camera=memory.Ptr(workspace+Off.CurrentCamera);}catch(IOException){return;}
            if(camera<0x10000)return;
            if(!active){if(cameraTypeCaptured&&cameraTypeSaved==camera)try{memory.SetBytes(camera+0x120,BitConverter.GetBytes(cameraTypeOriginal));}catch(IOException){}cameraTypeCaptured=false;return;}
            int wanted=s.CameraType=="Fixed"?0:s.CameraType=="Scriptable"?6:5;
            try{
                if(!cameraTypeCaptured||cameraTypeSaved!=camera){cameraTypeOriginal=BitConverter.ToInt32(memory.Read(camera+0x120,4),0);cameraTypeSaved=camera;cameraTypeCaptured=true;}
                if(BitConverter.ToInt32(memory.Read(camera+0x120,4),0)!=wanted)memory.SetBytes(camera+0x120,BitConverter.GetBytes(wanted));
            }catch(IOException){}
        }
        bool LocalReady(){return memory!=null&&localHumanoid>0x10000&&localRoot>0x10000;}
        void SaveHumanoid(long hum,long address,int size){
            if(humanoidSaved.ContainsKey(address))return;
            try{humanoidSaved[address]=memory.Read(address,size);}catch(IOException){}
        }
        void RestoreHumanoidSaved(){
            if(humanoidSaved.Count==0)return;
            if(memory!=null)foreach(var pair in humanoidSaved)try{memory.SetBytes(pair.Key,pair.Value);}catch(IOException){}
            humanoidSaved.Clear();
            freezeSaved.Clear();
            cameraTypeCaptured=false;
        }
        void SetByte(long address,byte value){try{memory.SetBytes(address,new[]{value});}catch(IOException){}}
        void SetFloatSafe(long address,float value){try{memory.SetFloat(address,value);}catch(IOException){}}
        V3 LocalVelocity(){
            try{return memory.Vector(memory.Ptr(localRoot+Off.Primitive)+0xe0);}catch(IOException){return new V3();}
        }
        void ClampLocalVelocity(V3 v){
            try{WriteVelocity(memory.Ptr(localRoot+Off.Primitive),v);}catch(IOException){}
        }
        static byte[] PosBytes(V3 p){
            byte[] data=new byte[12];
            Buffer.BlockCopy(BitConverter.GetBytes(p.X),0,data,0,4);
            Buffer.BlockCopy(BitConverter.GetBytes(p.Y),0,data,4,4);
            Buffer.BlockCopy(BitConverter.GetBytes(p.Z),0,data,8,4);
            return data;
        }
        // Teleport with the assembly velocity cleared. Writing a position while the old velocity is
        // still large makes the physics step resolve an overlap at speed, which is what kicks or
        // crashes a client when the destination is inside geometry.
        bool PlaceLocal(V3 p){
            if(memory==null||localRoot<0x10000||!p.Valid)return false;
            try{
                long primitive=memory.Ptr(localRoot+Off.Primitive);
                if(primitive<0x10000)return false;
                memory.SetBytes(primitive+Off.PrimitivePosition,PosBytes(p));
                memory.SetBytes(primitive+0xe0,new byte[12]);
                return true;
            }catch(IOException){return false;}
        }
        void Orbit(Settings s,double now){
            if(!s.OrbitTarget||rageTarget==0||!LocalReady()){
                if(orbitCamera!=0&&orbitOriginal!=null&&memory!=null)try{memory.SetBytes(orbitCamera+0xe4,orbitOriginal);}catch(IOException){}
                orbitCamera=0;orbitOriginal=null;return;
            }
            Entity e=FindEntity(Current,rageTarget);if(e==null)return;
            long camera=0;
            try{camera=memory.Ptr(workspace+Off.CurrentCamera);}catch(IOException){return;}
            if(camera<0x10000)return;
            try{
                if(orbitCamera!=camera||orbitOriginal==null){orbitCamera=camera;orbitOriginal=memory.Read(camera+0xe4,12);}
                double angle=now*1.6;
                V3 center=new V3(e.Root.X,e.Root.Y+2f,e.Root.Z);
                V3 position=new V3((float)(center.X+Math.Cos(angle)*s.OrbitDistance),center.Y+1.5f,(float)(center.Z+Math.Sin(angle)*s.OrbitDistance));
                byte[] rotation=RotationBytes(V3.Sub(center,position));
                if(rotation==null)return;
                lock(cameraLock){memory.SetBytes(camera+0xe4,PosBytes(position));memory.SetBytes(camera+0xc0,rotation);}
            }catch(IOException){}
        }
        void Freecam(Settings s){
            if(!s.Freecam||!LocalReady()){
                if(freecamCamera!=0&&freecamOriginal!=null&&memory!=null)try{memory.SetBytes(freecamCamera+0xe4,freecamOriginal);}catch(IOException){}
                freecamCamera=0;freecamOriginal=null;return;
            }
            long camera=0;
            try{camera=memory.Ptr(workspace+Off.CurrentCamera);}catch(IOException){return;}
            if(camera<0x10000)return;
            double now=watch.Elapsed.TotalSeconds;
            try{
                if(freecamCamera!=camera||freecamOriginal==null){
                    freecamCamera=camera;freecamOriginal=memory.Read(camera+0xe4,12);freecamPos=memory.Vector(camera+0xe4);freecamAt=now;
                }
                double dt=now-freecamAt;freecamAt=now;
                if(dt<=0||dt>.25)dt=.016;
                byte[] rotation=memory.Read(camera+0xc0,36);
                float fx=-BitConverter.ToSingle(rotation,8),fy=-BitConverter.ToSingle(rotation,20),fz=-BitConverter.ToSingle(rotation,32);
                float rx=BitConverter.ToSingle(rotation,0),ry=BitConverter.ToSingle(rotation,12),rz=BitConverter.ToSingle(rotation,24);
                float forward=(Native.Down(87)?1:0)-(Native.Down(83)?1:0),side=(Native.Down(68)?1:0)-(Native.Down(65)?1:0),up=(Native.Down(32)?1:0)-(Native.Down(17)?1:0);
                float speed=48f*(float)dt;
                freecamPos=new V3(freecamPos.X+(fx*forward+rx*side)*speed,freecamPos.Y+(fy*forward+ry*side+up)*speed,freecamPos.Z+(fz*forward+rz*side)*speed);
                if(!freecamPos.Valid){freecamPos=memory.Vector(camera+0xe4);}
                lock(cameraLock)memory.SetBytes(camera+0xe4,PosBytes(freecamPos));
            }catch(IOException){}
        }
        void RestoreHitboxes(){
            if(memory!=null)foreach(var pair in hitboxSaved)try{memory.SetBytes(pair.Key,pair.Value);}catch(IOException){}
            hitboxSaved.Clear();
        }
        void ApplyHitboxExpander(Settings s,Frame f){
            if(memory==null)return;
            if(!s.HitboxExpander){if(hitboxSaved.Count>0)RestoreHitboxes();return;}
            float scale=s.HitboxScale/100f;
            if(scale<=1.001f)return;
            int count=0;
            // All-parts mode uses the part primitives the roster already collected, so a full
            // body expansion costs no extra instance walk. Head-only stays the default because
            // a fat torso is visible from a mile away.
            Actor[] players=actorsView,npcs=npcsView;
            if(s.HitboxAll){
                foreach(Actor a in players){
                    if(a==null||a.Parts==null||count++>=24)continue;
                    foreach(long primitive in a.Parts)ExpandHitbox(primitive,scale);
                }
                count=0;
                foreach(Actor a in npcs){
                    if(a==null||a.Parts==null||count++>=24)continue;
                    foreach(long primitive in a.Parts)ExpandHitbox(primitive,scale);
                }
                return;
            }
            if(f.Entities!=null)for(int i=0;i<f.EntityCount&&i<f.Entities.Length&&count<24;i++){Entity e=f.Entities[i];if(e!=null){count++;ExpandHitbox(e.HeadPrimitive,scale);}}
            count=0;
            if(f.Npcs!=null)for(int i=0;i<f.NpcCount&&i<f.Npcs.Length&&count<24;i++){Entity e=f.Npcs[i];if(e!=null){count++;ExpandHitbox(e.HeadPrimitive,scale);}}
        }
        void ExpandHitbox(long primitive,float scale){
            if(primitive<0x10000||scale<=1.001f)return;
            try{
                byte[] original;
                if(!hitboxSaved.TryGetValue(primitive,out original)){
                    original=memory.Read(primitive+Off.PrimitiveSize,12);
                    hitboxSaved[primitive]=original;
                }
                // Always scale the captured original. Reading the live size meant every expansion
                // pass multiplied the previous result, so a 150% setting grew the collider by 1.5×
                // five times a second until physics fell over.
                float x=BitConverter.ToSingle(original,0),y=BitConverter.ToSingle(original,4),z=BitConverter.ToSingle(original,8);
                if(x<=0||y<=0||z<=0||x>100||y>100||z>100)return;
                // Widen only along the horizontal axes. Growing the head downward pushed its
                // collider into the torso, and the solver resolved that self-overlap with impulses
                // large enough to fling or crash the client. Height stays as the game authored it.
                float nx=x*scale,ny=y,nz=z*scale;
                if(nx>10||nz>10)return;
                byte[] grown=new byte[12];
                Buffer.BlockCopy(BitConverter.GetBytes(nx),0,grown,0,4);
                Buffer.BlockCopy(BitConverter.GetBytes(ny),0,grown,4,4);
                Buffer.BlockCopy(BitConverter.GetBytes(nz),0,grown,8,4);
                byte[] current=memory.Read(primitive+Off.PrimitiveSize,12);
                if(BitConverter.ToSingle(current,0)==nx&&BitConverter.ToSingle(current,4)==ny&&BitConverter.ToSingle(current,8)==nz)return;
                memory.SetBytes(primitive+Off.PrimitiveSize,grown);
            }catch(IOException){}
        }
        void FreezePlayers(Settings s,Frame f,double now){
            if(!s.FreezePlayers){if(freezeSaved.Count>0){if(memory!=null)foreach(var pair in freezeSaved)try{memory.SetFloat(pair.Key,pair.Value);}catch(IOException){}freezeSaved.Clear();}return;}
            if(now-freezeAt<.25)return;
            freezeAt=now;
            if(f.Target==0)return;
            for(int i=0;i<f.EntityCount&&i<f.Entities.Length;i++){
                Entity e=f.Entities[i];
                if(e==null||e.Id!=f.Target)continue;
                Actor actor=null;foreach(Actor a in actorsView)if(a.Player==e.Id)actor=a;
                if(actor==null||actor.Humanoid<0x10000)return;
                if(!freezeSaved.ContainsKey(actor.Humanoid))try{freezeSaved[actor.Humanoid]=memory.Float(actor.Humanoid+0x1c8);}catch(IOException){return;}
                SetFloatSafe(actor.Humanoid+0x1c8,0);
            }
        }
        void AntiAim(Settings s,double now){
            if(!s.AntiAim||!LocalReady())return;
            try{
                V3 v=LocalVelocity();
                double heading=Math.Atan2(v.X,v.Z)*180/Math.PI;
                long primitive=memory.Ptr(localRoot+Off.Primitive);
                if(Math.Abs(v.X)+Math.Abs(v.Z)<.4){
                    byte[] facing=memory.Read(primitive+0xb0,36);
                    heading=Math.Atan2(-BitConverter.ToSingle(facing,8),-BitConverter.ToSingle(facing,32))*180/Math.PI;
                }
                double offset=Math.Sin(now*11.0)*s.AntiAimAngle;
                byte[] rotation=RotationBytes(new V3((float)Math.Sin((heading+offset)*Math.PI/180),0,(float)Math.Cos((heading+offset)*Math.PI/180)));
                if(!ValidRotation(rotation))return;
                memory.SetBytes(primitive+0xb0,rotation);
                antiApplied=(float)offset;
            }catch(IOException){}
        }
        void LongNeck(Settings s){
            if(!s.LongNeck||!LocalReady()){if(neckPart!=0&&neckSaved!=null&&memory!=null)try{memory.SetBytes(neckPart,neckSaved);}catch(IOException){}neckPart=0;neckSaved=null;return;}
            try{
                long part=memory.Find(localModel,"Head",false);
                if(part<0x10000)return;
                long primitive=memory.Ptr(part+Off.Primitive);
                if(neckPart!=primitive||neckSaved==null||neckSaved.Length<12){neckPart=primitive;neckSaved=memory.Read(primitive+Off.PrimitivePosition,12);}
                if(neckSaved==null||neckSaved.Length<12)return;
                // Offset from the captured position, not from the current one. Adding the offset to
                // the live head every tick walked it upward at metres per second.
                float x=BitConverter.ToSingle(neckSaved,0),y=BitConverter.ToSingle(neckSaved,4),z=BitConverter.ToSingle(neckSaved,8);
                V3 raised=new V3(x,y+s.NeckLength,z);
                if(raised.Valid)memory.SetBytes(primitive+Off.PrimitivePosition,PosBytes(raised));
            }catch(IOException){}
        }
        // Each feature group runs behind its own catch. One bad pointer used to abort every
        // feature registered after it for that tick, so a dead offset could silently disable
        // half the panel. exploitLanded names the groups that completed; exploitFault names the
        // last one that threw.
        volatile string exploitFault="";
        long exploitLanded;
        void Fault(string block,Exception ex){exploitFault=block+":"+ex.GetType().Name;}
        void Exploits(Settings s,Frame f,double now){
            // Unfocused is not "off". The panel takes focus the moment a toggle is clicked, and
            // gating on foreground tore every humanoid, lighting and gravity write back down
            // while the click was still on the way to the game. Only losing the client stops them.
            if(memory==null||Paused){RestoreExploits();exploitLanded=0;return;}
            if(exploitFault.Length!=0)exploitFault="";
            long landed=0;
            long b0=Stopwatch.GetTimestamp();
            try{ApplyLighting(s);landed|=1L<<0;}catch(Exception ex){Fault("lighting",ex);}
            f.BlockMs[0]=(Stopwatch.GetTimestamp()-b0)*1000.0/Stopwatch.Frequency;
            long b1=Stopwatch.GetTimestamp();
            try{ApplyCameraType(s,s.CameraOverride||s.CameraType!="Custom");landed|=1L<<1;}catch(Exception ex){Fault("camera",ex);}
            f.BlockMs[1]=(Stopwatch.GetTimestamp()-b1)*1000.0/Stopwatch.Frequency;
            long b2=Stopwatch.GetTimestamp();
            try{if(now-afkAt>45){afkAt=now;if(s.AntiAfk){Native.Move(1,0);Native.Move(-1,0);}}landed|=1L<<2;}catch(Exception ex){Fault("afk",ex);}
            f.BlockMs[2]=(Stopwatch.GetTimestamp()-b2)*1000.0/Stopwatch.Frequency;
            long b3=Stopwatch.GetTimestamp();
            try{FreezePlayers(s,f,now);landed|=1L<<3;}catch(Exception ex){Fault("freeze",ex);}
            f.BlockMs[3]=(Stopwatch.GetTimestamp()-b3)*1000.0/Stopwatch.Frequency;
            long b4=Stopwatch.GetTimestamp();
            try{
                if(now-hitboxAt>=.2){hitboxAt=now;ApplyHitboxExpander(s,f);}
                if(!s.HitboxExpander&&hitboxSaved.Count>0)RestoreHitboxes();
                landed|=1L<<4;
            }catch(Exception ex){Fault("hitbox",ex);}
            f.BlockMs[4]=(Stopwatch.GetTimestamp()-b4)*1000.0/Stopwatch.Frequency;
            long b5=Stopwatch.GetTimestamp();
            try{ApplyGravity(s);landed|=1L<<5;}catch(Exception ex){Fault("gravity",ex);}
            f.BlockMs[5]=(Stopwatch.GetTimestamp()-b5)*1000.0/Stopwatch.Frequency;
            if(!LocalReady()){
                prevFreecamTp=s.FreecamTeleport;prevPlatform=s.PlatformStand;undergroundArmed=false;
                exploitLanded=landed;
                return;
            }
            try{
                if(s.JumpPowerOn){
                    SaveHumanoid(localHumanoid,localHumanoid+0x19c,4);
                    SetFloatSafe(localHumanoid+0x19c,s.JumpPowerV);
                    SetByte(localHumanoid+0x1d9,1);
                }
                if(s.HipHeightOn)SetFloatSafe(localHumanoid+0x188,s.HipHeightV);
                // The engine rewrites PlatformStand every physics step, so a one-shot write never sticks.
                if(s.PlatformStand||prevPlatform)SetByte(localHumanoid+0x1d5,(byte)(s.PlatformStand?1:0));
                prevPlatform=s.PlatformStand;
                landed|=1L<<6;
            }catch(Exception ex){Fault("humanoid",ex);}
            try{
                if(s.NoJumpCooldown||s.InfiniteJump||s.Bunnyhop||s.Jetpack){
                    bool space=Native.Down(32);
                    if(s.Jetpack&&space){
                        V3 v=LocalVelocity();
                        ClampLocalVelocity(new V3(v.X,Math.Max(v.Y,s.JetpackForce),v.Z));
                    }else if((s.InfiniteJump||s.NoJumpCooldown)&&space){
                        SetByte(localHumanoid+0x1d4,1);
                    }else if(s.Bunnyhop&&space){
                        try{byte jumping=memory.Read(localHumanoid+0x1d4,1)[0];if(jumping==0)SetByte(localHumanoid+0x1d4,1);}catch(IOException){}
                    }
                }
                if(s.Spider&&Native.Down(32)&&Native.Down(87)){
                    V3 v=LocalVelocity();
                    ClampLocalVelocity(new V3(v.X,s.SpiderSpeed,v.Z));
                }
                landed|=1L<<7;
            }catch(Exception ex){Fault("jump",ex);}
            try{
                if(!s.FlyEnabled&&(s.SlowFall||s.InstantFall||s.QuickStop||s.NoKnockback)){
                    V3 v=LocalVelocity();
                    V3 next=v;
                    if(s.InstantFall&&v.Y<0)next.Y=-s.FallSpeed;
                    else if(s.SlowFall&&v.Y<-8)next.Y=-8;
                    if(s.QuickStop&&!Native.Down(87)&&!Native.Down(83)&&!Native.Down(65)&&!Native.Down(68)){next.X=0;next.Z=0;}
                    if(s.NoKnockback){
                        float limit=Math.Max(20,Config.MoveSpeed*1.5f);
                        double horizontal=Math.Sqrt(v.X*v.X+v.Z*v.Z);
                        if(horizontal>limit){next.X=0;next.Z=0;}
                    }
                    if(next.X!=v.X||next.Y!=v.Y||next.Z!=v.Z)ClampLocalVelocity(next);
                }
                landed|=1L<<8;
            }catch(Exception ex){Fault("fall",ex);}
            try{
                if(s.Underground){
                    if(!undergroundArmed){try{undergroundOrigin=Position(localRoot);undergroundArmed=undergroundOrigin.Valid;}catch(IOException){}}
                    if(undergroundArmed&&now-undergroundAt>=.2){
                        undergroundAt=now;
                        // Eight studs is enough to drop below a floor without spending the whole game
                        // fighting the solver twenty times a second.
                        PlaceLocal(new V3(undergroundOrigin.X,undergroundOrigin.Y-8f,undergroundOrigin.Z));
                    }
                }else if(undergroundArmed){
                    undergroundArmed=false;
                    PlaceLocal(undergroundOrigin);
                }
                landed|=1L<<9;
            }catch(Exception ex){Fault("underground",ex);}
            try{
                if(s.FreecamTeleport&&!prevFreecamTp){
                    try{long camera=memory.Ptr(workspace+Off.CurrentCamera);V3 p=memory.Vector(camera+0xe4);PlaceLocal(p);}catch(IOException){}
                }
                prevFreecamTp=s.FreecamTeleport;
                landed|=1L<<10;
            }catch(Exception ex){Fault("freecam-teleport",ex);}
            try{
                if(s.RageAim&&(s.RageStick||s.RageFly||s.RageTp)&&rageTarget!=0&&now-rageTpAt>=1.0/30){
                    rageTpAt=now;
                    Entity e=FindEntity(f,rageTarget);
                    if(e!=null&&!e.Dead&&(!s.RageTeam||!e.Team)&&(!s.RageVisibility||TargetVisible(f,e))){
                        V3 head,root;
                        if(LivePosition(e.Id,out head,out root)){
                            V3 goal=new V3(head.X,head.Y+Math.Max(3,s.RageHeight),head.Z);
                            if(goal.Valid)PlaceLocal(goal);
                        }
                    }
                }
                landed|=(1L<<11)|(1L<<12);
            }catch(Exception ex){Fault("rage-stick",ex);}
            try{if(s.AntiAim&&!s.Spinbot)AntiAim(s,now);landed|=1L<<13;}catch(Exception ex){Fault("anti-aim",ex);}
            try{LongNeck(s);landed|=1L<<14;}catch(Exception ex){Fault("long-neck",ex);}
            try{
                if(s.OrbitTarget)Orbit(s,now);
                else if(s.Freecam)Freecam(s);
                landed|=1L<<15;
            }catch(Exception ex){Fault("camera-move",ex);}
            exploitLanded=landed;
        }
        void RestoreExploits(){
            if(humanoidSaved.Count>0)RestoreHumanoidSaved();
            if(lightingSaved.Count>0)RestoreLighting();
            if(hitboxSaved.Count>0)RestoreHitboxes();
            if(freecamCamera!=0&&freecamOriginal!=null&&memory!=null)try{memory.SetBytes(freecamCamera+0xe4,freecamOriginal);}catch(IOException){}
            freecamCamera=0;freecamOriginal=null;
            if(orbitCamera!=0&&orbitOriginal!=null&&memory!=null)try{memory.SetBytes(orbitCamera+0xe4,orbitOriginal);}catch(IOException){}
            orbitCamera=0;orbitOriginal=null;
            if(gravityCaptured&&memory!=null)try{memory.SetFloat(gravityAddress,gravityOriginal);}catch(IOException){}
            gravityCaptured=false;
            neckPart=0;neckSaved=null;prevPlatform=false;prevFreecamTp=false;undergroundArmed=false;
        }
        void HitTick(Settings s,Frame f,double now){
            bool firing=Native.Down(1);
            if(firing&&!hitArmed&&f.Target!=0){
                Entity e=FindEntity(f,f.Target);
                if(e!=null){hitArmed=true;hitAt=now;hitTarget=f.Target;hitHealth=e.Health;}
            }
            if(hitArmed){
                if(now-hitAt>.8){hitArmed=false;return;}
                Entity e=FindEntity(f,hitTarget);
                if(e!=null&&e.Health<hitHealth-.5f){
                    hitmarkerStamp=Stopwatch.GetTimestamp();hitArmed=false;
                    if(s.HitmarkerSound)try{System.Media.SystemSounds.Asterisk.Play();}catch{}
                }
            }
        }
        public MapData Map(){return mapData;}
        public V3 FreshEye(){
            try{
                if(memory==null||workspace==0)return new V3();
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera<0x10000)return new V3();
                V3 eye=memory.Vector(camera+0xe4);
                return eye.Valid?eye:new V3();
            }catch{return new V3();}
        }
        static readonly HashSet<string> MapPartClasses=new HashSet<string>(new[]{"Part","MeshPart","UnionOperation","WedgePart","CornerWedgePart","TrussPart","Seat","SpawnLocation","NegateOperation"});
        public bool MapRequested;
        void MapLoop(){
            // Only the visibility path reads the map. Scanning a 1400-part world every 1.5 s
            // while occlusion was off cost more than the whole ESP and starved the sampler
            // thread next to it; when nothing wants the map, nothing scans.
            Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
            double next=0;
            while(Running){
                try{
                    double now=watch.Elapsed.TotalSeconds;
                    Memory m=memory;long ws=workspace;Settings s=Config;
                    if(m==null||ws==0){mapData=new MapData();next=now+2;Thread.Sleep(250);continue;}
                    bool wants=MapRequested||s.AimVisibility||s.SilentVisibility||s.RageVisibility||s.VisualChecks||s.VisibilityColors||(s.Skeleton&&s.VisibleBones)||(s.Skeleton&&s.DashedSkeleton);
                    if(!wants){if(mapData.Count!=0)mapData=new MapData();next=now+2;Thread.Sleep(400);continue;}
                    if(now<next){Thread.Sleep(200);continue;}
                    next=now+4;
                    mapData=ScanMap(m,ws);
                }catch{Thread.Sleep(400);}
            }
        }
        MapData ScanMap(Memory m,long ws){
            var models=new HashSet<long>();
            if(localModel>0x10000)models.Add(localModel);
            Actor[] players=actorsView,npcs=npcsView;
            if(players!=null)foreach(Actor a in players)if(a.Model>0x10000)models.Add(a.Model);
            if(npcs!=null)foreach(Actor a in npcs)if(a.Model>0x10000)models.Add(a.Model);
            V3 origin;bool hasOrigin=false;
            try{origin=Position(localRoot);hasOrigin=origin.Valid;}catch(IOException){origin=new V3();}
            var parts=new List<MapPart>(1400);
            var stack=new Stack<long>();stack.Push(ws);
            int visited=0;
            while(stack.Count>0&&visited<6000&&parts.Count<1400){
                long node=stack.Pop();
                if(models.Contains(node))continue;
                visited++;if((visited&15)==0)Thread.Sleep(2);if(!Running)break;
                List<long> children;
                try{children=m.Children(node);}catch(IOException){continue;}
                bool humanoid=false;
                foreach(long child in children)try{if(m.Class(child)=="Humanoid"){humanoid=true;break;}}catch(IOException){}
                if(humanoid)continue;
                int mapBatch=0;foreach(long child in children){if((++mapBatch&31)==0)Thread.Sleep(1);if(!Running)break;if(parts.Count>=1400)break;
                    string cls;
                    try{cls=m.Class(child);}catch(IOException){continue;}
                    if(cls=="Model"||cls=="Folder"||cls=="Workspace"||cls=="WorldRoot"){if(stack.Count<2500)stack.Push(child);continue;}
                    if(!MapPartClasses.Contains(cls))continue;
                    try{
                        long primitive=m.Ptr(child+Off.Primitive);
                        if(primitive<0x10000)continue;
                        byte[] geometry=m.Pool(primitive+0xb0,0x120);
                        float[] r=new float[9];Buffer.BlockCopy(geometry,0,r,0,36);
                        V3 center=new V3(BitConverter.ToSingle(geometry,36),BitConverter.ToSingle(geometry,40),BitConverter.ToSingle(geometry,44));
                        V3 size=new V3(BitConverter.ToSingle(geometry,0x114),BitConverter.ToSingle(geometry,0x118),BitConverter.ToSingle(geometry,0x11c));
                        if(!center.Valid||!size.Valid)continue;
                        if(size.X<=.05f||size.Y<=.05f||size.Z<=.05f||size.X>4096||size.Y>4096||size.Z>4096)continue;
                        bool bad=false;foreach(float value in r)if(float.IsNaN(value)||Math.Abs(value)>1.01f){bad=true;break;}
                        if(bad)continue;
                        if(hasOrigin){
                            double dx=center.X-origin.X,dy=center.Y-origin.Y,dz=center.Z-origin.Z;
                            if(dx*dx+dy*dy+dz*dz>450.0*450.0)continue;
                        }
                        parts.Add(new MapPart{Center=center,Half=new V3(size.X*.5f,size.Y*.5f,size.Z*.5f),Primitive=primitive,
                            Ax0=r[0],Ax1=r[1],Ax2=r[2],Ax3=r[3],Ax4=r[4],Ax5=r[5],Ax6=r[6],Ax7=r[7],Ax8=r[8]});
                    }catch(IOException){}
                }
            }
            // Nearest first. The traversal order is arbitrary, so a capped list has to keep the
            // geometry around the player: those are the walls a shot actually reaches.
            if(hasOrigin){
                V3 originCopy=origin;
                parts.Sort(delegate(MapPart a,MapPart b){
                    double da=V3.Distance(a.Center,originCopy),db=V3.Distance(b.Center,originCopy);
                    return da<db?-1:(da>db?1:0);
                });
            }
            var map=new MapData{Parts=parts.ToArray(),Count=parts.Count};
            BuildMapGrid(map);
            return map;
        }
        // Bucket every part into the XZ cells its oriented box covers. Counting sort, two passes:
        // one to size the buckets, one to fill them. Runs on the map thread, never the painter.
        internal static void BuildMapGrid(MapData map){
            int n=map.Count;if(n<=0)return;
            var ex=new float[n];var ez=new float[n];
            float minX=float.MaxValue,minZ=float.MaxValue,maxX=float.MinValue,maxZ=float.MinValue;
            for(int i=0;i<n;i++){
                MapPart p=map.Parts[i];
                float x=Math.Abs(p.Ax0)*p.Half.X+Math.Abs(p.Ax3)*p.Half.Y+Math.Abs(p.Ax6)*p.Half.Z;
                float z=Math.Abs(p.Ax2)*p.Half.X+Math.Abs(p.Ax5)*p.Half.Y+Math.Abs(p.Ax8)*p.Half.Z;
                if(float.IsNaN(x)||float.IsNaN(z)){x=z=0;}
                ex[i]=x;ez[i]=z;
                if(p.Center.X-x<minX)minX=p.Center.X-x;
                if(p.Center.X+x>maxX)maxX=p.Center.X+x;
                if(p.Center.Z-z<minZ)minZ=p.Center.Z-z;
                if(p.Center.Z+z>maxZ)maxZ=p.Center.Z+z;
            }
            if(minX>maxX||minZ>maxZ)return;
            float spanX=Math.Max(1f,maxX-minX),spanZ=Math.Max(1f,maxZ-minZ);
            // Aim for a handful of parts per cell. Cells are clamped so a pathological map cannot
            // make the index bigger than the data it indexes.
            int target=Math.Max(12,Math.Min(80,(int)Math.Sqrt(n)*2));
            float cell=Math.Max(4f,Math.Max(spanX,spanZ)/target);
            int cols=Math.Max(1,Math.Min(160,(int)Math.Ceiling(spanX/cell)));
            int rows=Math.Max(1,Math.Min(160,(int)Math.Ceiling(spanZ/cell)));
            map.GridX=minX;map.GridZ=minZ;map.GridCell=cell;map.GridCols=cols;map.GridRows=rows;
            int cells=cols*rows;
            var counts=new int[cells+1];
            var large=new List<int>();
            int largeCap=Math.Max(6,cells/6);
            for(int i=0;i<n;i++){
                MapPart p=map.Parts[i];
                int cx0=Cell((p.Center.X-ex[i]-minX)/cell,cols),cx1=Cell((p.Center.X+ex[i]-minX)/cell,cols);
                int cz0=Cell((p.Center.Z-ez[i]-minZ)/cell,rows),cz1=Cell((p.Center.Z+ez[i]-minZ)/cell,rows);
                if((cx1-cx0+1)*(cz1-cz0+1)>largeCap){large.Add(i);continue;}
                for(int cz=cz0;cz<=cz1;cz++)for(int cx=cx0;cx<=cx1;cx++)counts[cz*cols+cx]++;
            }
            var start=new int[cells+1];
            for(int i=0;i<cells;i++)start[i+1]=start[i]+counts[i];
            var items=new int[start[cells]];
            var cursor=(int[])start.Clone();
            for(int i=0;i<n;i++){
                MapPart p=map.Parts[i];
                int cx0=Cell((p.Center.X-ex[i]-minX)/cell,cols),cx1=Cell((p.Center.X+ex[i]-minX)/cell,cols);
                int cz0=Cell((p.Center.Z-ez[i]-minZ)/cell,rows),cz1=Cell((p.Center.Z+ez[i]-minZ)/cell,rows);
                if((cx1-cx0+1)*(cz1-cz0+1)>largeCap)continue;
                for(int cz=cz0;cz<=cz1;cz++)for(int cx=cx0;cx<=cx1;cx++)items[cursor[cz*cols+cx]++]=i;
            }
            map.GridStart=start;map.GridItems=items;
            map.Large=large.ToArray();map.LargeCount=large.Count;
            map.Stamp=new int[n];
        }
        static int Cell(float value,int limit){
            if(value<0)return 0;
            int cell=(int)value;
            return cell>=limit?limit-1:cell;
        }
        static bool SameBytes(byte[] a,byte[] b){
            if(a==null||b==null||a.Length!=b.Length)return false;
            for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;
            return true;
        }
        // Re-assert foreground until the client owns it or the budget runs out. Synthetic input is
        // only delivered to the window that has focus, so a probe that assumes focus silently
        // reads a stale position when another window wins the race.
        bool EnsureForeground(IntPtr window,int milliseconds){
            if(window==IntPtr.Zero)return false;
            DateTime deadline=DateTime.UtcNow.AddMilliseconds(milliseconds);
            while(DateTime.UtcNow<deadline){
                if(Native.GetForegroundWindow()==window)return true;
                try{Native.Focus(window);}catch{}
                System.Threading.Thread.Sleep(80);
            }
            return Native.GetForegroundWindow()==window;
        }
        // Layout probe for the MouseService chain. Roblox resolves Mouse.Hit from an InputObject
        // owned by MouseService, so writing that object's cursor pair is a silent redirect that
        // never touches the camera or the OS cursor. The field offsets move between client
        // versions, so the probe finds the pair by correlation: move the cursor from A to B and
        // take the float pair whose delta equals B-A. That identifies both the InputObject field
        // under MouseService and the position offset inside it, without trusting a dump.
        public string MouseServiceTest(){
            if(memory==null||dataModel==0)return "FAIL: not attached";
            try{
                long mouseService=0;
                foreach(long child in memory.Children(dataModel)){
                    try{if(memory.Class(child)=="MouseService"){mouseService=child;break;}}catch(IOException){}
                }
                if(mouseService==0)return "FAIL: no MouseService under DataModel";
                var fields=new List<int>();var inputs=new List<long>();
                foreach(int off in MouseInputOffsets){
                    long p;
                    try{p=memory.Ptr(mouseService+off);}catch(IOException){continue;}
                    if(p<=0x10000)continue;
                    string cls;
                    try{cls=memory.Class(p);}catch(IOException){continue;}
                    if(cls=="InputObject"){fields.Add(off);inputs.Add(p);}
                }
                if(inputs.Count==0)return "FAIL: no InputObject at ms+0xE8 or ms+0x100";
                Native.Rect rect;Native.GetClientRect(process.MainWindowHandle,out rect);
                Native.Point origin=new Native.Point{X=0,Y=0};
                Native.ClientToScreen(process.MainWindowHandle,ref origin);
                int[] px={rect.Right*3/10,rect.Right*7/10,rect.Right*5/10};
                int[] py={rect.Bottom*3/10,rect.Bottom*7/10,rect.Bottom*5/10};
                var cursors=new Native.Point[3];
                var atD4=new float[3,2];
                var atBc=new float[3,2];
                for(int p=0;p<3;p++){
                    EnsureForeground(process.MainWindowHandle,2000);
                    // Absolute input events, not SetCursorPos: the client only sees the raw path.
                    Native.MoveTo(origin.X+px[p],origin.Y+py[p]);
                    System.Threading.Thread.Sleep(450);
                    Native.GetCursorPos(out cursors[p]);
                    Native.ScreenToClient(process.MainWindowHandle,ref cursors[p]);
                    byte[] d4=memory.Read(inputs[0]+0xd4,8);
                    byte[] bc=memory.Read(inputs[0]+0xbc,8);
                    atD4[p,0]=BitConverter.ToSingle(d4,0);atD4[p,1]=BitConverter.ToSingle(d4,4);
                    atBc[p,0]=BitConverter.ToSingle(bc,0);atBc[p,1]=BitConverter.ToSingle(bc,4);
                }
                var report=new System.Text.StringBuilder();
                report.Append("dims=").Append(rect.Right).Append("x").Append(rect.Bottom)
                      .Append(" fields=").Append(string.Join("/",fields.ConvertAll(f=>"0x"+f.ToString("X")).ToArray()))
                      .Append(" cursor=").Append(cursors[0].X).Append(",").Append(cursors[0].Y)
                      .Append("/").Append(cursors[1].X).Append(",").Append(cursors[1].Y)
                      .Append("/").Append(cursors[2].X).Append(",").Append(cursors[2].Y);
                for(int p=0;p<3;p++)
                    report.Append(" d4[").Append(p).Append("]=").Append(atD4[p,0].ToString("F0")).Append(",").Append(atD4[p,1].ToString("F0"))
                          .Append(" bc[").Append(p).Append("]=").Append(atBc[p,0].ToString("F0")).Append(",").Append(atBc[p,1].ToString("F0"));
                int d4Hits=0,bcHits=0;
                for(int p=0;p<3;p++){
                    if(Math.Abs(atD4[p,0]-cursors[p].X)+Math.Abs(atD4[p,1]-cursors[p].Y)<=3)d4Hits++;
                    if(Math.Abs(atBc[p,0]-cursors[p].X)+Math.Abs(atBc[p,1]-cursors[p].Y)<=3)bcHits++;
                }
                report.Append(" d4Hits=").Append(d4Hits).Append(" bcHits=").Append(bcHits);
                if(bcHits>=1||d4Hits>=1){
                    string chosen=bcHits>=d4Hits?"+0xBC":"+0xD4";
                    return "PASS: live cursor pair is "+chosen+"; "+report;
                }
                return "UNVERIFIED: client did not consume the synthetic cursor moves; "+report;
            }catch(Exception ex){return "FAIL: "+ex.Message;}
        }
        // End-to-end check for the mouse redirect without the user clicking: focus the client, put
        // silent aim in Mouse mode, wait for a target, then deliver a real synthetic left click so
        // the low-level hook runs exactly the code path a player's click runs.
        public string SilentClickTest(){
            if(memory==null||dataModel==0)return "FAIL: engine not attached";
            if(process==null||process.MainWindowHandle==IntPtr.Zero)return "FAIL: no game window";
            try{
                Settings previous=Config;
                Settings s=previous.Copy();s.SilentAim=true;s.SilentMode="Mouse";Config=s;
                EnsureForeground(process.MainWindowHandle,2000);
                Thread.Sleep(900);
                long id=silentTarget;
                if(id==0)return "FAIL: no silent target inside the radius";
                if(!mouseReady)return "FAIL: MouseService InputObject not resolved";
                Frame f=Current;
                P2 want;
                if(!SilentScreen(s,id,f.Matrix,out want))return "FAIL: target does not project";
                long before=silentRedirects;
                Native.Click();
                Thread.Sleep(40);
                byte[] pair=memory.Read(mouseInput+mousePositionOffset,8);
                float px=BitConverter.ToSingle(pair,0),py=BitConverter.ToSingle(pair,4);
                long fired=silentRedirects-before;
                Config=previous;
                bool redirected=fired>0;
                bool onTarget=Math.Abs(px-want.X)<=4&&Math.Abs(py-want.Y)<=4;
                return (redirected&&onTarget?"PASS":"FAIL")+": hook ran="+redirected+" redirects="+fired
                      +" pair="+px.ToString("F0")+","+py.ToString("F0")+" target="+want.X.ToString("F0")+","+want.Y.ToString("F0")
                      +" field=ms+0x"+mouseFieldOffset.ToString("X")+" offset=+0x"+mousePositionOffset.ToString("X");
            }catch(Exception ex){return "FAIL: "+ex.Message;}
        }
        // Lists every Vector2 inside every MouseService InputObject that holds the current cursor
        // position. The dump says +0xD4, but the live client can serve a different InputObject
        // layout; this names what is actually there so the redirect writes the real field.
        public string MousePairsTest(){
            if(memory==null||dataModel==0)return "FAIL: not attached";
            try{
                // The stored pair only tracks the cursor while the client owns the mouse, so
                // focus it and park the cursor at a distinctive point before reading.
                if(process!=null&&process.MainWindowHandle!=IntPtr.Zero){
                    Native.Focus(process.MainWindowHandle);
                    Thread.Sleep(350);
                    Native.Rect r;Native.GetClientRect(process.MainWindowHandle,out r);
                    Native.Point o=new Native.Point();
                    if(Native.ClientToScreen(process.MainWindowHandle,ref o))Native.SetCursorPos(o.X+r.Right*2/5,o.Y+r.Bottom*3/5);
                    Thread.Sleep(250);
                }
                long mouseService=0;
                foreach(long child in memory.Children(dataModel)){
                    try{if(memory.Class(child)=="MouseService"){mouseService=child;break;}}catch(IOException){}
                }
                if(mouseService==0)return "FAIL: no MouseService under DataModel";
                Native.Rect rect;Native.GetClientRect(process.MainWindowHandle,out rect);
                Native.Point cur;Native.GetCursorPos(out cur);Native.ScreenToClient(process.MainWindowHandle,ref cur);
                double pw,ph;MousePairSize(Current,out pw,out ph);
                double cxp=cur.X*pw/Math.Max(1,rect.Right),cyp=cur.Y*ph/Math.Max(1,rect.Bottom);
                var report=new System.Text.StringBuilder();
                report.Append("dims=").Append(rect.Right).Append("x").Append(rect.Bottom).Append(" cursor=").Append(cur.X).Append(",").Append(cur.Y);
                report.Append(" pairSpace=").Append(pw.ToString("F0")).Append("x").Append(ph.ToString("F0")).Append(" cursorPair=").Append(cxp.ToString("F0")).Append(",").Append(cyp.ToString("F0"));
                for(int off=0x60;off<=0x200;off+=8){
                    long p;
                    try{p=memory.Ptr(mouseService+off);}catch(IOException){continue;}
                    if(p<=0x10000)continue;
                    string cls;
                    try{cls=memory.Class(p);}catch(IOException){continue;}
                    if(cls!="InputObject")continue;
                    report.Append(" | ms+0x").Append(off.ToString("X")).Append(":");
                    byte[] data=memory.Read(p,0x200);
                    int hits=0,bestOff=-1;double bestDist=double.MaxValue;float bestX=0,bestY=0;
                    for(int o=0;o<0x1f8;o+=4){
                        float a=BitConverter.ToSingle(data,o),b=BitConverter.ToSingle(data,o+4);
                        if(float.IsNaN(a)||float.IsNaN(b))continue;
                        double d=Math.Abs(a-cxp)+Math.Abs(b-cyp);
                        if(d<bestDist){bestDist=d;bestOff=o;bestX=a;bestY=b;}
                        if(d<=6){report.Append(" +0x").Append(o.ToString("X")).Append("=").Append(a.ToString("F0")).Append(",").Append(b.ToString("F0"));hits++;}
                    }
                    report.Append(" hits=").Append(hits);
                    if(bestOff>=0)report.Append(" nearest=+0x").Append(bestOff.ToString("X")).Append(" d=").Append(bestDist.ToString("F0")).Append(" v=").Append(bestX.ToString("F0")).Append(",").Append(bestY.ToString("F0"));
                }
                return "INFO: "+report;
            }catch(Exception ex){return "FAIL: "+ex.Message;}
        }
        // Live verification of every write the exploit panel depends on. Each row writes a value,
        // reads it back, and restores the captured original, so the report names exactly which
        // offset is still valid on this client instead of guessing from the panel not reacting.
        public string ExploitTest(){
            if(memory==null)return "FAIL: engine not attached";
            if(localHumanoid<0x10000||localRoot<0x10000)return "FAIL: local character unavailable";
            var report=new System.Text.StringBuilder();
            try{
                float speed=memory.Float(localHumanoid+0x1c8);
                memory.SetFloat(localHumanoid+0x1c8,24f);
                float speedBack=memory.Float(localHumanoid+0x1c8);
                memory.SetFloat(localHumanoid+0x1c8,speed);
                report.Append("walkspeed=").Append(Math.Abs(speedBack-24f)<.01f?"ok":"dead").Append("; ");
            }catch(Exception ex){report.Append("walkspeed=").Append(ex.GetType().Name).Append("; ");}
            try{
                float power=memory.Float(localHumanoid+0x19c);byte use=memory.Read(localHumanoid+0x1d9,1)[0];
                memory.SetFloat(localHumanoid+0x19c,77f);memory.SetBytes(localHumanoid+0x1d9,new byte[]{1});
                bool ok=Math.Abs(memory.Float(localHumanoid+0x19c)-77f)<.01f&&memory.Read(localHumanoid+0x1d9,1)[0]==1;
                memory.SetFloat(localHumanoid+0x19c,power);memory.SetBytes(localHumanoid+0x1d9,new byte[]{use});
                report.Append("jumppower=").Append(ok?"ok":"dead").Append("; ");
            }catch(Exception ex){report.Append("jumppower=").Append(ex.GetType().Name).Append("; ");}
            try{
                float hip=memory.Float(localHumanoid+0x188);
                memory.SetFloat(localHumanoid+0x188,3.5f);
                bool ok=Math.Abs(memory.Float(localHumanoid+0x188)-3.5f)<.01f;
                memory.SetFloat(localHumanoid+0x188,hip);
                report.Append("hipheight=").Append(ok?"ok":"dead").Append("; ");
            }catch(Exception ex){report.Append("hipheight=").Append(ex.GetType().Name).Append("; ");}
            try{
                byte stand=memory.Read(localHumanoid+0x1d5,1)[0];
                memory.SetBytes(localHumanoid+0x1d5,new byte[]{1});
                bool ok=memory.Read(localHumanoid+0x1d5,1)[0]==1;
                memory.SetBytes(localHumanoid+0x1d5,new byte[]{stand});
                report.Append("platformstand=").Append(ok?"ok":"dead").Append("; ");
            }catch(Exception ex){report.Append("platformstand=").Append(ex.GetType().Name).Append("; ");}
            try{
                long address=GravityAddress();
                report.Append("gravityAddress=").Append(address>0x10000?"0x"+address.ToString("X"):"unresolved");
                if(address>0x10000){
                    float original=memory.Float(address);
                    memory.SetFloat(address,120f);
                    bool ok=Math.Abs(memory.Float(address)-120f)<.01f;
                    memory.SetFloat(address,original);
                    report.Append(" value=").Append(original.ToString("F1")).Append(" write=").Append(ok?"ok":"dead");
                }
                report.Append("; world=").Append(world>0x10000?"resolved":"none").Append("; ");
            }catch(Exception ex){report.Append("gravity=").Append(ex.GetType().Name).Append("; ");}
            try{
                long head=memory.Find(localModel,"Head",false);
                long primitive=head>0x10000?memory.Ptr(head+Off.Primitive):0;
                if(primitive<0x10000)report.Append("hitbox=nohead; ");
                else{
                    byte[] size=memory.Read(primitive+Off.PrimitiveSize,12);
                    float x=BitConverter.ToSingle(size,0),y=BitConverter.ToSingle(size,4),z=BitConverter.ToSingle(size,8);
                    memory.SetFloat(primitive+Off.PrimitiveSize,x*1.5f);
                    bool ok=Math.Abs(memory.Float(primitive+Off.PrimitiveSize)-x*1.5f)<.01f;
                    memory.SetBytes(primitive+Off.PrimitiveSize,size);
                    report.Append("hitbox=").Append(ok?"ok":"dead").Append(" (").Append(x.ToString("F2")).Append("x").Append(y.ToString("F2")).Append("x").Append(z.ToString("F2")).Append("); ");
                }
            }catch(Exception ex){report.Append("hitbox=").Append(ex.GetType().Name).Append("; ");}
            try{
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                float fov=memory.Float(camera+Off.FieldOfView);
                memory.SetFloat(camera+Off.FieldOfView,1.2f);
                bool ok=Math.Abs(memory.Float(camera+Off.FieldOfView)-1.2f)<.01f;
                memory.SetFloat(camera+Off.FieldOfView,fov);
                report.Append("fov=").Append(ok?"ok":"dead").Append("; ");
            }catch(Exception ex){report.Append("fov=").Append(ex.GetType().Name).Append("; ");}
            try{
                long root=memory.Ptr(localRoot+Off.Primitive);
                byte flags=memory.Read(root+0x1be,1)[0];
                report.Append("flags=0x").Append(flags.ToString("X2")).Append(" canCollide=").Append((flags&8)!=0).Append(" canQuery=").Append((flags&0x20)!=0).Append("; ");
            }catch(Exception ex){report.Append("flags=").Append(ex.GetType().Name).Append("; ");}
            report.Append("mapParts=").Append(mapData.Count);
            int withPrimitive=0;if(mapData.Parts!=null)foreach(MapPart part in mapData.Parts)if(part.Primitive>0x10000)withPrimitive++;
            report.Append(" mapPrimitives=").Append(withPrimitive);
            return "INFO: "+report;
        }
        static string Stick(bool ok,float value){return (ok?"sticky":"reverted")+"("+value.ToString("F2")+")";}
        // The immediate readback in ExploitTest only proves the address is writable. It does not
        // prove the value survives the engine's own write, which is what decides whether an
        // exploit does anything in a live game. This writes every humanoid and global value,
        // waits six rendered frames, reads again, then restores the authored values.
        public string ExploitStickTest(){
            if(memory==null)return "FAIL: engine not attached";
            if(localHumanoid<0x10000||localRoot<0x10000)return "FAIL: local character unavailable";
            var report=new System.Text.StringBuilder();
            float speed=0,power=0,hip=0,gravity=0,fov=0;byte use=0,stand=0;
            long gravityAddr=0,camera=0;
            try{
                speed=memory.Float(localHumanoid+0x1c8);
                power=memory.Float(localHumanoid+0x19c);
                use=memory.Read(localHumanoid+0x1d9,1)[0];
                hip=memory.Float(localHumanoid+0x188);
                stand=memory.Read(localHumanoid+0x1d5,1)[0];
                gravityAddr=GravityAddress();
                if(gravityAddr>0x10000)gravity=memory.Float(gravityAddr);
                camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera>0x10000&&memory.Class(camera)=="Camera")fov=memory.Float(camera+Off.FieldOfView);else camera=0;
            }catch(Exception ex){return "FAIL: capture "+ex.GetType().Name;}
            try{
                memory.SetFloat(localHumanoid+0x1c8,24f);
                memory.SetFloat(localHumanoid+0x19c,77f);
                memory.SetBytes(localHumanoid+0x1d9,new byte[]{1});
                memory.SetFloat(localHumanoid+0x188,3.5f);
                memory.SetBytes(localHumanoid+0x1d5,new byte[]{1});
                if(gravityAddr>0x10000)memory.SetFloat(gravityAddr,120f);
                if(camera>0x10000)memory.SetFloat(camera+Off.FieldOfView,1.2f);
            }catch(Exception ex){return "FAIL: write "+ex.GetType().Name;}
            Thread.Sleep(180);
            try{
                float s2=memory.Float(localHumanoid+0x1c8),p2=memory.Float(localHumanoid+0x19c),h2=memory.Float(localHumanoid+0x188);
                byte u2=memory.Read(localHumanoid+0x1d9,1)[0],st2=memory.Read(localHumanoid+0x1d5,1)[0];
                report.Append("walkspeed=").Append(Stick(Math.Abs(s2-24f)<.5f,s2));
                report.Append("; jumppower=").Append(Stick(Math.Abs(p2-77f)<.5f,p2)).Append("/use=").Append(u2==1);
                report.Append("; hipheight=").Append(Stick(Math.Abs(h2-3.5f)<.05f,h2));
                report.Append("; platformstand=").Append(st2==1);
                if(gravityAddr>0x10000){float g2=memory.Float(gravityAddr);report.Append("; gravity=").Append(Stick(Math.Abs(g2-120f)<.5f,g2));}
                if(camera>0x10000){float f2=memory.Float(camera+Off.FieldOfView);report.Append("; fov=").Append(Stick(Math.Abs(f2-1.2f)<.001f,f2));}
            }catch(Exception ex){report.Append("readback=").Append(ex.GetType().Name);}
            try{
                memory.SetFloat(localHumanoid+0x1c8,speed);
                memory.SetFloat(localHumanoid+0x19c,power);
                memory.SetBytes(localHumanoid+0x1d9,new byte[]{use});
                memory.SetFloat(localHumanoid+0x188,hip);
                memory.SetBytes(localHumanoid+0x1d5,new byte[]{stand});
                if(gravityAddr>0x10000)memory.SetFloat(gravityAddr,gravity);
                if(camera>0x10000)memory.SetFloat(camera+Off.FieldOfView,fov);
            }catch{}
            return "INFO: "+report+" (sticky = still ours after 180 ms; reverted = the engine rewrote it)";
        }
        // Noclip-bullets persistence. Clears the raycast bits on the scanned world parts, waits
        // 300 ms, and re-reads to see whether the client restores them. Near parts lose only
        // CanQuery: clearing CanCollide under the character would drop the test subject through
        // the floor when noclip is off.
        public string WallbangTest(){
            if(memory==null)return "FAIL: engine not attached";
            MapData map=mapData;
            if((map==null||map.Parts==null||map.Parts.Length==0)&&workspace>0x10000){
                // The map thread is gated on features that consume it; this test consumes it
                // directly, so it builds the snapshot once instead of failing on an idle scan.
                map=ScanMap(memory,workspace);
                mapData=map;
            }
            if(map==null||map.Parts==null||map.Parts.Length==0)return "FAIL: map not scanned";
            var saved=new Dictionary<long,byte>();
            var kept=new List<long>();
            V3 me=new V3();bool haveMe=false;
            try{me=Position(localRoot);haveMe=me.Valid;}catch(IOException){}
            int parts=0,query=0,collide=0,cleared=0;
            for(int i=0;i<map.Parts.Length;i++){
                long primitive=map.Parts[i].Primitive;
                if(primitive<0x10000)continue;
                try{
                    byte flags=memory.Read(primitive+0x1be,1)[0];
                    bool near=haveMe&&V3.Distance(map.Parts[i].Center,me)<60f;
                    byte mask=(byte)(near?0x20:0x28);
                    if(!saved.ContainsKey(primitive))saved[primitive]=flags;
                    parts++;
                    if((flags&0x20)!=0)query++;
                    if((flags&8)!=0)collide++;
                    if((flags&mask)==0)continue;
                    memory.SetBytes(primitive+0x1be,new[]{(byte)(flags&~mask)});
                    cleared++;kept.Add(primitive);
                }catch(IOException){}
            }
            Thread.Sleep(300);
            int held=0;
            for(int i=0;i<kept.Count;i++)try{byte flags=memory.Read(kept[i]+0x1be,1)[0];if((flags&0x20)==0)held++;}catch(IOException){}
            int restored=0;
            foreach(var pair in saved)try{memory.SetBytes(pair.Key,new[]{pair.Value});restored++;}catch(IOException){}
            return "INFO: parts="+parts+" canQuery="+query+" canCollide="+collide+" cleared="+cleared+" held="+held+"/"+cleared+" restored="+restored+"/"+saved.Count;
        }
        // End-to-end check for the assist-rate hold: turn on a speed setting, let the engine run,
        // and read the property while the hold is live, then turn it off and confirm the authored
        // value comes back. A property that only reads back on the write frame is not an exploit.
        public string SpeedHoldTest(){
            if(memory==null)return "FAIL: engine not attached";
            if(localHumanoid<0x10000)return "FAIL: local humanoid unavailable";
            float authored;
            try{authored=memory.Float(localHumanoid+0x1c8);}catch(Exception ex){return "FAIL: "+ex.GetType().Name;}
            var fast=new Settings();fast.SpeedEnabled=true;fast.MoveSpeed=64;
            Config=fast;
            Thread.Sleep(900);
            float held=0;try{held=memory.Float(localHumanoid+0x1c8);}catch{}
            var off=new Settings();off.SpeedEnabled=false;
            Config=off;
            Thread.Sleep(500);
            float restored=0;try{restored=memory.Float(localHumanoid+0x1c8);}catch{}
            bool heldOk=Math.Abs(held-64f)<.5f;
            bool restoredOk=Math.Abs(restored-authored)<.5f||Math.Abs(restored-16f)<.5f;
            return (heldOk&&restoredOk?"PASS":"FAIL")+": authored="+authored.ToString("F2")+" held="+held.ToString("F2")+" restored="+restored.ToString("F2")+" (hold survives the client's own write; toggle-off returns the authored value)";
        }
        // End-to-end proof for the lighting path: one field switch, no master toggle. Reads the
        // authored colour, writes through the same code the panel drives, reads it back, then
        // turns the switch off and confirms the original came back.
        public string LightingTest(){
            if(memory==null)return "FAIL: engine not attached";
            if(!ResolveLighting())return "FAIL: Lighting did not resolve";
            float[] before;
            try{before=ReadColor(lighting+0xb8);}catch(Exception ex){return "FAIL: "+ex.GetType().Name;}
            var on=new Settings();on.LightingOverride=false;on.AmbientOn=true;on.AmbientColor="#FF0000";
            Config=on;Thread.Sleep(800);
            float[] applied;try{applied=ReadColor(lighting+0xb8);}catch{applied=null;}
            var off=new Settings();Config=off;Thread.Sleep(600);
            float[] restored;try{restored=ReadColor(lighting+0xb8);}catch{restored=null;}
            bool appliedOk=applied!=null&&applied[0]>.9f&&applied[1]<.1f&&applied[2]<.1f;
            bool restoredOk=restored!=null&&Math.Abs(restored[0]-before[0])<.02f&&Math.Abs(restored[1]-before[1])<.02f&&Math.Abs(restored[2]-before[2])<.02f;
            return (appliedOk&&restoredOk?"PASS":"FAIL")+": before="+FmtColor(before)+" applied="+FmtColor(applied)+" restored="+FmtColor(restored)
                +" (single field switch, master off)";
        }
        static string FmtColor(float[] c){return c==null?"?":c[0].ToString("F2")+","+c[1].ToString("F2")+","+c[2].ToString("F2");}
        float[] ReadColor(long address){
            byte[] raw=memory.Read(address,12);
            return new[]{BitConverter.ToSingle(raw,0),BitConverter.ToSingle(raw,4),BitConverter.ToSingle(raw,8)};
        }
        public string ExtraStatus(){
            try{ResolveLighting();ResolveWorld();}catch{}
            return "dataModel="+(dataModel>0x10000)+"; lighting="+(lighting>0x10000)+"; world="+(world>0x10000)+"; humanoid="+(localHumanoid>0x10000)+"; silentHook="+(hook!=IntPtr.Zero)+"; silentPending="+silentPending+"; silentRedirects="+silentRedirects+"; silentRewrites="+silentRewrites+"; mouseReady="+mouseReady+"; mouseWrites="+mouseWrites+"; mapParts="+mapData.Count+"; landed=0x"+exploitLanded.ToString("X")+"; fault="+(exploitFault.Length==0?"none":exploitFault)+"; tung="+TungStatus();
        }
        // The client rewrites humanoid properties and camera FOV from its own state every frame,
        // so a write from the 144 Hz sampler loses the race for the physics step that actually
        // moves the character. Fly works because it writes the assembly at the assist rate; this
        // gives the toggled fields the same treatment. A value is only written when it differs.
        bool HoldExploits(Settings s){
            double now=watch.Elapsed.TotalSeconds;
            if(memory==null||Paused||!LocalReady()){if(tungModel!=0||tungParts.Count>0)RestoreTung();return false;}
            // One dead field must not stop the others: each write owns its catch.
            if(s.SpeedEnabled){
                if(s.SpeedMode=="Velocity"){try{SpeedVelocity(s);}catch(Exception){}}
                else try{
                    float current=memory.Float(localHumanoid+0x1c8);
                    if(Math.Abs(current-s.MoveSpeed)>.001f)memory.SetFloat(localHumanoid+0x1c8,s.MoveSpeed);
                }catch(Exception){}
            }
            if(s.JumpPowerOn)try{
                if(s.JumpMode=="Velocity"){
                    // Velocity jump: the client rewrites JumpPower and the humanoid state, but the
                    // assembly Y it reads on the physics step is a write it honours. One edge per
                    // press so holding space is not a jetpack.
                    bool down=Native.Down(32);
                    if(down&&!jumpHeld){
                        long primitive=memory.Ptr(localRoot+Off.Primitive);
                        if(primitive>0x10000){V3 v=LocalVelocity();WriteVelocity(primitive,new V3(v.X,Math.Max(v.Y,s.JumpPowerV),v.Z));}
                        // Property too, for a jump controller that reads JumpPower instead of the
                        // assembly. One store, and it covers both kinds of client.
                        try{memory.SetFloat(localHumanoid+0x19c,s.JumpPowerV);memory.SetBytes(localHumanoid+0x1d9,new byte[]{1});}catch(Exception){}
                    }
                    jumpHeld=down;
                }else{
                    float current=memory.Float(localHumanoid+0x19c);
                    if(Math.Abs(current-s.JumpPowerV)>.001f)memory.SetFloat(localHumanoid+0x19c,s.JumpPowerV);
                    memory.SetBytes(localHumanoid+0x1d9,new byte[]{1});
                }
            }catch(Exception){}
            if(s.HipHeightOn)try{
                float current=memory.Float(localHumanoid+0x188);
                if(Math.Abs(current-s.HipHeightV)>.001f)memory.SetFloat(localHumanoid+0x188,s.HipHeightV);
            }catch(Exception){}
            if(s.PlatformStand)try{memory.SetBytes(localHumanoid+0x1d5,new byte[]{1});}catch(Exception){}
            if(s.GravityOn&&gravityCaptured&&gravityAddress>0x10000)try{memory.SetFloat(gravityAddress,s.GravityV);}catch(Exception){}
            // Camera hold resolves the camera itself. It used to depend on cameraSaved being set
            // by the sampler, so with the panel open and the game unfocused the hold had nothing
            // to write to and the FOV snapped straight back.
            bool cameraWanted=s.CameraOverride||s.CameraZoom!=100||Math.Abs(s.CameraFov-90)>.01;
            if(cameraWanted&&workspace>0x10000)try{
                long camera=cameraSaved;
                if(camera<0x10000){camera=memory.Ptr(workspace+Off.CurrentCamera);if(camera>0x10000&&memory.Class(camera)=="Camera"){float live=memory.Float(camera+Off.FieldOfView);if(!float.IsNaN(live)&&live>.02&&live<3.13){cameraSaved=camera;originalFov=live;}}else camera=0;}
                if(camera>0x10000){
                    float zoom=Math.Max(.25f,Math.Min(4f,s.CameraZoom/100f));
                    lastFov=s.CameraFov*(float)Math.PI/180f/zoom;
                    if(Math.Abs(memory.Float(camera+Off.FieldOfView)-lastFov)>.001f)memory.SetFloat(camera+Off.FieldOfView,lastFov);
                }
            }catch(Exception){}
            if(s.FreezeLocal)try{
                long primitive=memory.Ptr(localRoot+Off.Primitive);
                if(primitive>0x10000){V3 v=LocalVelocity();if(Math.Abs(v.X)+Math.Abs(v.Y)+Math.Abs(v.Z)>.01f)memory.SetBytes(primitive+0xe0,new byte[12]);}
            }catch(Exception){}
            if(s.AntiFling)try{
                long primitive=memory.Ptr(localRoot+Off.Primitive);
                if(primitive>0x10000){
                    V3 v=LocalVelocity();
                    double horizontal=Math.Sqrt(v.X*v.X+v.Z*v.Z);
                    if(horizontal>120||Math.Abs(v.Y)>400)WriteVelocity(primitive,new V3(0,Math.Max(-80,Math.Min(80,v.Y)),0));
                }
            }catch(Exception){}
            if(s.TeleportToCursor&&now-teleportAt>.2&&Native.Down(s.TeleportKey))try{
                // Blink along the cursor ray: camera forward plus the viewport offset of the
                // pointer, so it lands where the player is looking rather than dead ahead.
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera>0x10000){
                    V3 eye=memory.Vector(camera+0xe4);
                    Frame frame=Current;
                    Native.Point cursor;Native.GetCursorPos(out cursor);
                    if(process!=null&&process.MainWindowHandle!=IntPtr.Zero)Native.ScreenToClient(process.MainWindowHandle,ref cursor);
                    double px=cursor.X,py=cursor.Y;
                    if(frame.Width>1&&frame.Height>1){
                        byte[] r=memory.Pool(camera+0xc0,36);
                        V3 forward=new V3(-BitConverter.ToSingle(r,8),-BitConverter.ToSingle(r,20),-BitConverter.ToSingle(r,32)).Normalized();
                        V3 right=V3.Cross(forward,new V3(0,1,0));if(right.Length<.001f)right=new V3(1,0,0);right=right.Normalized();
                        V3 up=V3.Cross(right,forward).Normalized();
                        float fov=memory.Float(camera+Off.FieldOfView);
                        if(!float.IsNaN(fov)&&fov>.02f&&fov<3.13f){
                            double tan=Math.Tan(fov/2.0),aspect=(double)frame.Width/frame.Height;
                            double a=(px/frame.Width*2-1)*tan*aspect,b=(1-py/frame.Height*2)*tan;
                            V3 direction=V3.Add(forward,V3.Add(V3.Scale(right,(float)a),V3.Scale(up,(float)b))).Normalized();
                            V3 destination=V3.Add(eye,V3.Scale(direction,s.TeleportDistance));
                            if(destination.Valid&&PlaceLocal(destination))teleportAt=now;
                        }
                    }
                }
            }catch(Exception){}
            if(s.VoidSpam){
                try{
                    if(!voidArmed){
                        voidAnchor=Position(localRoot);
                        voidArmed=voidAnchor.Valid;
                        voidPhase=false;voidCycleAt=now;
                        try{voidHealth=memory.Float(localHumanoid+0x184);voidHealthOk=voidHealth>0&&voidHealth<100000;}catch(Exception){voidHealthOk=false;}
                    }
                    double hold=Math.Max(.08,s.VoidHold/1000.0);
                    if(voidArmed&&now-voidCycleAt>=hold){
                        voidCycleAt=now;voidPhase=!voidPhase;
                        V3 goal=voidPhase?new V3(voidAnchor.X,voidAnchor.Y-s.VoidDepth,voidAnchor.Z):voidAnchor;
                        if(goal.Valid)PlaceLocal(goal);
                        // The point is to look like the void, not to die in it. Health is put back
                        // to the value captured on enable on every cycle, and once more on disable.
                        if(voidHealthOk)memory.SetFloat(localHumanoid+0x184,voidHealth);
                    }
                }catch(Exception){}
            }else if(voidArmed){
                voidArmed=false;
                try{if(voidAnchor.Valid)PlaceLocal(voidAnchor);}catch(Exception){}
                if(voidHealthOk)try{memory.SetFloat(localHumanoid+0x184,voidHealth);}catch(Exception){}
            }
            if(s.AntiVoid&&!s.VoidSpam&&now-safeAt>.5)try{
                safeAt=now;
                V3 here=Position(localRoot);
                if(here.Valid){
                    if(here.Y>-40){safeSpot=here;safeOk=true;}
                    else if(safeOk&&now-voidAt>.5){voidAt=now;PlaceLocal(new V3(safeSpot.X,safeSpot.Y+3,safeSpot.Z));}
                }
            }catch(Exception){}
            // The rig is a separate machine from the humanoid: joint rest transforms and part
            // properties are read and written per character, not per tick, so it owns its cadence.
            lock(tungGate){
                if(s.TungPose||s.TungArms||s.TungWeapon||s.TungAvatar||s.TungEveryone)try{TungTick(s);}catch(Exception ex){tungStatus="Tung error: "+ex.GetType().Name;}
                else if(tungModel!=0)try{RestoreTung();}catch(Exception){}
            }
            return s.SpeedEnabled||s.JumpPowerOn||s.HipHeightOn||s.PlatformStand||s.GravityOn||s.CameraOverride||s.TungPose||s.TungArms||s.TungWeapon||s.TungAvatar||s.TungEveryone;
        }
        void ExtraFrame(Frame f,Settings s,double now){
            // The engine's physics step reads humanoid properties between our writes. Re-asserting
            // at 60 Hz left gaps where the authored value was the one the step saw; at the sample
            // rate a property write lands in every rendered frame. The sub-features below keep
            // their own slower timers.
            if(now-extraAt<1.0/144)return;
            extraAt=now;
            long tCpu=Stopwatch.GetTimestamp();
            try{ApplyCpu(s);}catch{}
            f.CpuMs=(Stopwatch.GetTimestamp()-tCpu)*1000.0/Stopwatch.Frequency;
            long tExp=Stopwatch.GetTimestamp();
            try{Exploits(s,f,now);}catch{}
            f.ExpMs=(Stopwatch.GetTimestamp()-tExp)*1000.0/Stopwatch.Frequency;
            long tHit=Stopwatch.GetTimestamp();
            try{HitTick(s,f,now);}catch{}
            f.HitMs=(Stopwatch.GetTimestamp()-tHit)*1000.0/Stopwatch.Frequency;
        }
        string cpuApplied="";
        void ApplyCpu(Settings s){
            if(s.CpuPriority==cpuApplied)return;
            cpuApplied=s.CpuPriority;
            uint cls=(uint)(s.CpuPriority=="BelowNormal"?0x4000:s.CpuPriority=="AboveNormal"?0x8000:s.CpuPriority=="High"?0x80:0x20);
            Process target=process;
            if(target==null)return;
            IntPtr handle=Native.OpenProcess(0x200,false,target.Id);
            if(handle==IntPtr.Zero)return;
            try{Native.SetPriorityClass(handle,cls);}finally{Native.CloseHandle(handle);}
        }
    }
}
