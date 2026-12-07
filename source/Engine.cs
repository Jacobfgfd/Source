// C# 5 / .NET Framework 4.8 / Windows x64
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Serialization;

namespace Sixteen {
    public class Settings {
        public bool Aim=false, Esp=true, TeamCheck=true, Sticky=true, Fov=true, Boxes=true, Names=true, Health=true, Distance=true, Lines=false, Heads=true, Skeleton=false, Fill=false;
        public int Bind=2, Rate=144, Radius=180, MaxDistance=1000, Smooth=45, Thickness=2;
        public string Mode="Smooth",AimMethod="Mouse", BoxStyle="Corners", LineOrigin="Bottom", Accent="#FF6258";
        public bool Outlines=false, HealthText=false, TeamColors=false, TargetHighlight=true, Offscreen=false, Crosshair=false, DistanceFade=false, EspTeamCheck=false, CameraOverride=false;
        public int TextSize=11, FillOpacity=10, CornerLength=25, MaxPlayers=100, MinHealth=1, CameraFov=90;
        public string HealthPosition="Left", SnapStyle="Solid", NamePosition="Above", AimPart="Head", Priority="Crosshair";
        public int BoxPadding=2,BoxOpacity=100,BoxRoundness=6,NameMaxChars=24,NameOpacity=100,LabelBackgroundOpacity=60,LabelGap=5,HealthBarWidth=3,HealthBarGap=6,HealthBarOpacity=100,DistancePrecision=0,HeadMarkerScale=100,HeadMarkerWidth=1,SkeletonWidth=1,SkeletonOpacity=100,SnapWidth=1,SnapOpacity=75,SnapInset=0,ArrowSize=8,ArrowInset=26,ArrowOpacity=100,FovOpacity=65,FovWidth=1,CrossSize=7,CrossGap=3,CrossWidth=1,CrossOpacity=100,MinDistance=0;
        public bool BoxDashed=false,LabelBackground=false,HealthTextPercent=false,ArrowDistance=false,FovDashed=false,CrossDot=false,TextBold=true;        public string HealthColorMode="Gradient",HeadMarkerStyle="Circle",SnapEndpoint="Root",TextFont="Segoe UI",TargetColor="#F2D49A",TeammateColor="#83D4BE";
        public int AimDeadzone=1,AimStepLimit=600,AimGain=100,AimLead=0,AimShootMultiplier=1;public bool AimNpcs=true,MultiPointAim=false;
        // Trigger bot: auto-click when the crosshair is within TriggerRadius pixels of an eligible
        // target. Runs independently of the aim key — no mouse movement, just fires when the
        // player has lined up a shot themselves. TriggerDelay is a human-feel pause before the
        // click lands so every shot isn't 0 ms reaction time. Honest filters default on.
        // Trigger bot. Defaults ON for team and visibility checks — a trigger that shoots
        // teammates or through walls is not useful. Trigger radius was dropped as a separate
        // knob: it now reads the effective aim FOV (s.Radius for the aimbot, enlarged for
        // silent-aim). The TriggerRadius field survives for XML compat but is no longer in UI.
        public bool TriggerBot=false,TriggerTeam=true,TriggerVisibility=true;public int TriggerRadius=8,TriggerDelay=0;
        // Backtrack: aim at where the target WAS N ms ago. On lag-comp hit reg the server
        // rewinds to the shooter's own time, so an older target position frequently registers
        // better than the current one. 0 ms = off.
        public bool Backtrack=false;public int BacktrackMs=0;
        // Humanized aim: add sub-pixel jitter to each aim correction so the input stream reads
        // less like a straight-line computer sweep. Affects the regular aimbot only.
        public bool HumanizedAim=false;public int HumanizedJitter=2;
        // Backing storage for fields the test harness, silent path, rage path and preview call
        // through to. Defaults match the App.cs test expectations; bounds enforced in Normalize.
        public int FireRateCap=120,RageDistance=1000,SilentLead=0,SilentLeadLimit=20,SilentDistance=50,EspShapeMs=0,EspShapeReset=30,AimHorizontal=100,AimVertical=100,ClickJitter=0;
        public string RagePriority="Crosshair",RagePart="Head",AimCurve="Linear";
        // WantsNpcScan — the sampler + roster + test harness read this to decide whether any
        // active feature consumes NPC data this frame. Tung NPC ESP, NPC ESP, NPC-as-target aim,
        // and SoundESP (which detects NPC motion) all want the walk; TungAvatar alone does not.
        public bool WantsNpcScan{get{return NpcEsp||TungNpcs||SoundEsp||(AimNpcs&&(Aim||RageAim||SilentAim));}}
        // WantsTungOverlay — any feature that draws or hides a Tung log on the screen, local
        // avatar included. The overlay compositor and preview check this to skip the rig layer.
        public bool WantsTungOverlay{get{return TungAvatar||TungEveryone||TungArms||TungWeapon||TungPose||TungFace||TungEnemies||TungNpcs;}}
        // Spectator detector: any player whose look vector points toward the local player within
        // SpectatorCone degrees AND within SpectatorMaxDistance studs gets a "SPECTATING" tag
        // above the box. Uses the already-sampled e.Look so no new RPM reads.
        public bool SpectatorDetect=false;public int SpectatorCone=15,SpectatorMaxDistance=600;
        // Perf readout: adds RenderMs + sampler Hz + read ms to the watermark line so the user
        // can see live overlay cost without opening the FPS counter overlay.
        public bool PerfReadout=false;
        public bool SpeedEnabled=false,FlyEnabled=false,NoclipEnabled=false,NoclipBullets=true;public int MoveSpeed=24,FlySpeed=35;
        // Silent aim redirects the shot without moving the view. Mouse writes the MouseService
        // InputObject (invisible, works where the game fires through Mouse.Hit); Camera writes the
        // camera CFrame on the click frame (works where the game fires through the camera).
        public bool SilentAim=false,AimVisibility=false,SilentVisibility=false,SilentTeamCheck=true,RageVisibility=false,RageStick=true;public int SilentHold=40;public string SilentPart="Head",SilentMode="Mouse";
        // Rage. RageAutoFire clicks once the above-head point is locked. RageTeleport writes
        // the local root position to target.Head + (0, RageHeight, 0) on every assist tick,
        // so the local player stays glued above the target for a point-blank shot. The
        // AssistLoop re-runs this every tick so the stick holds while the target moves.
        public bool RageAim=false,RageAutoFire=false,RageTeam=true,RageFly=false,RageTeleport=false,RageTeleportWaitSafe=true;public int RageFov=150,RageCps=18,RageOffset=1,RageHeight=3,RageShootMultiplier=1;
        public bool AntiRecoil=false,Spinbot=false;public int SpinSpeed=720;
        // Void spam is the teleport kind: the local rig is dropped into the void and pulled back
        // on a cycle, with health re-asserted so the drop cannot kill. Chat spam is its own switch.
        public bool VoidSpam=false,ChatSpam=false;
        public int VoidInterval=900,VoidDepth=250,VoidHold=220;public string VoidMessage="void",VoidOpen="Enter";
        // Visuals.
        public bool Wireframe=false,Chams=false;public int ChamsOpacity=55;public string ChamsColor="#FF2E4C";
        // NPC ESP.
        public bool NpcEsp=true,NpcBoxes=true,NpcWireframe=false,NpcChams=false,NpcNames=true,NpcHealth=false;
        public int NpcDistance=800,NpcMax=80;public string NpcColor="#B07CFF";
        // Geometry is projected with a fresh view matrix at draw time; velocity covers the sample age.
        public bool EspPrediction=true;
        // Visual filters and extra overlays.
        public bool ShowTeammates=false,ShowHidden=false,VisualizeTarget=false,ShowFocused=false,VisualChecks=false;
        public bool Sonar=false,SoundEsp=false,TeamFlag=false,LookTracer=false,HeadDot=false;
        public bool Trails=false,DeadChams=false,Weapon=false,Flags=false,Hitmarker=false,HitmarkerSound=false;
        public int SonarSize=150,SonarDistance=300,TrailLength=14,HitmarkerSize=16,SonarOpacity=85;
        // Lighting override. Each switch owns its field and restores the captured value on exit.
        public bool LightingOverride=false;
        public bool AmbientOn=false,OutdoorOn=false,ShiftOn=false,BrightnessOn=false,ExposureOn=false,ClockOn=false,FogOn=false,ShadowOn=false,DiffuseOn=false,SpecularOn=false;
        public string AmbientColor="#4A4A4A",OutdoorColor="#8C8C8C",ShiftTopColor="#000000",ShiftBottomColor="#000000",FogColorU="#C8C8C8";
        public int BrightnessV=200,ExposureV=0,ClockV=14,ShadowSoftnessV=20,FogStartV=0,FogEndV=10000,DiffuseScaleV=100,SpecularScaleV=100;
        // Camera.
        public string CameraType="Custom";public int CameraZoom=100;
        // Exploits.
        public bool OrbitTarget=false,Spider=false,JumpPowerOn=false,HipHeightOn=false,Bunnyhop=false,InfiniteJump=false,AntiAfk=false,NoKnockback=false;
        public bool GravityOn=false,RageTp=false,PlatformStand=false,AntiAim=false,NoJumpCooldown=false,Jetpack=false,Underground=false;
        public bool SlowFall=false,InstantFall=false,QuickStop=false,LongNeck=false,HitboxExpander=false,VisualizeHitboxes=false,Freecam=false,FreecamTeleport=false,FreezePlayers=false;
        public int JumpPowerV=50,HipHeightV=2,GravityV=196,JetpackForce=60,FallSpeed=120,NeckLength=2,HitboxScale=150,OrbitDistance=12,SpiderSpeed=30,AntiAimAngle=45;
        // Settings / performance.
        public string CpuPriority="Default",RaycastOrigin="Camera";
        public bool ShowWatermark=true,KeybindList=false,AntiCapture=false,FpsCounter=false;
        public int CacheRate=33;
        // Box styling.
        public bool BoneBox=true,Box3D=false,BoxGradient=false,Rainbow=false,BoxPulse=false,BoxGlow=false;
        public bool VisibilityColors=false,FillGradient=false,Scanlines=false,CornerTicks=false,DynamicCorners=false;
        public bool HitFlash=true,BoxShadow=false,GroundRing=false,DirectionArrow=false,LockHighlight=true,LimbCapsules=false;
        public string BoxGradientColor="#8B5CF6",VisibleColor="#7DFFA8",OccludedColor="#FF5A6E",FriendColor="#FFD166",FriendList="";
        public int GlowStrength=6,RainbowSpeed=90;
        // Skeleton extras.
        public bool SkeletonGradient=false,JointNodes=false,HeadSphere=false,SpineCurve=false,VisibleBones=false,Posture=false;
        public bool BackTurned=false,AimAlert=false,SkeletonGlow=false,DashedSkeleton=false,WeaponAnchor=false;
        public string SkeletonColor2="#22D3EE";
        public int BoneThicknessScale=100,LookLength=8,SkeletonLod=150;
        // Bars and telemetry.
        public bool HealthDecay=true,HealthGradient=true,LowHpPulse=true,HealthInline=false,HideFullHealth=false;
        public bool HealthHorizontal=false,DamagePopups=false,HealthRound=false;
        public int HealthSegments=1,HealthBackdrop=60,HealthBarLength=100;
        // Labels.
        public bool Uppercase=false,PillTags=false,DistanceScale=false,DebugTag=false,BotTag=true,ImmuneTag=true,SpeedTag=false,ElevationTag=false;
        public string TextOutline="Shadow",TextAlign="Center";
        // Radar and markers.
        public bool RadarCone=true,RadarSquare=false,RadarElevation=true,ArrowScale=true,TaperedLines=true,CrossOutline=true;
        // Tung Tung. The character side rewrites joint rest transforms and part properties; the
        // ESP side is a drawing mode, so the two are independent switches.
        public bool TungPose=false,TungArms=false,TungWeapon=false,TungEnemies=false,TungNpcs=false,TungOnly=false,TungAvatar=false,TungEveryone=false,TungFace=false;
        public bool AliasedEdges=true,AliasedText=true;
        public int TungScale=100,TungOpacity=100;
        // Interface.
        public int DpiScale=100,PreviewZoom=100,PanicKey=0;public bool MenuAnimation=true;public string PreviewBg="Dark grid";
        // --- Silent aim v2 -------------------------------------------------------
        // Independent selection window and priority: silent aim no longer borrows the aimbot's
        // radius, so a quiet redirect can reach a target the aim ring would never touch.
        public int SilentFov=260;public string SilentPriority="Crosshair";
        // Auto ignores cursor proximity and picks by priority anywhere on screen, which is what
        // a triggerbot-shaped silent wants. Skip protected drops ForceField targets.
        public bool SilentAuto=false,SilentSkipProtected=true;
        // Extra lead in milliseconds for games that validate hits against a delayed server state.
        public int SilentPing=0;
        // --- Aimbot v2 ----------------------------------------------------------
        public bool AimSkipProtected=true,AimPrediction=true;
        public int AimAcquireMs=0,AimStickyRadius=150;
        // --- Exploit v2 ---------------------------------------------------------
        // Velocity mode writes the assembly instead of WalkSpeed, which the client owns and
        // rewrites. Property mode is kept for games that never clamp the humanoid.
        public string SpeedMode="Velocity",JumpMode="Velocity";
        public bool HitboxAll=false,TeleportToCursor=false,FreezeLocal=false,AntiVoid=false,AntiFling=false,Fullbright=false;
        public bool KernelMode=false,KernelAutoLoad=false,NtTransport=true;
        public int TeleportKey=86,TeleportDistance=14;
        // --- Interface theme ----------------------------------------------------
        public string UiTheme="Hex",UiDensity="Comfortable";public bool UiGlowHex=true;
        public Settings Copy() { return (Settings)MemberwiseClone(); }
        public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"616WARE"); } }
        public static string ConfigFolder { get { string path=Path.Combine(Folder,"configs");Directory.CreateDirectory(path);return path; } }
        public void SaveTo(string path) { using(var f=File.Create(path)) new XmlSerializer(typeof(Settings)).Serialize(f,this); }
        public static Settings LoadFrom(string path) { using(var f=File.OpenRead(path)){var s=(Settings)new XmlSerializer(typeof(Settings)).Deserialize(f);s.Normalize();return s;} }
        public void Normalize() {
            if(AimMethod!="Camera")AimMethod="Mouse";
            Rate=Math.Max(60,Math.Min(240,Rate)); Radius=Math.Max(25,Math.Min(800,Radius)); Smooth=Math.Max(1,Math.Min(100,Smooth));
            MaxDistance=Math.Max(100,Math.Min(5000,MaxDistance)); Thickness=Math.Max(1,Math.Min(4,Thickness));
            if(Bind<1 || Bind>254 || Bind==45 || Bind==119) Bind=2;
            if(Mode!="Snap") Mode="Smooth"; if(BoxStyle!="Full"&&BoxStyle!="Rounded"&&BoxStyle!="Chamfer") BoxStyle="Corners";
            TextSize=Math.Max(9,Math.Min(18,TextSize)); FillOpacity=Math.Max(0,Math.Min(50,FillOpacity));CornerLength=Math.Max(10,Math.Min(50,CornerLength));MaxPlayers=Math.Max(1,Math.Min(100,MaxPlayers));MinHealth=Math.Max(1,Math.Min(1000,MinHealth));CameraFov=Math.Max(40,Math.Min(120,CameraFov));
            if(HealthPosition!="Right"&&HealthPosition!="Bottom")HealthPosition="Left";if(SnapStyle!="Dashed")SnapStyle="Solid";if(NamePosition!="Below")NamePosition="Above";if(AimPart!="Torso"&&AimPart!="Root"&&AimPart!="Nearest")AimPart="Head";if(Priority!="Distance"&&Priority!="Health")Priority="Crosshair";
            if(LineOrigin!="Center" && LineOrigin!="Top") LineOrigin="Bottom";
            if(!System.Text.RegularExpressions.Regex.IsMatch(Accent??"", "^#[0-9a-fA-F]{6}$")) Accent="#FF6258";
            foreach(string field in new[]{"BoxOpacity","NameOpacity","LabelBackgroundOpacity","HealthBarOpacity","SkeletonOpacity","SnapOpacity","ArrowOpacity","FovOpacity","CrossOpacity","ChamsOpacity"}){var info=typeof(Settings).GetField(field);info.SetValue(this,Math.Max(0,Math.Min(100,(int)info.GetValue(this))));}
            BoxPadding=Math.Max(0,Math.Min(20,BoxPadding));BoxRoundness=Math.Max(0,Math.Min(25,BoxRoundness));NameMaxChars=Math.Max(4,Math.Min(40,NameMaxChars));LabelGap=Math.Max(0,Math.Min(20,LabelGap));HealthBarWidth=Math.Max(1,Math.Min(10,HealthBarWidth));HealthBarGap=Math.Max(1,Math.Min(20,HealthBarGap));DistancePrecision=Math.Max(0,Math.Min(2,DistancePrecision));HeadMarkerScale=Math.Max(25,Math.Min(200,HeadMarkerScale));HeadMarkerWidth=Math.Max(1,Math.Min(5,HeadMarkerWidth));SkeletonWidth=Math.Max(1,Math.Min(5,SkeletonWidth));SnapWidth=Math.Max(1,Math.Min(5,SnapWidth));SnapInset=Math.Max(0,Math.Min(100,SnapInset));ArrowSize=Math.Max(4,Math.Min(25,ArrowSize));ArrowInset=Math.Max(15,Math.Min(150,ArrowInset));FovWidth=Math.Max(1,Math.Min(5,FovWidth));CrossSize=Math.Max(3,Math.Min(30,CrossSize));CrossGap=Math.Max(0,Math.Min(20,CrossGap));CrossWidth=Math.Max(1,Math.Min(5,CrossWidth));MinDistance=Math.Max(0,Math.Min(MaxDistance,MinDistance));
            if(HealthColorMode!="Accent")HealthColorMode="Gradient";if(HeadMarkerStyle!="Dot"&&HeadMarkerStyle!="Cross")HeadMarkerStyle="Circle";if(SnapEndpoint!="Head"&&SnapEndpoint!="Feet")SnapEndpoint="Root";if(TextFont==null||TextFont.Trim().Length==0)TextFont="Segoe UI";
            foreach(string field in new[]{"TargetColor","TeammateColor","ChamsColor","NpcColor","AmbientColor","OutdoorColor","ShiftTopColor","ShiftBottomColor","FogColorU"}){var info=typeof(Settings).GetField(field);if(!System.Text.RegularExpressions.Regex.IsMatch((string)info.GetValue(this)??"","^#[0-9a-fA-F]{6}$"))info.SetValue(this,field=="NpcColor"?"#B07CFF":field=="ChamsColor"?"#FF2E4C":field=="AmbientColor"?"#4A4A4A":field=="OutdoorColor"?"#8C8C8C":field=="FogColorU"?"#C8C8C8":"#000000");}
            AimDeadzone=Math.Max(1,Math.Min(10,AimDeadzone));AimStepLimit=Math.Max(2,Math.Min(1200,AimStepLimit));AimGain=Math.Max(10,Math.Min(200,AimGain));AimLead=Math.Max(0,Math.Min(200,AimLead));
            AimShootMultiplier=Math.Max(1,Math.Min(10,AimShootMultiplier));TriggerRadius=Math.Max(1,Math.Min(100,TriggerRadius));TriggerDelay=Math.Max(0,Math.Min(500,TriggerDelay));
            SpectatorCone=Math.Max(2,Math.Min(90,SpectatorCone));SpectatorMaxDistance=Math.Max(10,Math.Min(5000,SpectatorMaxDistance));
            BacktrackMs=Math.Max(0,Math.Min(400,BacktrackMs));HumanizedJitter=Math.Max(0,Math.Min(10,HumanizedJitter));
            // 24 ms floor covers two full display frames at 60 Hz (~33 ms per frame), so the
            // firing frame always consumes the redirect even on games that process the click
            // one or two frames after the message arrives. 60 ms ceiling keeps camera return
            // snappy when silent is switched between targets.
            SilentHold=Math.Max(16,Math.Min(80,SilentHold));if(SilentPart!="Torso"&&SilentPart!="Root"&&SilentPart!="Nearest")SilentPart="Head";if(SilentMode!="Camera"&&SilentMode!="Viewport"&&SilentMode!="Auto")SilentMode="Mouse";
            // Silent fine-control bounds.
            SilentLead=Math.Max(0,Math.Min(200,SilentLead));SilentLeadLimit=Math.Max(1,Math.Min(100,SilentLeadLimit));SilentDistance=Math.Max(50,Math.Min(5000,SilentDistance));
            // Rage / fire bounds and whitelist.
            FireRateCap=Math.Max(1,Math.Min(120,FireRateCap));RageDistance=Math.Max(50,Math.Min(5000,RageDistance));
            if(RagePriority!="Distance"&&RagePriority!="Health")RagePriority="Crosshair";
            if(RagePart!="Torso"&&RagePart!="Root")RagePart="Head";
            // ESP settle bounds (EspShapeMs=0 disables the feature; otherwise it's a damping ms).
            EspShapeMs=Math.Max(0,Math.Min(500,EspShapeMs));EspShapeReset=Math.Max(1,Math.Min(100,EspShapeReset));
            // Fine control bounds. AimHorizontal / AimVertical are percent-of-screen fractions.
            AimHorizontal=Math.Max(0,Math.Min(100,AimHorizontal));AimVertical=Math.Max(0,Math.Min(100,AimVertical));
            if(AimCurve!="Gentle"&&AimCurve!="Responsive")AimCurve="Linear";
            // Click jitter: percent randomisation on each auto-click's timing. 0 = perfect metronome,
            // 50 = each inter-click gap can be up to 50 % longer than nominal. Reduces the "robot
            // click pattern" fingerprint without meaningfully slowing the fire rate on average.
            ClickJitter=Math.Max(0,Math.Min(50,ClickJitter));
            RageFov=Math.Max(25,Math.Min(800,RageFov));RageCps=Math.Max(2,Math.Min(30,RageCps));RageOffset=Math.Max(0,Math.Min(8,RageOffset));RageHeight=Math.Max(1,Math.Min(20,RageHeight));
            // Burst multiplier: 1 = one click per RageCps interval (current behavior). 2-10 = that
            // many clicks per interval, 1 ms apart. Values past ~5 commonly rate-limit on the
            // client side; ship to the user and let them tune, but clamp hard at 10.
            RageShootMultiplier=Math.Max(1,Math.Min(10,RageShootMultiplier));
            SpinSpeed=Math.Max(90,Math.Min(1440,SpinSpeed));
            TungScale=Math.Max(40,Math.Min(220,TungScale));TungOpacity=Math.Max(10,Math.Min(100,TungOpacity));
            if(VoidOpen!="/")VoidOpen="Enter";
            if(VoidMessage==null)VoidMessage="";if(VoidMessage.Length>64)VoidMessage=VoidMessage.Substring(0,64);if(VoidMessage.Trim().Length==0)VoidMessage="void";
            NpcDistance=Math.Max(25,Math.Min(5000,NpcDistance));NpcMax=Math.Max(1,Math.Min(200,NpcMax));
            MoveSpeed=Math.Max(1,Math.Min(150,MoveSpeed));FlySpeed=Math.Max(1,Math.Min(150,FlySpeed));
            SonarSize=Math.Max(90,Math.Min(320,SonarSize));SonarDistance=Math.Max(25,Math.Min(5000,SonarDistance));TrailLength=Math.Max(3,Math.Min(64,TrailLength));
            HitmarkerSize=Math.Max(6,Math.Min(40,HitmarkerSize));SonarOpacity=Math.Max(10,Math.Min(100,SonarOpacity));CacheRate=Math.Max(10,Math.Min(500,CacheRate));
            BrightnessV=Math.Max(0,Math.Min(1000,BrightnessV));ExposureV=Math.Max(-300,Math.Min(300,ExposureV));ClockV=Math.Max(0,Math.Min(24,ClockV));
            ShadowSoftnessV=Math.Max(0,Math.Min(100,ShadowSoftnessV));FogStartV=Math.Max(0,Math.Min(100000,FogStartV));FogEndV=Math.Max(0,Math.Min(100000,FogEndV));
            if(FogEndV<FogStartV)FogEndV=FogStartV;DiffuseScaleV=Math.Max(0,Math.Min(1000,DiffuseScaleV));SpecularScaleV=Math.Max(0,Math.Min(1000,SpecularScaleV));
            CameraZoom=Math.Max(50,Math.Min(250,CameraZoom));
            if(CameraType!="Fixed"&&CameraType!="Scriptable")CameraType="Custom";
            JumpPowerV=Math.Max(1,Math.Min(500,JumpPowerV));HipHeightV=Math.Max(0,Math.Min(20,HipHeightV));GravityV=Math.Max(0,Math.Min(500,GravityV));
            JetpackForce=Math.Max(5,Math.Min(300,JetpackForce));FallSpeed=Math.Max(10,Math.Min(500,FallSpeed));NeckLength=Math.Max(0,Math.Min(10,NeckLength));
            HitboxScale=Math.Max(50,Math.Min(500,HitboxScale));OrbitDistance=Math.Max(3,Math.Min(60,OrbitDistance));SpiderSpeed=Math.Max(5,Math.Min(120,SpiderSpeed));AntiAimAngle=Math.Max(5,Math.Min(180,AntiAimAngle));
            if(CpuPriority!="BelowNormal"&&CpuPriority!="AboveNormal"&&CpuPriority!="High")CpuPriority="Default";
            if(RaycastOrigin!="Character")RaycastOrigin="Camera";
            // Styling additions.
            GlowStrength=Math.Max(2,Math.Min(20,GlowStrength));RainbowSpeed=Math.Max(20,Math.Min(360,RainbowSpeed));
            BoneThicknessScale=Math.Max(50,Math.Min(200,BoneThicknessScale));LookLength=Math.Max(2,Math.Min(40,LookLength));SkeletonLod=Math.Max(60,Math.Min(1200,SkeletonLod));
            HealthSegments=Math.Max(1,Math.Min(10,HealthSegments));HealthBackdrop=Math.Max(0,Math.Min(100,HealthBackdrop));HealthBarLength=Math.Max(20,Math.Min(100,HealthBarLength));
            if(TextOutline!="Outline"&&TextOutline!="None")TextOutline="Shadow";if(TextAlign!="Left"&&TextAlign!="Right")TextAlign="Center";
            DpiScale=Math.Max(75,Math.Min(150,DpiScale));PreviewZoom=Math.Max(50,Math.Min(200,PreviewZoom));
            if(PanicKey!=0&&(PanicKey<1||PanicKey>254||PanicKey==45||PanicKey==119))PanicKey=0;
            if(PreviewBg!="Bright sky"&&PreviewBg!="Foliage"&&PreviewBg!="Indoor")PreviewBg="Dark grid";
            foreach(string field in new[]{"BoxGradientColor","VisibleColor","OccludedColor","FriendColor","SkeletonColor2"}){var info=typeof(Settings).GetField(field);if(!System.Text.RegularExpressions.Regex.IsMatch((string)info.GetValue(this)??"","^#[0-9a-fA-F]{6}$"))info.SetValue(this,field=="BoxGradientColor"?"#8B5CF6":field=="VisibleColor"?"#7DFFA8":field=="OccludedColor"?"#FF5A6E":field=="FriendColor"?"#FFD166":"#22D3EE");}
            if(FriendList==null)FriendList="";if(FriendList.Length>512)FriendList=FriendList.Substring(0,512);
            // Silent v2. The window is independent of the aimbot ring and clamped to something a
            // screen can actually show; Auto ignores the cursor so it is meaningful at any size.
            SilentFov=Math.Max(25,Math.Min(900,SilentFov));SilentPing=Math.Max(0,Math.Min(400,SilentPing));
            if(SilentPriority!="Distance"&&SilentPriority!="Health")SilentPriority="Crosshair";
            if(SilentPart!="Torso"&&SilentPart!="Root"&&SilentPart!="Nearest")SilentPart="Head";
            if(SilentMode!="Camera"&&SilentMode!="Viewport"&&SilentMode!="Auto")SilentMode="Mouse";
            // Aim v2.
            AimAcquireMs=Math.Max(0,Math.Min(500,AimAcquireMs));AimStickyRadius=Math.Max(0,Math.Min(900,AimStickyRadius));
            // Exploit v2.
            if(SpeedMode!="Property")SpeedMode="Velocity";if(JumpMode!="Property")JumpMode="Velocity";
            TeleportKey=Math.Max(1,Math.Min(254,TeleportKey));if(TeleportKey==45||TeleportKey==119)TeleportKey=86;
            TeleportDistance=Math.Max(2,Math.Min(100,TeleportDistance));
            VoidDepth=Math.Max(20,Math.Min(1500,VoidDepth));VoidHold=Math.Max(40,Math.Min(1000,VoidHold));
            VoidInterval=Math.Max(200,Math.Min(10000,VoidInterval));
            if(UiTheme!="Obsidian"&&UiTheme!="Frost")UiTheme="Hex";if(UiDensity!="Compact")UiDensity="Comfortable";
        }
        public void Save(string name) { Directory.CreateDirectory(Folder); using(var f=File.Create(Path.Combine(Folder,name+".xml"))) new XmlSerializer(typeof(Settings)).Serialize(f,this); }
        public static Settings Load(string name) { using(var f=File.OpenRead(Path.Combine(Folder,name+".xml"))) { var s=(Settings)new XmlSerializer(typeof(Settings)).Deserialize(f); s.Normalize(); return s; } }
    }
    public struct V3 {
        public float X,Y,Z;
        public bool Valid { get { return !float.IsNaN(X)&&!float.IsNaN(Y)&&!float.IsNaN(Z)&&Math.Abs(X)<1000000&&Math.Abs(Y)<1000000&&Math.Abs(Z)<1000000; } }
        public V3(float x,float y,float z) { X=x;Y=y;Z=z; }
        public static double Distance(V3 a,V3 b) { double dx=a.X-b.X,dy=a.Y-b.Y,dz=a.Z-b.Z; return Math.Sqrt(dx*dx+dy*dy+dz*dz); }
        public static V3 Add(V3 a,V3 b) { return new V3(a.X+b.X,a.Y+b.Y,a.Z+b.Z); }
        public static V3 Sub(V3 a,V3 b) { return new V3(a.X-b.X,a.Y-b.Y,a.Z-b.Z); }
        public static V3 Scale(V3 a,float f) { return new V3(a.X*f,a.Y*f,a.Z*f); }
        public static V3 Lerp(V3 a,V3 b,float t) { return new V3(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t,a.Z+(b.Z-a.Z)*t); }
        public float Length { get { return (float)Math.Sqrt(X*X+Y*Y+Z*Z); } }
        public V3 Normalized() { float n=Length; return n<.0001f?new V3(0,0,0):new V3(X/n,Y/n,Z/n); }
        public static V3 Cross(V3 a,V3 b) { return new V3(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X); }
    }
    public struct P2 { public double X,Y; public P2(double x,double y){X=x;Y=y;} }
    public class Entity {
        public long RootPart;
        public Entity Reanchor(V3 root) {
            Entity copy=(Entity)MemberwiseClone();
            V3 delta=V3.Sub(root,Root);
            copy.Root=root;copy.Head=V3.Add(Head,delta);copy.HeadTop+=delta.Y;
            copy.Offset=V3.Add(Offset,delta);
            copy.Bounds=Translate(Bounds,delta);copy.Bones=Translate(Bones,delta);copy.BoxBounds=Translate(BoxBounds,delta);
            return copy;
        }
        public static V3[] Translate(V3[] points,V3 delta) {
            if(points==null)return null;
            var moved=new V3[points.Length];
            for(int i=0;i<points.Length;i++)moved[i]=V3.Add(points[i],delta);
            return moved;
        }
        public long Id; public long ModelId; public long HeadPrimitive; public string Name; public V3 Head,Root,Velocity,Offset,HeadSize,Look; public float HeadTop; public float Health,MaxHealth; public double Distance=-1; public bool Team,Npc,Dead,Protected,Visible; public string Weapon=""; public int Index;
        public V3[] Bones,Bounds,BoxBounds,HeadBounds; public V3[][] PartBoxes; public P2 HeadScreen; public double ScreenVX,ScreenVY; public bool OnScreen; public double VisAt; public long VisId;
    }
    public sealed class TrackingFrame {
        public readonly Dictionary<long,V3> Roots=new Dictionary<long,V3>();
        public float[] Matrix;public long Stamp;public double ReadMs;
    }
    public class Frame {
        public string Status="Waiting for Roblox", Build="No client detected", Detail="Launch Roblox; connection is automatic.";
        public bool Ready,Foreground; public IntPtr Window; public int Width,Height,X,Y; public double Hz,ReadMs;
        // Per-section cost of one sample. A 100 ms cycle is either the actor walk, the aim
        // selection, the camera/movement pass or the exploit pass; this says which.
        public double DescMs,AimMs,CamMs,ExtraMs,MatrixMs;public double CpuMs,ExpMs,HitMs;
        // Cost of each exploit group. A sample that spends 300 ms in Exploits is one blocked
        // resolution, not twenty small writes, and this names which group held the thread.
        public double[] BlockMs=new double[16];
        public long Stamp; public long Target; public Entity[] Entities=new Entity[256]; public Entity[] Npcs=new Entity[128]; public int EntityCount,NpcCount; public float[] Matrix; public string CameraStatus="Off",MovementStatus="Off";public float CameraDegrees;public double SampledAt;public long Focused,HitmarkerAt;public V3 Local,Eye;public MapData Map;
    }
    public struct MapPart { public V3 Center,Half; public long Primitive; public float Ax0,Ax1,Ax2,Ax3,Ax4,Ax5,Ax6,Ax7,Ax8; }
    // Uniform XZ grid over the map parts. Occlusion used to test every part for every entity;
    // a ray now walks only the cells it crosses. Parts too large to bucket cheaply (floors,
    // giant unions) live in Large and are tested on every ray, which is what they are for.
    public sealed class MapData {
        public MapPart[] Parts=new MapPart[0]; public int Count;
        public float GridX,GridZ,GridCell; public int GridCols,GridRows;
        public int[] GridStart=new int[0]; public int[] GridItems=new int[0];
        public int[] Large=new int[0]; public int LargeCount;
        public int[] Stamp=new int[0]; public int StampValue;
    }
    class Memory : IDisposable {
        IntPtr handle,writer;int pid;volatile bool disposed;readonly object writeLock=new object();
        [ThreadStatic] static byte[] scratch;
        static byte[] Scratch(int size){
            byte[] buffer=scratch;
            if(buffer==null||buffer.Length<size){buffer=scratch=new byte[Math.Max(65536,size)];}
            return buffer;
        }
        // Hot reads share one per-thread buffer; the caller consumes it before the next read.
        public byte[] Pool(long a,int count){
            byte[] buffer=Scratch(count);
            ReadRaw(a,buffer,count);
            return buffer;
        }
        // The kernel bridge does the copy with MmCopyVirtualMemory against a referenced
        // EPROCESS, so the game never sees an OpenProcess on it.
        bool ViaKernel { get { return Kdrv.Live && Kdrv.Pid==pid; } }
        void ReadRaw(long a,byte[] buffer,int count){
            if(a<0x10000||a>0x7FFFFFFFFFFF||count<0||count>65536)throw new IOException("Pointer validation failed at 0x"+a.ToString("X")+" ("+count+" bytes). No game output is enabled.");
            if(ViaKernel){
                if(!Kdrv.Read(a,buffer,count))throw new IOException("Kernel read failed at 0x"+a.ToString("X")+".");
                return;
            }
            if(nt){
                int got;
                if(!Native.NtRead(handle,a,buffer,count,out got)||got!=count)throw new IOException("Client memory is unreadable; supplied offsets are not verified for this session.");
                return;
            }
            IntPtr read;
            if(!Native.ReadProcessMemory(handle,new IntPtr(a),buffer,count,out read)||read.ToInt64()!=count)throw new IOException("Client memory is unreadable; supplied offsets are not verified for this session.");
        }
        bool nt;
        public Memory(int pid) {
            this.pid=pid;
            // Try the ntdll transport first. It is the same kernel path as ReadProcessMemory
            // without the kernel32 wrapper that most protections hook.
            if(Native.NtReads){
                handle=Native.NtOpen(pid,0x10);
                if(handle!=IntPtr.Zero){nt=true;return;}
            }
            handle=Native.OpenProcess(0x1010,false,pid);
            if(handle==IntPtr.Zero) throw new IOException("Windows denied read access ("+System.Runtime.InteropServices.Marshal.GetLastWin32Error()+").");
        }
        public void SetFloat(long address,float value){if(float.IsNaN(value)||float.IsInfinity(value))throw new IOException("Invalid float write.");SetBytes(address,BitConverter.GetBytes(value));}
        public void SetBytes(long address,byte[] data){lock(writeLock){if(disposed)throw new IOException("Client reader is closed.");if(address<0x10000||address>0x7FFFFFFFFFFF||data.Length>64)throw new IOException("Invalid write request.");if(ViaKernel){if(!Kdrv.Write(address,data,data.Length))throw new IOException("Kernel write failed.");return;}
            if(nt){if(writer==IntPtr.Zero)writer=Native.NtOpen(pid,0x28);if(writer==IntPtr.Zero)throw new IOException("Write access unavailable.");if(!Native.NtWrite(writer,address,data,data.Length))throw new IOException("Write failed.");return;}
            if(writer==IntPtr.Zero)writer=Native.OpenProcess(0x28,false,pid);if(writer==IntPtr.Zero)throw new IOException("Write access unavailable.");IntPtr written;if(!Native.WriteProcessMemory(writer,new IntPtr(address),data,data.Length,out written)||written.ToInt64()!=data.Length)throw new IOException("Write failed.");}}
        public byte[] Read(long a,int count) {
            if(a<0x10000 || a>0x7FFFFFFFFFFF || count<0 || count>65536) throw new IOException("Pointer validation failed at 0x"+a.ToString("X")+" ("+count+" bytes). No game output is enabled.");
            byte[] b=new byte[count];
            if(ViaKernel){if(!Kdrv.Read(a,b,count))throw new IOException("Kernel read failed at 0x"+a.ToString("X")+".");return b;}
            if(nt){int got;if(!Native.NtRead(handle,a,b,count,out got)||got!=count)throw new IOException("Client memory is unreadable; supplied offsets are not verified for this session.");return b;}
            IntPtr n;
            if(!Native.ReadProcessMemory(handle,new IntPtr(a),b,count,out n)||n.ToInt64()!=count) throw new IOException("Client memory is unreadable; supplied offsets are not verified for this session."); return b;
        }
        public long Ptr(long a) { return BitConverter.ToInt64(Pool(a,8),0); }
        public float Float(long a) { return BitConverter.ToSingle(Pool(a,4),0); }
        public V3 Vector(long a) { byte[] b=Pool(a,12); V3 v=new V3(BitConverter.ToSingle(b,0),BitConverter.ToSingle(b,4),BitConverter.ToSingle(b,8)); if(!v.Valid) throw new IOException("Invalid position data."); return v; }
        public string String(long a) {
            byte[] b=Pool(a,32); long len=BitConverter.ToInt64(b,16),cap=BitConverter.ToInt64(b,24);
            if(len<0||len>256||cap<len||cap>1048576) throw new IOException("Unrecognized string layout.");
            if(len==0) return ""; return Encoding.UTF8.GetString(cap<16?b:Pool(BitConverter.ToInt64(b,0),(int)len),0,(int)len);
        }
        public string Name(long i) { return String(Ptr(i+Off.Name)); }
        // Class name lives behind a stable descriptor. The map scan asks for it thousands of
        // times per pass; resolving the same descriptor to a fresh string each time was the
        // garbage that showed up as a hitch every scan interval.
        readonly Dictionary<long,string> classCache=new Dictionary<long,string>();
        readonly object classLock=new object();
        public string Class(long i) {
            long descriptor=Ptr(Ptr(i+Off.ClassDescriptor)+Off.ClassName);
            string cached;
            lock(classLock){if(classCache.TryGetValue(descriptor,out cached))return cached;}
            string value=String(descriptor);
            lock(classLock){if(classCache.Count>8192)classCache.Clear();classCache[descriptor]=value;}
            return value;
        }
        public List<long> Children(long i) {
            // An instance with no children has a null child vector. That is a valid empty list,
            // not a layout error: treating it as an exception aborted every walk that hit a leaf
            // container, which is how the viewmodel rig read as "missing" while the game was
            // still building it.
            long list=Ptr(i+Off.ChildrenStart); var result=new List<long>();
            if(list<0x10000)return result;
            long start=Ptr(list),end=Ptr(list+8); long bytes=end-start;
            if(bytes<0 || bytes>65536 || bytes%16!=0) throw new IOException("Unrecognized child list.");
            if(bytes==0)return result; byte[] b=Pool(start,(int)bytes);
            for(int j=0;j<bytes;j+=16){long p=BitConverter.ToInt64(b,j); if(p>0x10000)result.Add(p);} return result;
        }
        public long Find(long parent,string name,bool byClass) { foreach(long child in Children(parent)) { try{if((byClass?Class(child):Name(child))==name)return child;}catch(IOException){} } return 0; }
        public void Dispose(){lock(writeLock){disposed=true;if(writer!=IntPtr.Zero){Native.CloseHandle(writer);writer=IntPtr.Zero;}}if(handle!=IntPtr.Zero){Native.CloseHandle(handle);handle=IntPtr.Zero;}}
    }
    class Actor {
        public long Player,Model,Head,Root,Humanoid,Team; public string Name,Weapon=""; public long[] Bones,Parts; public bool Npc,Protected; public double ProtectedAt;
        public V3 LastRoot,BonesRoot; public double LastRootAt; public V3 SmoothVelocity;
        // Sampled world position and when it was read. Far actors are refreshed at a coarser
        // rate; paint and aim re-read the live position when precision matters.
        public V3 CachedHead,CachedRoot; public double PosAt; public bool PosOk;
        // The head part handle only changes when the roster rebuilds. Re-resolving it every
        // sample cost one read per actor per tick for a value that is stable for minutes.
        public long CachedHeadPrimitive,HeadPrimitiveFor; public double HeadPrimitiveAt;
        public double GeometryAt,BonesAt,HealthAt,WeaponAt,LookAt; public V3[] Bounds,HeadBounds,BonePoints,BoneBox; public V3[][] PartBoxes; public V3 GeometryRoot,HeadSize,Look;
        // BasePart handles collected once per roster and the world AABB rebuilt from their live
        // Primitive.Position/Size. The box is a pure function of those numbers, never of a cached
        // screen point or a velocity guess.
        public long[] PartList; public V3[] LiveBounds; public double LiveAt;
        // Rig shape relative to the root, refreshed on its own slow clock. The box is rebuilt
        // from these offsets plus the root sampled this cycle, so the outline never trails the
        // character even when the part walk is amortised.
        public V3 LiveMinOffset, LiveMaxOffset; public bool LiveBoxOk;
        public float Health,MaxHealth; public bool HealthOk;
        public Entity ViewA,ViewB;
        public Entity View(int slot){
            if(slot==0){if(ViewA==null)ViewA=new Entity();return ViewA;}
            if(ViewB==null)ViewB=new Entity();return ViewB;
        }
    }
}
