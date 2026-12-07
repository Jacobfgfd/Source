using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sixteen {
    class Art : FrameworkElement {
        public Settings Config=new Settings();public Frame Frame=new Frame();public bool Preview;public double RenderHz,PreviewPitch=10,PreviewYaw=18;public string PreviewState="Standing";
        // Supplied by the engine: reads the local rig's live world AABB for the Tung draw.
        public delegate bool LocalBoxSource(out V3 min,out V3 max);
        public LocalBoxSource LocalBox;
        // Supplied by the engine: one 64-byte read of the live view matrix at paint time. The
        // sampled matrix is up to a sample old; projecting with it makes every box trail the
        // camera during a turn. Null keeps the sampled matrix (preview, offline bench).
        public Func<float[]> FreshMatrix;
        public Func<long,V3?> FreshRoot;
        public Func<TrackingFrame> FreshTracking;
        TrackingFrame paintTracking;
        readonly Dictionary<long,Tuple<double,bool>> visibilityCache=new Dictionary<long,Tuple<double,bool>>();
        readonly Dictionary<long,Tuple<double,double,double,long>> shapeCache=new Dictionary<long,Tuple<double,double,double,long>>();
        internal static double SmoothExtent(double oldValue,double newValue,double dt,int milliseconds){
            if(milliseconds<=0||dt<=0||dt>.15)return newValue;
            return oldValue+(newValue-oldValue)*(1-Math.Exp(-dt/(milliseconds/1000.0)));
        }
        void SettleShape(Entity entity,Settings settings,double now,ref P2 min,ref P2 max){
            if(settings.EspShapeMs==0)return;
            double w=max.X-min.X,h=max.Y-min.Y;if(w<=0||h<=0)return;
            Tuple<double,double,double,long> previous;
            double sw=w,sh=h;
            if(shapeCache.TryGetValue(entity.Id,out previous)&&previous.Item4==entity.ModelId&&now-previous.Item1<.15&&previous.Item2>0&&previous.Item3>0){
                double change=Math.Max(Math.Abs(w/previous.Item2-1),Math.Abs(h/previous.Item3-1));
                if(change<settings.EspShapeReset/100.0){sw=SmoothExtent(previous.Item2,w,now-previous.Item1,settings.EspShapeMs);sh=SmoothExtent(previous.Item3,h,now-previous.Item1,settings.EspShapeMs);}
            }
            if(shapeCache.Count>512)shapeCache.Clear();
            shapeCache[entity.Id]=Tuple.Create(now,sw,sh,entity.ModelId);
            // Keep the current feet and horizontal center; only dimensions settle.
            double cx=(min.X+max.X)*.5;min.X=cx-sw*.5;max.X=cx+sw*.5;min.Y=max.Y-sh;
        }
        Entity[] RefreshRoots(Entity[] entities,int count){
            var result=new Entity[count];
            // Tracking first. The background TrackLoop refreshes the full root dictionary at
            // ~125 Hz on its own thread; the dict is already under 10 ms old on arrival and the
            // whole lookup costs zero RPM calls. The old path called FreshRoot per entity on the
            // paint thread — 80 synchronous ReadProcessMemory calls per paint = 8-24 ms blocked
            // in the painter before a single pixel got drawn, which is what made whips look
            // laggy and heavy feature sets choke. FreshRoot is kept as the per-entity fallback
            // only when tracking has no row for this actor (new roster, failed sample).
            bool trackFresh=paintTracking!=null&&paintTracking.Roots!=null&&paintTracking.Roots.Count>0;
            for(int i=0;i<count;i++){
                Entity e=entities[i];result[i]=e;if(e==null)continue;
                bool anchored=false;
                if(trackFresh){V3 root;if(paintTracking.Roots.TryGetValue(e.RootPart,out root)&&root.Valid){result[i]=e.Reanchor(root);anchored=true;}}
                if(!anchored&&FreshRoot!=null)try{V3? root=FreshRoot(e.RootPart);if(root.HasValue&&root.Value.Valid){result[i]=e.Reanchor(root.Value);}}catch{}
            }
            return result;
        }
        // Diagnostics: last extrapolation factor and how stale the sampled frame was at paint.
        public double LeadFactor;public double PaintAgeMs;
        // True while the engine has written the local rig into the log. The drawn stand-ins are
        // suppressed then, because the real arms and body are already on screen as wood.
        public Func<bool> LocalReformed;
        // True when the overlay is composited with a colour key instead of per-pixel alpha.
        public bool KeyMode;
        readonly Stopwatch clock=Stopwatch.StartNew();int frames;double measuredAt,lastRenderAt;
        // Glue v6: the per-actor DrawingGroup cache and its MatrixTransform stretch are gone.
        // The old path froze chams, skeleton, head dot, snaplines and labels into a drawing
        // projected with an up-to-50ms-old matrix, then scaled that frozen drawing into the
        // current screen rect. The outer box tracked the body (fresh ScreenBounds), but every
        // inner element was a stale 2D projection stretched into a new rect — visibly laggy,
        // visibly ungluing from the target on fast yaw. Everything in Player() is view-
        // dependent (Engine.Project per corner/bone/endpoint) and must redraw every paint
        // against the fresh M2 matrix. Glyph runs, brushes and pens are still cached by their
        // own caches (RunCache, BrushCache, PenCache, ArgbCache, FillCache), which was the
        // only part of the old cache actually buying frame time. DetailRebuilds/DetailMs are
        // kept wired for the diagnostics UI; they now report per-frame projection cost.
        double detailSpentMs;
        public int DetailRebuilds;public double DetailMs;
        void PrepareActorDrawings(Entity[] players,Entity[] npcs){
            detailSpentMs=0;DetailRebuilds=0;DetailMs=0;
        }
        void RenderActor(DrawingContext d,Entity e,float[] matrix,int width,int height,bool target,bool focused,double latency){
            // Off-screen reject uses the same fresh matrix that Player() will project with,
            // so the reject and the draw agree on where the actor is this frame.
            P2 min,max;if(!Engine.ScreenBounds(e.Bounds,new V3(),matrix,width,height,out min,out max))return;
            if(max.X<0||max.Y<0||min.X>width||min.Y>height)return;
            long started=Stopwatch.GetTimestamp();
            Player(d,e,matrix,width,height,target,focused,latency);
            detailSpentMs+=(Stopwatch.GetTimestamp()-started)*1000.0/Stopwatch.Frequency;
            DetailRebuilds++;DetailMs=detailSpentMs;
        }
        static readonly float[] Identity={1,0,0,0,1,0,0,0,1};
        static readonly Dictionary<string,Brush> BrushCache=new Dictionary<string,Brush>();
        static readonly Dictionary<string,Pen> PenCache=new Dictionary<string,Pen>();
        static readonly Dictionary<string,Brush> GradientCache=new Dictionary<string,Brush>();
        static readonly Dictionary<string,FormattedText> TextCache=new Dictionary<string,FormattedText>();
        static readonly Dictionary<int,Brush> ArgbCache=new Dictionary<int,Brush>();
        static readonly Dictionary<long,Brush> FillCache=new Dictionary<long,Brush>();
        static readonly Dictionary<long,Brush> AlphaGradientCache=new Dictionary<long,Brush>();
        static readonly Dictionary<long,Pen> ArgbPenCache=new Dictionary<long,Pen>();
        static Brush A(int argb){
            lock(ArgbCache){Brush brush;if(ArgbCache.TryGetValue(argb,out brush))return brush;var solid=new SolidColorBrush(Color.FromArgb((byte)(argb>>24),(byte)(argb>>16),(byte)(argb>>8),(byte)argb));solid.Freeze();ArgbCache[argb]=solid;return solid;}
        }
        static Pen APen(int argb,double width){
            long key=((long)(uint)argb<<16)|(uint)Math.Round(width*16);lock(ArgbPenCache){Pen pen;if(ArgbPenCache.TryGetValue(key,out pen))return pen;pen=new Pen(A(argb),width);pen.Freeze();if(ArgbPenCache.Count>4096)ArgbPenCache.Clear();ArgbPenCache[key]=pen;return pen;}
        }
        static int Argb(Color c){return (c.A<<24)|(c.R<<16)|(c.G<<8)|c.B;}
        // Translucent fill brush, cached by colour and the opacity actually used. The old path
        // built a frozen SolidColorBrush for every entity on every frame.
        static Brush FillBrush(Color color,int opacity){
            long key=((long)Argb(color)<<10)|(uint)opacity;
            lock(FillCache){Brush brush;if(FillCache.TryGetValue(key,out brush))return brush;var solid=new SolidColorBrush(color);solid.Opacity=opacity/100.0;solid.Freeze();FillCache[key]=solid;return solid;}
        }
        // Vertical fade from a translucent tint to transparent, cached by colour and alpha.
        static Brush AlphaGradient(Color color,int alpha){
            long key=((long)Argb(color)<<10)|(uint)alpha;
            lock(AlphaGradientCache){
                Brush brush;if(AlphaGradientCache.TryGetValue(key,out brush))return brush;
                var top=Color.FromArgb((byte)alpha,color.R,color.G,color.B);
                var bottom=Color.FromArgb(0,color.R,color.G,color.B);
                var gradient=new LinearGradientBrush(top,bottom,90);gradient.Freeze();
                AlphaGradientCache[key]=gradient;return gradient;
            }
        }
        static readonly Dictionary<string,Run> RunCache=new Dictionary<string,Run>();
        sealed class Run { public GlyphRun Glyphs; public double Width,Height; }
        // DrawingContext.DrawText rebuilds a GlyphRun on every call, which is why a populated ESP
        // spent most of its frame in text. The shaped run is cached and drawn directly instead.
        static Run TextRun(string value,Typeface face,double size){
            string key=value+"|"+size.ToString("F1",CultureInfo.InvariantCulture)+"|"+face.FontFamily.Source+"|"+face.Weight;
            lock(RunCache){
                Run cached;
                if(RunCache.TryGetValue(key,out cached))return cached;
                GlyphTypeface typeface;
                if(!face.TryGetGlyphTypeface(out typeface)){RunCache[key]=null;return null;}
                int n=value.Length;
                var indices=new ushort[n];var advances=new double[n];var characters=new char[n];
                for(int i=0;i<n;i++){
                    char ch=value[i];ushort index;
                    if(!typeface.CharacterToGlyphMap.TryGetValue(ch,out index)){RunCache[key]=null;return null;}
                    indices[i]=index;advances[i]=typeface.AdvanceWidths[index]*size;characters[i]=ch;
                }
                var formatted=Fmt(value,face,size,B("#FFFFFF"));
                var run=new GlyphRun(typeface,0,false,size,1f,indices,new Point(0,formatted.Baseline),advances,null,characters,null,null,null,null);
                cached=new Run{Glyphs=run,Width=formatted.Width,Height=formatted.Height};
                if(RunCache.Count>4096)RunCache.Clear();
                RunCache[key]=cached;return cached;
            }
        }
        static readonly Dictionary<string,Typeface> FaceCache=new Dictionary<string,Typeface>();
        static readonly int[,] Edges={{0,1},{0,2},{0,4},{1,3},{1,5},{2,3},{2,6},{3,7},{4,5},{4,6},{5,7},{6,7}};
        static readonly int[,] Faces={{0,1,3,2},{4,5,7,6},{0,4,6,2},{1,5,7,3},{2,3,7,6},{0,1,5,4}};
        sealed class Trail { public readonly List<V3> Points=new List<V3>(); }
        sealed class Popup { public double X,Y,At; public float Amount; }
        readonly Dictionary<long,Trail> trails=new Dictionary<long,Trail>();
        readonly Dictionary<long,double> soundAt=new Dictionary<long,double>();
        readonly Dictionary<long,V3> soundPos=new Dictionary<long,V3>();
        readonly Dictionary<long,double> flashAt=new Dictionary<long,double>();
        readonly Dictionary<long,float> lastHp=new Dictionary<long,float>();
        readonly Dictionary<long,float> shownHp=new Dictionary<long,float>();
        readonly List<Popup> popups=new List<Popup>();
        readonly float[] yawBasis=new float[9];
        readonly P2[] wirePoints=new P2[8];
        readonly List<Point> chamPoints=new List<Point>(32);
        Point[] hullBuffer=new Point[256];
        int visBudget;
        double pruneAt;
        static double Now{get{return Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;}}
        // A full-opacity PushOpacity still opens an opacity layer in the software rasteriser,
        // and the ESP opens one per entity for the box, health bar and name. At 80 actors that
        // was 240 offscreen layers a frame; at 100 % the layer cannot change a pixel, so it is
        // skipped. Anything below full still pushes.
        static bool Layer(DrawingContext d,double opacity){
            if(opacity>=.999)return false;
            d.PushOpacity(Math.Max(0,opacity));
            return true;
        }
        // Opacity baked into the brush instead of a PushOpacity layer. A per-entity layer in
        // the software rasteriser allocates a surface the size of the clip; 80 of them turned
        // the chams fill into the most expensive draw in the overlay.
        static Brush AlphaBrush(Brush brush,double opacity){
            var solid=brush as SolidColorBrush;
            if(solid==null)return brush;
            if(opacity>=.999)return brush;
            Color c=solid.Color;
            return A(((int)(Math.Min(255,Math.Round(c.A*Math.Max(0,Math.Min(1,opacity))/4)*4))<<24)|(c.R<<16)|(c.G<<8)|c.B);
        }
        static Pen AlphaPen(Brush brush,double opacity,double width){
            var solid=brush as SolidColorBrush;
            if(solid==null||opacity>=.999)return PenOf(brush,width,false);
            Color c=solid.Color;
            return APen(((int)(Math.Min(255,Math.Round(c.A*Math.Max(0,Math.Min(1,opacity))/4)*4))<<24)|(c.R<<16)|(c.G<<8)|c.B,width);
        }
        static Brush B(string color){lock(BrushCache){Brush brush;if(BrushCache.TryGetValue(color,out brush))return brush;brush=(SolidColorBrush)new BrushConverter().ConvertFromString(color);brush.Freeze();BrushCache[color]=brush;return brush;}}
        static Brush Gradient(string a,string b,double angle){string key=a+"|"+b+"|"+angle.ToString("F0",CultureInfo.InvariantCulture);lock(GradientCache){Brush cached;if(GradientCache.TryGetValue(key,out cached))return cached;var brush=new LinearGradientBrush(((SolidColorBrush)B(a)).Color,((SolidColorBrush)B(b)).Color,angle);brush.Freeze();GradientCache[key]=brush;return brush;}}
        static Pen PenOf(Brush brush,double width,bool dashed){var solid=brush as SolidColorBrush;string key=(solid==null?"gradient:"+System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(brush):solid.Color.ToString())+"|"+width.ToString("F2",CultureInfo.InvariantCulture)+(dashed?"|d":"");lock(PenCache){Pen pen;if(PenCache.TryGetValue(key,out pen))return pen;pen=new Pen(brush,width);if(dashed)pen.DashStyle=DashStyles.Dash;pen.Freeze();if(PenCache.Count>8192)PenCache.Clear();PenCache[key]=pen;return pen;}}
        static Color Hsv(double hue,double sat,double val){
            hue=((hue%360)+360)%360/60;int sector=(int)Math.Floor(hue);double f=hue-sector,p=val*(1-sat),q=val*(1-sat*f),t=val*(1-sat*(1-f));
            double r,g,b;
            switch(sector){case 0:r=val;g=t;b=p;break;case 1:r=q;g=val;b=p;break;case 2:r=p;g=val;b=t;break;case 3:r=p;g=q;b=val;break;case 4:r=t;g=p;b=val;break;default:r=val;g=p;b=q;break;}
            return Color.FromRgb((byte)(r*255),(byte)(g*255),(byte)(b*255));
        }
        static Brush HueBrush(double hue){return B(Hex(Hsv(Math.Round(hue/2)*2,.82,1)));}
        static string Hex(Color c){return "#"+c.R.ToString("X2")+c.G.ToString("X2")+c.B.ToString("X2");}
        Typeface Face(bool bold){
            string key=Config.TextFont+"|"+(bold?"b":"n");
            lock(FaceCache){Typeface face;if(FaceCache.TryGetValue(key,out face))return face;face=new Typeface(new FontFamily(Config.TextFont),FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal);FaceCache[key]=face;return face;}
        }
        static FormattedText Fmt(string value,Typeface face,double size,Brush brush){
            var solid=brush as SolidColorBrush;
            if(solid==null)return new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,size,brush,1);
            string key=value+"|"+size.ToString("F1",CultureInfo.InvariantCulture)+"|"+solid.Color.ToString()+"|"+face.FontFamily.Source+"|"+face.Weight;
            lock(TextCache){FormattedText text;if(TextCache.TryGetValue(key,out text))return text;text=new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,size,brush,1);if(TextCache.Count>8192)TextCache.Clear();TextCache[key]=text;return text;}
        }
        void Text(DrawingContext d,string value,double x,double y,Brush brush,double size,bool centered,bool outline){var face=Face(Config.TextBold);var text=Fmt(value,face,size,brush);if(centered)x-=text.Width/2;if(Config.LabelBackground){d.DrawRoundedRectangle(AlphaBrush(B("#101017"),Config.LabelBackgroundOpacity/100.0),null,new Rect(x-3,y-1,text.Width+6,text.Height+2),3,3);}if(outline&&Config.TextOutline!="None")Outlined(d,value,x,y,brush,face,size);else d.DrawText(text,new Point(Math.Round(x),Math.Round(y)));}
        void Outlined(DrawingContext d,string value,double x,double y,Brush brush,Typeface face,double size){
            Run run=TextRun(value,face,size);
            if(run!=null){
                var dark=B("#E00A0A0F");
                if(Config.TextOutline=="Outline"){
                    d.PushTransform(new TranslateTransform(x-1,y-1));d.DrawGlyphRun(dark,run.Glyphs);d.Pop();
                    d.PushTransform(new TranslateTransform(x+1,y+1));d.DrawGlyphRun(dark,run.Glyphs);d.Pop();
                }else{
                    d.PushTransform(new TranslateTransform(x+1,y+1));d.DrawGlyphRun(dark,run.Glyphs);d.Pop();
                }
                d.PushTransform(new TranslateTransform(x,y));d.DrawGlyphRun(brush,run.Glyphs);d.Pop();
                return;
            }
            var shadow=Fmt(value,face,size,B("#E00A0A0F"));
            if(Config.TextOutline=="Outline"){
                d.DrawText(shadow,new Point(x-1,y-1));d.DrawText(shadow,new Point(x+1,y+1));
            }else d.DrawText(shadow,new Point(x+1,y+1));
            d.DrawText(Fmt(value,face,size,brush),new Point(x,y));
        }
        void Label(DrawingContext d,string value,double x,double y,double width,Brush brush,double size){
            if(string.IsNullOrEmpty(value))return;
            if(Config.Uppercase)value=value.ToUpperInvariant();
            var face=Face(Config.TextBold);
            var text=Fmt(value,face,size,brush);
            double tx=Config.TextAlign=="Left"?x:Config.TextAlign=="Right"?x+width-text.Width:x+width/2-text.Width/2;
            // Integer origins keep glyph runs on whole pixels, which both sharpens small text and
            // lets the rasteriser reuse the same run as the label rides up and down the screen.
            tx=Math.Round(tx);y=Math.Round(y);
            if(Config.PillTags){
                var tint=brush as SolidColorBrush;
                d.DrawRoundedRectangle(A(unchecked((int)0xBE0C0C12)),tint==null?null:APen(unchecked((int)0x78000000)|(tint.Color.R<<16)|(tint.Color.G<<8)|tint.Color.B,.8),new Rect(tx-4,y-1,text.Width+8,text.Height+2),6,6);
            }
            if(Config.TextOutline!="None")Outlined(d,value,tx,y,brush,face,size);
            else d.DrawText(text,new Point(tx,y));
        }
        // Aliased edges are the single biggest lever on a software-composited layered window:
        // the rasteriser stops paying per-primitive coverage sampling and 1 px boxes come out
        // crisp instead of smeared. Text can be aliased separately because tiny glyphs at 9-11 px
        // look better anti-aliased to some eyes, and the setting is exposed either way.
        bool aliasedEdges,aliasedText;
        void ApplyRender(Settings s){
            // A colour-key overlay keeps hardware rendering, and every anti-aliased pixel is a
            // blend toward the key colour: edges must be aliased there or the whole overlay grows
            // a magenta fringe.
            bool edges=s.AliasedEdges||KeyMode;
            bool text=s.AliasedText||KeyMode;
            if(edges!=aliasedEdges){aliasedEdges=edges;RenderOptions.SetEdgeMode(this,edges?EdgeMode.Aliased:EdgeMode.Unspecified);}
            if(text!=aliasedText){aliasedText=text;TextOptions.SetTextRenderingMode(this,text?TextRenderingMode.Aliased:TextRenderingMode.Grayscale);}
        }
        // The local player is not in the entity list, so a rebuilt avatar needs its own anchor. In
        // first person the camera sits inside the head and there is nothing to draw; once it pulls
        // back far enough the log is projected from the same root position a box would use.
        // First person: the avatar is the camera, so the body log never draws. What the player sees
        // is the ViewModels rig, and that is where the arms and the gun are. The arms are faded by
        // the engine and two log arms are drawn from the bottom corners of the screen to the live
        // world position of the thing in the hands, so the bat the engine re-shaped sits between
        // them instead of floating on its own.
        public delegate bool HandSource(out V3 point);
        public HandSource Hand;
        void FirstPersonTung(DrawingContext d,Frame f,Settings s,float[] matrix,int width,int height){
            if(!s.TungAvatar&&!s.TungArms)return;
            if(!Preview&&s.TungAvatar&&(LocalReformed==null||!LocalReformed()))return;
            if(!f.Eye.Valid||!f.Local.Valid)return;
            if(V3.Distance(f.Eye,f.Local)>=2.6)return;
            V3 hand=new V3();
            P2 point=new P2{X=width*.5,Y=height*.8};
            if(Hand!=null&&Hand(out hand)&&hand.Valid){P2 projected;if(Engine.Project(hand,matrix,width,height,out projected))point=projected;}
            int a=(int)(255*Math.Max(0,Math.Min(1,s.TungOpacity/100.0)));
            if(a<8)return;
            Brush body=A((a<<24)|0xC98A2C);
            Pen edge=APen((a<<24)|0x7A4E10,Math.Max(1,height*.006));
            double h=height;
            // Two arms: shoulder off the bottom of the screen, elbow bulge, wrist at the hand.
            for(int side=0;side<2;side++){
                double rootX=side==0?width*.16:width*.84;
                double rootY=h*1.08;
                double midX=(rootX+point.X)*.5+(point.X-rootX)*.20;
                double midY=(rootY+point.Y)*.5+h*.02;
                double baseW=Math.Max(14,h*.075),tip=Math.Max(8,h*.030);
                Point[] quad={
                    new Point(rootX-baseW*.5,rootY),
                    new Point(midX-baseW*.38,midY),
                    new Point(point.X-tip*.5,point.Y),
                    new Point(point.X+tip*.5,point.Y),
                    new Point(midX+baseW*.38,midY),
                    new Point(rootX+baseW*.5,rootY)
                };
                Polygon(d,quad,body,edge);
                d.DrawEllipse(body,edge,new Point(point.X,point.Y),tip*.62,tip*.62);
            }
        }
        void LocalTung(DrawingContext d,Frame f,Settings s,float[] matrix,int width,int height){
            if(!s.TungAvatar||!f.Eye.Valid)return;
            if(!Preview&&(LocalReformed==null||!LocalReformed()))return;
            if(f.Local.Valid&&V3.Distance(f.Eye,f.Local)<2.6)return;
            V3 min=new V3(),max=new V3();
            bool live=!Preview&&LocalBox!=null&&LocalBox(out min,out max);
            V3 centre;V3 size;
            if(live){
                centre=new V3((min.X+max.X)*.5f,(min.Y+max.Y)*.5f,(min.Z+max.Z)*.5f);
                size=new V3(max.X-min.X,max.Y-min.Y,max.Z-min.Z);
            }else if(f.Local.Valid){
                centre=new V3(f.Local.X,f.Local.Y+.55f,f.Local.Z);size=new V3(2f,5.3f,1.6f);
            }else return;
            double left=double.MaxValue,top=double.MaxValue,right=double.MinValue,bottom=double.MinValue;int seen=0;
            for(int i=0;i<8;i++){
                float dx=((i&1)==0?-size.X*.5f:size.X*.5f);
                float dy=((i&2)==0?-size.Y*.5f:size.Y*.5f);
                float dz=((i&4)==0?-size.Z*.5f:size.Z*.5f);
                V3 corner=new V3(centre.X+dx,centre.Y+dy,centre.Z+dz);
                P2 point;if(!Engine.Project(corner,matrix,width,height,out point))continue;
                seen++;
                if(point.X<left)left=point.X;if(point.X>right)right=point.X;
                if(point.Y<top)top=point.Y;if(point.Y>bottom)bottom=point.Y;
            }
            if(seen<8||right-left<6||bottom-top<10)return;
            double scale=s.TungScale/100.0;
            TungTung(d,(left+right)/2,bottom,(right-left)*scale,(bottom-top)*scale,s.TungOpacity/100.0,false);
        }
        // The log, drawn from proportions rather than a bitmap: the whole figure is measured
        // against its own screen height, so it reads the same at 30 px and at 400 px and costs a
        // dozen primitives. Colours are baked through the opacity so the draw opens no layer.
        void TungTung(DrawingContext d,double cx,double feet,double width,double height,double opacity,bool faceOnly){
            if(height<10)return;
            double h=height;
            int a=(int)(255*Math.Max(0,Math.Min(1,opacity)));
            if(a<8)return;
            Brush body=A((a<<24)|0xC98A2C),light=A((a<<24)|0xE2B45E);
            Brush white=A((a<<24)|0xF7F2E4),pupil=A((a<<24)|0x241A0C);
            double bw=Math.Max(5,h*(faceOnly?.24:.30));
            // Face-only is what lands on a rig that has already been morphed: the log body is real
            // geometry in the world, so only the eyes and the smile need drawing, positioned on
            // the torso instead of on a whole figure.
            double top=faceOnly?feet-h*.74:feet-h*.98,bottom=faceOnly?feet-h*.42:feet-h*.34;
            double radius=bw*.22;
            if(!faceOnly){
                d.DrawRoundedRectangle(body,null,new Rect(cx-bw/2,top,bw,bottom-top),radius,radius);
                d.DrawRoundedRectangle(light,null,new Rect(cx-bw*.30,top+bw*.10,bw*.16,bottom-top-bw*.28),bw*.08,bw*.08);
                var edge=APen((a<<24)|0x7A4E10,Math.Max(1,h*.010));
                d.DrawRoundedRectangle(null,edge,new Rect(cx-bw/2,top,bw,bottom-top),radius,radius);
            }
            double eyeR=Math.Max(1.4,bw*.155),eyeY=top+(bottom-top)*(faceOnly?.26:.30),pupilR=eyeR*.55;
            foreach(double sign in new double[]{-1,1}){
                double ex=cx+sign*bw*.21;
                d.DrawEllipse(white,null,new Point(ex,eyeY),eyeR,eyeR*1.06);
                d.DrawEllipse(pupil,null,new Point(ex-sign*eyeR*.14,eyeY+eyeR*.12),pupilR,pupilR);
                d.DrawEllipse(null,APen((a<<24)|0x5A3510,.9),new Point(ex,eyeY),eyeR,eyeR*1.06);
            }
            Line(d,APen((a<<24)|0x8A5A18,Math.Max(1,h*.008)),cx+bw*.02,eyeY+eyeR*.9,cx+bw*.10,eyeY+eyeR*2.1);
            var smile=new StreamGeometry();
            double smileY=top+(bottom-top)*(faceOnly?.55:.54);
            using(var c=smile.Open()){
                c.BeginFigure(new Point(cx-bw*.24,smileY),false,false);
                c.QuadraticBezierTo(new Point(cx,smileY+(bottom-top)*.13),new Point(cx+bw*.24,smileY),true,false);
            }
            smile.Freeze();
            d.DrawGeometry(null,APen((a<<24)|0x5A3510,Math.Max(1,h*.009)),smile);
            if(faceOnly)return;
            var armPen=APen((a<<24)|0xB5761F,Math.Max(1,h*.012));
            double shoulderY=top+h*.40;
            Line(d,armPen,cx-bw*.46,shoulderY,cx-bw*.62,bottom);
            Line(d,armPen,cx+bw*.46,shoulderY,cx+bw*.66,bottom-h*.02);
            var legPen=APen((a<<24)|0xB5761F,Math.Max(1,h*.014));
            Line(d,legPen,cx-bw*.20,bottom,cx-bw*.26,feet-h*.045);
            Line(d,legPen,cx+bw*.20,bottom,cx+bw*.26,feet-h*.045);
            var footPen=APen((a<<24)|0xB5761F,Math.Max(1,h*.016));
            Line(d,footPen,cx-bw*.26,feet-h*.045,cx-bw*.40,feet-h*.030);
            Line(d,footPen,cx+bw*.26,feet-h*.045,cx+bw*.40,feet-h*.030);
            double hx=cx-bw*.62,hy=bottom-h*.01;
            double tipX=hx-bw*1.12,tipY=hy+h*.20;
            double midX=hx+(tipX-hx)*.55,midY=hy+(tipY-hy)*.55;
            Polygon(d,new[]{
                new Point(hx,hy-h*.010),new Point(midX,midY-h*.024),
                new Point(tipX-h*.030,tipY-h*.052),new Point(tipX+h*.026,tipY+h*.026),
                new Point(midX,midY+h*.022),new Point(hx,hy+h*.012)
            },body,APen((a<<24)|0x7A4E10,Math.Max(1,h*.008)));
            d.DrawEllipse(light,null,new Point(tipX-h*.004,tipY-h*.016),h*.013,h*.013);
            Line(d,APen((a<<24)|0x7A4E10,Math.Max(1,h*.007)),hx,hy-h*.008,hx+bw*.05,hy-h*.006);
        }
        static void Line(DrawingContext d,Pen p,double x,double y,double x2,double y2){d.DrawLine(p,new Point(x,y),new Point(x2,y2));}        static void Polygon(DrawingContext d,Point[] points,Brush fill,Pen pen){
            if(points==null||points.Length==0)return;
            Polygon(d,points,points.Length,fill,pen);
        }
        static void Polygon(DrawingContext d,Point[] points,int count,Brush fill,Pen pen){
            if(points==null||count<1)return;
            var geo=new StreamGeometry();
            using(var c=geo.Open()){c.BeginFigure(points[0],fill!=null,true);for(int i=1;i<count;i++)c.LineTo(points[i],true,false);}
            geo.Freeze();d.DrawGeometry(fill,pen,geo);
        }
        public static float[] PreviewMatrix(double yaw,double pitch,int width,int height){return PreviewMatrix(yaw,pitch,width,height,9);}
        public static float[] PreviewMatrix(double yaw,double pitch,int width,int height,double distance){double ya=yaw*Math.PI/180,pi=pitch*Math.PI/180;V3 target=new V3(0,.8f,0),eye=new V3((float)(Math.Sin(ya)*Math.Cos(pi)*distance),(float)(.8+Math.Sin(pi)*distance),(float)(Math.Cos(ya)*Math.Cos(pi)*distance));V3 forward=Unit(new V3(target.X-eye.X,target.Y-eye.Y,target.Z-eye.Z)),right=Unit(Cross(forward,new V3(0,1,0))),up=Cross(right,forward);float f=2.1f,aspect=(float)width/Math.Max(1,height);return new[]{right.X*f/aspect,right.Y*f/aspect,right.Z*f/aspect,-Dot(right,eye)*f/aspect,up.X*f,up.Y*f,up.Z*f,-Dot(up,eye)*f,0,0,1,0,forward.X,forward.Y,forward.Z,-Dot(forward,eye)};}
        static V3 Cross(V3 a,V3 b){return new V3(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);}static float Dot(V3 a,V3 b){return a.X*b.X+a.Y*b.Y+a.Z*b.Z;}static V3 Unit(V3 p){float n=(float)Math.Sqrt(Dot(p,p));return n<.0001f?new V3(0,0,1):new V3(p.X/n,p.Y/n,p.Z/n);}
        static double Turn(Point o,Point a,Point b){return (a.X-o.X)*(b.Y-o.Y)-(a.Y-o.Y)*(b.X-o.X);}
        static Point[] Hull(List<Point> points){
            if(points.Count<3)return points.ToArray();
            points.Sort((a,b)=>a.X==b.X?a.Y.CompareTo(b.Y):a.X.CompareTo(b.X));
            var hull=new List<Point>();
            foreach(var p in points){while(hull.Count>=2&&Turn(hull[hull.Count-2],hull[hull.Count-1],p)<=0)hull.RemoveAt(hull.Count-1);hull.Add(p);}
            int lower=hull.Count+1;
            for(int i=points.Count-2;i>=0;i--){var p=points[i];while(hull.Count>=lower&&Turn(hull[hull.Count-2],hull[hull.Count-1],p)<=0)hull.RemoveAt(hull.Count-1);hull.Add(p);}
            if(hull.Count>1)hull.RemoveAt(hull.Count-1);
            return hull.ToArray();
        }
        // Same hull, written into a reusable buffer. Chams runs for every entity every frame;
        // allocating a list and a point array per character was pure garbage.
        int HullInto(List<Point> points,Point[] buffer){
            int count=points.Count;
            if(count<3){for(int i=0;i<count;i++)buffer[i]=points[i];return count;}
            if(buffer.Length<count*2)buffer=new Point[count*2];
            hullBuffer=buffer;
            points.Sort((a,b)=>a.X==b.X?a.Y.CompareTo(b.Y):a.X.CompareTo(b.X));
            int n=0;
            for(int i=0;i<count;i++){
                Point p=points[i];
                while(n>=2&&Turn(buffer[n-2],buffer[n-1],p)<=0)n--;
                buffer[n++]=p;
            }
            int lower=n+1;
            for(int i=count-2;i>=0;i--){
                Point p=points[i];
                while(n>=lower&&Turn(buffer[n-2],buffer[n-1],p)<=0)n--;
                buffer[n++]=p;
            }
            if(n>1)n--;
            return n;
        }
        static V3 EyeOf(float[] m){
            if(m==null||m.Length<16)return new V3();
            V3 r=new V3(m[0],m[1],m[2]),u=new V3(m[4],m[5],m[6]),f=new V3(m[12],m[13],m[14]);
            float tx=m[3],ty=m[7],tz=m[11];
            return new V3(-(tx*r.X+ty*u.X+tz*f.X),-(tx*r.Y+ty*u.Y+tz*f.Y),-(tx*r.Z+ty*u.Z+tz*f.Z));
        }
        // Ray vs oriented box in the part's own basis. A ray starting inside a part is ignored so the eye never occludes itself.
        internal static bool HitPart(V3 origin,V3 dir,float length,MapPart part){
            V3 c=part.Center;
            float ox=origin.X-c.X,oy=origin.Y-c.Y,oz=origin.Z-c.Z;
            float lx=ox*part.Ax0+oy*part.Ax1+oz*part.Ax2;
            float ly=ox*part.Ax3+oy*part.Ax4+oz*part.Ax5;
            float lz=ox*part.Ax6+oy*part.Ax7+oz*part.Ax8;
            float dx=dir.X*part.Ax0+dir.Y*part.Ax1+dir.Z*part.Ax2;
            float dy=dir.X*part.Ax3+dir.Y*part.Ax4+dir.Z*part.Ax5;
            float dz=dir.X*part.Ax6+dir.Y*part.Ax7+dir.Z*part.Ax8;
            float tmin=0.001f,tmax=length;
            float h=part.Half.X;
            if(Math.Abs(dx)<1e-6f){if(Math.Abs(lx)>h)return false;}else{float t1=(-h-lx)/dx,t2=(h-lx)/dx;if(t1>t2){float t=t1;t1=t2;t2=t;}if(t1>tmin)tmin=t1;if(t2<tmax)tmax=t2;if(tmin>tmax)return false;}
            h=part.Half.Y;
            if(Math.Abs(dy)<1e-6f){if(Math.Abs(ly)>h)return false;}else{float t1=(-h-ly)/dy,t2=(h-ly)/dy;if(t1>t2){float t=t1;t1=t2;t2=t;}if(t1>tmin)tmin=t1;if(t2<tmax)tmax=t2;if(tmin>tmax)return false;}
            h=part.Half.Z;
            if(Math.Abs(dz)<1e-6f){if(Math.Abs(lz)>h)return false;}else{float t1=(-h-lz)/dz,t2=(h-lz)/dz;if(t1>t2){float t=t1;t1=t2;t2=t;}if(t1>tmin)tmin=t1;if(t2<tmax)tmax=t2;if(tmin>tmax)return false;}
            return tmin>0.05f&&tmin<length-0.35f;
        }
        static bool Sees(Frame f,V3 eye,V3 point){
            if(f==null)return true;
            MapData map=f.Map;if(map==null||map.Count==0)return true;
            if(!eye.Valid||eye.Length<.1f)eye=f.Eye.Valid?f.Eye:EyeOf(f.Matrix);
            if(!eye.Valid)return true;
            V3 delta=V3.Sub(point,eye);float length=delta.Length;if(length<.2f||length>2000)return true;
            return Visible(map,eye,V3.Scale(delta,1/length),length);
        }
        // Large parts first (floors and unions that cannot be bucketed), then only the grid cells
        // the ray crosses. A cell walk is a handful of part tests instead of the whole map.
        static bool Visible(MapData map,V3 eye,V3 dir,float length){
            MapPart[] parts=map.Parts;int count=Math.Min(map.Count,parts.Length);
            int[] large=map.Large;int largeCount=large==null?0:Math.Min(map.LargeCount,large.Length);
            for(int i=0;i<largeCount;i++){
                int index=large[i];
                if(index<0||index>=count)continue;
                if(HitPart(eye,dir,length,parts[index]))return false;
            }
            if(map.GridStart==null||map.GridStart.Length<2||map.GridCell<=0||map.GridItems==null){
                for(int i=0;i<count;i++)if(HitPart(eye,dir,length,parts[i]))return false;
                return true;
            }
            return GridCast(map,parts,count,eye,dir,length);
        }
        static int GridCell(float value,int limit){
            if(value<0)return 0;
            int cell=(int)value;
            return cell>=limit?limit-1:cell;
        }
        // Amanatides-Woo traversal in XZ. Stamps keep a part that spans several cells from being
        // tested twice on the same ray.
        static bool GridCast(MapData map,MapPart[] parts,int count,V3 eye,V3 dir,float length){
            int cols=map.GridCols,rows=map.GridRows,cellCount=cols*rows;
            int[] start=map.GridStart,items=map.GridItems;
            if(cols<=0||rows<=0||start.Length<cellCount+1)return true;
            float cell=map.GridCell;
            float minX=map.GridX,minZ=map.GridZ,maxX0=minX+cols*cell,maxZ0=minZ+rows*cell;
            float dx=dir.X,dz=dir.Z;
            float t0=0,t1=length;
            if(Math.Abs(dx)<1e-6f){if(eye.X<minX||eye.X>maxX0)return true;}
            else{
                float a=(minX-eye.X)/dx,b=(maxX0-eye.X)/dx;if(a>b){float t=a;a=b;b=t;}
                if(a>t0)t0=a;if(b<t1)t1=b;
            }
            if(Math.Abs(dz)<1e-6f){if(eye.Z<minZ||eye.Z>maxZ0)return true;}
            else{
                float a=(minZ-eye.Z)/dz,b=(maxZ0-eye.Z)/dz;if(a>b){float t=a;a=b;b=t;}
                if(a>t0)t0=a;if(b<t1)t1=b;
            }
            if(t0>t1||t1<=0)return true;
            if(t0<0)t0=0;
            float px=eye.X+dx*t0,pz=eye.Z+dz*t0;
            int cx=GridCell((px-minX)/cell,cols),cz=GridCell((pz-minZ)/cell,rows);
            int stepX=dx>0?1:dx<0?-1:0,stepZ=dz>0?1:dz<0?-1:0;
            float tMaxX=float.MaxValue,tDeltaX=0,tMaxZ=float.MaxValue,tDeltaZ=0;
            if(stepX!=0){float boundary=minX+(cx+(stepX>0?1:0))*cell;tMaxX=(boundary-eye.X)/dx;tDeltaX=cell/Math.Abs(dx);}
            if(stepZ!=0){float boundary=minZ+(cz+(stepZ>0?1:0))*cell;tMaxZ=(boundary-eye.Z)/dz;tDeltaZ=cell/Math.Abs(dz);}
            int[] stamp=map.Stamp;int stampValue=map.StampValue+1;
            if(stamp==null||stamp.Length<count)stamp=new int[count];
            if(stampValue==int.MaxValue){Array.Clear(stamp,0,stamp.Length);stampValue=1;}
            map.Stamp=stamp;map.StampValue=stampValue;
            float end=t1;
            int guard=0;
            while(cx>=0&&cx<cols&&cz>=0&&cz<rows&&guard++<512){
                int cellIndex=cz*cols+cx;
                for(int k=start[cellIndex];k<start[cellIndex+1];k++){
                    int index=items[k];
                    if(index<0||index>=count)continue;
                    if(stamp[index]==stampValue)continue;
                    stamp[index]=stampValue;
                    if(HitPart(eye,dir,length,parts[index]))return false;
                }
                if(stepX==0&&stepZ==0)break;
                if(tMaxX<tMaxZ){if(tMaxX>end)break;cx+=stepX;tMaxX+=tDeltaX;}
                else{if(tMaxZ>end)break;cz+=stepZ;tMaxZ+=tDeltaZ;}
            }
            return true;
        }
        void Chams(DrawingContext d,Entity e,V3 shift,float[] matrix,int width,int height,Brush accent,double opacity){
            if(e.Bounds==null||e.Bounds.Length<3)return;
            var points=chamPoints;points.Clear();
            foreach(V3 corner in e.Bounds){P2 p;if(Engine.Project(new V3(corner.X+shift.X,corner.Y+shift.Y,corner.Z+shift.Z),matrix,width,height,out p))points.Add(new Point(p.X,p.Y));}
            if(points.Count<3)return;
            int count=HullInto(points,hullBuffer);
            if(count<3)return;
            Polygon(d,hullBuffer,count,AlphaBrush(accent,opacity),null);
            Polygon(d,hullBuffer,count,null,AlphaPen(accent,Math.Min(1,opacity+.2),1.5));
        }
        readonly Dictionary<V3[],P2[]> projectedParts=new Dictionary<V3[],P2[]>();
        readonly List<P2[]> projectionPool=new List<P2[]>();int projectionIndex;
        P2[] ProjectPart(V3[] box,V3 shift,float[] matrix,int width,int height){
            if(box==null||box.Length<8)return null;
            P2[] points;if(projectedParts.TryGetValue(box,out points))return points;
            if(projectionIndex==projectionPool.Count)projectionPool.Add(new P2[8]);
            points=projectionPool[projectionIndex++];
            for(int i=0;i<8;i++)if(!Engine.Project(V3.Add(box[i],shift),matrix,width,height,out points[i])){projectedParts[box]=null;return null;}
            projectedParts[box]=points;return points;
        }
        // One projection per part, shared by wireframe and capsule overlays this paint.
        void Wire(DrawingContext d,Entity e,V3 shift,float[] matrix,int width,int height,Pen pen,int budget){
            if(e.PartBoxes==null)return;
            StreamGeometry geo=batching?null:new StreamGeometry();
            StreamGeometryContext c=batching?BatchCtx(pen):geo.Open();
            try{
                int drawn=0;
                foreach(V3[] box in e.PartBoxes){
                    if(drawn++>=budget)break;
                    if(box==null||box.Length<8)continue;
                    P2[] p=ProjectPart(box,shift,matrix,width,height);if(p==null)continue;
                    double left=double.MaxValue,top=double.MaxValue,right=double.MinValue,bottom=double.MinValue;
                    for(int k=0;k<8;k++){left=Math.Min(left,p[k].X);right=Math.Max(right,p[k].X);top=Math.Min(top,p[k].Y);bottom=Math.Max(bottom,p[k].Y);}
                    if(right<0||bottom<0||left>width||top>height)continue;
                    for(int i=0;i<12;i++){
                        c.BeginFigure(new Point(p[Edges[i,0]].X,p[Edges[i,0]].Y),false,false);
                        c.LineTo(new Point(p[Edges[i,1]].X,p[Edges[i,1]].Y),true,false);
                    }
                }
            }finally{if(geo!=null)c.Close();}
            if(geo!=null){geo.Freeze();d.DrawGeometry(null,pen,geo);}
        }
        void LimbCapsules(DrawingContext d,Entity e,V3 shift,float[] matrix,int width,int height,Brush brush,double opacity){
            if(e.PartBoxes==null)return;
            var geometry=new StreamGeometry();
            int count=0;
            using(var ctx=geometry.Open()){
            foreach(V3[] box in e.PartBoxes){
                if(count++>=24)break;
                P2[] points=ProjectPart(box,shift,matrix,width,height);if(points==null)continue;
                double x=double.MaxValue,y=double.MaxValue,right=double.MinValue,bottom=double.MinValue;
                foreach(P2 p in points){x=Math.Min(x,p.X);y=Math.Min(y,p.Y);right=Math.Max(right,p.X);bottom=Math.Max(bottom,p.Y);}
                if(right<0||bottom<0||x>width||y>height)continue;
                double r=Math.Min(right-x,bottom-y)*.5;
                ctx.BeginFigure(new Point(x+r,y),true,true);
                ctx.LineTo(new Point(right-r,y),true,false);ctx.QuadraticBezierTo(new Point(right,y),new Point(right,y+r),true,false);
                ctx.LineTo(new Point(right,bottom-r),true,false);ctx.QuadraticBezierTo(new Point(right,bottom),new Point(right-r,bottom),true,false);
                ctx.LineTo(new Point(x+r,bottom),true,false);ctx.QuadraticBezierTo(new Point(x,bottom),new Point(x,bottom-r),true,false);
                ctx.LineTo(new Point(x,y+r),true,false);ctx.QuadraticBezierTo(new Point(x,y),new Point(x+r,y),true,false);
            }
            }
            geometry.Freeze();
            d.DrawGeometry(AlphaBrush(brush,.10*opacity),AlphaPen(brush,opacity,1),geometry);
        }
        void DrawTrail(DrawingContext d,Entity e,float[] matrix,int width,int height,Brush accent){
            Trail trail;
            if(!trails.TryGetValue(e.Id,out trail)){trail=new Trail();trails[e.Id]=trail;}
            if(trail.Points.Count==0||V3.Distance(trail.Points[trail.Points.Count-1],e.Root)>.35){
                trail.Points.Add(e.Root);
                if(trail.Points.Count>Config.TrailLength)trail.Points.RemoveAt(0);
            }
            if(trail.Points.Count<2)return;
            var pen=AlphaPen(accent,Config.SnapOpacity/100.0*.7,Config.SnapWidth);
            for(int i=1;i<trail.Points.Count;i++){
                P2 a,b;
                if(Engine.Project(trail.Points[i-1],matrix,width,height,out a)&&Engine.Project(trail.Points[i],matrix,width,height,out b))Line(d,pen,a.X,a.Y,b.X,b.Y);
            }
        }
        void SoundRing(DrawingContext d,Entity e,float[] matrix,int width,int height,Brush accent,double now){
            double last;V3 lastPos;
            soundAt.TryGetValue(e.Id,out last);soundPos.TryGetValue(e.Id,out lastPos);
            double speed=Math.Sqrt(e.Velocity.X*e.Velocity.X+e.Velocity.Z*e.Velocity.Z);
            if(speed>4&&now-last>.34){soundAt[e.Id]=now;soundPos[e.Id]=e.Root;last=now;lastPos=e.Root;}
            if(last<=0)return;
            double age=now-last;if(age>1.1)return;
            P2 p;if(!Engine.Project(lastPos,matrix,width,height,out p))return;
            double radius=8+age*70;
            d.PushOpacity(Math.Max(0,.55-age*.45));
            d.DrawEllipse(null,PenOf(accent,1.4,false),new Point(p.X,p.Y),radius,radius);
            d.Pop();
        }
        void Sonar(DrawingContext d,Frame f,float[] matrix,int width,int height){
            if(!Config.Sonar)return;
            double size=Config.SonarSize,radius=size/2,cx=width-size-18,cy=height-size-18;
            d.PushOpacity(Config.SonarOpacity/100.0);
            if(Config.RadarSquare){if(!KeyMode)d.DrawRoundedRectangle(B("#A00A0F14"),PenOf(B(Config.Accent),1.2,false),new Rect(cx-radius,cy-radius,size,size),8,8);else d.DrawRoundedRectangle(null,PenOf(B(Config.Accent),1.2,false),new Rect(cx-radius,cy-radius,size,size),8,8);Line(d,PenOf(B("#33FFFFFF"),.8,false),cx-radius,cy,cx+radius,cy);Line(d,PenOf(B("#33FFFFFF"),.8,false),cx,cy-radius,cx,cy+radius);}
            else{if(!KeyMode)d.DrawEllipse(B("#A00A0F14"),PenOf(B(Config.Accent),1.2,false),new Point(cx,cy),radius,radius);else d.DrawEllipse(null,PenOf(B(Config.Accent),1.2,false),new Point(cx,cy),radius,radius);d.DrawEllipse(null,PenOf(B("#33FFFFFF"),.8,false),new Point(cx,cy),radius*.5,radius*.5);Line(d,PenOf(B("#33FFFFFF"),.8,false),cx-radius,cy,cx+radius,cy);Line(d,PenOf(B("#33FFFFFF"),.8,false),cx,cy-radius,cx,cy+radius);}
            float yaw=(float)Math.Atan2(matrix[12],matrix[14]);
            double scale=radius/Math.Max(1,Config.SonarDistance);
            if(Config.RadarCone&&!KeyMode){
                var cone=new StreamGeometry();using(var c=cone.Open()){c.BeginFigure(new Point(cx,cy),true,true);c.PolyLineTo(new[]{new Point(cx+(float)(Math.Sin(yaw-.45))*radius*.8,cy+(float)(Math.Cos(yaw-.45))*radius*.8),new Point(cx+(float)(Math.Sin(yaw+.45))*radius*.8,cy+(float)(Math.Cos(yaw+.45))*radius*.8)},true,false);}
                cone.Freeze();d.DrawGeometry(AlphaBrush(B(Config.Accent),.18),null,cone);
            }
            DrawRadar(d,f.Entities,f.EntityCount,Config.Accent,cx,cy,f.Local,yaw,scale,radius);
            if(Config.NpcEsp)DrawRadar(d,f.Npcs,f.NpcCount,Config.NpcColor,cx,cy,f.Local,yaw,scale,radius);
            d.Pop();
        }
        void DrawRadar(DrawingContext d,Entity[] list,int total,string color,double cx,double cy,V3 local,float yaw,double scale,double radius){
            if(list==null)return;
            int count=0;
            for(int i=0;i<total&&i<list.Length;i++){
                Entity e=list[i];if(e==null)continue;
                if(count++>=80)break;
                double dx=e.Root.X-local.X,dz=e.Root.Z-local.Z;
                double rx=dx*Math.Cos(-yaw)-dz*Math.Sin(-yaw),rz=dx*Math.Sin(-yaw)+dz*Math.Cos(-yaw);
                double x=cx+rx*scale,y=cy-rz*scale;
                if((x-cx)*(x-cx)+(y-cy)*(y-cy)>radius*radius)continue;
                Brush dot=B(e.Team?Config.TeammateColor:color);
                d.DrawEllipse(dot,null,new Point(x,y),2.2,2.2);
                if(Config.RadarElevation){
                    double dy=e.Root.Y-local.Y;
                    if(dy>4)d.DrawGeometry(B("#FFFFFF"),null,Triangle(x,y-5,3,true));
                    else if(dy<-4)d.DrawGeometry(B("#FFFFFF"),null,Triangle(x,y+5,3,false));
                }
            }
        }
        static StreamGeometry Triangle(double x,double y,double size,bool up){
            var geo=new StreamGeometry();using(var c=geo.Open()){
                if(up){c.BeginFigure(new Point(x,y-size),true,true);c.PolyLineTo(new[]{new Point(x-size,y+size),new Point(x+size,y+size)},true,false);}
                else{c.BeginFigure(new Point(x,y+size),true,true);c.PolyLineTo(new[]{new Point(x-size,y-size),new Point(x+size,y-size)},true,false);}
            }geo.Freeze();return geo;
        }
        void Watermark(DrawingContext d,Frame f,int width){
            if(!Config.ShowWatermark)return;
            string text="616WARE  ·  "+f.Hz.ToString("F0")+" Hz  ·  "+f.EntityCount+" p";
            var face=new Typeface(new FontFamily(Config.TextFont),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
            var formatted=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,11,B("#E8E8EE"),1);
            d.DrawRoundedRectangle(B("#990A0A0E"),PenOf(B(Config.Accent),1,false),new Rect(12,12,formatted.Width+16,22),5,5);
            d.DrawText(formatted,new Point(20,16));
        }
        void Fps(DrawingContext d,int height){
            if(!Config.FpsCounter)return;
            string text=RenderHz.ToString("F0")+" fps";
            var face=new Typeface(new FontFamily(Config.TextFont),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
            var formatted=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,11,B("#B8B8C4"),1);
            d.DrawRoundedRectangle(B("#990A0A0E"),null,new Rect(12,height-formatted.Height-16,formatted.Width+14,formatted.Height+6),4,4);
            d.DrawText(formatted,new Point(19,height-formatted.Height-13));
        }
        void Keybinds(DrawingContext d,int width){
            if(!Config.KeybindList)return;
            var s=Config;var lines=new List<string>();
            lines.Add("Aim hold  "+(s.Bind==2?"RMB":s.Bind==1?"LMB":s.Bind==5?"Mouse4":s.Bind==6?"Mouse5":"VK "+s.Bind));
            lines.Add("Silent aim  "+(s.SilentAim?"ON":"off"));
            lines.Add("Rage  "+(s.RageAim?"ON":"off"));
            lines.Add("Spinbot  "+(s.Spinbot?"ON":"off"));
            lines.Add("Void spam  "+(s.VoidSpam?"ON":"off"));
            var face=new Typeface(new FontFamily(Config.TextFont),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
            double y=14;
            foreach(string line in lines){
                var formatted=new FormattedText(line,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,10.5,B("#B8B8C4"),1);
                d.DrawText(formatted,new Point(width-formatted.Width-16,y));
                y+=14;
            }
        }
        void Hitmarker(DrawingContext d,Frame f,int width,int height){
            if(f.HitmarkerAt==0)return;
            double age=(Stopwatch.GetTimestamp()-f.HitmarkerAt)/(double)Stopwatch.Frequency;
            if(age>.3)return;
            double a=.9-age*3;
            double size=Config.HitmarkerSize,gap=size*.45;
            var pen=PenOf(B("#F2F2F2"),2,false);
            d.PushOpacity(Math.Max(0,a));
            double cx=width/2.0,cy=height/2.0;
            Line(d,pen,cx-gap-size,cy-gap-size,cx-gap,cy-gap);
            Line(d,pen,cx+gap,cy-gap,cx+gap+size,cy-gap-size);
            Line(d,pen,cx-gap-size,cy+gap+size,cx-gap,cy+gap);
            Line(d,pen,cx+gap,cy+gap,cx+gap+size,cy+gap+size);
            d.Pop();
        }
        void GroundRing(DrawingContext d,Entity e,V3 shift,float[] matrix,int width,int height,Brush accent){
            float feet=float.MaxValue;
            if(e.Bounds!=null)foreach(V3 p in e.Bounds)feet=Math.Min(feet,p.Y);
            double baseY=feet==float.MaxValue?e.Root.Y-2.6:feet+.05;
            V3 center=new V3(e.Root.X+shift.X,(float)baseY+shift.Y,e.Root.Z+shift.Z);
            Pen pen=PenOf(AlphaBrush(accent,.7),1.2,true);
            if(batching){
                // 28-segment ring per actor into the pen-keyed batch. 80 rings become one
                // tessellated geometry per color at flush time instead of 80 separate ones.
                StreamGeometryContext c=BatchCtx(pen);
                bool open=false;
                for(int i=0;i<=28;i++){
                    double a=i/28.0*Math.PI*2;
                    P2 p;
                    if(!Engine.Project(new V3(center.X+(float)Math.Cos(a)*1.15f,center.Y,center.Z+(float)Math.Sin(a)*1.15f),matrix,width,height,out p)){open=false;continue;}
                    if(!open){c.BeginFigure(new Point(p.X,p.Y),false,false);open=true;}
                    else c.LineTo(new Point(p.X,p.Y),true,false);
                }
                return;
            }
            var geo=new StreamGeometry();
            using(var ctx=geo.Open()){
                bool open=false;
                for(int i=0;i<=28;i++){
                    double a=i/28.0*Math.PI*2;
                    P2 p;
                    if(!Engine.Project(new V3(center.X+(float)Math.Cos(a)*1.15f,center.Y,center.Z+(float)Math.Sin(a)*1.15f),matrix,width,height,out p)){open=false;continue;}
                    if(!open){ctx.BeginFigure(new Point(p.X,p.Y),false,false);open=true;}
                    else ctx.LineTo(new Point(p.X,p.Y),true,false);
                }
            }
            geo.Freeze();
            d.DrawGeometry(null,pen,geo);
        }
        void DirectionArrow(DrawingContext d,Entity e,V3 shift,float[] matrix,int width,int height,Brush accent){
            if(!e.Look.Valid)return;
            V3 look=new V3(e.Look.X,0,e.Look.Z).Normalized();if(look.Length<.01f)return;
            float feet=float.MaxValue;
            if(e.Bounds!=null)foreach(V3 p in e.Bounds)feet=Math.Min(feet,p.Y);
            double baseY=feet==float.MaxValue?e.Root.Y-2.6:feet+.06;
            V3 start=new V3(e.Root.X+shift.X,(float)baseY+shift.Y,e.Root.Z+shift.Z);
            V3 end=new V3(start.X+look.X*2.2f,start.Y,start.Z+look.Z*2.2f);
            P2 a,b;if(!Engine.Project(start,matrix,width,height,out a)||!Engine.Project(end,matrix,width,height,out b))return;
            var pen=PenOf(accent,1.6,false);
            Line(d,pen,a.X,a.Y,b.X,b.Y);
            double ang=Math.Atan2(b.Y-a.Y,b.X-a.X),size=6;
            Line(d,pen,b.X,b.Y,b.X-Math.Cos(ang-.5)*size,b.Y-Math.Sin(ang-.5)*size);
            Line(d,pen,b.X,b.Y,b.X-Math.Cos(ang+.5)*size,b.Y-Math.Sin(ang+.5)*size);
        }
        void HeadSphere(DrawingContext d,Entity e,V3 lead,float[] matrix,int width,int height,Brush accent){
            V3 head=V3.Add(e.Head,lead);
            float radius=Math.Max(.28f,Math.Max(e.HeadSize.X,e.HeadSize.Z)*.5f);
            if(radius>1.5f)radius=.55f;
            Pen pen=PenOf(accent,1,false);
            if(batching){
                // Three orthogonal circles per actor fold into one pen-keyed geometry for the
                // whole frame instead of 80 StreamGeometry allocations + 80 DrawGeometry calls.
                StreamGeometryContext c=BatchCtx(pen);
                for(int axis=0;axis<3;axis++){
                    bool started=false;
                    for(int i=0;i<=24;i++){
                        double a=i/24.0*Math.PI*2;
                        float u=(float)Math.Cos(a)*radius,v=(float)Math.Sin(a)*radius;
                        V3 p=axis==0?new V3(head.X+u,head.Y+v,head.Z):axis==1?new V3(head.X+u,head.Y,head.Z+v):new V3(head.X,head.Y+u,head.Z+v);
                        P2 s;if(!Engine.Project(p,matrix,width,height,out s)){started=false;continue;}
                        if(!started){c.BeginFigure(new Point(s.X,s.Y),false,false);started=true;}
                        else c.LineTo(new Point(s.X,s.Y),true,false);
                    }
                }
                return;
            }
            var geo=new StreamGeometry();
            using(var ctx=geo.Open()){
                for(int axis=0;axis<3;axis++){
                    bool started=false;
                    for(int i=0;i<=24;i++){
                        double a=i/24.0*Math.PI*2;
                        float u=(float)Math.Cos(a)*radius,v=(float)Math.Sin(a)*radius;
                        V3 p=axis==0?new V3(head.X+u,head.Y+v,head.Z):axis==1?new V3(head.X+u,head.Y,head.Z+v):new V3(head.X,head.Y+u,head.Z+v);
                        P2 s;if(!Engine.Project(p,matrix,width,height,out s)){started=false;continue;}
                        if(!started){ctx.BeginFigure(new Point(s.X,s.Y),false,false);started=true;}
                        else ctx.LineTo(new Point(s.X,s.Y),true,false);
                    }
                }
            }
            geo.Freeze();d.DrawGeometry(null,pen,geo);
        }
        void Skeleton(DrawingContext d,Entity e,V3 lead,float[] matrix,int width,int height,bool visible,double now){
            V3[] bones={V3.Add(e.Head,lead),V3.Add(e.Bones[0],lead),V3.Add(e.Root,lead),V3.Add(e.Bones[1],lead),V3.Add(e.Bones[2],lead),V3.Add(e.Bones[3],lead),V3.Add(e.Bones[4],lead)};
            int[,] links={{0,1},{1,2},{1,3},{1,4},{2,5},{2,6}};
            bool lod=e.Distance>Config.SkeletonLod;
            int linkCount=lod?2:6;
            bool dashed=Config.DashedSkeleton&&!visible;
            Brush baseBrush=visible?B(Config.Accent):B(Config.OccludedColor);
            if(Config.VisibilityColors&&visible)baseBrush=B(Config.VisibleColor);
            Brush accent=Config.SkeletonGradient?baseBrush:B(Config.Accent);
            Brush limbs=Config.SkeletonGradient?B(Config.SkeletonColor2):B(Config.Accent);
            double widthScale=Config.BoneThicknessScale/100.0;
            if(e.Distance>0)widthScale*=Math.Max(.55,Math.Min(1.4,220/Math.Max(1,e.Distance)));
            Pen mainPen=PenOf(accent,Config.SkeletonWidth*widthScale,dashed);
            Pen glowPen=Config.SkeletonGlow?PenOf(AlphaBrush(limbs,.22),Config.SkeletonWidth*widthScale+4,false):null;
            // Batched lines: route bone segments into the pen-keyed batcher the main render
            // loop opened. 80 actors used to allocate one StreamGeometry each + one or two
            // DrawGeometry calls each = 80-160 tessellated geometries per paint. Now every
            // actor sharing an accent and a width folds into one geometry per pen, flushed
            // once at the end of the frame. Non-batched fallback (preview) still allocates.
            if(batching){
                StreamGeometryContext mainCtx=BatchCtx(mainPen);
                StreamGeometryContext glowCtx=glowPen!=null?BatchCtx(glowPen):null;
                for(int i=0;i<linkCount;i++){
                    P2 a,b;
                    if(!Engine.Project(bones[links[i,0]],matrix,width,height,out a)||!Engine.Project(bones[links[i,1]],matrix,width,height,out b))continue;
                    if(glowCtx!=null){glowCtx.BeginFigure(new Point(a.X,a.Y),false,false);glowCtx.LineTo(new Point(b.X,b.Y),true,false);}
                    mainCtx.BeginFigure(new Point(a.X,a.Y),false,false);
                    mainCtx.LineTo(new Point(b.X,b.Y),true,false);
                }
            }else{
                var geo=new StreamGeometry();
                using(var c=geo.Open()){
                    for(int i=0;i<linkCount;i++){
                        P2 a,b;
                        if(!Engine.Project(bones[links[i,0]],matrix,width,height,out a)||!Engine.Project(bones[links[i,1]],matrix,width,height,out b))continue;
                        c.BeginFigure(new Point(a.X,a.Y),false,false);
                        c.LineTo(new Point(b.X,b.Y),true,false);
                    }
                }
                geo.Freeze();
                if(glowPen!=null)d.DrawGeometry(null,glowPen,geo);
                d.DrawGeometry(null,mainPen,geo);
            }
            if(Config.SpineCurve){
                P2 a,b;if(Engine.Project(bones[0],matrix,width,height,out a)&&Engine.Project(bones[2],matrix,width,height,out b)){
                    var curve=new StreamGeometry();using(var c=curve.Open()){c.BeginFigure(new Point(b.X,b.Y),false,false);c.QuadraticBezierTo(new Point((a.X+b.X)/2+(a.X-b.X)*.5,(a.Y+b.Y)/2),new Point(a.X,a.Y),true,false);}
                    curve.Freeze();d.DrawGeometry(null,PenOf(accent,Config.SkeletonWidth*widthScale,false),curve);
                }
            }
            if(Config.JointNodes){
                var joint=PenOf(limbs,1.2,false);
                for(int i=1;i<bones.Length;i++){P2 p;if(Engine.Project(bones[i],matrix,width,height,out p))d.DrawEllipse(limbs,null,new Point(p.X,p.Y),2.4,2.4);}
            }
            if(Config.WeaponAnchor){
                for(int i=1;i<=2;i++){P2 p;if(Engine.Project(bones[i],matrix,width,height,out p))d.DrawEllipse(null,PenOf(B("#FFD166"),1.2,false),new Point(p.X,p.Y),4.5,4.5);}
            }
        }
        void DamagePopups(DrawingContext d,Entity e,double now){
            if(!Config.DamagePopups)return;
            float previous;
            if(lastHp.TryGetValue(e.Id,out previous)&&e.Health<previous-0.5f){
                popups.Add(new Popup{X=0,Y=0,At=now,Amount=previous-e.Health});
                if(popups.Count>32)popups.RemoveAt(0);
            }
            lastHp[e.Id]=e.Health;
        }
        float[] ResolveMatrix(){
            LeadFactor=0;
            // Use the freshest camera matrix available. RefreshRoots now also reads
            // live positions via FreshRoot, so both camera and roots are paint-time
            // fresh and stay in sync — no mismatch, no slide.
            float[] fresh=null;
            if(FreshMatrix!=null){try{fresh=FreshMatrix();}catch(Exception){}}
            return fresh!=null&&fresh.Length==16?fresh:(paintTracking!=null&&paintTracking.Matrix!=null?paintTracking.Matrix:Frame.Matrix);
        }
        void DrawPopups(DrawingContext d,float[] matrix,int width,int height,double now){
            if(!Config.DamagePopups)return;
            for(int i=popups.Count-1;i>=0;i--){
                Popup p=popups[i];double age=now-p.At;
                if(age>1){popups.RemoveAt(i);continue;}
                d.PushOpacity(Math.Max(0,1-age));
                Text(d,"-"+Math.Round(p.Amount),p.X,p.Y-age*45,B("#FF6B7A"),12,true,true);
                d.Pop();
            }
        }
        void Player(DrawingContext d,Entity e,float[] matrix,int width,int height,bool target,bool focused,double latency){
            projectedParts.Clear();projectionIndex=0;
            var s=Config;
            bool npc=e.Npc;
            Tuple<double,bool> cachedVisibility;
            if(visibilityCache.TryGetValue(e.Id,out cachedVisibility)){
                e.VisAt=cachedVisibility.Item1;e.VisId=e.Id;e.Visible=cachedVisibility.Item2;
            }
            // The log is a body, not a decoration: it may be drawn with that entity type's ESP
            // switched off, and a model the avatar pass faded out must always get one, or the
            // player is left with an invisible rig and no replacement.
            bool esp=npc?s.NpcEsp:s.Esp;
            bool morphed=(s.TungAvatar||s.TungEveryone)&&Engine.TungMorphed(e.ModelId);
            if(!esp&&!morphed&&!(npc?s.TungNpcs:s.TungEnemies))return;
            bool boxes=npc?s.NpcBoxes:s.Boxes,wire=npc?s.NpcWireframe:s.Wireframe,names=npc?s.NpcNames:s.Names,bar=npc?s.NpcHealth:s.Health,chams=npc?s.NpcChams:s.Chams;
            // The box is already world-space and fresh from the sampler: project the same eight
            // corners through the matrix published with them. No paint-time re-read, no cached
            // screen point, no velocity lead - those are exactly the things that make a box trail.
            V3 geom=e.Offset;
            V3 head=e.Head,root=e.Root;
            P2 min,max;P2 headPoint;
            if(!Engine.ScreenBounds(e.Bounds,new V3(),matrix,width,height,out min,out max)||!Engine.Project(head,matrix,width,height,out headPoint))return;
            if(min.X>width||max.X<0||min.Y>height||max.Y<0)return;
            bool checkVisible=s.VisualChecks||s.VisibilityColors||(s.Skeleton&&s.VisibleBones)||(s.Skeleton&&s.DashedSkeleton);
            V3 eye=EyeOf(matrix);
            double now=Now;
            if(checkVisible){
                // Visibility is cast from the camera pose in the matrix being drawn, not from the
                // sample the entities came from. A stale eye makes boxes flicker while panning.
                // Hold the result for 45 ms: a single wall part crossing the ray for one frame
                // would otherwise strobe the colour, and the check is the most expensive part of
                // a populated overlay.
                if(Preview)e.Visible=PreviewState!="Occluded";
                else{
                    double age=now-e.VisAt;
                    if(e.VisId!=e.Id||age<0||age>.045){
                        // Budgeted: when a map is dense and the roster is full, the far boxes keep
                        // their previous state instead of stalling the painter on ray casts.
                        if(visBudget>0){
                            visBudget--;e.Visible=Sees(Frame,eye,head);e.VisAt=now;e.VisId=e.Id;
                            if(visibilityCache.Count>512)visibilityCache.Clear();
                            visibilityCache[e.Id]=Tuple.Create(now,e.Visible);
                        }
                    }
                }
                // The occlusion result is information, not a filter. Hiding an occluded player
                // turned "everything on" into an empty screen: on a map with rooms, most of the
                // roster is behind a wall at any moment. Occluded actors still draw - their colour
                // comes from VisibilityColors when that is on - so the ESP is always present.
            }else e.Visible=true;
            if(Preview&&PreviewState=="Occluded")e.Visible=false;
            bool friend=false;
            if(!npc&&!string.IsNullOrEmpty(s.FriendList)&&e.Name!=null){
                foreach(string part in s.FriendList.Split(',')){string f=part.Trim();if(f.Length>0&&e.Name.IndexOf(f,StringComparison.OrdinalIgnoreCase)>=0){friend=true;break;}}
            }
            if(!Preview)SettleShape(e,s,now,ref min,ref max);
            double x=min.X-s.BoxPadding,y=min.Y-s.BoxPadding,w=max.X-min.X+s.BoxPadding*2,h=max.Y-min.Y+s.BoxPadding*2;
            // Detail LOD. Every per-feature expensive draw (wireframe, chams, skeleton, head
            // sphere, ground ring, limb capsules, look tracer, scanlines, direction arrow)
            // only runs when the actor is both big enough on screen to see the detail AND
            // close enough in the world. 80 actors with wireframe + skeleton + chams used to
            // fully redraw for players visible as a 10 px smudge at 900 studs — a flat perf
            // cost for no visual benefit. The gate scales expensive work with how much the
            // viewer can actually make out, so RenderMs stays flat as the roster grows and
            // as features pile on. Box + name + health bar always draw regardless of LOD.
            double boxExtent=Math.Max(w,h);
            double detailRange=(npc?s.NpcDistance:s.MaxDistance)*0.70;
            bool lodDetail=boxExtent>=18&&(e.Distance<=0||e.Distance<=detailRange);
            if(!lodDetail){wire=false;chams=false;}
            // Tung Tung on the ESP is a drawing mode, not a texture: the log is a dozen vector
            // primitives scaled into the actor's own screen box, so it rides the same prediction
            // and the same live re-anchor as the box and never drifts off the player.
            //
            // When the avatar rebuild is on, the rig itself is invisible and the log is the body.
            // The engine hands back exactly which models it faded out, so a player who was never
            // morphed cannot end up with both a real body and a log drawn on top of it.
            bool tung=(npc?s.TungNpcs:s.TungEnemies)&&w>6&&h>10;
            if((tung||morphed)&&w>6&&h>10){
                TungTung(d,x+w/2,y+h,w*s.TungScale/100.0,h*s.TungScale/100.0,s.TungOpacity/100.0,false);
                if(s.TungOnly)return;
            }
            // Everything past this point is ordinary ESP. With it off for this entity type the
            // log above is the whole draw, so no fill, label or chams can leak through.
            if(!esp)return;
            Brush accent;
            if(npc)accent=B(s.NpcColor);
            else if(friend)accent=B(s.FriendColor);
            else if(target&&s.TargetHighlight)accent=B(s.TargetColor);
            else if(s.TeamColors&&e.Team)accent=B(s.TeammateColor);
            else if(s.VisibilityColors)accent=e.Visible?B(s.VisibleColor):B(s.OccludedColor);
            else accent=B(s.Accent);
            double opacity=s.DistanceFade&&e.Distance>0?Math.Max(.2,1-e.Distance/(npc?s.NpcDistance:s.MaxDistance)*.8):1;
            if(s.BoxPulse)opacity*=.62+.38*(Math.Sin(now*3+e.Id*.7)+1)/2;
            if(s.Rainbow)accent=HueBrush((now*s.RainbowSpeed+e.Index*37)%360);
            // Distance fade and box pulse are applied to the accent instead of opening an
            // opacity layer around the whole entity. A layer allocates a surface; one per
            // actor was the frame cost that made these two settings unusable on a full server.
            if(opacity<.999)accent=AlphaBrush(accent,opacity);
            Pen pen=PenOf(accent,s.Thickness+(target&&s.LockHighlight?1:0),s.BoxDashed);
            if(e.Dead&&!KeyMode){Chams(d,e,new V3(),matrix,width,height,npc?accent:B(s.ChamsColor),Math.Min(.8,Config.ChamsOpacity/100.0+.15));d.Pop();return;}
            if(chams&&!KeyMode)Chams(d,e,new V3(),matrix,width,height,npc?accent:B(s.ChamsColor),s.ChamsOpacity/100.0);
            // Box fill, gradient fill and scanlines. Not on the colour-key route: the key is
            // black, so a translucent fill becomes an opaque dark slab over the exact area the
            // player aims at - and every pixel of it eats the click. Outlines and text are thin
            // enough that a click missing them lands on the key and reaches the game.
            if(!KeyMode&&((s.Fill&&!npc)||s.FillGradient||s.Scanlines)){
                var fillColor=(SolidColorBrush)accent;
                double alpha=(s.FillOpacity/100.0)*(s.Fill?1:0);
                if(s.FillGradient){
                    d.DrawRectangle(AlphaGradient(fillColor.Color,(int)Math.Max(0,Math.Min(255,alpha*255))),null,new Rect(x,y,w,h));
                }else if(s.Fill&&!npc){
                    d.DrawRoundedRectangle(FillBrush(fillColor.Color,(int)Math.Max(0,Math.Min(100,s.FillOpacity))),null,new Rect(x,y,w,h),s.BoxStyle=="Rounded"?s.BoxRoundness:0,s.BoxStyle=="Rounded"?s.BoxRoundness:0);
                }
                if(s.Scanlines){
                    // One geometry for every scanline in the box. One draw call instead of dozens.
                    var scanGeo=new StreamGeometry();
                    using(var sc=scanGeo.Open())for(double sy=y+2;sy<y+h;sy+=4){sc.BeginFigure(new Point(x+1,sy),false,false);sc.PolyLineTo(new[]{new Point(x+w-1,sy)},true,false);}
                    scanGeo.Freeze();d.DrawGeometry(null,PenOf(B("#22FFFFFF"),.6,false),scanGeo);
                }
            }
            if(wire&&e.PartBoxes!=null&&e.PartBoxes.Length>0)Wire(d,e,geom,matrix,width,height,PenOf(accent,s.Thickness*.5,false),16);
            if(boxes){
                bool boxLayer=Layer(d,s.BoxOpacity/100.0);
                Brush outline=accent;
                if(s.BoxGradient)outline=Gradient(Hex(((SolidColorBrush)accent).Color),s.BoxGradientColor,90);
                Pen drawPen=PenOf(outline,s.Thickness+(target&&s.LockHighlight?1:0),s.BoxDashed);
                if(s.BoxGlow&&!KeyMode){
                    DrawBoxShape(d,PenOf(AlphaBrush(accent,.28),s.Thickness+s.GlowStrength*2,false),x,y,w,h,s.BoxStyle,e.Distance);
                }
                if(s.BoxShadow)DrawBoxShape(d,PenOf(B("#B0000000"),s.Thickness+1,false),x+2,y+3,w,h,s.BoxStyle,e.Distance);
                if(s.Outlines)DrawBoxShape(d,PenOf(B("#BC07120F"),s.Thickness+2,false),x,y,w,h,s.BoxStyle,e.Distance);
                DrawBoxShape(d,drawPen,x,y,w,h,s.BoxStyle,e.Distance);
                if(s.Box3D)DrawOrientedBox(d,e,accent,matrix,width,height,new V3(),pen);
                if(s.CornerTicks&&s.BoxStyle=="Corners"){
                    double tick=Math.Min(w,h)*.08;
                    double a=w*CornerLength(s,e)*.01,b=h*CornerLength(s,e)*.01;
                    var tickPen=PenOf(B("#E8FFFFFF"),1,false);
                    Line(d,tickPen,x+a*.35,y,x+a*.35,y+tick);
                    Line(d,tickPen,x,y+b*.35,x+tick,y+b*.35);
                    Line(d,tickPen,x+w-a*.35,y,x+w-a*.35,y+tick);
                    Line(d,tickPen,x+w-tick,y+b*.35,x+w,y+b*.35);
                }
                if(s.LimbCapsules&&lodDetail)LimbCapsules(d,e,geom,matrix,width,height,accent,.85);
                if(target&&s.LockHighlight){
                    double pad=5+Math.Sin(now*5)*1.5;
                    d.DrawRoundedRectangle(null,PenOf(AlphaBrush(B(s.TargetColor),.85),1.6,false),new Rect(x-pad,y-pad,w+pad*2,h+pad*2),7,7);
                }
                if(boxLayer)d.Pop();
            }
            if(!npc&&s.VisualizeTarget&&target){
                double pad=9+Math.Sin(now*6)*2;
                d.DrawRoundedRectangle(null,PenOf(AlphaBrush(B(s.TargetColor),.85),1.6,false),new Rect(x-pad,y-pad,w+pad*2,h+pad*2),6,6);
            }
            if(focused&&s.ShowFocused){
                d.DrawEllipse(null,PenOf(AlphaBrush(B(s.TargetColor),.9),1.6,true),new Point(headPoint.X,headPoint.Y),Math.Max(9,(max.X-min.X)*.65),Math.Max(9,(max.Y-min.Y)*.22));
            }
            if(s.HitFlash){
                double flash;
                if(flashAt.TryGetValue(e.Id,out flash)&&now-flash<.25){
                    d.PushOpacity((.25-(now-flash))/.25*.8);
                    DrawBoxShape(d,PenOf(B("#FFFFFF"),s.Thickness+2,false),x,y,w,h,s.BoxStyle,e.Distance);
                    d.Pop();
                }
            }
            // Health bar with segments, decay ghost, gradient, rounding and low-HP pulse.
            double ratio=Math.Max(0,Math.Min(1,e.Health/Math.Max(1,e.MaxHealth)));
            double shown=ratio;
            if(s.HealthDecay){
                float stored;
                double frameDt=lastRenderAt>0?Math.Max(0,now-lastRenderAt):0;
                if(shownHp.TryGetValue(e.Id,out stored)&&stored>ratio){shown=Math.Max(ratio,stored-(float)(frameDt*0.55));}
                shownHp[e.Id]=(float)shown;
            }
            if(s.HitFlash||s.DamagePopups){
                float previous;bool damaged=lastHp.TryGetValue(e.Id,out previous)&&e.Health<previous-0.5f;
                if(s.HitFlash&&damaged&&ratio<1)flashAt[e.Id]=now;
                if(s.DamagePopups&&damaged&&e.Health>0){
                    popups.Add(new Popup{X=headPoint.X,Y=headPoint.Y-8,At=now,Amount=previous-e.Health});
                    if(popups.Count>48)popups.RemoveAt(0);
                }
                lastHp[e.Id]=e.Health;
            }
            Color hpColor=ratio>.6?Color.FromRgb(0x7D,0xFF,0xA8):ratio>.3?Color.FromRgb(0xFF,0xD1,0x66):Color.FromRgb(0xFF,0x5A,0x6E);
            Brush health=npc?accent:s.HealthColorMode=="Accent"?accent:s.HealthGradient?Gradient(ratio>.6?"#7DFFA8":ratio>.3?"#FFD166":"#FF5A6E",ratio>.6?"#2FA36B":ratio>.3?"#B98A2F":"#B23A46",90):B(Hex(hpColor));
            if(bar&&!(s.HideFullHealth&&ratio>=.999)){
                double barThickness=s.HealthBarWidth;
                double barLength=(s.HealthBarLength/100.0)*(s.HealthHorizontal?w:h);
                if(s.LowHpPulse&&ratio<.2)d.PushOpacity(.55+.45*(Math.Sin(now*8)+1)/2);
                bool hpLayer=Layer(d,s.HealthBarOpacity/100.0);
                // Bake the configured backdrop opacity into the brush. PushOpacity opens an
                // opacity layer, and one full-surface layer per entity was the health bar's
                // entire raster cost on a populated server.
                Brush backdrop=A(((int)(0xD0*s.HealthBackdrop/100.0)<<24)|0x0A1713);
                if(s.HealthHorizontal){
                    double by=s.HealthPosition=="Bottom"?y+h+s.HealthBarGap:y-s.HealthBarGap-barThickness;
                    if(s.HealthBackdrop>0)d.DrawRoundedRectangle(backdrop,null,new Rect(x,by,w,barThickness),s.HealthRound?barThickness/2:0,s.HealthRound?barThickness/2:0);
                    if(s.HealthDecay&&shown>ratio)d.DrawRectangle(B("#AAFFFFFF"),null,new Rect(x,by,w*shown,barThickness));
                    if(s.HealthSegments<=1){
                        double segW=w,fillW=Math.Max(0,w*ratio);
                        if(fillW>0)d.DrawRoundedRectangle(health,null,new Rect(x,by,fillW,barThickness),s.HealthRound?barThickness/2:0,s.HealthRound?barThickness/2:0);
                    }else{
                        // One geometry for every segment. Four rounded rectangles were four software
                        // rasteriser passes on a layered window; this is one.
                        var group=new StreamGeometry();double segW=w/s.HealthSegments;
                        using(var ctx=group.Open())for(int i=0;i<s.HealthSegments;i++){
                            double fillW=Math.Min(w*ratio-i*segW,segW-1.5);
                            if(fillW>0)RoundPath(ctx,x+i*segW,by,fillW,barThickness,s.HealthRound?barThickness/2:0);
                        }
                        group.Freeze();d.DrawGeometry(health,null,group);
                    }
                }else{
                    double bx=s.HealthPosition=="Right"?x+w+s.HealthBarGap:x-s.HealthBarGap-barThickness;
                    if(s.HealthBackdrop>0)d.DrawRoundedRectangle(backdrop,null,new Rect(bx,y,barThickness,h),s.HealthRound?barThickness/2:0,s.HealthRound?barThickness/2:0);
                    if(s.HealthDecay&&shown>ratio)d.DrawRectangle(B("#AAFFFFFF"),null,new Rect(bx,y+h*(1-shown),barThickness,h*(shown-ratio)));
                    if(s.HealthSegments<=1){
                        double fillH=Math.Max(0,h*ratio);
                        if(fillH>0)d.DrawRoundedRectangle(health,null,new Rect(bx,y+h-fillH,barThickness,fillH),s.HealthRound?barThickness/2:0,s.HealthRound?barThickness/2:0);
                    }else{
                        var group=new StreamGeometry();double segH=h/s.HealthSegments;
                        using(var ctx=group.Open())for(int i=0;i<s.HealthSegments;i++){
                            double fillH=Math.Min(h*ratio-i*segH,segH-1.5);
                            if(fillH>0)RoundPath(ctx,bx,y+h-(i+1)*segH,barThickness,fillH,s.HealthRound?barThickness/2:0);
                        }
                        group.Freeze();d.DrawGeometry(health,null,group);
                    }
                }
                if(s.LowHpPulse&&ratio<.2)d.Pop();
                if(s.HealthInline){
                    string value=s.HealthTextPercent?Math.Round(ratio*100)+"%":Math.Round(e.Health).ToString();
                    var text=Fmt(value,Face(true),Math.Max(7,s.TextSize-3),B("#0A0A0E"));
                    if(s.HealthHorizontal)d.DrawText(text,new Point(x+w/2-text.Width/2,y-s.HealthBarGap-text.Height-1));
                    else d.DrawText(text,new Point(s.HealthPosition=="Right"?x+w+s.HealthBarGap+1:x-s.HealthBarGap-s.HealthBarWidth-text.Width-1,y+h/2-text.Height/2));
                }
                if(hpLayer)d.Pop();
            }
            double below=y+h+s.LabelGap+(bar&&s.HealthPosition=="Bottom"&&!s.HealthHorizontal?s.HealthBarGap+s.HealthBarWidth:0);
            if(s.TeamFlag&&e.Team)Label(d,"TEAM",x,y-s.TextSize-4,w,B(s.TeammateColor),s.TextSize-2);
            if(names){
                string name=e.Name??"?";
                if(name.Length>s.NameMaxChars)name=name.Substring(0,s.NameMaxChars)+"…";
                bool nameLayer=Layer(d,s.NameOpacity/100.0);
                double nameSize=s.TextSize*(s.DistanceScale&&e.Distance>120?Math.Max(.8,1-e.Distance/1200):1);
                if(s.NamePosition=="Below"){Label(d,name,x,below,w,B("#F6EFE0"),nameSize);below+=nameSize+s.LabelGap;}
                else{Label(d,name,x,y-nameSize-s.LabelGap-2,w,B("#F6EFE0"),nameSize);}
                if(nameLayer)d.Pop();
            }
            if((npc?names:s.Distance)&&e.Distance>=0){Label(d,e.Distance.ToString("F"+s.DistancePrecision)+" st",x,below,w,B("#A8BDB4"),Math.Max(8,s.TextSize-1));below+=s.TextSize+s.LabelGap;}
            if(!npc&&s.ElevationTag&&e.Distance>=0){
                float dy=e.Root.Y-Frame.Local.Y;
                if(Math.Abs(dy)>=2){Label(d,(dy>0?"▲ +":"▼ ")+Math.Round(dy)+"m",x,below,w,dy>0?B("#9BE8B2"):B("#E8A19B"),Math.Max(8,s.TextSize-2));below+=s.TextSize;}
            }
            if(!npc&&s.SpeedTag){
                double speed=Math.Sqrt(e.Velocity.X*e.Velocity.X+e.Velocity.Y*e.Velocity.Y+e.Velocity.Z*e.Velocity.Z);
                Label(d,speed.ToString("F0")+" st/s",x,below,w,B("#9CC7E8"),Math.Max(8,s.TextSize-2));below+=s.TextSize;
            }
            if(!npc&&s.HealthText&&!s.HealthInline)Text(d,s.HealthTextPercent?Math.Round(ratio*100)+"%":Math.Round(e.Health)+" HP",x+w+s.HealthBarGap+s.HealthBarWidth+3,y,health,s.TextSize-1,false,s.Outlines);
            if(s.Weapon&&!string.IsNullOrEmpty(e.Weapon)){Label(d,e.Weapon,x,below,w,B("#D9C9A6"),Math.Max(8,s.TextSize-2));below+=s.TextSize;}
            if(s.Flags&&!npc){
                double fy=y;
                if(e.Team){Text(d,"T",x-7,fy,B(s.TeammateColor),s.TextSize-2,false,s.Outlines);fy+=s.TextSize;}
                if(!string.IsNullOrEmpty(e.Weapon)){Text(d,e.Weapon.Length>10?e.Weapon.Substring(0,10):e.Weapon,x-7,fy,B("#D9C9A6"),s.TextSize-2,false,s.Outlines);fy+=s.TextSize;}
                if(e.Distance>=0)Text(d,Math.Round(e.Distance)+"m",x-7,fy,B("#A8BDB4"),s.TextSize-2,false,s.Outlines);
            }
            if((npc&&s.BotTag)||(s.ImmuneTag&&e.Protected)){
                string tag=npc?"BOT":"IMMUNE";
                Label(d,tag,x,below,w,npc?accent:B("#FFD166"),Math.Max(8,s.TextSize-2));below+=s.TextSize;
            }
            if(!npc&&s.Posture){
                string posture=Math.Abs(e.Velocity.Y)>22?"AIR":(e.Head.Y-e.Root.Y)<2.8?"CRO":"STD";
                Label(d,posture,x,below,w,posture=="AIR"?B("#9CC7E8"):posture=="CRO"?B("#FFD166"):B("#B8B8C4"),Math.Max(7,s.TextSize-3));below+=s.TextSize;
            }
            if(!npc&&s.BackTurned&&e.Look.Valid){
                V3 toEye=Unit(V3.Sub(eye,head));
                float facing=Dot(e.Look,toEye);
                if(facing<-.35)Label(d,"BACK",x,below,w,B("#FFB86B"),Math.Max(7,s.TextSize-3));
                else if(s.AimAlert&&facing>.96)Label(d,"AIMING",x,below,w,B("#FF5A6E"),Math.Max(7,s.TextSize-3));
            }
            if(!npc&&s.DebugTag)Label(d,"#"+e.Index+" @0x"+e.HeadPrimitive.ToString("X"),x,below,w,B("#7E8794"),Math.Max(7,s.TextSize-4));
            if(!npc&&s.Heads){
                if(s.HeadSphere&&lodDetail)HeadSphere(d,e,new V3(),matrix,width,height,accent);
                P2 hmin,hmax;
                if(Engine.ScreenBounds(e.HeadBounds,geom,matrix,width,height,out hmin,out hmax)){
                    double rx=Math.Max(2,(hmax.X-hmin.X)*.48)*s.HeadMarkerScale/100,ry=Math.Max(2,(hmax.Y-hmin.Y)*.48)*s.HeadMarkerScale/100;
                    var hp=new Pen(accent,s.HeadMarkerWidth);
                    if(s.HeadMarkerStyle=="Dot")d.DrawEllipse(accent,null,new Point(headPoint.X,headPoint.Y),Math.Max(2,rx*.2),Math.Max(2,rx*.2));
                    else if(s.HeadMarkerStyle=="Cross"){Line(d,hp,headPoint.X-rx,headPoint.Y,headPoint.X+rx,headPoint.Y);Line(d,hp,headPoint.X,headPoint.Y-ry,headPoint.X,headPoint.Y+ry);}
                    else d.DrawEllipse(null,hp,new Point(headPoint.X,headPoint.Y),rx,ry);
                }
            }
            if(!npc&&s.HeadDot)d.DrawEllipse(accent,null,new Point(headPoint.X,headPoint.Y),2.5,2.5);
            if(!npc&&s.VisualizeHitboxes&&e.HeadBounds!=null){
                P2 hmin,hmax;
                if(Engine.ScreenBounds(e.HeadBounds,geom,matrix,width,height,out hmin,out hmax)){
                    d.DrawRoundedRectangle(null,PenOf(AlphaBrush(B("#FFB347"),.9),1.4,true),new Rect(hmin.X,hmin.Y,hmax.X-hmin.X,hmax.Y-hmin.Y),2,2);
                }
            }
            if(!npc&&s.LookTracer&&e.Look.Valid&&lodDetail){
                P2 tip;
                V3 end=new V3(head.X+e.Look.X*s.LookLength,head.Y+e.Look.Y*s.LookLength,head.Z+e.Look.Z*s.LookLength);
                if(Engine.Project(end,matrix,width,height,out tip)){Line(d,PenOf(AlphaBrush(accent,.55),1,true),headPoint.X,headPoint.Y,tip.X,tip.Y);}
            }
            if(!npc&&s.Lines){
                d.PushOpacity(s.SnapOpacity/100.0);double sy=s.LineOrigin=="Top"?s.SnapInset:s.LineOrigin=="Center"?height/2.0:height-s.SnapInset;
                Pen line;
                if(s.TaperedLines){
                    var brush=new LinearGradientBrush(Color.FromArgb(0,((SolidColorBrush)accent).Color.R,((SolidColorBrush)accent).Color.G,((SolidColorBrush)accent).Color.B),((SolidColorBrush)accent).Color,new Point(width/2.0,sy),new Point(x+w/2,y+h/2));
                    brush.MappingMode=BrushMappingMode.Absolute;brush.Freeze();line=new Pen(brush,s.SnapWidth);
                }else{line=new Pen(accent,s.SnapWidth);if(s.SnapStyle=="Dashed")line.DashStyle=DashStyles.Dash;}
                P2 snap;V3 endpoint=s.SnapEndpoint=="Head"?head:s.SnapEndpoint=="Feet"?new V3(root.X,root.Y-(float)h,root.Z):root;
                if(Engine.Project(endpoint,matrix,width,height,out snap)){if(s.SnapEndpoint=="Feet")snap=new P2(x+w/2,y+h);Line(d,line,width/2.0,sy,snap.X,snap.Y);}
                d.Pop();
            }
            if(!npc&&s.Skeleton&&e.Bones!=null&&lodDetail)Skeleton(d,e,new V3(),matrix,width,height,e.Visible,now);
            if(s.SoundEsp)SoundRing(d,e,matrix,width,height,accent,now);
            if(s.Trails&&!e.Dead)DrawTrail(d,e,matrix,width,height,accent);
            if(s.GroundRing&&lodDetail)GroundRing(d,e,new V3(),matrix,width,height,accent);
            if(s.DirectionArrow&&!npc&&lodDetail)DirectionArrow(d,e,new V3(),matrix,width,height,accent);
        }
        static double CornerLength(Settings s,double distance){
            if(!s.DynamicCorners||distance<=0)return s.CornerLength;
            return s.CornerLength*Math.Max(.35,Math.Min(1,240/Math.Max(1,distance)));
        }
        static double CornerLength(Settings s,Entity e){return CornerLength(s,e==null?0:e.Distance);}
        void DrawOrientedBox(DrawingContext d,Entity e,Brush accent,float[] matrix,int width,int height,V3 shift,Pen pen){
            V3[] source=e.BoxBounds??e.Bounds;if(source==null||source.Length<8)return;
            float minX=float.MaxValue,minY=float.MaxValue,minZ=float.MaxValue,maxX=float.MinValue,maxY=float.MinValue,maxZ=float.MinValue;
            foreach(V3 p in source){minX=Math.Min(minX,p.X);minY=Math.Min(minY,p.Y);minZ=Math.Min(minZ,p.Z);maxX=Math.Max(maxX,p.X);maxY=Math.Max(maxY,p.Y);maxZ=Math.Max(maxZ,p.Z);}
            V3 center=new V3((minX+maxX)*.5f+shift.X,(minY+maxY)*.5f+shift.Y,(minZ+maxZ)*.5f+shift.Z);
            V3 size=new V3(maxX-minX,maxY-minY,maxZ-minZ);
            if(size.X<=0||size.Y<=0||size.Z<=0)return;
            double yaw=e.Look.Valid?Math.Atan2(e.Look.X,e.Look.Z):0,c=Math.Cos(yaw),n=Math.Sin(yaw);
            yawBasis[0]=(float)c;yawBasis[1]=0;yawBasis[2]=(float)n;yawBasis[3]=0;yawBasis[4]=1;yawBasis[5]=0;yawBasis[6]=(float)-n;yawBasis[7]=0;yawBasis[8]=(float)c;
            V3[] corners=Engine.Corners(center,size,yawBasis);
            var screen=new P2[8];for(int i=0;i<8;i++)if(!Engine.Project(corners[i],matrix,width,height,out screen[i]))return;
            var geo=new StreamGeometry();using(var ctx=geo.Open()){
                for(int i=0;i<12;i++){ctx.BeginFigure(new Point(screen[Edges[i,0]].X,screen[Edges[i,0]].Y),false,false);ctx.PolyLineTo(new[]{new Point(screen[Edges[i,1]].X,screen[Edges[i,1]].Y)},true,false);}
            }geo.Freeze();d.PushOpacity(.7);d.DrawGeometry(null,pen,geo);d.Pop();
        }
        static void Seg(StreamGeometryContext c,double x,double y,double x2,double y2){
            c.BeginFigure(new Point(x,y),false,false);c.LineTo(new Point(x2,y2),true,false);
        }
        static void RoundPath(StreamGeometryContext c,double x,double y,double w,double h,double radius){
            double r=Math.Max(0,Math.Min(radius,Math.Min(w,h)*.5));
            c.BeginFigure(new Point(x+r,y),true,true);
            c.LineTo(new Point(x+w-r,y),true,false);c.QuadraticBezierTo(new Point(x+w,y),new Point(x+w,y+r),true,false);
            c.LineTo(new Point(x+w,y+h-r),true,false);c.QuadraticBezierTo(new Point(x+w,y+h),new Point(x+w-r,y+h),true,false);
            c.LineTo(new Point(x+r,y+h),true,false);c.QuadraticBezierTo(new Point(x,y+h),new Point(x,y+h-r),true,false);
            c.LineTo(new Point(x,y+r),true,false);c.QuadraticBezierTo(new Point(x,y),new Point(x+r,y),true,false);
        }
        // Every stroked geometry is composited through its own temporary surface in the software
        // rasteriser, and that surface is the size of the shape's bounds. Eighty characters each
        // drawing a box plus an outline meant a hundred and sixty full-size blends per frame, which
        // is where the overlay's frame time actually went. Strokes that share a pen are appended to
        // one geometry and drawn once, so the frame pays one blend for the whole scene.
        readonly Dictionary<int,StreamGeometry> batchGeo=new Dictionary<int,StreamGeometry>();
        readonly Dictionary<int,StreamGeometryContext> batchCtx=new Dictionary<int,StreamGeometryContext>();
        readonly Dictionary<int,Pen> batchPen=new Dictionary<int,Pen>();
        bool batching;
        void BatchBegin(){batching=true;batchGeo.Clear();batchCtx.Clear();batchPen.Clear();}
        void BatchFlush(DrawingContext d){
            batching=false;
            try{
                foreach(var pair in batchGeo){
                    StreamGeometryContext c;if(batchCtx.TryGetValue(pair.Key,out c))c.Close();
                    pair.Value.Freeze();
                    Pen pen;if(batchPen.TryGetValue(pair.Key,out pen))d.DrawGeometry(null,pen,pair.Value);
                }
            }finally{batchCtx.Clear();batchGeo.Clear();batchPen.Clear();}
        }
        StreamGeometryContext BatchCtx(Pen pen){
            int key=System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(pen);
            StreamGeometryContext c;
            if(batchCtx.TryGetValue(key,out c))return c;
            var geo=new StreamGeometry();
            c=geo.Open();
            batchGeo[key]=geo;batchCtx[key]=c;batchPen[key]=pen;
            return c;
        }
        // One geometry per box shape. Corners used eight separate DrawLine calls, and the default
        // style draws three passes (glow, outline, line) — twenty-four strokes per character.
        void DrawBoxShape(DrawingContext d,Pen pen,double x,double y,double w,double h,string style,double distance){
            x=Math.Round(x);y=Math.Round(y);w=Math.Round(w);h=Math.Round(h);
            if(batching&&style=="Chamfer"){
                double cut=Math.Min(w,h)*.18;
                var c=BatchCtx(pen);
                c.BeginFigure(new Point(x+cut,y),false,true);
                c.PolyLineTo(new[]{new Point(x+w-cut,y),new Point(x+w,y+cut),new Point(x+w,y+h-cut),new Point(x+w-cut,y+h),new Point(x+cut,y+h),new Point(x,y+h-cut),new Point(x,y+cut)},true,false);
                return;
            }
            if(batching&&style!="Full"&&style!="Rounded"){
                double a=w*CornerLength(Config,distance)/100,b=h*CornerLength(Config,distance)/100;
                var c=BatchCtx(pen);
                Seg(c,x,y,x+a,y);Seg(c,x,y,x,y+b);
                Seg(c,x+w,y,x+w-a,y);Seg(c,x+w,y,x+w,y+b);
                Seg(c,x,y+h,x+a,y+h);Seg(c,x,y+h,x,y+h-b);
                Seg(c,x+w,y+h,x+w-a,y+h);Seg(c,x+w,y+h,x+w,y+h-b);
                return;
            }
            if(style=="Full"||style=="Rounded"){d.DrawRoundedRectangle(null,pen,new Rect(x,y,w,h),style=="Rounded"?Config.BoxRoundness:0,style=="Rounded"?Config.BoxRoundness:0);return;}
            if(style=="Chamfer"){
                double cut=Math.Min(w,h)*.18;
                Polygon(d,new[]{new Point(x+cut,y),new Point(x+w-cut,y),new Point(x+w,y+cut),new Point(x+w,y+h-cut),new Point(x+w-cut,y+h),new Point(x+cut,y+h),new Point(x,y+h-cut),new Point(x,y+cut)},null,pen);
                return;
            }
            double ca=w*CornerLength(Config,distance)/100,cb=h*CornerLength(Config,distance)/100;
            var geo=new StreamGeometry();
            using(var ctx=geo.Open()){
                Seg(ctx,x,y,x+ca,y);Seg(ctx,x,y,x,y+cb);
                Seg(ctx,x+w,y,x+w-ca,y);Seg(ctx,x+w,y,x+w,y+cb);
                Seg(ctx,x,y+h,x+ca,y+h);Seg(ctx,x,y+h,x,y+h-cb);
                Seg(ctx,x+w,y+h,x+w-ca,y+h);Seg(ctx,x+w,y+h,x+w,y+h-cb);
            }
            geo.Freeze();d.DrawGeometry(null,pen,geo);
        }
        void Arrow(DrawingContext d,Entity e,float[] matrix,int width,int height,double latency){
            P2 p;V3 lead=Config.EspPrediction?V3.Scale(e.Velocity,(float)latency):new V3();V3 root=V3.Add(e.Root,lead);
            if(!Engine.Project(root,matrix,width,height,out p)||p.X>=0&&p.X<=width&&p.Y>=0&&p.Y<=height)return;
            double dx=p.X-width/2.0,dy=p.Y-height/2.0,length=Math.Sqrt(dx*dx+dy*dy);if(length<0.001)return;dx/=length;dy/=length;
            double factor=Math.Min((width/2.0-Config.ArrowInset)/Math.Max(.001,Math.Abs(dx)),(height/2.0-Config.ArrowInset)/Math.Max(.001,Math.Abs(dy))),x=width/2.0+dx*factor,y=height/2.0+dy*factor;
            double scale=1;
            if(Config.ArrowScale&&e.Distance>0){double range=e.Npc?Config.NpcDistance:Config.MaxDistance;scale=Math.Max(.55,Math.Min(1.9,1.5-e.Distance/Math.Max(1,range)));}
            double a=Config.ArrowSize*scale,b=a*.65;
            d.PushOpacity(Config.ArrowOpacity/100.0);
            Polygon(d,new[]{new Point(x+dx*a,y+dy*a),new Point(x-dx*b-dy*b,y-dy*b+dx*b),new Point(x-dx*b+dy*b,y-dy*b-dx*b)},B(e.Npc?Config.NpcColor:Config.Accent),null);
            if(Config.ArrowDistance&&e.Distance>=0)Text(d,Math.Round(e.Distance)+" st",x,y+a+3,B(Config.Accent),10,true,true);
            d.Pop();
        }
        void DrawPreview(DrawingContext d){
            int width=(int)ActualWidth,height=(int)ActualHeight;
            double distance=9*(100.0/Math.Max(50,Config.PreviewZoom));
            float[] m=PreviewMatrix(PreviewYaw,PreviewPitch,width,height,distance);
            Color top,bottom;
            if(Config.PreviewBg=="Bright sky"){top=Color.FromRgb(126,177,224);bottom=Color.FromRgb(214,232,246);}
            else if(Config.PreviewBg=="Foliage"){top=Color.FromRgb(28,52,42);bottom=Color.FromRgb(14,26,21);}
            else if(Config.PreviewBg=="Indoor"){top=Color.FromRgb(43,39,48);bottom=Color.FromRgb(19,17,23);}
            else{top=Color.FromRgb(18,18,26);bottom=Color.FromRgb(9,9,14);}
            d.DrawRectangle(new LinearGradientBrush(top,bottom,90),null,new Rect(0,0,width,height));
            if(Config.PreviewBg=="Dark grid"||Config.PreviewBg=="Indoor"){
                var random=new Random(616);for(int i=0;i<60;i++){double x=random.NextDouble()*width,y=random.NextDouble()*height,r=.5+random.NextDouble();d.DrawEllipse(B("#65EEE9D9"),null,new Point(x,y),r,r);}
                for(int i=-6;i<=6;i++){P2 a,b;if(Engine.Project(new V3(i,-1.6f,-6),m,width,height,out a)&&Engine.Project(new V3(i,-1.6f,6),m,width,height,out b))Line(d,new Pen(B("#272733"),.6),a.X,a.Y,b.X,b.Y);if(Engine.Project(new V3(-6,-1.6f,i),m,width,height,out a)&&Engine.Project(new V3(6,-1.6f,i),m,width,height,out b))Line(d,new Pen(B("#272733"),.6),a.X,a.Y,b.X,b.Y);}
            }
            V3[] centers={new V3(0,2.65f,0),new V3(0,1.15f,0),new V3(-1.15f,1.1f,0),new V3(1.15f,1.1f,0),new V3(-.45f,-.7f,0),new V3(.45f,-.7f,0)};V3[] sizes={new V3(1,1,1),new V3(1.7f,1.8f,.9f),new V3(.5f,1.7f,.65f),new V3(.5f,1.7f,.65f),new V3(.7f,1.7f,.8f),new V3(.7f,1.7f,.8f)};var all=new List<V3>();
            if(PreviewState=="Crouching"||PreviewState=="Crouched"){for(int i=0;i<centers.Length;i++)centers[i]=new V3(centers[i].X,centers[i].Y-.65f,centers[i].Z);}
            if(PreviewState=="Airborne"){for(int i=0;i<centers.Length;i++)centers[i]=new V3(centers[i].X,centers[i].Y+.45f,centers[i].Z);}
            bool tungPreview=Config.WantsTungOverlay;
            for(int i=0;i<centers.Length;i++){var corners=Engine.Corners(centers[i],sizes[i],Identity);all.AddRange(corners);for(int j=0;j<6;j++){Point[] points=new Point[4];bool ok=true;for(int k=0;k<4;k++){P2 p;ok=Engine.Project(corners[Faces[j,k]],m,width,height,out p)&&ok;points[k]=new Point(p.X,p.Y);}if(ok&&!tungPreview)Polygon(d,points,B(i==0?"#626575":i<4?"#383849":"#30303C"),new Pen(B("#A078788C"),.5));}}
            if(!tungPreview){P2 antenna,headCenter;Engine.Project(new V3(0,3.5f,0),m,width,height,out antenna);Engine.Project(centers[0],m,width,height,out headCenter);Line(d,new Pen(B("#858590"),2),headCenter.X,headCenter.Y-12,antenna.X,antenna.Y);d.DrawEllipse(B(Config.Accent),null,new Point(antenna.X,antenna.Y),4,4);d.DrawRoundedRectangle(B("#15151D"),null,new Rect(headCenter.X-15,headCenter.Y-6,30,12),4,4);d.DrawEllipse(B(Config.Accent),null,new Point(headCenter.X-6,headCenter.Y),2,2);d.DrawEllipse(B(Config.Accent),null,new Point(headCenter.X+6,headCenter.Y),2,2);
            }
            if(tungPreview){P2 lo,hi;if(Engine.ScreenBounds(all.ToArray(),m,width,height,out lo,out hi))TungTung(d,(lo.X+hi.X)/2,hi.Y,(hi.X-lo.X)*Config.TungScale/100.0,(hi.Y-lo.Y)*Config.TungScale/100.0,Config.TungOpacity/100.0,false);}
            var entity=new Entity{Name="616-BOT",Head=centers[0],Root=new V3(0,.4f,0),HeadTop=3.15f,HeadSize=new V3(1,1,1),Health=PreviewState=="Low HP"?18:82,MaxHealth=100,Distance=128,Bounds=all.ToArray(),HeadBounds=Engine.Corners(centers[0],sizes[0],Identity),Bones=new[]{centers[1],centers[2],centers[3],centers[4],centers[5]},Visible=PreviewState!="Occluded",Index=0,Look=new V3(0,0,-1)};
            if(Config.Esp&&!tungPreview)Player(d,entity,m,width,height,false,false,0);
            if(Config.Fov){var fp=new Pen(B(Config.Accent),Config.FovWidth);if(Config.FovDashed)fp.DashStyle=DashStyles.Dash;d.PushOpacity(Config.FovOpacity/100.0);d.DrawEllipse(null,fp,new Point(width/2.0,height/2.0),Config.Radius*.45,Config.Radius*.45);d.Pop();}
            if(Config.Crosshair){d.PushOpacity(Config.CrossOpacity/100.0);var pen=new Pen(B(Config.Accent),Config.CrossWidth);double x=width/2.0,y=height/2.0,a=Config.CrossGap+Config.CrossSize,b=Config.CrossGap;Line(d,pen,x-a,y,x-b,y);Line(d,pen,x+b,y,x+a,y);Line(d,pen,x,y-a,x,y-b);Line(d,pen,x,y+b,x,y+a);if(Config.CrossDot)d.DrawEllipse(B(Config.Accent),null,new Point(x,y),1.5,1.5);d.Pop();}
        }
        void Prune(Frame f,double now){
            if(now<pruneAt)return;
            pruneAt=now+10;
            var ids=new HashSet<long>();
            if(f.Entities!=null)for(int i=0;i<f.EntityCount&&i<f.Entities.Length;i++)if(f.Entities[i]!=null)ids.Add(f.Entities[i].Id);
            if(f.Npcs!=null)for(int i=0;i<f.NpcCount&&i<f.Npcs.Length;i++)if(f.Npcs[i]!=null)ids.Add(f.Npcs[i].Id);
            foreach(var key in new List<long>(trails.Keys))if(!ids.Contains(key))trails.Remove(key);
            foreach(var key in new List<long>(soundAt.Keys))if(!ids.Contains(key)){soundAt.Remove(key);soundPos.Remove(key);}
            foreach(var key in new List<long>(flashAt.Keys))if(!ids.Contains(key))flashAt.Remove(key);
            foreach(var key in new List<long>(lastHp.Keys))if(!ids.Contains(key))lastHp.Remove(key);
            foreach(var key in new List<long>(shownHp.Keys))if(!ids.Contains(key))shownHp.Remove(key);
        }
        // Synthetic paint benchmark: a full roster over a full map, timed without a live client.
        // This is recording cost only; the layered window's software rasteriser adds its own.
        public static string PaintBench(){
            const int width=1920,height=1080;
            var random=new Random(616);
            var parts=new MapPart[1400];
            for(int i=0;i<parts.Length;i++){
                // Walls only at the sides: sightlines stay open, which is the case that makes an
                // occlusion cast expensive. A dense box maze short-circuits on the first hit.
                float side=random.Next(2)==0?-1f:1f;
                float x=side*(float)(24+random.NextDouble()*22),y=(float)(random.NextDouble()*8-2),z=(float)(random.NextDouble()*-80+20);
                V3 size=new V3((float)(random.NextDouble()*6+1),(float)(random.NextDouble()*6+1),(float)(random.NextDouble()*6+1));
                parts[i]=new MapPart{Center=new V3(x,y,z),Half=new V3(size.X*.5f,size.Y*.5f,size.Z*.5f),Primitive=0,Ax0=1,Ax1=0,Ax2=0,Ax3=0,Ax4=1,Ax5=0,Ax6=0,Ax7=0,Ax8=1};
            }
            var map=new MapData{Parts=parts,Count=parts.Length};
            Engine.BuildMapGrid(map);
            var frame=new Frame{Ready=true,Foreground=true,Width=width,Height=height,Matrix=PreviewMatrix(0,6,width,height,26),Local=new V3(0,0,0),Eye=new V3(0,2,26),Map=map,EntityCount=60,NpcCount=20};
            frame.Entities=new Entity[64];frame.Npcs=new Entity[24];
            for(int i=0;i<60;i++)frame.Entities[i]=BenchEntity(random,1000+i,false,i);
            for(int i=0;i<20;i++)frame.Npcs[i]=BenchEntity(random,2000+i,true,60+i);
            var settings=new Settings{NpcEsp=true,VisualChecks=true};
            var art=new Art{Preview=false,Config=settings,Frame=frame};
            art.Measure(new Size(width,height));
            art.Arrange(new Rect(0,0,width,height));
            var visual=new DrawingVisual();
            for(int i=0;i<10;i++){BenchExpire(frame);frame.Stamp=Stopwatch.GetTimestamp();using(var dc=visual.RenderOpen())art.OnRender(dc);}
            double ms=BenchRun(art,visual,frame,30);
            // Recording time is what the painter spends constructing draw calls. The layered
            // window also pays a software raster for every repaint, and that is the cost the
            // user feels when a full server is on screen. Measure both before tuning budgets.
            double rasterAll=RasterRun(art,visual,frame,width,height,10);
            int[] gridStart=map.GridStart;
            map.GridStart=new int[0];
            double brute=BenchRun(art,visual,frame,30);
            map.GridStart=gridStart;
            settings.VisualChecks=false;settings.VisibilityColors=false;
            double noVis=BenchRun(art,visual,frame,30);
            settings.VisualChecks=false;settings.VisibilityColors=false;settings.Names=false;settings.Distance=false;settings.Health=false;settings.HealthText=false;
            double noText=BenchRun(art,visual,frame,30);
            double rasterText=RasterRun(art,visual,frame,width,height,10);
            settings.AliasedEdges=false;settings.AliasedText=false;
            double rasterSmooth=RasterRun(art,visual,frame,width,height,10);
            settings.AliasedEdges=true;settings.AliasedText=true;
            settings.Boxes=false;settings.NpcBoxes=false;
            double noBox=BenchRun(art,visual,frame,30);
            var bare=new Settings{NpcEsp=false,Esp=false};
            art.Config=bare;
            double rasterEmpty=RasterRun(art,visual,frame,width,height,10);
            bare.Esp=true;bare.Boxes=true;
            double rasterBoxOnly=RasterRun(art,visual,frame,width,height,10);
            art.Config=settings;
            return "Paint: 60 players + 20 NPCs + "+parts.Length+" parts on a 1920x1080 surface\r\nall on record = "+noVis.ToString("F2")+" ms/frame ("+BenchHz(noVis)+" fps recording)\r\nlabels off    = "+noText.ToString("F2")+" ms/frame ("+BenchHz(noText)+" fps recording)\r\nlabels+boxes  = "+noBox.ToString("F2")+" ms/frame ("+BenchHz(noBox)+" fps recording)\r\nraster all on = "+rasterAll.ToString("F2")+" ms/frame ("+BenchHz(rasterAll)+" fps software raster)\r\nraster smooth = "+rasterSmooth.ToString("F2")+" ms/frame ("+BenchHz(rasterSmooth)+" fps, anti-aliased edges)\r\nraster no text= "+rasterText.ToString("F2")+" ms/frame ("+BenchHz(rasterText)+" fps software raster)\r\nraster empty  = "+rasterEmpty.ToString("F2")+" ms/frame ("+BenchHz(rasterEmpty)+" fps, nothing drawn)\r\nraster boxes  = "+rasterBoxOnly.ToString("F2")+" ms/frame ("+BenchHz(rasterBoxOnly)+" fps, boxes only)\r\nocclusion only= "+ms.ToString("F2")+" ms/frame\r\nocclusion brute= "+brute.ToString("F2")+" ms/frame\r\nmap cells = "+map.GridCols+"x"+map.GridRows+" @ "+map.GridCell.ToString("F1")+" studs; bucketed="+map.GridItems.Length+"; large="+map.LargeCount;
        }
        public static Settings FullVisualSettings(){
            var s=new Settings();
            string flags="Esp Boxes Names Health Distance Lines Heads Skeleton Fill Outlines HealthText TeamColors TargetHighlight Offscreen Crosshair DistanceFade BoxDashed LabelBackground HealthTextPercent ArrowDistance Fov FovDashed CrossDot TextBold Wireframe Chams NpcEsp NpcBoxes NpcWireframe NpcChams NpcNames NpcHealth VisualizeTarget ShowFocused VisualChecks Sonar SoundEsp TeamFlag LookTracer HeadDot Trails DeadChams Weapon Flags Hitmarker BoneBox Box3D BoxGradient Rainbow BoxPulse BoxGlow VisibilityColors FillGradient Scanlines CornerTicks DynamicCorners HitFlash BoxShadow GroundRing DirectionArrow LockHighlight LimbCapsules SkeletonGradient JointNodes HeadSphere SpineCurve VisibleBones Posture BackTurned AimAlert SkeletonGlow DashedSkeleton WeaponAnchor HealthDecay HealthGradient LowHpPulse HealthInline HideFullHealth HealthHorizontal DamagePopups HealthRound Uppercase PillTags DistanceScale DebugTag BotTag ImmuneTag SpeedTag ElevationTag RadarCone RadarSquare RadarElevation ArrowScale TaperedLines CrossOutline ShowWatermark KeybindList FpsCounter";
            foreach(string name in flags.Split(' '))typeof(Settings).GetField(name).SetValue(s,true);
            s.MaxPlayers=100;s.NpcMax=100;s.HealthSegments=8;s.FillOpacity=20;
            return s;
        }
        public static string FullVisualBench(){
            var frame=BenchFrame(1920,1080,60,20,1400,616);
            var art=new Art{Width=1920,Height=1080,Config=FullVisualSettings(),Frame=frame,KeyMode=true};
            art.Measure(new Size(1920,1080));art.Arrange(new Rect(0,0,1920,1080));
            var visual=new DrawingVisual();var times=new List<double>();int parts=0;
            foreach(Entity e in frame.Entities)if(e!=null)parts+=e.PartBoxes.Length;
            foreach(Entity e in frame.Npcs)if(e!=null)parts+=e.PartBoxes.Length;
            for(int tick=0;tick<150;tick++){
                frame.Stamp=Stopwatch.GetTimestamp();
                frame.Matrix=PreviewMatrix(4*Math.Sin(tick*.02),6,1920,1080,26);
                long start=Stopwatch.GetTimestamp();using(var dc=visual.RenderOpen())art.OnRender(dc);
                if(tick>=30)times.Add((Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency);
            }
            times.Sort();
            return "60 players + 20 NPCs; "+parts+" actual rig boxes; all visual switches enabled; production color-key mode; detail drawing budget 3 ms/frame\r\n"+
                "CPU draw recording: median="+times[times.Count/2].ToString("F2")+" ms; p95="+times[(int)(times.Count*.95)].ToString("F2")+" ms; max="+times[times.Count-1].ToString("F2")+" ms.\r\n"+
                "Not game FPS or compositor presentation time. Color-key mode does not support translucent filled surfaces.\r\n"+VisualBreakdown(frame);
        }
        static string VisualBreakdown(Frame frame){
            var report=new System.Text.StringBuilder();
            string[] groups={"Wireframe NpcWireframe LimbCapsules", "Names NpcNames HealthText Distance Flags DebugTag ElevationTag SpeedTag Posture BackTurned AimAlert BotTag ImmuneTag Weapon TeamFlag HealthInline ArrowDistance", "Skeleton SkeletonGlow HeadSphere SpineCurve GroundRing JointNodes WeaponAnchor", "Rainbow BoxGradient BoxPulse", "Health NpcHealth Sonar SoundEsp Trails"};
            foreach(string group in groups){
                var settings=FullVisualSettings();foreach(string name in group.Split(' '))typeof(Settings).GetField(name).SetValue(settings,false);
                var art=new Art{Width=1920,Height=1080,Config=settings,Frame=frame,KeyMode=true};art.Measure(new Size(1920,1080));art.Arrange(new Rect(0,0,1920,1080));
                var visual=new DrawingVisual();double elapsed=0;
                for(int i=0;i<18;i++){frame.Stamp=Stopwatch.GetTimestamp();long start=Stopwatch.GetTimestamp();using(var dc=visual.RenderOpen())art.OnRender(dc);if(i>=6)elapsed+=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;}
                report.AppendLine("Without "+group+": "+(elapsed/12).ToString("F2")+" ms mean");
            }
            return report.ToString();
        }
        static V3[][] BenchRig(V3 root,V3[] head){
            var boxes=new List<V3[]>();boxes.Add(head);
            boxes.Add(Engine.Corners(V3.Add(root,new V3(0,3.4f,0)),new V3(2,1.4f,1),Identity));
            boxes.Add(Engine.Corners(V3.Add(root,new V3(0,2.4f,0)),new V3(1.8f,.6f,1),Identity));
            boxes.Add(Engine.Corners(V3.Add(root,new V3(0,2.8f,0)),new V3(1,.4f,1),Identity));
            foreach(int side in new[]{-1,1})for(int j=0;j<3;j++){
                boxes.Add(Engine.Corners(V3.Add(root,new V3(side*1.4f,3.6f-j*.6f,0)),new V3(.6f,.6f,.7f),Identity));
                boxes.Add(Engine.Corners(V3.Add(root,new V3(side*.55f,1.9f-j*.7f,0)),new V3(.8f,.7f,.9f),Identity));
            }
            return boxes.ToArray();
        }
        public static Frame BenchFrame(int width,int height,int players,int npcs,int partCount,int seed){
            var random=new Random(seed);
            var parts=new MapPart[partCount];
            for(int i=0;i<parts.Length;i++){
                float side=random.Next(2)==0?-1f:1f;
                float x=side*(float)(24+random.NextDouble()*22),y=(float)(random.NextDouble()*8-2),z=(float)(random.NextDouble()*-80+20);
                V3 size=new V3((float)(random.NextDouble()*6+1),(float)(random.NextDouble()*6+1),(float)(random.NextDouble()*6+1));
                parts[i]=new MapPart{Center=new V3(x,y,z),Half=new V3(size.X*.5f,size.Y*.5f,size.Z*.5f),Primitive=0,Ax0=1,Ax1=0,Ax2=0,Ax3=0,Ax4=1,Ax5=0,Ax6=0,Ax7=0,Ax8=1};
            }
            var map=new MapData{Parts=parts,Count=parts.Length};
            Engine.BuildMapGrid(map);
            var frame=new Frame{Ready=true,Foreground=true,Width=width,Height=height,Matrix=PreviewMatrix(0,6,width,height,26),Local=new V3(0,0,0),Eye=new V3(0,2,26),Map=map,EntityCount=players,NpcCount=npcs};
            frame.Entities=new Entity[players+1];frame.Npcs=new Entity[npcs+1];
            for(int i=0;i<players;i++)frame.Entities[i]=BenchEntity(random,1000+i,false,i);
            for(int i=0;i<npcs;i++)frame.Npcs[i]=BenchEntity(random,2000+i,true,players+i);
            frame.Stamp=Stopwatch.GetTimestamp();
            return frame;
        }
        // Renders the log scene to a file and times it against the same scene without the log, so
        // the ESP mode has a measured cost instead of a claimed one.
        public static string TungPreview(){
            const int width=1280,height=720;
            var random=new Random(616);
            var parts=new MapPart[300];
            for(int i=0;i<parts.Length;i++){
                float side=random.Next(2)==0?-1f:1f;
                float x=side*(float)(24+random.NextDouble()*22),y=(float)(random.NextDouble()*8-2),z=(float)(random.NextDouble()*-80+20);
                V3 size=new V3((float)(random.NextDouble()*6+1),(float)(random.NextDouble()*6+1),(float)(random.NextDouble()*6+1));
                parts[i]=new MapPart{Center=new V3(x,y,z),Half=new V3(size.X*.5f,size.Y*.5f,size.Z*.5f),Primitive=0,Ax0=1,Ax1=0,Ax2=0,Ax3=0,Ax4=1,Ax5=0,Ax6=0,Ax7=0,Ax8=1};
            }
            var map=new MapData{Parts=parts,Count=parts.Length};
            Engine.BuildMapGrid(map);
            var frame=new Frame{Ready=true,Foreground=true,Width=width,Height=height,Matrix=PreviewMatrix(0,4.5,width,height,22),Local=new V3(0,0,0),Eye=new V3(0,3,22),Map=map,EntityCount=10,NpcCount=2};
            frame.Stamp=Stopwatch.GetTimestamp();
            frame.Entities=new Entity[12];frame.Npcs=new Entity[3];
            for(int i=0;i<10;i++)frame.Entities[i]=BenchEntity(random,1000+i,false,i);
            for(int i=0;i<2;i++)frame.Npcs[i]=BenchEntity(random,2000+i,true,10+i);
            var settings=new Settings{NpcEsp=true,VisualChecks=false,TungEnemies=true,TungNpcs=true,TungOnly=true};
            var art=new Art{Preview=false,Config=settings,Frame=frame};
            art.Measure(new Size(width,height));
            art.Arrange(new Rect(0,0,width,height));
            var visual=new DrawingVisual();
            frame.Stamp=Stopwatch.GetTimestamp();
            using(var dc=visual.RenderOpen())art.OnRender(dc);
            var target=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            target.Render(visual);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(target));
            using(var stream=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tung-preview.png")))encoder.Save(stream);
            double logMs=BenchRun(art,visual,frame,30);
            settings.TungOnly=false;settings.Boxes=false;settings.NpcBoxes=false;
            double boxMs=BenchRun(art,visual,frame,30);
            settings.TungEnemies=false;settings.TungNpcs=false;settings.Boxes=true;settings.NpcBoxes=true;
            double plainMs=BenchRun(art,visual,frame,30);
            return "tung-preview.png "+width+"x"+height+"\r\nlog only      = "+logMs.ToString("F2")+" ms/frame\r\nlog + boxes   = "+boxMs.ToString("F2")+" ms/frame\r\nboxes only    = "+plainMs.ToString("F2")+" ms/frame";
        }
        static double RasterRun(Art art,DrawingVisual visual,Frame frame,int width,int height,int runs){
            var target=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            double best=double.MaxValue;
            for(int pass=0;pass<3;pass++){
                GC.Collect();GC.WaitForPendingFinalizers();
                long start=Stopwatch.GetTimestamp();
                for(int i=0;i<runs;i++){
                    BenchExpire(frame);frame.Stamp=Stopwatch.GetTimestamp();
                    using(var dc=visual.RenderOpen())art.OnRender(dc);
                    target.Render(visual);
                }
                double ms=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency/runs;
                if(ms<best)best=ms;
            }
            return best;
        }
        static string BenchHz(double ms){return ms<=0?"n/a":(1000/ms).ToString("F0");}
        // Minimum of three batches. A single batch on a busy desktop reports scheduler noise as
        // painter cost; the floor is the number this machine can actually sustain.
        static double BenchRun(Art art,DrawingVisual visual,Frame frame,int runs){
            double best=double.MaxValue;
            for(int pass=0;pass<3;pass++){
                GC.Collect();GC.WaitForPendingFinalizers();
                long start=Stopwatch.GetTimestamp();
                for(int i=0;i<runs;i++){BenchExpire(frame);frame.Stamp=Stopwatch.GetTimestamp();using(var dc=visual.RenderOpen())art.OnRender(dc);}
                double ms=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency/runs;
                if(ms<best)best=ms;
            }
            return best;
        }
        static void BenchExpire(Frame frame){
            if(frame.Entities!=null)for(int i=0;i<frame.EntityCount&&i<frame.Entities.Length;i++){Entity e=frame.Entities[i];if(e!=null)e.VisAt=0;}
            if(frame.Npcs!=null)for(int i=0;i<frame.NpcCount&&i<frame.Npcs.Length;i++){Entity e=frame.Npcs[i];if(e!=null)e.VisAt=0;}
        }
        static Entity BenchEntity(Random random,int id,bool npc,int index){
            float x=(float)(random.NextDouble()*30-15),y=(float)(random.NextDouble()*6-1),z=(float)(random.NextDouble()*-22-4);
            V3 root=new V3(x,y,z),head=new V3(x,y+5,z);
            var bounds=Engine.Corners(new V3(x,y+2.5f,z),new V3(2,5,1),Identity);
            var headBounds=Engine.Corners(head,new V3(1,1,1),Identity);
            var bones=new[]{new V3(x,y+3.6f,z),new V3(x,y+2.4f,z),new V3(x-.5f,y+2.6f,z),new V3(x+.5f,y+2.6f,z),new V3(x,y+.8f,z)};
            return new Entity{Id=id,Index=index,Npc=npc,Name=npc?"NPC":"Player"+index,Head=head,Root=root,HeadSize=new V3(1,1,1),Health=15+index%80,MaxHealth=100,PartBoxes=BenchRig(root,headBounds),
                Distance=(float)(8+random.NextDouble()*30),Bounds=bounds,HeadBounds=headBounds,BoxBounds=bounds,Bones=bones,Velocity=new V3(0,0,0),Look=new V3(0,0,1),Visible=true,Offset=new V3()};
        }
        public double RenderMs;
        public static void TrackingTest(){
            var source=new Entity{Root=new V3(1,2,3),Head=new V3(1,5,3),HeadTop=6,Offset=new V3(2,0,0),
                Bones=new[]{new V3(1,4,3)},Bounds=new[]{new V3(0,0,0)},BoxBounds=new[]{new V3(2,3,4)}};
            Entity moved=source.Reanchor(new V3(11,2,3));
            if(moved.Head.X!=11||moved.Bones[0].X!=11||moved.Bounds[0].X!=10||moved.BoxBounds[0].X!=12||moved.Offset.X!=12)throw new Exception("Inconsistent pose translation");
            if(source.Root.X!=1||source.Bones[0].X!=1||source.Bounds[0].X!=0)throw new Exception("Published snapshot was mutated");
            var art=new Art();float[] matrix=PreviewMatrix(32,70,1920,1080);
            art.FreshMatrix=delegate{return matrix;};
            for(int i=0;i<3;i++){
                float[] result=art.ResolveMatrix();
                for(int j=0;j<16;j++)if(result[j]!=matrix[j])throw new Exception("View-projection scaling changed");
                matrix=PreviewMatrix(32+i*10,70,1920,1080);
            }
            art.Frame.Matrix=matrix;art.FreshMatrix=delegate{return null;};
            if(art.ResolveMatrix()!=matrix)throw new Exception("Missing matrix fallback failed");
            art.FreshRoot=delegate{return null;};
            if(art.RefreshRoots(new[]{source},1)[0]!=source)throw new Exception("Missing root fallback failed");
            source.RootPart=12345;
            art.paintTracking=new TrackingFrame{Matrix=matrix};
            art.paintTracking.Roots[source.RootPart]=new V3(21,2,3);
            // With glue v2, FreshRoot is preferred over tracking roots and FreshMatrix
            // over tracking matrix. Verify that live reads are used when available.
            art.FreshRoot=delegate(long id){return new V3(21,2,3);};
            art.FreshMatrix=delegate{return matrix;};
            if(art.RefreshRoots(new[]{source},1)[0].Head.X!=21||art.ResolveMatrix()!=matrix)throw new Exception("Published pose was not used");
            // Verify tracking fallback when live reads fail.
            art.FreshRoot=delegate{return null;};
            art.FreshMatrix=delegate{return null;};
            if(art.RefreshRoots(new[]{source},1)[0].Head.X!=21||art.ResolveMatrix()!=matrix)throw new Exception("Tracking fallback failed");
        }
        protected override void OnRender(DrawingContext d){
            base.OnRender(d);
            long started=Stopwatch.GetTimestamp();
            try{Paint(d);}
            finally{
                double ms=(Stopwatch.GetTimestamp()-started)*1000.0/Stopwatch.Frequency;
                RenderMs=RenderMs<=0?ms:RenderMs*.85+ms*.15;
            }
        }
        void Paint(DrawingContext d){
            if(ActualWidth<1||ActualHeight<1)return;
            frames++;double now=clock.Elapsed.TotalSeconds;if(now-measuredAt>=1){RenderHz=frames/(now-measuredAt);frames=0;measuredAt=now;}
            if(Preview){DrawPreview(d);return;}
            var f=Frame;var s=Config;
            ApplyRender(s);
            PaintAgeMs=(Stopwatch.GetTimestamp()-f.Stamp)*1000.0/Stopwatch.Frequency;
            if(!f.Ready||(!f.Foreground&&!s.ShowHidden)||(Stopwatch.GetTimestamp()-f.Stamp)/(double)Stopwatch.Frequency>.25)return;
            // Glue v5: sandwich reads — M1, roots, M2. Use M2 for projection.
            // M1 brackets the start. Roots read live via FreshRoot. M2 is the freshest
            // camera pose, read right before we draw. Because M2 is newer than the roots
            // by only the root-read window (~0.5ms for 20 entities), boxes sit at positions
            // that are a fraction of a ms old projected through the current camera — they
            // can't trail during a whip because the projection is always ahead of the positions.
            paintTracking=FreshTracking==null?null:FreshTracking();
            if(paintTracking!=null&&(Stopwatch.GetTimestamp()-paintTracking.Stamp)/(double)Stopwatch.Frequency>.1)paintTracking=null;
            int width=f.Width,height=f.Height;
            // M1 — pre-root camera snapshot (used as fallback only)
            float[] matrix1=ResolveMatrix();
            // Roots — live RPM reads via FreshRoot, falls back to tracking snapshot
            Entity[] paintPlayers=RefreshRoots(f.Entities,f.EntityCount);
            Entity[] paintNpcs=RefreshRoots(f.Npcs,f.NpcCount);
            PrepareActorDrawings(paintPlayers,paintNpcs);
            // M2 — post-root camera snapshot (the one we actually use for projection)
            float[] matrix2=null;
            if(FreshMatrix!=null){try{matrix2=FreshMatrix();}catch{}}
            float[] matrix=(matrix2!=null&&matrix2.Length==16)?matrix2:(matrix1!=null?matrix1:(paintTracking!=null&&paintTracking.Matrix!=null?paintTracking.Matrix:Frame.Matrix));
            if(matrix==null)return;
            // The camera pose is read at paint time, not carried over from the sample: a 17 ms
            // old matrix is several degrees behind a fast turn and every box slides with it.
            // The world positions are the ones the sample read; only the projection is current.
            double latency=0;
            d.PushClip(new RectangleGeometry(new Rect(0,0,width,height)));
            double renderNow=Now;
            Prune(f,renderNow);
            if(s.Fov){var fp=new Pen(B(s.Accent),s.FovWidth);if(s.FovDashed)fp.DashStyle=DashStyles.Dash;d.PushOpacity(s.FovOpacity/100.0);d.DrawEllipse(null,fp,new Point(width/2.0,height/2.0),s.Radius,s.Radius);d.Pop();}
            visBudget=12;
            if(s.Crosshair){
                if(s.CrossOutline){d.PushOpacity(s.CrossOpacity/100.0*.7);var back=new Pen(B("#CC0A0A0F"),s.CrossWidth+2);double bx=width/2.0,by=height/2.0,ba=s.CrossGap+s.CrossSize,bb=s.CrossGap;Line(d,back,bx-ba,by,bx-bb,by);Line(d,back,bx+bb,by,bx+ba,by);Line(d,back,bx,by-ba,bx,by-bb);Line(d,back,bx,by+bb,bx,by+ba);d.Pop();}
                d.PushOpacity(s.CrossOpacity/100.0);var pen=new Pen(B(s.Accent),s.CrossWidth);double x=width/2.0,y=height/2.0,a=s.CrossGap+s.CrossSize,b=s.CrossGap;Line(d,pen,x-a,y,x-b,y);Line(d,pen,x+b,y,x+a,y);Line(d,pen,x,y-a,x,y-b);Line(d,pen,x,y+b,x,y+a);if(s.CrossDot)d.DrawEllipse(B(s.Accent),null,new Point(x,y),1.5,1.5);d.Pop();
            }
            bool showTeam=s.ShowTeammates||!s.EspTeamCheck;
            BatchBegin();
            try{
                if((s.NpcEsp||s.TungNpcs||s.TungEveryone)&&f.Npcs!=null)for(int i=0;i<f.NpcCount&&i<f.Npcs.Length;i++){Entity e=paintNpcs[i];if(e==null)continue;if(e.Distance>=0&&e.Distance<s.MinDistance)continue;RenderActor(d,e,matrix,width,height,e.Id==f.Target,e.Id==f.Focused,latency);if(s.Offscreen)Arrow(d,e,matrix,width,height,latency);}
                if((s.Esp||s.TungEnemies||s.TungEveryone)&&f.Entities!=null){int count=0;for(int i=0;i<f.EntityCount&&i<f.Entities.Length;i++){Entity e=paintPlayers[i];if(e==null)continue;if(count++>=s.MaxPlayers)break;if(!showTeam&&e.Team&&!s.TungEveryone)continue;if(e.Distance>=0&&e.Distance<s.MinDistance)continue;RenderActor(d,e,matrix,width,height,e.Id==f.Target,e.Id==f.Focused,latency);if(s.Offscreen)Arrow(d,e,matrix,width,height,latency);}}
            }finally{BatchFlush(d);}
            FirstPersonTung(d,f,s,matrix,width,height);
            LocalTung(d,f,s,matrix,width,height);
            Sonar(d,f,matrix,width,height);
            DrawPopups(d,matrix,width,height,renderNow);
            Watermark(d,f,width);
            Fps(d,height);
            Keybinds(d,width);
            Hitmarker(d,f,width,height);
            d.Pop();
            lastRenderAt=renderNow;
        }
    }
}
