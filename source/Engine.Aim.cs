// C# 5 / .NET Framework 4.8 / Windows x64
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Sixteen {
    public partial class Engine {
        sealed class TargetVisibility {public long At;public MapData Map;public V3 Eye,Point;public bool Clear;}
        readonly object visibilityLock=new object();
        readonly Dictionary<long,TargetVisibility> targetVisibility=new Dictionary<long,TargetVisibility>();
        internal static bool HasLineOfSight(Frame f,V3 point){
            // Permissive on indeterminate state. The old path returned false — "not visible" —
            // whenever it couldn't check (null frame, cold map scan, invalid eye, invalid point).
            // That made every visibility-gated aim/esp decision refuse EVERYTHING until the
            // MapLoop finished its first populate, which the user saw as "visibility check
            // broken". Now "can't check" means "don't reject on that basis"; the check only
            // ever returns false when a real map part actually blocks the ray.
            if(f==null||!point.Valid||!f.Eye.Valid)return true;
            if(f.Map==null||f.Map.Count==0)return true;
            V3 delta=V3.Sub(point,f.Eye);float length=delta.Length;
            if(length<=.05f||length>=450)return true;
            V3 direction=V3.Scale(delta,1/length);
            for(int i=0;i<f.Map.Count&&i<f.Map.Parts.Length;i++)if(Art.HitPart(f.Eye,direction,length,f.Map.Parts[i]))return false;
            return true;
        }
        bool TargetVisible(Frame f,Entity e){
            // Same permissive policy as HasLineOfSight: indeterminate state means we cannot
            // disprove visibility, so the gate does not reject. Only a real occluding ray hit
            // produces a false here.
            if(f==null||e==null||!f.Eye.Valid)return true;
            if(f.Map==null||f.Map.Count==0)return true;
            long stamp=Stopwatch.GetTimestamp();TargetVisibility cached;
            lock(visibilityLock)if(targetVisibility.TryGetValue(e.Id,out cached)&&cached.Map==f.Map&&
                (stamp-cached.At)/(double)Stopwatch.Frequency<.05&&V3.Distance(cached.Eye,f.Eye)<.5&&V3.Distance(cached.Point,e.Head)<.5)return cached.Clear;
            bool clear=HasLineOfSight(f,e.Head);
            lock(visibilityLock){if(targetVisibility.Count>256)targetVisibility.Clear();targetVisibility[e.Id]=new TargetVisibility{At=stamp,Map=f.Map,Eye=f.Eye,Point=e.Head,Clear=clear};}
            return clear;
        }
        bool SilentEligible(Settings s,long id){
            Entity e=FindEntity(Current,id);
            return e!=null&&!e.Dead&&e.Health>=s.MinHealth&&(!s.SilentTeamCheck||!e.Team)
                &&(!s.SilentSkipProtected||!e.Protected)
                &&(!s.SilentVisibility||TargetVisible(Current,e));
        }
        // Aim state. The selected target comes from the sampler; the mouse correction is frame-synced here.
        double aimSens=1.35,aimMoveAt,aimMatrixAt,aimMatrixPollAt,aimFrameInterval=1.0/120,lastCameraWriteAt;
        double aimPollAt,aimStepAt;long aimCamera;byte[] aimRead,aimWrote;
        double calAt=-1,calHeading;long calSentX,aimSentX;
        float[] aimLastMatrix=new float[16];
        bool aimHasMatrix,aimInFlight,aimLock,aimPose;
        // Snap-mode lockout. A snap is a full-strength one-shot correction. Without a lockout
        // every subsequent tick (gated only by 1.2 ms) would read the residual error from the
        // prior snap plus whatever the learned sens was off by, and fire another full-strength
        // correction on top of it — the view wobbled around the target as two near-full writes
        // stacked between matrix updates. With the lockout, the second snap only fires when
        // the target has drifted off the last pose by more than the reset threshold; small
        // residuals from an imperfect first application decay on their own.
        bool aimSnapHeld;
        double aimAcquiredAt;
        double aimYaw,aimPitch;
        double aimInFlightAt,aimInFlightErrorX,aimInFlightErrorY;
        int aimInFlightDx,aimInFlightDy;
        double lastAimError=double.MaxValue;
        long slowAimTicks;
        public double AimError{get{return lastAimError;}}
        public bool AimLocked{get{return aimLock;}}

        void AimSelect(Frame f,Settings s){
            bool rage=s.RageAim;
            bool held=s.Aim&&Native.Down(s.Bind);
            bool silent=s.SilentAim;
            if(Paused||!f.Foreground||(!rage&&!held&&!silent)){target=0;silentTarget=0;rageTarget=0;aimLock=false;lastAimError=double.MaxValue;f.Focused=0;return;}
            // Rage always applies team check — hard-coded, not user-togglable. A ragebot that
            // snaps onto teammates ruins the round and lights up detection flags; there is no
            // scenario where it should be off.
            bool teamCheck=rage?true:((held&&s.TeamCheck)||(silent&&s.SilentTeamCheck));
            double radius=rage?s.RageFov:s.Radius;
            // Silent aim fires from where the player is pointing. Anchor its FOV on the cursor so
            // the chosen target is the one under the pointer; with a locked cursor this is the
            // screen centre and behaves exactly like the aimbot window.
            double anchorX=f.Width/2.0,anchorY=f.Height/2.0;
            if(silent&&!rage&&!held&&s.SilentMode!="Camera"&&process!=null&&process.MainWindowHandle!=IntPtr.Zero){
                try{Native.Point cursor;if(Native.GetCursorPos(out cursor)){Native.ScreenToClient(process.MainWindowHandle,ref cursor);if(cursor.X>=0&&cursor.Y>=0&&cursor.X<=f.Width&&cursor.Y<=f.Height){anchorX=cursor.X;anchorY=cursor.Y;}}}catch{}
            }
            // Silent aim owns its own window now. The aimbot radius is tuned for the aim key and
            // is far too tight for a redirect that has to catch a target beside the cursor.
            // SilentAuto widens the window to the whole screen and lets priority choose.
            string priority=s.Priority;
            if(silent&&!rage&&!held){
                radius=s.SilentFov;
                priority=s.SilentPriority;
                if(s.SilentAuto){radius=Math.Max(f.Width,f.Height)*1.5;anchorX=f.Width/2.0;anchorY=f.Height/2.0;}
            }
            Entity selected=null;P2 aim=new P2();double nearest=double.MaxValue;
            Select(f,f.Entities,f.EntityCount,s,rage,teamCheck,radius,anchorX,anchorY,priority,ref selected,ref aim,ref nearest);
            if(s.AimNpcs)Select(f,f.Npcs,f.NpcCount,s,rage,teamCheck,radius,anchorX,anchorY,priority,ref selected,ref aim,ref nearest);
            if(selected==null){target=0;silentTarget=0;rageTarget=0;lastAimError=double.MaxValue;f.Focused=0;return;}
            if(target!=selected.Id){remainderX=remainderY=0;aimPose=false;aimInFlight=false;aimHasMatrix=false;calAt=-1;aimMoveAt=watch.Elapsed.TotalSeconds;aimSnapHeld=false;aimAcquiredAt=watch.Elapsed.TotalSeconds;}
            target=selected.Id;
            silentTarget=silent?target:0;
            rageTarget=rage?target:0;
            f.Target=target;
            f.Focused=target;
        }
        void Select(Frame f,Entity[] list,int count,Settings s,bool rage,bool teamCheck,double radius,double anchorX,double anchorY,string priority,ref Entity selected,ref P2 aim,ref double nearest){
            if(list==null)return;
            for(int i=0;i<count&&i<list.Length;i++){
                Entity e=list[i];
                if(e==null||(teamCheck&&e.Team)||e.Health<s.MinHealth)continue;
                // Forced target protection is a per-mode decision; rage deliberately ignores it
                // because a shielded target is still a legal perch for the teleport flow.
                if(!rage&&s.AimSkipProtected&&e.Protected)continue;
                V3 point=AimPoint(e,rage,s);
                P2 p;if(!Project(point,f.Matrix,f.Width,f.Height,out p))continue;
                if(p.X<0||p.Y<0||p.X>f.Width||p.Y>f.Height)continue;
                double distance=Math.Sqrt(Math.Pow(p.X-anchorX,2)+Math.Pow(p.Y-anchorY,2));
                bool sticky=s.Sticky&&e.Id==target;
                // Sticky keeps a held target inside a user-sized retention window rather than a
                // fixed 1.5x multiplier: a wide silent window needs a real number.
                if(distance>(sticky?Math.Max(radius,s.AimStickyRadius):radius))continue;
                // Rage never does a visibility check — it's a teleport-above + shoot-down flow,
                // so walls don't matter. The old RageVisibility knob only ever rejected targets
                // that were a moment away from being on top of anyway.
                bool visibility=rage?false:((s.Aim&&Native.Down(s.Bind)&&s.AimVisibility)||(s.SilentAim&&s.SilentVisibility));
                if(visibility&&!TargetVisible(f,e))continue;
                if(sticky){selected=e;aim=p;nearest=-1;continue;}
                if(nearest<0)continue;
                double score=priority=="Health"?e.Health:priority=="Distance"?(e.Distance<0?double.MaxValue:e.Distance):distance;
                if(score<nearest){nearest=score;selected=e;aim=p;}
            }
        }
        public static V3 AimPoint(Entity e,bool rage,Settings s){
            if(rage){
                // Rage respects its own body-part slider (RagePart). The test harness relies on
                // Torso and Root both resolving against the rig's head+root midpoint or root;
                // default stays head so a config that never touched RagePart behaves the way
                // the old rage path did.
                if(s!=null&&s.RagePart=="Torso")return new V3((e.Head.X+e.Root.X)*.5f,(e.Head.Y+e.Root.Y)*.5f,(e.Head.Z+e.Root.Z)*.5f);
                if(s!=null&&s.RagePart=="Root")return e.Root;
                return e.Head;
            }
            if(s!=null&&s.AimPart=="Root")return e.Root;
            if(s!=null&&s.AimPart=="Torso")return new V3((e.Head.X+e.Root.X)*.5f,(e.Head.Y+e.Root.Y)*.5f,(e.Head.Z+e.Root.Z)*.5f);
            return e.Head;
        }
        // Firing interval cap. The ragebot and shoot-multiplier paths consume this to decide the
        // minimum gap between clicks. cps is the user's configured clicks/second; mult is any
        // burst multiplier stacked on top; cap is a per-session or per-weapon ceiling. The result
        // is always at least 1/120 so a misconfigured MAX_INT trio can't resolve to zero and
        // schedule clicks every tick.
        public static double FireInterval(int cps,int mult,int cap){
            double eff=(double)Math.Max(1,cps)*Math.Max(1,mult);
            double capped=Math.Min(eff,Math.Max(1,cap));
            double ceiling=Math.Min(capped,120.0);
            return 1.0/Math.Max(1.0,ceiling);
        }
        // Clamped velocity lead. Multiplies a target's velocity by leadMs/1000 and limits the
        // resulting world-space vector's length to capStuds. Rejects a NaN or infinity input
        // (returns zero) so a bad velocity read can never propagate into the aim point. Used by
        // the silent path for its predicted aim offset and by the test harness for regression
        // coverage on the cap behaviour.
        public static V3 LimitedLead(V3 velocity,int leadMs,int capStuds){
            if(!velocity.Valid||leadMs<=0)return new V3();
            float factor=leadMs/1000f;
            V3 lead=new V3(velocity.X*factor,velocity.Y*factor,velocity.Z*factor);
            if(capStuds<=0)return lead;
            float len=lead.Length;
            if(len<=capStuds||len<=.0001f)return lead;
            float scale=capStuds/len;
            return new V3(lead.X*scale,lead.Y*scale,lead.Z*scale);
        }
        // Damped response factor for a given dt and nominal time constant. AimCurve picks a
        // multiplier on tau: Gentle doubles it (slower response), Responsive halves it (snappier).
        // Linear uses tau directly. Result stays in (0, 1) for any positive dt/tau so the aim
        // controller can scale it straight onto the pixel error.
        public static double Response(Settings s,double dt,double tau){
            double mult=s==null?1.0:s.AimCurve=="Gentle"?2.0:s.AimCurve=="Responsive"?0.5:1.0;
            double scaled=Math.Max(.0001,tau*mult);
            return 1.0-Math.Exp(-Math.Max(0,dt)/scaled);
        }
        void AimTick(Settings s,double now){
            if(memory==null||Paused||!Current.Foreground)return;
            bool rage=s.RageAim;
            bool held=s.Aim&&Native.Down(s.Bind);
            if(!rage&&!held){aimInFlight=false;aimLock=false;aimPose=false;aimSnapHeld=false;return;}
            long id=rage?rageTarget:target;
            if(id==0){aimInFlight=false;aimLock=false;aimPose=false;aimSnapHeld=false;return;}
            Entity e=FindEntity(Current,id);
            if(e==null||((rage?true:s.TeamCheck)&&e.Team)||((rage?false:s.AimVisibility)&&!TargetVisible(Current,e))){aimInFlight=false;aimLock=false;aimPose=false;aimSnapHeld=false;return;}
            // Poll at most once per 1.4 ms. The game cannot produce view matrices faster than that,
            // and hammering ReadProcessMemory from a hot loop steals time from the client.
            if(now-aimMatrixPollAt<.004)return;
            aimMatrixPollAt=now;
            float[] matrix=FreshMatrix();
            if(matrix==null)return;
            Frame f=Current;
            bool changed=!aimHasMatrix||!SameMatrix(matrix,aimLastMatrix);
            if(changed){
                if(aimHasMatrix&&aimMatrixAt>0){
                    double interval=now-aimMatrixAt;
                    if(interval>0.001&&interval<0.2)aimFrameInterval=aimFrameInterval*.82+Math.Min(0.033,interval)*.18;
                }
                aimMatrixAt=now;Array.Copy(matrix,aimLastMatrix,16);aimHasMatrix=true;
            }
            double targetSpeed=e.Velocity.Valid?Math.Sqrt(e.Velocity.X*e.Velocity.X+e.Velocity.Y*e.Velocity.Y+e.Velocity.Z*e.Velocity.Z):0;
            // Anchor the aim point to the position at this instant. The sampled entity can be a few
            // milliseconds old, and at that point the camera write lands behind a strafing target.
            V3 liveHead,liveRoot,point;
            bool haveLive=LivePosition(id,out liveHead,out liveRoot);
            if(!haveLive){liveHead=e.Head;liveRoot=e.Root;}
            V3 liveTorso=new V3((liveHead.X+liveRoot.X)*.5f,(liveHead.Y+liveRoot.Y)*.5f,(liveHead.Z+liveRoot.Z)*.5f);
            if(s.MultiPointAim){
                // Multi-point: try the preferred body part first, then two alternates in a
                // sensible order (rage prefers head → torso → root for highest damage; regular
                // aim follows the configured AimPart with the alternates after). Pick the first
                // candidate that passes line-of-sight. Falls back to the preferred part when
                // nothing is visible, so the aim always has a point to work with.
                V3[] candidates=rage?new[]{liveHead,liveTorso,liveRoot}
                    :s.AimPart=="Root"?new[]{liveRoot,liveTorso,liveHead}
                    :s.AimPart=="Torso"?new[]{liveTorso,liveHead,liveRoot}
                    :new[]{liveHead,liveTorso,liveRoot};
                point=candidates[0];
                for(int c=0;c<candidates.Length;c++){V3 cand=candidates[c];if(cand.Valid&&HasLineOfSight(f,cand)){point=cand;break;}}
            }else{
                if(rage)point=liveHead;
                else if(s.AimPart=="Root")point=liveRoot;
                else if(s.AimPart=="Torso")point=liveTorso;
                else if(s.AimPart=="Nearest")point=HasLineOfSight(f,liveHead)?liveHead:liveTorso;
                else point=liveHead;
            }
            if(!haveLive&&!s.MultiPointAim)point=AimPoint(e,rage,s);
            // Smooth mode trails the target by roughly one time constant. Feed the target's own
            // velocity forward so the cursor is already where the target will be, not where it was.
            double tau=.012+s.Smooth*.0011;
            // One prediction for every mode. The old smooth-mode term added the controller's own
            // time constant on top of the frame lead, which made the camera sit ahead of a
            // strafing target and wobble as the target reversed. The controller now aims at the
            // point the target will occupy when the write is consumed.
            double lead=s.AimPrediction?s.AimLead/1000.0:0;
            if(lead>0&&e.Velocity.Valid)point=V3.Add(point,V3.Scale(new V3(e.Velocity.X,e.Velocity.Y*.35f,e.Velocity.Z),(float)lead));
            // Backtrack: subtract velocity * BacktrackMs/1000 from the aim point to aim where
            // the target WAS N ms ago. On lag-comp hit reg the server rewinds to the shooter's
            // own time when validating shots, so hitting an older position frequently reads as
            // a hit when the live position does not. Only active when BacktrackMs > 0 and the
            // entity has a valid velocity, so a standing target isn't nudged by stale velocity.
            if(s.Backtrack&&s.BacktrackMs>0&&e.Velocity.Valid){
                double back=s.BacktrackMs/1000.0;
                point=V3.Sub(point,V3.Scale(new V3(e.Velocity.X,e.Velocity.Y*.35f,e.Velocity.Z),(float)back));
            }
            P2 screen;if(!Project(point,matrix,f.Width,f.Height,out screen)){aimInFlight=false;aimLock=false;return;}
            double ex=screen.X-f.Width/2.0,ey=screen.Y-f.Height/2.0;
            double error=Math.Sqrt(ex*ex+ey*ey);
            lastAimError=error;aimLock=error<=Math.Max(10,s.AimDeadzone+6);
            // Acquisition settle. A freshly selected target is not chased for the configured
            // delay, so a flick across a lobby does not read as the view snapping onto every
            // body the cursor passed over on the way.
            if(s.AimAcquireMs>0&&now-aimAcquiredAt<s.AimAcquireMs/1000.0){remainderX=remainderY=0;return;}
            // Rage retains its camera controller. Normal aim uses only relative input; the
            // camera script otherwise competes with external rotation writes. The
            // two controllers must not correct the same error simultaneously.
            if((rage||s.AimMethod=="Camera")&&CameraAim(s,f,point,now)){aimInFlight=false;return;}
            if(!rage&&s.AimMethod=="Mouse")CalibrateSens(s,f,now);
            if(aimInFlight){
                if(!changed){
                    if(now-aimInFlightAt<Math.Max(.03,aimFrameInterval*2.2))return;
                    // The game never rendered the delta; re-issuing the same correction would drift the cursor.
                    aimInFlight=false;
                    slowAimTicks++;
                    if(slowAimTicks%90==0)f.Detail="Game is not applying relative mouse movement; aim is holding.";
                    return;
                }
                // Target-derived fallback: only while the target is nearly still. A moving target
                // changes the error by itself and would teach the controller the wrong sensitivity.
                if(targetSpeed<8){
                    double sum=0;int samples=0;
                    if(Math.Abs(aimInFlightDx)>=3&&!double.IsNaN(aimInFlightErrorX)){sum+=(aimInFlightErrorX-ex)/aimInFlightDx;samples++;}
                    if(Math.Abs(aimInFlightDy)>=3&&!double.IsNaN(aimInFlightErrorY)){sum+=(aimInFlightErrorY-ey)/aimInFlightDy;samples++;}
                    if(samples>0)LearnSens(sum/samples);
                }
                aimInFlight=false;
            }
            if(now-aimMoveAt<.0012)return;
            if(error<=s.AimDeadzone){remainderX=remainderY=0;return;}
            bool snapMode=!rage&&s.Mode=="Snap";
            if(snapMode&&aimSnapHeld){
                // The previous snap already landed. Stay quiet until the target has drifted
                // off that pose by more than the reset threshold (3x deadzone, floor 15 px) —
                // small residual error from one snap's imperfect application never gets
                // re-amplified by another full-strength correction. Genuine target motion
                // still re-arms the snap immediately.
                double snapReset=Math.Max(15.0,s.AimDeadzone*3.0);
                if(error<=snapReset){remainderX=remainderY=0;return;}
                aimSnapHeld=false;
            }
            double dt=Math.Max(.002,Math.Min(.05,now-aimMoveAt));
            double strength=rage||s.Mode=="Snap"?1.0:1-Math.Exp(-dt/tau);
            // Every mode scales by the learned pixels-per-count. Gain 1 on a 1.5 px/count client
            // overshoots every step and reads as the twitchy aim; the learned value removes that.
            double gain=(s.AimGain/100.0)/Math.Max(.15,aimSens);
            // Snap must never multiply overshoot through the user gain slider. Cap gain at the
            // deterministic 1 / sens so a configured gain of 200 cannot send twice the pixels
            // in one write — the snap still lands in one step, it just lands on the target
            // instead of past it.
            if(snapMode)gain=Math.Min(gain,1.0/Math.Max(.15,aimSens));
            double limit=rage?900:s.Mode=="Snap"?Math.Max(f.Width,f.Height)/Math.Max(.15,aimSens):Math.Max(1,Math.Min(s.AimStepLimit,error*.35/Math.Max(.15,aimSens)));
            double wantX=ex*strength*gain+remainderX,wantY=ey*strength*gain+remainderY;
            // Snap hard cap: never send more counts than the exact pixels-to-counts for the
            // current error. 0.98 keeps the last fractional pixel inside the deadzone so the
            // very next tick lands in the if(error<=s.AimDeadzone) early-out instead of ringing.
            if(snapMode){
                double capX=Math.Abs(ex)/Math.Max(.15,aimSens)*0.98;
                double capY=Math.Abs(ey)/Math.Max(.15,aimSens)*0.98;
                if(Math.Abs(wantX)>capX)wantX=Math.Sign(wantX)*capX;
                if(Math.Abs(wantY)>capY)wantY=Math.Sign(wantY)*capY;
            }
            // Per-axis gain: 0 leaves that axis entirely to the player, which is how a lot of
            // people run a vertical-only or horizontal-only assist.
            wantX*=Math.Max(0,Math.Min(1,s.AimHorizontal/100.0));
            wantY*=Math.Max(0,Math.Min(1,s.AimVertical/100.0));
            double cx=Math.Max(-limit,Math.Min(limit,wantX)),cy=Math.Max(-limit,Math.Min(limit,wantY));
            // Humanized jitter: non-rage only. Adds ±HumanizedJitter pixels of per-axis noise to
            // the final correction so a long aim pull doesn't look like a straight-line computer
            // sweep. Jitter stays inside the correction limit so it can't make the shot miss.
            if(!rage&&s.HumanizedAim&&s.HumanizedJitter>0){
                int jitter=s.HumanizedJitter;
                double jx=(humanRand.NextDouble()*2-1)*jitter,jy=(humanRand.NextDouble()*2-1)*jitter;
                cx=Math.Max(-limit,Math.Min(limit,cx+jx));
                cy=Math.Max(-limit,Math.Min(limit,cy+jy));
            }
            int dx=(int)Math.Round(cx),dy=(int)Math.Round(cy);
            if(dx==0&&dy==0){remainderX=cx;remainderY=cy;return;}
            if(Native.Move(dx,dy)){
                remainderX=cx-dx;remainderY=cy-dy;
                aimInFlight=true;aimInFlightAt=now;aimInFlightDx=dx;aimInFlightDy=dy;aimInFlightErrorX=ex;aimInFlightErrorY=ey;
                aimMoveAt=now;slowAimTicks=0;aimSentX+=dx;
                if(snapMode)aimSnapHeld=true;
            }else{
                if(++slowAimTicks%60==0)f.Detail="Windows refused mouse input; aim is not verified.";
            }
        }
        // Writes the camera's rotation toward the aim point, blending by the same time constant the
        // mouse path uses. Works in third person, with or without the right button held, because it
        // does not depend on the client accepting injected raw input.
        bool CameraAim(Settings s,Frame f,V3 point,double now){
            if(memory==null||workspace==0)return false;
            try{
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera==0||memory.Class(camera)!="Camera")return false;
                if(camera!=aimCamera){aimCamera=camera;aimWrote=null;aimStepAt=now;lastCameraWriteAt=0;aimPose=false;}
                // Poll much faster than the client renders. The camera script rewrites this
                // CFrame once per rendered frame; the write has to land after that rewrite and
                // before the renderer reads it.
                if(now-aimPollAt<.0004)return true;
                aimPollAt=now;
                if(aimRead==null)aimRead=new byte[36];
                Buffer.BlockCopy(memory.Pool(camera+0xc0,36),0,aimRead,0,36);
                // The aimed pose below is carried across writes and only ever moves toward the
                // target. Deriving it from the client's freshly rewritten pose every frame was the
                // glitch: the client resets the CFrame from its own yaw/pitch each rendered frame,
                // so a sub-unity blend re-applied the same fraction of the same error forever and
                // the view strobed between the real and corrected angle.
                //
                // Writes are idempotent (the pose only advances), so they run at the assist rate
                // rather than once per detected client step. The renderer picks up the newest pose
                // written before it builds the frame; writing only after detecting the client's
                // rewrite left frames where the client's pose was the one that got drawn.
                if(now-lastCameraWriteAt<.001)return true;
                double elapsed=Math.Max(.001,Math.Min(.05,now-lastCameraWriteAt));
                lastCameraWriteAt=now;
                float fov=memory.Float(camera+Off.FieldOfView);
                if(float.IsNaN(fov)||fov<.02f||fov>3.13f)return false;
                float fx=-BitConverter.ToSingle(aimRead,8),fy=-BitConverter.ToSingle(aimRead,20),fz=-BitConverter.ToSingle(aimRead,32);
                double length=Math.Sqrt(fx*fx+fy*fy+fz*fz);if(length<.5)return false;
                V3 eye=memory.Vector(camera+0xe4);
                V3 direction=V3.Sub(point,eye);double reach=direction.Length;
                if(reach<.2||!direction.Valid)return false;
                double yaw=Math.Atan2(fx,fz),pitch=Math.Asin(Math.Max(-1,Math.Min(1,fy/length)));
                double targetYaw=Math.Atan2(direction.X,direction.Z),targetPitch=Math.Asin(Math.Max(-1,Math.Min(1,direction.Y/reach)));
                if(!aimPose){aimYaw=yaw;aimPitch=pitch;aimPose=true;}
                double tau=.004+s.Smooth*.0007;
                double strength=s.RageAim||s.Mode=="Snap"?1.0:1-Math.Exp(-elapsed/tau);
                aimYaw+=Wrap(targetYaw-aimYaw)*strength;
                aimPitch+=(targetPitch-aimPitch)*strength;
                // Keep the pose off the pole; asin around +/-pi/2 flips the yaw frame.
                aimPitch=Math.Max(-1.55,Math.Min(1.55,aimPitch));
                float nx=(float)(Math.Sin(aimYaw)*Math.Cos(aimPitch)),ny=(float)Math.Sin(aimPitch),nz=(float)(Math.Cos(aimYaw)*Math.Cos(aimPitch));
                byte[] aimed=RotationBytes(new V3(nx,ny,nz));
                if(!ValidRotation(aimed))return false;
                lock(cameraLock)memory.SetBytes(camera+0xc0,aimed);
                aimWrote=aimed;
                double remainYaw=Wrap(targetYaw-aimYaw),remainPitch=targetPitch-aimPitch;
                double scale=f.Height/(2*Math.Tan(fov/2));
                lastAimError=Math.Sqrt(remainYaw*remainYaw+remainPitch*remainPitch)*scale;
                aimLock=lastAimError<=Math.Max(10,s.AimDeadzone+6);
                return true;
            }catch{
                // A failed read means this tick does nothing; the next one retries. Falling back
                // to injected mouse movement here put two controllers on one error.
                return workspace>0x10000;
            }
        }
        // Measures pixels per mouse count from the camera itself. Every matrix change compares the
        // camera yaw with the counts the controller has sent over the last 50 ms. Raw mouse input,
        // movement acceleration and client sensitivity all fold into one number the loop can invert.
        void CalibrateSens(Settings s,Frame f,double now){
            if(s.SilentAim||(s.AntiRecoil&&Native.Down(1))){calAt=-1;return;}
            double heading,pitch,fov;
            if(!CameraAngles(out heading,out pitch,out fov)){calAt=-1;return;}
            if(calAt<0){calAt=now;calHeading=heading;calSentX=aimSentX;return;}
            if(now-calAt<.05)return;
            long counts=aimSentX-calSentX;
            double delta=Wrap(heading-calHeading);
            if(Math.Abs(counts)>=6&&Math.Abs(delta)>2e-5&&Math.Sign(delta)==Math.Sign(counts)){
                double scale=f.Height/(2*Math.Tan(fov*Math.PI/360));
                LearnSens(Math.Abs(delta)*scale/Math.Abs(counts));
            }
            calAt=now;calHeading=heading;calSentX=aimSentX;
        }
        static double Wrap(double angle){while(angle>Math.PI)angle-=Math.PI*2;while(angle< -Math.PI)angle+=Math.PI*2;return angle;}
        // Reads the camera's actual yaw and pitch. The game applies raw mouse counts to these,
        // so the delta after a correction is the real counts-to-radians mapping.
        bool CameraAngles(out double heading,out double pitch,out double fov){
            heading=pitch=fov=0;
            if(memory==null||workspace==0)return false;
            try{
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera==0||memory.Class(camera)!="Camera")return false;
                byte[] r=memory.Pool(camera+0xc0,36);
                float fx=-BitConverter.ToSingle(r,8),fy=-BitConverter.ToSingle(r,20),fz=-BitConverter.ToSingle(r,32);
                double length=Math.Sqrt(fx*fx+fy*fy+fz*fz);
                if(length<.5)return false;
                heading=Math.Atan2(fx,fz);
                pitch=Math.Asin(Math.Max(-1,Math.Min(1,fy/length)));
                float f=memory.Float(camera+Off.FieldOfView);
                if(float.IsNaN(f)||f<.02f||f>3.13f)return false;
                fov=f*180/Math.PI;
                return true;
            }catch{return false;}
        }
        void LearnSens(double observed){
            if(double.IsNaN(observed)||double.IsInfinity(observed))return;
            // Zero or negative observations mean the input was not applied or the target moved;
            // they are not evidence about sensitivity.
            if(observed<=.03)return;
            if(observed>8)observed=8;
            if(observed<.06)observed=.06;
            aimSens=aimSens*.80+observed*.20;
        }
        static bool SameMatrix(float[] a,float[] b){
            if(a==null||b==null)return false;
            for(int i=0;i<16;i++)if(Math.Abs(a[i]-b[i])>1e-5f)return false;
            return true;
        }
        // Ragebot teleport-above-head. When RageAim and RageTeleport are both on and a target
        // is selected, write the local root Position (CFrame.Position, 12 bytes at primitive +
        // 0xd4) to the target's head position plus (0, RageHeight, 0) studs. The local player
        // teleports onto the target and the existing RageAutoFire + camera-aim path takes the
        // shot. Writes are capped at 60 Hz: the physics step won't react usefully to anything
        // faster, and more writes per second means more chances to land on a freed root pointer
        // during a respawn / scene change. Teleport skips entirely while the local player is
        // mid-respawn (invalid localRoot) or when the target has died since selection.
        double lastAimClick,lastTriggerClick;
        static readonly Random humanRand=new Random();
        // Trigger bot — walks the active roster once per CPS slot and auto-clicks when the
        // player's own crosshair is already over an eligible target. No mouse writes, no camera
        // writes, no CFrame writes; only Native.Click() when the geometry already lines up. The
        // filters (team / visibility) follow the same policies the aimbot uses so a target the
        // regular ESP would mark as friendly or occluded never gets fired at.
        bool TriggerStep(Settings s,double now){
            Frame f=Current;
            if(f==null||!f.Ready||!f.Foreground||f.Matrix==null||f.Width<2||f.Height<2)return false;
            if(Native.GetForegroundWindow()!=f.Window)return false;
            double anchorX=f.Width/2.0,anchorY=f.Height/2.0;
            // Trigger radius inherits the effective aim FOV instead of being its own knob.
            // s.Radius is the aimbot FOV; silent-aim widens that window internally. Trigger
            // reuses whichever is live so one FOV slider drives both the aim ring and the
            // trigger-click window — simpler mental model for the user.
            double radius=Math.Max(1,s.Radius);
            if(s.SilentAim)radius=Math.Max(radius,Math.Min(420.0,Math.Max(120.0,f.Width*0.16)));
            Entity hit=null;double nearest=radius;
            if(f.Entities!=null)for(int i=0;i<f.EntityCount&&i<f.Entities.Length;i++){
                Entity e=f.Entities[i];if(e==null||e.Dead||e.Health<=0||e.Health<s.MinHealth)continue;
                if(s.TriggerTeam&&e.Team)continue;
                V3 point=AimPoint(e,false,s);
                P2 p;if(!Project(point,f.Matrix,f.Width,f.Height,out p))continue;
                if(p.X<0||p.Y<0||p.X>f.Width||p.Y>f.Height)continue;
                double dx=p.X-anchorX,dy=p.Y-anchorY,dist=Math.Sqrt(dx*dx+dy*dy);
                if(dist>=nearest)continue;
                if(s.TriggerVisibility&&!TargetVisible(f,e))continue;
                hit=e;nearest=dist;
            }
            if(hit==null&&s.AimNpcs&&f.Npcs!=null)for(int i=0;i<f.NpcCount&&i<f.Npcs.Length;i++){
                Entity e=f.Npcs[i];if(e==null||e.Dead||e.Health<=0||e.Health<s.MinHealth)continue;
                V3 point=AimPoint(e,false,s);
                P2 p;if(!Project(point,f.Matrix,f.Width,f.Height,out p))continue;
                if(p.X<0||p.Y<0||p.X>f.Width||p.Y>f.Height)continue;
                double dx=p.X-anchorX,dy=p.Y-anchorY,dist=Math.Sqrt(dx*dx+dy*dy);
                if(dist>=nearest)continue;
                if(s.TriggerVisibility&&!TargetVisible(f,e))continue;
                hit=e;nearest=dist;
            }
            if(hit==null)return false;
            lastTriggerClick=now;
            if(s.TriggerDelay>0)Thread.Sleep(Math.Max(0,Math.Min(500,s.TriggerDelay)));
            Native.Click();
            return true;
        }
        double lastTeleport;bool teleportHolding;
        public bool TeleportHolding{get{return teleportHolding;}}
        void TeleportStep(Settings s,double now){
            teleportHolding=false;
            if(memory==null||localRoot<0x10000||rageTarget==0)return;
            if(now-lastTeleport<.016)return;
            Entity target=FindEntity(Current,rageTarget);
            if(target==null||target.Dead||!target.Head.Valid)return;
            if(target.Health<=0||target.Health<s.MinHealth)return;
            // Wait-safe gate. The teleport HOLDS while the target has a ForceField (standard
            // Roblox spawn shield) or any other Protected flag the sampler read. Teleporting
            // onto a shielded player burns the CPS budget on zero-damage shots, hammers the
            // ragdoll loop between invulnerable frames and lights up patterns anti-cheat can
            // see. The sampler refreshes the ForceField flag at 250 ms cadence so the hold
            // releases within a quarter of a second of the shield coming off and the target
            // becoming actually damageable. Toggle off (RageTeleportWaitSafe=false) if the
            // user specifically wants to teleport onto shielded targets.
            if(s.RageTeleportWaitSafe&&target.Protected){teleportHolding=true;return;}
            try{
                long primitive=memory.Ptr(localRoot+Off.Primitive);
                if(primitive==0)return;
                V3 destination=new V3(target.Head.X,target.Head.Y+Math.Max(1,s.RageHeight),target.Head.Z);
                if(!destination.Valid)return;
                byte[] position=new byte[12];
                Array.Copy(BitConverter.GetBytes(destination.X),0,position,0,4);
                Array.Copy(BitConverter.GetBytes(destination.Y),0,position,4,4);
                Array.Copy(BitConverter.GetBytes(destination.Z),0,position,8,4);
                memory.SetBytes(primitive+Off.PrimitivePosition,position);
                // Zero the linear velocity so physics doesn't fling the character off the perch
                // between frames. Velocity on BasePart is +0xe0 (12 bytes) in the same CFrame
                // extended block the sample side reads from.
                memory.SetBytes(primitive+0xe0,new byte[12]);
                lastTeleport=now;
            }catch(IOException){}
        }
        // One character rotation per assist tick. The camera is never touched by the spin.
        void SpinStep(Settings s,double now){
            if(memory==null||localRoot<0x10000)return;
            // One character rotation per rendered frame. Writing at the assist rate fought the
            // physics step and read as judder; 60 Hz is visually the same spin with far fewer writes.
            if(now-lastSpin<.016)return;
            double dt=now-lastSpin;lastSpin=now;
            if(dt>.08)return;
            try{
                long primitive=memory.Ptr(localRoot+Off.Primitive);
                if(primitive==0)return;
                byte[] rotation=memory.Read(primitive+0xb0,36);
                RotateY(rotation,s.SpinSpeed*dt);
                if(!ValidRotation(rotation))return;
                memory.SetBytes(primitive+0xb0,rotation);
            }catch(IOException){}
        }
        void AssistLoop(){
            while(Running){
                bool idle=true;
                try{
                    Settings s=Config;double now=watch.Elapsed.TotalSeconds;
                    // Exploit holds run before the focus gate: clicking the panel takes focus, and
                    // a humanoid write must not stop for the second the click is in flight.
                    try{HoldExploits(s);}catch{}
                    if(s.SpeedEnabled||s.JumpPowerOn||s.HipHeightOn||s.PlatformStand||s.GravityOn||s.CameraOverride)idle=false;
                    if(Paused||!Current.Foreground){RestoreAssist();RestoreSilent();SilentRelease();lastVoid=now;aimLock=false;Thread.Sleep(20);continue;}
                    if(pendingChat!=null){
                        string queued=pendingChat;pendingChat=null;
                        if(now-pendingChatAt<=15)try{lock(chatLock)Native.Chat(queued,true);}catch{}
                    }
                    if(s.Spinbot){SpinStep(s,now);idle=false;}else lastSpin=now;
                    // Rage bundle: when RageAim is on, teleport, auto-aim and auto-fire all run
                    // together — one master switch, not four sub-toggles the user has to turn on
                    // individually. The sub-toggles still exist for anyone who wants to disable a
                    // piece, but turning on Rage alone gives the full combo: snap onto target,
                    // aim at their head, click.
                    if(s.RageAim&&rageTarget!=0){TeleportStep(s,now);idle=false;}else lastTeleport=now;
                    if(s.SilentAim){RestoreSilentDue(now);SilentHoldTick(s,now);if(silentPending)idle=false;SilentMouseTick(s,now);idle=false;}else SilentRelease();
                    bool aiming=(s.Aim&&Native.Down(s.Bind))||s.RageAim;
                    if(aiming){AimTick(s,now);idle=false;}else{aimPose=false;aimInFlight=false;aimHasMatrix=false;remainderX=remainderY=0;aimMoveAt=now;calAt=-1;aimSnapHeld=false;}
                    bool fire=Native.Down(1);
                    // AntiRecoil engages on any held fire except when Rage is driving the camera
                    // itself (Rage's CameraAim and HoldCamera would write the same CFrame on the
                    // same tick and race). The old condition also excluded the aim-key-held case,
                    // which meant AntiRecoil did nothing in the most common flow — RMB to aim +
                    // LMB to fire — because the aim key was held so the gate fell through. Now
                    // AntiRecoil runs alongside AimTick: AimTick pulls yaw toward the target via
                    // mouse input, HoldCamera locks pitch back to the first-fire anchor so the
                    // recoil kick never leaves it; the two writes don't collide because one is
                    // SendInput (relative mouse) and the other is CFrame SetBytes (absolute pose).
                    if(fire&&s.AntiRecoil&&!s.RageAim){HoldCamera();idle=false;}else RestoreAssist();
                    if(s.RageAim&&rageTarget!=0&&!fire&&aimLock&&now-lastClick>=1.0/Math.Max(1,s.RageCps)){
                        if(Native.GetForegroundWindow()==Current.Window){
                            lastClick=now;
                            // The camera aims the target at screen centre. Put the cursor on that same
                            // pixel so a client that raycasts through the cursor still fires at it.
                            Frame nowFrame=Current;
                            if(nowFrame.Ready)Native.SetCursorPos(nowFrame.X+nowFrame.Width/2,nowFrame.Y+nowFrame.Height/2);
                            // Burst multiplier. RageShootMultiplier=1 → single click at RageCps rate
                            // (previous behaviour). RageShootMultiplier=N → N clicks back-to-back,
                            // 1 ms apart, inside one RageCps slot. Effective fire rate is
                            // RageCps * N; a slider from 1 to 10 gives up to 300 clicks/second
                            // at RageCps=30. Clients that rate-limit at the input handler simply
                            // drop the extras — the setting is "try harder", not "guaranteed harder".
                            // The 1 ms spacing uses Thread.Sleep(1) which rounds to the system
                            // timer resolution (timeBeginPeriod(1) is already called at startup).
                            int burst=Math.Max(1,Math.Min(10,s.RageShootMultiplier));
                            Native.Click();
                            int jitterCap=Math.Max(0,Math.Min(50,s.ClickJitter));
                            for(int shot=1;shot<burst;shot++){int sleep=1+(jitterCap>0?humanRand.Next(0,jitterCap/5+1):0);Thread.Sleep(sleep);Native.Click();}
                        }
                    }
                    // Aimbot shoot multiplier. Previous gate required s.Aim + aim-key held + LMB,
                    // which meant it did nothing unless all three were true — the common case
                    // "I want my LMB hold to fire faster" fell through the ANDs. New gate: LMB
                    // physically down + multiplier > 1 + Rage isn't already driving auto-fire.
                    // Pacing stays on the RageCps slot so the burst runs at a known rate; each
                    // burst adds (N-1) extra Native.Click() calls 1 ms apart, so a hold reads as
                    // rapid-fire at effectively RageCps * N clicks/second.
                    int aimBurst=Math.Max(1,Math.Min(10,s.AimShootMultiplier));
                    if(aimBurst>1&&fire&&!s.RageAim&&now-lastAimClick>=1.0/Math.Max(1,s.RageCps)){
                        if(Native.GetForegroundWindow()==Current.Window){
                            lastAimClick=now;
                            int jitterCap2=Math.Max(0,Math.Min(50,s.ClickJitter));
                            for(int shot=1;shot<aimBurst;shot++){int sleep=1+(jitterCap2>0?humanRand.Next(0,jitterCap2/5+1):0);Thread.Sleep(sleep);Native.Click();}
                            idle=false;
                        }
                    }
                    // Trigger bot. Walks the roster once per CPS slot looking for an eligible
                    // target whose aim point projects within TriggerRadius pixels of the screen
                    // centre (the crosshair). Independent of the aim key — no mouse movement,
                    // just an auto-click when the player has lined up a shot on their own.
                    // Trigger bot requires the aim key to be held. The old gate fired any time
                    // the crosshair happened to graze an enemy, which meant simple hover over an
                    // enemy with no intent to shoot still produced a click — reads as "clicks my
                    // mouse by itself." Requiring the aim key makes trigger an INTENTIONAL
                    // shortcut: user holds their aim key with the crosshair over a target, the
                    // click lands without them pressing fire. No key held, no click.
                    if(s.TriggerBot&&!s.RageAim&&s.Aim&&Native.Down(s.Bind)&&now-lastTriggerClick>=1.0/Math.Max(1,s.RageCps)){
                        if(TriggerStep(s,now)){idle=false;}
                    }
                }catch{RestoreAssist();}
                // Yield the core even while aiming. The camera write is capped at 144 Hz and the
                // sample loop runs on its own timer, so a free-running 700 Hz assist loop only
                // starved the game and the overlay.
                Thread.Sleep(idle?16:4);
            }
            RestoreAssist();
        }
        void VoidLoop(){
            while(Running){
                try{
                    Settings s=Config;
                    if(s.ChatSpam&&!Paused&&Current.Foreground&&Current.Ready){
                        double now=watch.Elapsed.TotalSeconds;
                        if(now-lastVoid>=s.VoidInterval/1000.0){
                            lastVoid=now;
                            try{lock(chatLock)Native.Chat(s.VoidMessage,s.VoidOpen=="Enter");}catch{}
                        }
                    }else lastVoid=watch.Elapsed.TotalSeconds;
                    Thread.Sleep(40);
                }catch{Thread.Sleep(250);}
            }
        }
        public static int Correction(double error,Settings s,double dt,ref double remainder){return Correction(error,s,0,dt,ref remainder);}
        public static int Correction(double error,Settings s,double velocity,double dt,ref double remainder){
            if(Math.Abs(error)<=s.AimDeadzone){remainder=0;return 0;}
            dt=Math.Max(.0001,Math.Min(.025,dt));
            double tau=.025+s.Smooth*.0045;
            double factor=s.Mode=="Snap"?.8:1-Math.Exp(-dt/tau);
            double limit=Math.Min(s.AimStepLimit,Math.Max(1,Math.Abs(error)*.3));
            return Step(error,factor,s.AimGain/100.0,limit,velocity,dt,ref remainder);
        }
        static int Step(double error,double factor,double gain,double limit,double velocity,double dt,ref double remainder){
            dt=Math.Max(.0001,Math.Min(.025,dt));
            double requested=error*factor*gain+velocity*dt*gain+remainder;
            double limited=Math.Max(-limit,Math.Min(limit,requested));
            int output=(int)Math.Round(limited);
            remainder=limited-output;
            return output;
        }
        void HoldCamera(){
            if(memory==null||workspace==0)return;
            try{
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera==0||memory.Class(camera)!="Camera")return;
                byte[] current=memory.Read(camera+0xc0,36);
                if(!assistWrote||assistCamera!=camera||assistOriginal==null){assistCamera=camera;assistOriginal=current;assistWrote=true;return;}
                double delta=Heading(current)-Heading(assistOriginal);
                while(delta>Math.PI)delta-=Math.PI*2;
                while(delta< -Math.PI)delta+=Math.PI*2;
                byte[] target=(byte[])assistOriginal.Clone();
                RotateY(target,delta*180/Math.PI);
                lock(cameraLock)memory.SetBytes(camera+0xc0,target);
                Thread.Sleep(3);
            }catch{}
        }
        void RestoreAssist(){assistWrote=false;assistCamera=0;assistOriginal=null;}
        public static bool ValidRotation(byte[] rotation){
            if(rotation==null||rotation.Length<36)return false;
            float r0=BitConverter.ToSingle(rotation,0),r1=BitConverter.ToSingle(rotation,4),r2=BitConverter.ToSingle(rotation,8);
            float r3=BitConverter.ToSingle(rotation,12),r4=BitConverter.ToSingle(rotation,16),r5=BitConverter.ToSingle(rotation,20);
            float r6=BitConverter.ToSingle(rotation,24),r7=BitConverter.ToSingle(rotation,28),r8=BitConverter.ToSingle(rotation,32);
            if(float.IsNaN(r0)||float.IsNaN(r1)||float.IsNaN(r2)||float.IsNaN(r3)||float.IsNaN(r4)||float.IsNaN(r5)||float.IsNaN(r6)||float.IsNaN(r7)||float.IsNaN(r8))return false;
            double x=r0*r0+r3*r3+r6*r6,y=r1*r1+r4*r4+r7*r7,z=r2*r2+r5*r5+r8*r8;
            if(Math.Abs(x-1)>.05||Math.Abs(y-1)>.05||Math.Abs(z-1)>.05)return false;
            double xy=r0*r1+r3*r4+r6*r7,xz=r0*r2+r3*r5+r6*r8,yz=r1*r2+r4*r5+r7*r8;
            return Math.Abs(xy)<.05&&Math.Abs(xz)<.05&&Math.Abs(yz)<.05;
        }
        public static byte[] RotationBytes(V3 forward){
            if(!forward.Valid)return null;
            V3 f=forward.Normalized();
            if(f.Length<0.5f)return null;
            V3 right=V3.Cross(f,new V3(0,1,0));
            if(right.Length<0.001f)right=new V3(1,0,0);
            right=right.Normalized();
            V3 up=V3.Cross(right,f).Normalized();
            float[] m=new float[9];
            m[0]=right.X;m[1]=up.X;m[2]=-f.X;
            m[3]=right.Y;m[4]=up.Y;m[5]=-f.Y;
            m[6]=right.Z;m[7]=up.Z;m[8]=-f.Z;
            byte[] bytes=new byte[36];Buffer.BlockCopy(m,0,bytes,0,36);return bytes;
        }
        public static void RotateY(byte[] rotation,double degrees){
            double angle=degrees*Math.PI/180,c=Math.Cos(angle),s=Math.Sin(angle);
            float[] m=new float[9];Buffer.BlockCopy(rotation,0,m,0,36);
            float a0=m[0],a1=m[1],a2=m[2],b0=m[6],b1=m[7],b2=m[8];
            m[0]=(float)(c*a0+s*b0);m[1]=(float)(c*a1+s*b1);m[2]=(float)(c*a2+s*b2);
            m[6]=(float)(-s*a0+c*b0);m[7]=(float)(-s*a1+c*b1);m[8]=(float)(-s*a2+c*b2);
            Buffer.BlockCopy(m,0,rotation,0,36);
        }
        public static double Heading(byte[] rotation){
            float fx=-BitConverter.ToSingle(rotation,8),fz=-BitConverter.ToSingle(rotation,32);
            return Math.Atan2(fx,fz);
        }
    }
}
