// C# 5 / .NET Framework 4.8 / Windows x64
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Sixteen {
    public partial class Engine {
        // The Tung Tung tab drives two different machines with one name. The character side
        // rewrites Motor6D rest transforms and part properties on the local rig; the ESP side
        // draws the log at every enemy's box. Nothing here shares state with the aim or silent
        // paths, so a dead joint offset cannot take the weapon down with it.
        sealed class TungJoint {
            public long Id, Part0, Part1, Primitive1;
            public int C0Offset;
            public byte[] C0;          // rotation block as captured, 36 bytes
            public byte[] C0Position;  // the 12 bytes behind the rotation, never rewritten
            public byte[] Applied;     // last rotation this module wrote
            public int Mode;           // 0 = untested, 1 = P0t*Q*P0 convention, 2 = transposed
            public int Side = 1;       // +1 right, -1 left, 0 not an arm
            public bool Arm, Landed;
        }
        sealed class TungPart {
            public long Id, Primitive, Model;
            public byte[] Color, Size;
            public float[] Reformed;   // log proportions applied to a body part, null for a fade
            public bool Alpha;         // this module owns the opacity; the head keeps the client's
            public float Transparency;
            public byte Collide;
            public bool Save;
            public int Role;   // 0 body, 1 weapon, 2 viewmodel arm, 3 the bat itself
        }

        readonly List<TungJoint> tungJoints = new List<TungJoint>();
        readonly List<TungPart> tungParts = new List<TungPart>();
        readonly Dictionary<long,double> tungModels = new Dictionary<long,double>();
        // Models whose rig is currently hidden. The ESP reads this so it only draws the log over a
        // body that is actually gone, instead of stacking a second Tung Tung on a normal avatar.
        static readonly HashSet<long> tungHidden = new HashSet<long>();
        public static bool TungMorphed(long model) {
            if (model < 0x10000) return false;
            lock (tungHidden) return tungHidden.Contains(model);
        }
        // True while the local rig is worn as the log. The overlay reads this to keep its stand-in
        // arms and local body log off the screen, because the real geometry is already wood.
        public bool LocalReformed() {
            return localModel > 0x10000 && TungMorphed(localModel);
        }
        long tungModel;
        int tungJointOffset = -1, tungJointCount;
        double tungAt, tungAvatarAt;
        string tungStatus = "off", tungDetail = "";
        // The rig the player actually sees in first person is not the character: it is a
        // Workspace/ViewModels/FirstPerson model named after the player, with Motor6D arms and an
        // ItemVisual weapon mesh. It is the only place a T-pose is visible and the only place the
        // gun exists, so joint and weapon work is aimed at it.
        long viewModelRig;
        double viewModelAt;
        double viewModelWait = .5;
        int vmWalk;
        string vmDebug = "";
        string viewModelLabel = "";
        bool tungArmsOn, tungWeaponOn;
        int tungSelection=-1;
        readonly object tungGate=new object();

        long CameraViewModel(){
            if(memory==null||workspace<0x10000)return 0;
            try{
                long camera=memory.Ptr(workspace+Off.CurrentCamera);
                if(camera<0x10000||memory.Class(camera)!="Camera")return 0;
                int budget=100;
                var queue=new Queue<Tuple<long,int>>();queue.Enqueue(Tuple.Create(camera,0));
                while(queue.Count>0&&budget>0){var node=queue.Dequeue();foreach(long child in memory.Children(node.Item1)){
                    if(--budget<0)break;
                    string cls=memory.Class(child),name=(memory.Name(child)??"").ToLowerInvariant();
                    if(cls=="Model"&&(name.Contains("viewmodel")||name=="arms"||name=="firstperson"))return child;
                    if(node.Item2<2&&(cls=="Model"||cls=="Folder"))queue.Enqueue(Tuple.Create(child,node.Item2+1));
                }}
            }catch(IOException){}
            return 0;
        }

        // The two arms of the first-person rig. ItemVisual children carry "Arm" in their names on
        // some weapon bundles, so the grip parts are excluded by name before fading.
        int ViewModelArms() {
            if (viewModelRig < 0x10000) return 0;
            var rig = new List<long>();
            int budget = 90;
            CollectParts(viewModelRig, rig, 3, ref budget);
            int touched = 0;
            foreach (long id in rig) {
                string name;
                try { name = memory.Name(id) ?? ""; } catch (IOException) { continue; }
                if (name.IndexOf("Arm", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (name.IndexOf("Item", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                TungPart part = Track(id, viewModelRig);
                if (part == null) continue;
                part.Role = 2;
                Hide(part);
                touched++;
            }
            return touched;
        }

        void RestoreViewModelArms() {
            for (int i = tungParts.Count - 1; i >= 0; i--) {
                TungPart part = tungParts[i];
                if (part.Role != 2) continue;
                RestorePart(part);
                tungParts.RemoveAt(i);
            }
        }

        // Restores the weapon subtree and the bat without touching the viewmodel arms, so the two
        // switches can be flipped independently.
        void RestoreWeapon() {
            for (int i = tungParts.Count - 1; i >= 0; i--) {
                TungPart part = tungParts[i];
                if (part.Model != viewModelRig) continue;
                if (part.Role != 1 && part.Role != 3) continue;
                RestorePart(part);
                tungParts.RemoveAt(i);
            }
        }

        // BasePart.Color3 and BasePart.Transparency live on the instance, Size on the primitive.
        // Materials are deliberately not written: the offset carries a 16-bit enum on some builds
        // and a 32-bit one on others, and colour plus size already reads as the log.
        const int PartColor = 0x11c, PartTransparency = 0x118, PartPrimitive = 0x178;
        const int PrimitiveSize = 0x1c4, PrimitiveRotation = 0xb0, PrimitivePosition = 0xd4, PrimitiveFlags = 0x1be;
        const int JointPart0 = 0x100, JointPart1 = 0x110;
        static readonly float[] Wood = new float[] { 0.784f, 0.545f, 0.184f };

        static double[] Ident() { return new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }; }
        static double[] Rotation(long primitive, Memory m) {
            byte[] b = m.Read(primitive + PrimitiveRotation, 36);
            double[] r = new double[9];
            for (int i = 0; i < 9; i++) r[i] = BitConverter.ToSingle(b, i * 4);
            return r;
        }
        static double[] Mul(double[] a, double[] b) {
            double[] r = new double[9];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++) {
                    double sum = 0;
                    for (int k = 0; k < 3; k++) sum += a[i * 3 + k] * b[k * 3 + j];
                    r[i * 3 + j] = sum;
                }
            return r;
        }
        static double[] Transpose(double[] a) {
            double[] r = new double[9];
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) r[j * 3 + i] = a[i * 3 + j];
            return r;
        }
        static double[] Column(double[] m, int c) { return new double[] { m[c], m[3 + c], m[6 + c] }; }
        static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        static double[] Cross(double[] a, double[] b) {
            return new double[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        }
        static double[] AxisAngle(double[] axis, double angle) {
            double x = axis[0], y = axis[1], z = axis[2];
            double n = Math.Sqrt(x * x + y * y + z * z);
            if (n < 1e-9) return Ident();
            x /= n; y /= n; z /= n;
            double c = Math.Cos(angle), s = Math.Sin(angle), t = 1 - c;
            return new double[] {
                t*x*x+c,   t*x*y-s*z, t*x*z+s*y,
                t*x*y+s*z, t*y*y+c,   t*y*z-s*x,
                t*x*z-s*y, t*y*z+s*x, t*z*z+c
            };
        }
        // Smallest rotation carrying one unit vector onto another. The degenerate pair is the
        // important part: an arm already pointing the wrong way by close to 180 degrees has no
        // preferred axis, so any perpendicular will do.
        static double[] FromTo(double[] a, double[] b) {
            double d = Dot(a, b);
            if (d > 0.99999) return Ident();
            if (d < -0.99999) {
                double[] axis = Cross(a, new double[] { 1, 0, 0 });
                if (Math.Sqrt(Dot(axis, axis)) < .1) axis = Cross(a, new double[] { 0, 1, 0 });
                return AxisAngle(axis, Math.PI);
            }
            return AxisAngle(Cross(a, b), Math.Acos(Math.Max(-1, Math.Min(1, d))));
        }
        static byte[] RotationBytes(double[] m) {
            byte[] b = new byte[36];
            for (int i = 0; i < 9; i++) Buffer.BlockCopy(BitConverter.GetBytes((float)m[i]), 0, b, i * 4, 4);
            return b;
        }

        // ------------------------------------------------------------------------------------
        // Joint discovery
        // ------------------------------------------------------------------------------------

        // Motor6D holds Part0 at 0x100 and Part1 at 0x110; the two CFrame properties follow as
        // 36 bytes of rotation plus a 12-byte position. The CFrame offsets move between builds,
        // so each joint is probed: a CFrame signature is nine floats whose rows are unit length
        // and mutually perpendicular, followed by three finite position floats. Two matches are
        // C0 then C1 in declaration order, and that ordering is checked per joint.
        int ProbeC0(Memory m, long joint) {
            for (int offset = 0x118; offset <= 0x1c0; offset += 4) {
                byte[] block;
                try { block = m.Read(joint + offset, 48); } catch (IOException) { return -1; }
                if (!Orthonormal(block, 0)) continue;
                bool finite = true;
                for (int i = 9; i < 12; i++) {
                    float v = BitConverter.ToSingle(block, i * 4);
                    if (float.IsNaN(v) || float.IsInfinity(v) || Math.Abs(v) > 5000) { finite = false; break; }
                }
                if (finite) return offset;
            }
            return -1;
        }
        static bool Orthonormal(byte[] b, int at) {
            float[] m = new float[9];
            for (int i = 0; i < 9; i++) {
                m[i] = BitConverter.ToSingle(b, at + i * 4);
                if (float.IsNaN(m[i]) || float.IsInfinity(m[i])) return false;
            }
            double x = m[0] * m[0] + m[3] * m[3] + m[6] * m[6];
            double y = m[1] * m[1] + m[4] * m[4] + m[7] * m[7];
            double z = m[2] * m[2] + m[5] * m[5] + m[8] * m[8];
            if (Math.Abs(x - 1) > .01 || Math.Abs(y - 1) > .01 || Math.Abs(z - 1) > .01) return false;
            double xy = m[0] * m[1] + m[3] * m[4] + m[6] * m[7];
            double xz = m[0] * m[2] + m[3] * m[5] + m[6] * m[8];
            double yz = m[1] * m[2] + m[4] * m[5] + m[7] * m[8];
            return Math.Abs(xy) < .01 && Math.Abs(xz) < .01 && Math.Abs(yz) < .01;
        }

        // Workspace/ViewModels/FirstPerson/<player name> - <weapon> - <weapon>. Resolved by the
        // local player's own name so a lobby where every client carries a different gun still
        // finds the one on this screen. Cached for half a second: the model is rebuilt on every
        // weapon switch.
        void ResolveViewModel() {
            double now = watch.Elapsed.TotalSeconds;
            if (now - viewModelAt < viewModelWait) return;
            viewModelAt = now;
            if (memory == null || workspace < 0x10000) {
                // The sampler publishes Workspace late in a session and a failed world resolve can
                // leave it empty for a beat. A miss is retried quickly and the last good rig is
                // kept, because a weapon switch is not the only thing that empties this pointer.
                viewModelWait = .1;
                vmDebug = "no workspace";
                return;
            }
            long previous = viewModelRig;
            string previousLabel = viewModelLabel;
            long pick = 0;
            viewModelLabel = "";
            long container = 0, firstPerson = 0;
            vmWalk = 0; vmDebug = "";
            try {
                foreach (long child in memory.Children(workspace)) {
                    vmWalk++;
                    string name;
                    try { name = (memory.Name(child) ?? "").Trim(); } catch (IOException) { continue; }
                    if (name == "ViewModels") { container = child; break; }
                }
            } catch (IOException ex) { vmDebug = ex.GetType().Name; }
            if (container == 0) {
                long fallback=CameraViewModel();
                if(fallback!=previous){RestoreViewModelArms();RestoreWeapon();RestoreJoints();tungJoints.Clear();tungArmsOn=tungWeaponOn=false;}
                viewModelRig=fallback;
                viewModelLabel=fallback>0x10000?"camera viewmodel":"";
                viewModelWait = .1;
                vmDebug = "ws=0x" + workspace.ToString("X") + " walk=" + vmWalk;
                return;
            }
            try {
                foreach (long child in memory.Children(container)) {
                    string name;
                    try { name = (memory.Name(child) ?? "").Trim(); } catch (IOException) { continue; }
                    if (name == "FirstPerson") { firstPerson = child; break; }
                }
            } catch (IOException) { }
            if (firstPerson == 0) firstPerson = container;
            string me = "";
            try { if (local > 0x10000) me = (memory.Name(local) ?? "").Trim(); } catch (IOException) { }
            long first = 0;
            try {
                foreach (long child in memory.Children(firstPerson)) {
                    if (first == 0) first = child;
                    string name;
                    try { name = (memory.Name(child) ?? "").Trim(); } catch (IOException) { continue; }
                    if (me.Length > 0 && name.StartsWith(me, StringComparison.OrdinalIgnoreCase)) { pick = child; break; }
                }
            } catch (IOException) { }
            // Some bundles parent the weapon models straight under ViewModels and keep FirstPerson
            // as a marker. One level of that is enough to find ours.
            if (pick == 0 && first == 0) {
                try {
                    foreach (long child in memory.Children(container)) {
                        if (child == firstPerson) continue;
                        if (first == 0) first = child;
                        string name;
                        try { name = (memory.Name(child) ?? "").Trim(); } catch (IOException) { continue; }
                        if (me.Length > 0 && name.StartsWith(me, StringComparison.OrdinalIgnoreCase)) { pick = child; break; }
                    }
                } catch (IOException) { }
            }
            if (pick == 0) pick = first;
            if (pick == 0) {
                viewModelWait = .1;
                vmDebug = "c=0x" + container.ToString("X") + " fp=0x" + firstPerson.ToString("X") + " me=\"" + me + "\"";
                viewModelRig = previous; viewModelLabel = previousLabel;
                return;
            }
            viewModelWait = .5;
            viewModelRig = pick;
            try { viewModelLabel = (memory.Name(pick) ?? "").Trim(); } catch (IOException) { }
            if (pick != previous) {
                RestoreViewModelArms();RestoreWeapon();RestoreJoints();tungArmsOn=tungWeaponOn=false;
                // A weapon switch rebuilds the rig; the old joints point at freed parts.
                tungJoints.Clear();
                tungJointCount = 0;
            }
        }

        // Motor6D instances sit under the character model in R15 and under the torso in R6, so
        // both depths are scanned once per character and cached until the model changes.
        //
        // A modern rig can ship with no Motor6Ds at all: this client builds R15 characters out of
        // AnimationConstraint plus BallSocketConstraint, and those hold attachments, not parts, so
        // there is no rest CFrame to bend into a T-pose. The visible arms in first person live on
        // the ViewModels rig, which is still Motor6D driven, so that rig is scanned too and the
        // T-pose lands where the player can see it.
        void BuildJoints() {
            tungJoints.Clear();
            tungJointCount = 0;
            tungStatus = "scanning";
            if (memory == null) { tungStatus = "no character"; return; }
            ResolveViewModel();
            var rigs = new List<long>();
            if (localModel > 0x10000) rigs.Add(localModel);
            if (viewModelRig > 0x10000 && viewModelRig != localModel) rigs.Add(viewModelRig);
            var found = new List<long>();
            foreach (long rig in rigs) {
                try {
                    foreach (long child in memory.Children(rig)) {
                        string cls;
                        try { cls = memory.Class(child); } catch (IOException) { continue; }
                        if (cls == "Motor6D") { found.Add(child); continue; }
                        // The viewmodel keeps its Motor6Ds under HumanoidRootPart, and a classic R6
                        // character keeps them under the torso, so one extra level is enough.
                        if (cls != "Part" && cls != "MeshPart" && cls != "UnionOperation" && cls != "Model") continue;
                        try {
                            foreach (long grand in memory.Children(child)) {
                                if (memory.Class(grand) == "Motor6D") found.Add(grand);
                                else if (memory.Class(grand) == "Model")
                                    foreach (long deep in memory.Children(grand)) if (memory.Class(deep) == "Motor6D") found.Add(deep);
                            }
                        } catch (IOException) { }
                    }
                } catch (IOException) { }
            }
            if (found.Count == 0) { tungStatus = localModel > 0x10000 || viewModelRig > 0x10000 ? "no Motor6D (constraint rig)" : "no character"; return; }
            foreach (long id in found) {
                long part0, part1;
                try {
                    part0 = memory.Ptr(id + JointPart0);
                    part1 = memory.Ptr(id + JointPart1);
                } catch (IOException) { continue; }
                if (part0 < 0x10000 || part1 < 0x10000) continue;
                int offset = ProbeC0(memory, id);
                if (offset < 0) continue;
                var joint = new TungJoint { Id = id, Part0 = part0, Part1 = part1, C0Offset = offset };
                try {
                    joint.C0 = memory.Read(id + offset, 36);
                    joint.C0Position = memory.Read(id + offset + 36, 12);
                    joint.Primitive1 = memory.Ptr(part1 + PartPrimitive);
                    string name = memory.Name(part1) ?? "";
                    if (name.IndexOf("Right", StringComparison.OrdinalIgnoreCase) >= 0 && name.IndexOf("Arm", StringComparison.OrdinalIgnoreCase) >= 0) { joint.Side = 1; joint.Arm = true; }
                    else if (name.IndexOf("Left", StringComparison.OrdinalIgnoreCase) >= 0 && name.IndexOf("Arm", StringComparison.OrdinalIgnoreCase) >= 0) { joint.Side = -1; joint.Arm = true; }
                    else joint.Side = 0;
                } catch (IOException) { continue; }
                if (!Orthonormal(joint.C0, 0)) continue;
                tungJoints.Add(joint);
                if (joint.Arm) tungJointCount++;
            }
            if (tungJoints.Count > 0 && tungJointOffset < 0) tungJointOffset = tungJoints[0].C0Offset;
            tungStatus = tungJoints.Count == 0 ? "no joints" : "joints=" + tungJoints.Count + " arms=" + tungJointCount;
        }

        // ------------------------------------------------------------------------------------
        // Pose
        // ------------------------------------------------------------------------------------

        // A T-pose is a rest-offset change, not an animation: Roblox's animation layer writes the
        // joint Transform every frame but leaves C0 alone, so one write holds. The write is still
        // re-asserted on the hold cadence because a respawn or a rig rebuild resets it silently.
        //
        // Part1's world rotation is Part0 * C0 * C1^-1, so left-multiplying C0 by a world-space
        // rotation Q rotates the arm by Q. Q maps the arm's current down axis onto the torso's X
        // axis, which is exactly horizontal. Expressed in Part0's frame, C0 becomes
        // P0t * Q * P0 * C0. If the build stores the rotation transposed the result lands nowhere,
        // so each joint keeps a mode byte and the next tick verifies which convention took.
        void PoseJoint(TungJoint joint, bool force) {
            double[] p0 = Rotation(memory.Ptr(joint.Part0 + PartPrimitive), memory);
            double[] p1 = Rotation(joint.Primitive1, memory);
            double[] down = Column(p1, 1);
            var a = new double[] { -down[0], -down[1], -down[2] };
            double[] torsoX = Column(p0, 0);
            var h = new double[] { torsoX[0] * joint.Side, torsoX[1] * joint.Side, torsoX[2] * joint.Side };
            bool level = Math.Abs(a[1]) < .2;
            if (level && !force) { joint.Landed = true; return; }
            double[] q = FromTo(a, h);
            double[] c0 = RotationOf(joint.C0);
            double[] target = joint.Mode == 2
                ? Mul(Mul(p0, q), Mul(Transpose(p0), c0))
                : Mul(Mul(Transpose(p0), q), Mul(p0, c0));
            if (joint.Mode == 0) target = Mul(Mul(Transpose(p0), q), Mul(p0, c0));
            byte[] bytes = RotationBytes(target);
            if (joint.Applied != null && Same(joint.Applied, bytes)) return;
            memory.SetBytes(joint.Id + joint.C0Offset, bytes);
            joint.Applied = bytes;
            if (joint.Mode == 0) joint.Mode = 1;
            else if (joint.Mode == 1 && !level) joint.Mode = 2;
        }
        static double[] RotationOf(byte[] block) {
            double[] m = new double[9];
            for (int i = 0; i < 9; i++) m[i] = BitConverter.ToSingle(block, i * 4);
            return m;
        }
        static bool Same(byte[] a, byte[] b) {
            if (a == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        void RestoreJoints() {
            foreach (TungJoint joint in tungJoints) {
                if (joint.C0 == null) continue;
                try { memory.SetBytes(joint.Id + joint.C0Offset, joint.C0); } catch (IOException) { }
                joint.Applied = null;
                joint.Landed = false;
                joint.Mode = 0;
            }
        }

        // ------------------------------------------------------------------------------------
        // Part morph
        // ------------------------------------------------------------------------------------

        TungPart Track(long part, long model) {
            foreach (TungPart existing in tungParts) if (existing.Id == part) return existing;
            var entry = new TungPart { Id = part, Model = model };
            try {
                entry.Primitive = memory.Ptr(part + PartPrimitive);
                if (entry.Primitive < 0x10000) return null;
                entry.Color = memory.Read(part + PartColor, 12);
                entry.Size = memory.Read(entry.Primitive + PrimitiveSize, 12);
                entry.Transparency = memory.Float(part + PartTransparency);
                entry.Collide = memory.Read(entry.Primitive + PrimitiveFlags, 1)[0];
            } catch (IOException) { return null; }
            tungParts.Add(entry);
            return entry;
        }

        void RestoreParts() {
            foreach (TungPart part in tungParts) RestorePart(part);
            tungParts.Clear();
            tungModels.Clear();
            lock (tungHidden) tungHidden.Clear();
        }

        // Restoring one model matters for TungEveryone: a player who walks out of range has to get
        // their body back without disturbing every other morphed rig.
        void RestorePartsOf(long model) {
            for (int i = tungParts.Count - 1; i >= 0; i--) {
                TungPart part = tungParts[i];
                if (part.Model != model) continue;
                RestorePart(part);
                tungParts.RemoveAt(i);
            }
            lock (tungHidden) tungHidden.Remove(model);
        }

        // Re-asserts the reform without re-walking the tree. The client owns these properties and
        // an animation controller or a respawn can hand a part its authored value back, which is
        // the "normal avatar flickering through" state. A part whose reform was a fade stays at
        // 100 % transparency; a reformed part gets its log size, wood colour and opacity again.
        int Rehide(long model) {
            int touched = 0;
            foreach (TungPart part in tungParts) {
                if (part.Model != model) continue;
                try {
                    if (part.Reformed != null) {
                        Put(part.Primitive + PrimitiveSize, Floats(part.Reformed));
                        Put(part.Id + PartColor, Floats(Wood));
                        if (part.Alpha) PutFloat(part.Id + PartTransparency, 0f);
                    } else PutFloat(part.Id + PartTransparency, 1f);
                    touched++;
                } catch (IOException) { }
            }
            return touched;
        }

        void RestorePart(TungPart part) {
            if (part == null || !part.Save) return;
            try {
                if (memory.Ptr(part.Id + PartPrimitive) != part.Primitive) return;
                memory.SetBytes(part.Primitive + PrimitiveSize, part.Size);
                memory.SetBytes(part.Id + PartColor, part.Color);
                memory.SetFloat(part.Id + PartTransparency, part.Transparency);
                memory.SetBytes(part.Primitive + PrimitiveFlags, new byte[] { part.Collide });
            } catch (IOException) { }
        }

        // Transparency is the whole trick. A part that is faded out still collides and still has
        // its hitbox, so the character keeps standing on the map while the only thing the player
        // sees is the ESP log drawn over the same screen box. Scaling the rig into the log shape
        // was the wrong lane: shirts, accessories and leftover limbs stayed visible around it,
        // which is the "something weird" every screenshot showed.
        void Hide(TungPart part) {
            if (part == null) return;
            try {
                PutFloat(part.Id + PartTransparency, 1f);
                part.Save = true;
            } catch (IOException) { }        }

        static bool IsPart(string cls) {
            return cls == "Part" || cls == "MeshPart" || cls == "UnionOperation" || cls == "WedgePart" || cls == "TrussPart" || cls == "CornerWedgePart";
        }

        // Depth-limited walk, capped by a budget so a game with a fat accessory tree cannot turn a
        // visual toggle into a memory crawl.
        void CollectParts(long root, List<long> into, int depth, ref int budget) {
            if (depth < 0 || budget <= 0) return;
            IEnumerable<long> children;
            try { children = memory.Children(root); } catch (IOException) { return; }
            foreach (long child in children) {
                if (budget-- <= 0) return;
                string cls;
                try { cls = memory.Class(child); } catch (IOException) { continue; }
                if (IsPart(cls)) { into.Add(child); continue; }
                // Tools are the weapon, and the weapon has its own switch. Walking into one here
                // faded the held gun out with the body, which is not what "replace my avatar"
                // means when TungWeapon is off.
                if (cls == "Accessory" || cls == "Model" || cls == "Folder" || cls == "Humanoid" || cls == "ObjectValue") CollectParts(child, into, depth - 1, ref budget);
            }
        }

        long Named(long model, params string[] names) {
            foreach (string name in names) {
                try {
                    long part = memory.Find(model, name, false);
                    if (part > 0x10000) return part;
                } catch (IOException) { }
            }
            return 0;
        }

        // Client-side reform. The local rig is the only thing the player sees, and Size, Color3
        // and Transparency are local property writes, so the avatar can be turned into the log
        // without touching the server. Every BasePart under the model, accessories included, is
        // recoloured; head and torso take log proportions so the silhouette reads as one piece,
        // and the limbs are only thinned, never lengthened, so the hull still stands on the floor.
        //
        // `body` false keeps the old behaviour and fades just the arms, which is the arms-only
        // switch. Both paths save the original bytes first, so the toggle reverts exactly.
        int Avatar(long model, bool body) {
            if (model < 0x10000) return 0;
            if (localRoot > 0x10000) {
                V3 mine;
                try { mine = Position(localRoot); } catch (IOException) { mine = new V3(); }
                V3 theirs;
                try { theirs = Position(Named(model, "HumanoidRootPart") == 0 ? model : Named(model, "HumanoidRootPart")); } catch (IOException) { theirs = new V3(); }
                if (mine.Valid && theirs.Valid && V3.Sub(theirs, mine).Length > 320) return 0;
            }
            var parts = new List<long>();
            int budget = body ? 220 : 180;
            CollectParts(model, parts, 3, ref budget);
            int touched = 0;
            foreach (long id in parts) {
                string name;
                try { name = memory.Name(id) ?? ""; } catch (IOException) { continue; }
                if (!body && name.IndexOf("Arm", StringComparison.OrdinalIgnoreCase) < 0) continue;
                TungPart part = Track(id, model);
                if (part == null) continue;
                if (!body) { Hide(part); touched++; continue; }
                part.Role = 0;
                part.Reformed = null;
                Hide(part);
                if(part.Save)touched++;
            }
            if (body && touched > 0) lock (tungHidden) tungHidden.Add(model);
            return touched;
        }

        static bool LogPart(string name) {
            if (name == "Head" || name == "Torso") return true;
            return name.IndexOf("Torso", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Arm", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Leg", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Foot", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Hand", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // First person is the ViewModels rig, not the character. When the avatar is reformed the
        // arms on screen have to be wood too, so they are resized and recoloured in place instead
        // of being faded out and replaced by a drawn stand-in.
        int ViewModelReform() {
            if (viewModelRig < 0x10000) return 0;
            var rig = new List<long>();
            int budget = 90;
            CollectParts(viewModelRig, rig, 3, ref budget);
            int touched = 0;
            foreach (long id in rig) {
                string name;
                try { name = memory.Name(id) ?? ""; } catch (IOException) { continue; }
                if (name.IndexOf("Arm", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (name.IndexOf("Item", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                TungPart part = Track(id, viewModelRig);
                if (part == null) continue;
                part.Role = 2;
                float x = Math.Abs(BitConverter.ToSingle(part.Size, 0));
                float y = Math.Abs(BitConverter.ToSingle(part.Size, 4));
                float z = Math.Abs(BitConverter.ToSingle(part.Size, 8));
                part.Reformed = new float[] { Math.Min(x, 1.0f), y, Math.Min(z, 1.0f) };
                part.Alpha = true;
                try {
                    Put(part.Primitive + PrimitiveSize, Floats(part.Reformed));
                    Put(part.Id + PartColor, Floats(Wood));
                    if (part.Alpha) PutFloat(part.Id + PartTransparency, 0f);
                    part.Save = true;
                    touched++;
                } catch (IOException) { }
            }
            return touched;
        }

        // Log proportions per body part. Null means "recolour only, keep the authored size",
        // which is what every accessory gets: a hat stretched to log size is a floating slab.
        static float[] LogSize(string name, TungPart part) {
            if (name == "HumanoidRootPart") return null;
            float x = Math.Abs(BitConverter.ToSingle(part.Size, 0));
            float y = Math.Abs(BitConverter.ToSingle(part.Size, 4));
            float z = Math.Abs(BitConverter.ToSingle(part.Size, 8));
            if (name == "Head") return new float[] { 2.3f, 2.3f, 2.3f };
            if (name == "Torso" || name.IndexOf("UpperTorso", StringComparison.OrdinalIgnoreCase) >= 0) return new float[] { 2.3f, 2.6f, 1.5f };
            if (name.IndexOf("LowerTorso", StringComparison.OrdinalIgnoreCase) >= 0) return new float[] { 2.1f, 1.4f, 1.4f };
            if (name.IndexOf("Foot", StringComparison.OrdinalIgnoreCase) >= 0) return new float[] { .9f, .5f, 1.3f };
            // Limbs are thinned, never lengthened. Stretching a limb moves nothing in the joint
            // chain, so the mesh would grow through the floor and the next segment with it.
            if (name.IndexOf("Arm", StringComparison.OrdinalIgnoreCase) >= 0) return new float[] { Math.Min(x, .8f), y, Math.Min(z, .8f) };
            if (name.IndexOf("Leg", StringComparison.OrdinalIgnoreCase) >= 0) return new float[] { Math.Min(x, .9f), y, Math.Min(z, .9f) };
            return null;
        }

        static byte[] Floats(float[] values) {
            byte[] data = new byte[values.Length * 4];
            for (int i = 0; i < values.Length; i++) Buffer.BlockCopy(BitConverter.GetBytes(values[i]), 0, data, i * 4, 4);
            return data;
        }

        // A write into the live client costs milliseconds, a read costs microseconds, and this
        // module re-asserts sizes and colours ten times a second. Reading first is the difference
        // between a reform that rides along and a reform that eats the frame budget.
        bool SameBytes(long address, byte[] data) {
            try {
                byte[] live = memory.Read(address, data.Length);
                if (live == null || live.Length != data.Length) return false;
                for (int i = 0; i < data.Length; i++) if (live[i] != data[i]) return false;
                return true;
            } catch (IOException) { return false; }
        }
        void Put(long address, byte[] data) {
            if (!SameBytes(address, data)) memory.SetBytes(address, data);
        }
        void PutFloat(long address, float value) {
            Put(address, BitConverter.GetBytes(value));
        }

        // The first-person weapon. A Tool's handle is the usual case, but shooters routinely keep
        // the viewmodel under the camera instead, so both are scanned and the biggest BasePart in
        // either subtree becomes the bat. Its longest axis keeps its direction and grows to bat
        // length; the other two shrink, which turns any rifle or pistol mesh into a wooden club
        // without needing an asset. Everything else in that subtree is hidden so the muzzle, the
        // magazine and the sight do not float around the bat.
        // Locates the parts of the equipped weapon. The live client keeps the first-person gun in
        // Workspace/ViewModels/FirstPerson/<player> - <weapon>, so the ItemVisual subtree under
        // that model is the gun; a Tool under the character is still checked first for games that
        // hand the weapon to the character instead. Read-only, so --tung-test can report exactly
        // what the live client would turn into the bat.
        int BatScan(List<long> parts) {
            parts.Clear();
            int budget = 90;
            try {
                if (localModel > 0x10000) {
                    foreach (long child in memory.Children(localModel)) {
                        string cls;
                        try { cls = memory.Class(child); } catch (IOException) { continue; }
                        if (cls == "Tool") CollectParts(child, parts, 2, ref budget);
                    }
                }
            } catch (IOException) { }
            if (parts.Count > 0) return parts.Count;
            ResolveViewModel();
            if (viewModelRig < 0x10000) return 0;
            long visual = 0;
            try { visual = memory.Find(viewModelRig, "ItemVisual", false); } catch (IOException) { }
            if (visual > 0x10000) {
                int deep = 70;
                CollectParts(visual, parts, 3, ref deep);
            }
            if (parts.Count == 0) {
                // No ItemVisual: take every part of the rig except the arms, the camera and the
                // root, which are the rig itself rather than the thing in its hands.
                var all = new List<long>();
                int walk = 90;
                CollectParts(viewModelRig, all, 3, ref walk);
                foreach (long id in all) {
                    string name;
                    try { name = memory.Name(id) ?? ""; } catch (IOException) { continue; }
                    if (name.IndexOf("Arm", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (name.IndexOf("Camera", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (name.IndexOf("HumanoidRootPart", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    parts.Add(id);
                }
            }
            return parts.Count;
        }

        long BatBest(List<long> parts, out float extent) {
            long best = 0;
            extent = 0;
            foreach (long id in parts) {
                try {
                    long primitive = memory.Ptr(id + PartPrimitive);
                    if (primitive < 0x10000) continue;
                    byte[] size = memory.Read(primitive + PrimitiveSize, 12);
                    for (int i = 0; i < 3; i++) {
                        float value = Math.Abs(BitConverter.ToSingle(size, i * 4));
                        if (value > extent) { extent = value; best = id; }
                    }
                } catch (IOException) { }
            }
            return best;
        }

        int Bat() {
            if (memory == null || workspace == 0) return 0;
            var parts = new List<long>();
            if (BatScan(parts) == 0) return 0;
            float extent;
            long best = BatBest(parts, out extent);
            if (best == 0 || extent < .15f) return 0;
            // Everything else the rig draws is faded: the rifle body, magazine, sight and both
            // hand-grip parts. The arms are left alone because they are the player, and the
            // T-pose switch owns them.
            var rig = new List<long>();
            int walk = 90;
            CollectParts(viewModelRig, rig, 3, ref walk);
            int touched = 0;
            foreach (long id in rig) {
                if (id == best) continue;
                string name;
                try { name = memory.Name(id) ?? ""; } catch (IOException) { continue; }
                if (name.IndexOf("Arm", StringComparison.OrdinalIgnoreCase) >= 0 && name.IndexOf("Item", StringComparison.OrdinalIgnoreCase) < 0) continue;
                TungPart other = Track(id, viewModelRig);
                if (other == null) continue;
                other.Role = 1;
                Hide(other);
                touched++;
            }
            foreach (long id in parts) {
                if (id == best) continue;
                TungPart other = Track(id, viewModelRig);
                if (other == null) continue;
                if (!other.Save) { other.Role = 1; Hide(other); touched++; }
            }
            TungPart bat = Track(best, viewModelRig);
            if (bat != null) bat.Role = 3;
            if (Bat(bat)) touched++;
            return touched;
        }

        bool Bat(TungPart part) {
            if (part == null) return false;
            float[] size = new float[3];
            for (int i = 0; i < 3; i++) size[i] = Math.Abs(BitConverter.ToSingle(part.Size, i * 4));
            int axis = 0;
            if (size[1] > size[axis]) axis = 1;
            if (size[2] > size[axis]) axis = 2;
            byte[] bytes = new byte[12];
            byte[] color = new byte[12];
            for (int i = 0; i < 3; i++) {
                float value = i == axis ? 3.6f : .34f;
                Buffer.BlockCopy(BitConverter.GetBytes(value), 0, bytes, i * 4, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(Wood[i]), 0, color, i * 4, 4);
            }
            try {
                Put(part.Primitive + PrimitiveSize, bytes);
                Put(part.Id + PartColor, color);
                PutFloat(part.Id + PartTransparency, 0f);
                if ((part.Collide & 8) != 0) Put(part.Primitive + PrimitiveFlags, new byte[] { (byte)(part.Collide & ~8) });
                part.Save = true;
                return true;
            } catch (IOException) { return false; }
        }

        // World position of the thing in the player's hands, for the first-person Tung draw. The
        // bat is the biggest live viewmodel part; the fallback is the right arm's tip, so the arms
        // still converge somewhere sensible before the weapon has been scanned.
        public bool TungHand(out V3 point) {
            point = new V3();
            if (memory == null) return false;
            var parts = new List<long>();
            if (BatScan(parts) == 0) return false;
            float extent;
            long best = BatBest(parts, out extent);
            if (best == 0) return false;
            try {
                long primitive = memory.Ptr(best + PartPrimitive);
                if (primitive < 0x10000) return false;
                point = memory.Vector(primitive + PrimitivePosition);
                return point.Valid;
            } catch (IOException) { return false; }
        }

        // ------------------------------------------------------------------------------------
        // Tick
        // ------------------------------------------------------------------------------------

        void TungTick(Settings s) {
            if (memory == null || Paused) { RestoreTung(); return; }
            bool pose = s.TungPose, arms = s.TungArms, weapon = s.TungWeapon, avatar = s.TungAvatar, everyone = s.TungEveryone;
            int selection=(pose?1:0)|(arms?2:0)|(weapon?4:0)|(avatar?8:0)|(everyone?16:0);
            if (!pose && !arms && !weapon && !avatar && !everyone) { if (tungModel != 0 || tungParts.Count > 0) RestoreTung(); return; }
            if (localModel < 0x10000) { tungStatus = "no character"; return; }
            if (tungModel != localModel) { RestoreTung(); tungModel = localModel; }
            if(selection!=tungSelection){RestoreTung();tungModel=localModel;tungSelection=selection;tungAt=tungAvatarAt=-1;}
            ResolveViewModel();
            double now = watch.Elapsed.TotalSeconds;
            // Joints and the local rig ride the fast cadence; other players' rigs are pure visuals
            // and only need re-asserting twice a second, because the server rewrites them rarely.
            if (now - tungAt >= .1) {
                tungAt = now;
                if (tungJoints.Count == 0 && pose) BuildJoints();
                int posed = 0, landed = 0, morphed = 0;
                string fault = "";
                if (pose) try {
                    foreach (TungJoint joint in tungJoints) {
                        if (!joint.Arm) continue;
                        try { PoseJoint(joint, false); posed++; if (joint.Landed) landed++; } catch (Exception ex) { fault = "pose:" + ex.GetType().Name; }
                    }
                } catch (Exception ex) { fault = "joints:" + ex.GetType().Name; }
                if (!pose && tungJoints.Count > 0) RestoreJoints();
                // One walk per model, then a cheap transparency re-assert: the client can hand a
                // part its old value back (respawn, animation controller), and a body that comes
                // back is exactly the leftover-limb bug the first build shipped with.
                if (avatar) {
                    try {
                        if (!TungMorphed(localModel)) morphed += Avatar(localModel, true);
                        else morphed += Rehide(localModel);
                    } catch (Exception ex) { fault = "avatar:" + ex.GetType().Name; }
                }
                if (arms && !avatar) try { morphed += Avatar(localModel, false); } catch (Exception ex) { fault = "avatar:" + ex.GetType().Name; }
                // First person: the arms on screen belong to the ViewModels rig, not the character.
                // A reformed avatar gets those arms turned into wood in place; the arms-only switch
                // still fades them and lets the painter draw the stand-in.
                if (avatar || arms) {
                    try { morphed += ViewModelArms(); tungArmsOn = true; }
                    catch (Exception ex) { fault = "vmarm:" + ex.GetType().Name; }
                } else if (tungArmsOn) { RestoreViewModelArms(); tungArmsOn = false; }
                if (weapon) try { morphed += Bat(); tungWeaponOn = true; } catch (Exception ex) { fault = "weapon:" + ex.GetType().Name; }
                else if (tungWeaponOn) { RestoreWeapon(); tungWeaponOn = false; }
                if(pose&&tungJointCount==0)fault="T-pose unavailable: no supported arm joints";
                if(weapon&&viewModelRig==0&&morphed==0)fault="Bat unavailable: no equipped Tool or supported viewmodel";
                if (fault.Length > 0) tungStatus = fault;
                else tungStatus = "pose=" + posed + "/" + landed + " morph=" + morphed + " joints=" + tungJoints.Count + " parts=" + tungParts.Count;
                if (viewModelLabel.Length > 0) tungDetail = "vm=" + viewModelLabel;
            }
            // Twice a second is enough for bodies that only move through the server. Models that
            // leave the radius get their parts back, so a busy server does not accumulate hidden
            // rigs behind the player.
            if (everyone && now - tungAvatarAt >= .5) {
                tungAvatarAt = now;
                int models = 0;
                var live = new HashSet<long>();
                try {
                    Actor[] players = actorsView, npcs = npcsView;
                    for (int i = 0; i < players.Length && models < 40; i++) {
                        if (players[i] == null || players[i].Model == localModel) continue;
                        long model = players[i].Model;
                        if (TungMorphed(model)) { Rehide(model);live.Add(model); models++; continue; }
                        try { if (Avatar(model, true) > 0) { live.Add(model); models++; } } catch (Exception) { }
                    }
                    for (int i = 0; i < npcs.Length && models < 40; i++) {
                        if (npcs[i] == null) continue;
                        long model = npcs[i].Model;
                        if (TungMorphed(model)) { Rehide(model);live.Add(model); models++; continue; }
                        try { if (Avatar(model, true) > 0) { live.Add(model); models++; } } catch (Exception) { }
                    }
                } catch (Exception ex) { tungStatus = "everyone:" + ex.GetType().Name; }
                var drop = new List<long>();
                lock (tungHidden) {
                    foreach (long model in tungHidden) {
                        if (model == localModel || live.Contains(model)) continue;
                        drop.Add(model);
                    }
                }
                foreach (long model in drop) try { RestorePartsOf(model); } catch (IOException) { }
                tungDetail = "models=" + models;
            }
            if (!arms && !weapon && !avatar && !everyone && tungParts.Count > 0) RestoreParts();
        }

        void RestoreTung() {
            if (memory == null) { tungJoints.Clear(); tungParts.Clear(); tungModels.Clear();lock(tungHidden)tungHidden.Clear();tungModel = 0; tungStatus = "off";tungDetail="";tungSelection=-1; return; }
            try { RestoreJoints(); } catch (IOException) { }
            try { RestoreParts(); } catch (IOException) { }
            tungJoints.Clear();
            tungModel = 0;
            tungArmsOn = tungWeaponOn = false;
            tungStatus = "off";
            tungDetail="";tungSelection=-1;
        }

        public string TungStatus() { return tungStatus + (tungDetail.Length > 0 ? " · " + tungDetail : ""); }

        // Box audit. A box that trails the model is either paired with a stale matrix or derived
        // from a stale position; this prints, per entity, the live world AABB, the projected rect
        // and the projected root, so the two can be compared numerically instead of by eye.
        public string EspAudit(int limit) {
            var log = new StringBuilder();
            try {
                Thread.Sleep(3200);
                Frame f = Current;
                if (!f.Ready || f.Matrix == null) return "FAIL: no frame\r\n" + f.Status + "\r\n" + f.Detail + "\r\n";
                log.AppendLine("matrix age=" + ((Stopwatch.GetTimestamp() - f.Stamp) / (double)Stopwatch.Frequency * 1000).ToString("F2", CultureInfo.InvariantCulture) + " ms  entities=" + f.EntityCount + " npcs=" + f.NpcCount + " readMs=" + f.ReadMs.ToString("F2", CultureInfo.InvariantCulture));
                int shown = 0;
                for (int i = 0; i < f.EntityCount && shown < limit; i++) {
                    Entity e = f.Entities[i];
                    if (e == null || e.Bounds == null || e.Bounds.Length < 8) continue;
                    V3 min = e.Bounds[0], max = e.Bounds[0];
                    foreach (V3 p in e.Bounds) {
                        if (p.X < min.X) min.X = p.X; if (p.Y < min.Y) min.Y = p.Y; if (p.Z < min.Z) min.Z = p.Z;
                        if (p.X > max.X) max.X = p.X; if (p.Y > max.Y) max.Y = p.Y; if (p.Z > max.Z) max.Z = p.Z;
                    }
                    P2 lo, hi;
                    bool box = ScreenBounds(e.Bounds, new V3(), f.Matrix, f.Width, f.Height, out lo, out hi);
                    P2 root;
                    bool rootOk = Project(e.Root, f.Matrix, f.Width, f.Height, out root);
                    log.AppendLine(e.Name + " size=" + (max.X - min.X).ToString("F2", CultureInfo.InvariantCulture) + "x" + (max.Y - min.Y).ToString("F2", CultureInfo.InvariantCulture) + "x" + (max.Z - min.Z).ToString("F2", CultureInfo.InvariantCulture)
                        + " box=" + (box ? lo.X.ToString("F0") + "," + lo.Y.ToString("F0") + " " + hi.X.ToString("F0") + "," + hi.Y.ToString("F0") : "off")
                        + " root=" + (rootOk ? root.X.ToString("F0") + "," + root.Y.ToString("F0") : "off")
                        + " dist=" + e.Distance.ToString("F0"));
                    shown++;
                }
                return log.ToString();
            } catch (Exception ex) {
                return "FAIL: " + ex.GetType().Name + ": " + ex.Message + "\r\n" + log;
            }
        }

        // Read-only hierarchy dump. The live rig decides what the character really looks like:
        // whether Motor6Ds sit under the model, under a part, or under a container the old fixed
        // offsets never visited, and where the first-person viewmodel is parented. --tung-test
        // reads it when a probe fails instead of guessing at another offset.
        public string TungDump() {
            var log = new StringBuilder();
            try {
                Thread.Sleep(200);
                if (memory == null || localModel < 0x10000) return "FAIL: local character unavailable\r\n"+Current.Status+"\r\n"+Current.Detail;
                log.AppendLine("model=0x" + localModel.ToString("X") + " class=" + SafeClass(localModel) + " name=\"" + SafeName(localModel) + "\"");
                V3 root = new V3();
                try { if (localRoot > 0x10000) root = Position(localRoot); } catch (IOException) { }
                log.AppendLine("root=0x" + localRoot.ToString("X") + " pos=" + (root.Valid ? root.X.ToString("F2", CultureInfo.InvariantCulture) + "," + root.Y.ToString("F2", CultureInfo.InvariantCulture) + "," + root.Z.ToString("F2", CultureInfo.InvariantCulture) : "invalid"));
                int budget = 460;
                DumpTree(localModel, 0, 4, log, ref budget);
                long camera = 0;
                try { camera = workspace == 0 ? 0 : memory.Ptr(workspace + 0x4a8); } catch (IOException) { }
                log.AppendLine("camera=0x" + camera.ToString("X") + " class=" + SafeClass(camera) + " name=\"" + SafeName(camera) + "\"");
                budget = 160;
                DumpTree(camera, 0, 3, log, ref budget);
                // A first-person viewmodel is sometimes a model under Workspace rather than the
                // camera. Name the candidates so the bat scan has a real handle to aim at.
                int scanned = 0;
                try {
                    foreach (long child in memory.Children(workspace)) {
                        if (++scanned > 400) break;
                        string cls = SafeClass(child), name = SafeName(child);
                        if (cls != "Model" && cls != "Folder" && cls != "Tool") continue;
                        string lower = name.ToLowerInvariant();
                        if (lower.IndexOf("viewmodel") >= 0) {
                            // The first-person weapon lives here. Full depth, generous budget:
                            // this subtree is the one the bat has to find.
                            log.AppendLine("VIEWMODELS: " + cls + " \"" + name + "\" 0x" + child.ToString("X"));
                            int deep = 260;
                            DumpTree(child, 1, 4, log, ref deep);
                            continue;
                        }
                        if (lower.IndexOf("view") < 0 && lower.IndexOf("arm") < 0 && lower.IndexOf("weapon") < 0 && lower.IndexOf("gun") < 0 && lower.IndexOf("tool") < 0) continue;
                        log.AppendLine("workspace candidate: " + cls + " \"" + name + "\" 0x" + child.ToString("X"));
                        int sub = 90;
                        DumpTree(child, 1, 2, log, ref sub);
                    }
                } catch (IOException) { }
                return log.ToString();
            } catch (Exception ex) {
                return "FAIL: " + ex.GetType().Name + ": " + ex.Message + "\r\n" + log;
            }
        }
        int jointDumps;
        string SafeClass(long instance) { if (instance < 0x10000) return "?"; try { return memory.Class(instance); } catch (IOException) { return "?"; } }
        string SafeName(long instance) { if (instance < 0x10000) return "?"; try { return memory.Name(instance) ?? ""; } catch (IOException) { return "?"; } }
        void DumpTree(long parent, int depth, int maxDepth, StringBuilder log, ref int budget) {
            if (parent < 0x10000 || depth > maxDepth || budget <= 0) return;
            IEnumerable<long> children;
            try { children = memory.Children(parent); } catch (IOException) { return; }
            foreach (long child in children) {
                if (budget-- <= 0) return;
                string cls = SafeClass(child), name = SafeName(child);
                log.AppendLine(new string(' ', depth * 2) + cls + " \"" + name + "\" 0x" + child.ToString("X"));
                if (cls == "Motor6D" || cls == "AnimationConstraint") {
                    // Only the arm chain, and only a few of them: the rest of the tree has to fit
                    // in the same report.
                    string lower = name.ToLowerInvariant();
                    if (jointDumps < 4 && (lower.IndexOf("arm") >= 0 || lower.IndexOf("shoulder") >= 0 || lower.IndexOf("elbow") >= 0 || lower.IndexOf("wrist") >= 0)) {
                        jointDumps++;
                        log.AppendLine("    [" + cls + "] \"" + name + "\"");
                        DumpJoint(child, log);
                    }
                }
                if (depth < maxDepth && (cls == "Model" || cls == "Folder" || cls == "Tool" || cls == "Accessory" || cls == "Humanoid" || cls == "Part" || cls == "MeshPart" || cls == "UnionOperation" || cls == "WedgePart"))
                    DumpTree(child, depth + 1, maxDepth, log, ref budget);
            }
        }
        void DumpJoint(long joint, StringBuilder log) {
            long p0 = 0, p1 = 0;
            try { p0 = memory.Ptr(joint + JointPart0); p1 = memory.Ptr(joint + JointPart1); } catch (IOException) { }
            log.AppendLine("    joint part0=0x" + p0.ToString("X") + " \"" + SafeName(p0) + "\" [" + SafeClass(p0) + "] part1=0x" + p1.ToString("X") + " \"" + SafeName(p1) + "\" [" + SafeClass(p1) + "]");
            // Pointer fields: any 8-byte value whose class reads back is a real instance handle.
            // For AnimationConstraint the joint's two parts are here, and the offsets differ from
            // Motor6D, so the probe prints them instead of assuming 0x100/0x110 again.
            for (int offset = 0x80; offset <= 0x2a0; offset += 8) {
                long value;
                try { value = memory.Ptr(joint + offset); } catch (IOException) { break; }
                if (value < 0x10000) continue;
                string cls = SafeClass(value);
                if (cls == "?") continue;
                log.AppendLine("    ptr 0x" + offset.ToString("X") + " -> [" + cls + "] \"" + SafeName(value) + "\"");
            }
            int found = 0;
            for (int offset = 0x80; offset <= 0x2d0 && found < 5; offset += 4) {
                byte[] block;
                try { block = memory.Read(joint + offset, 48); } catch (IOException) { break; }
                if (!Orthonormal(block, 0)) continue;
                bool finite = true;
                for (int i = 9; i < 12; i++) {
                    float value = BitConverter.ToSingle(block, i * 4);
                    if (float.IsNaN(value) || float.IsInfinity(value) || Math.Abs(value) > 5000) { finite = false; break; }
                }
                if (!finite) continue;
                log.AppendLine("    c0 candidate=0x" + offset.ToString("X"));
                found++;
            }
        }

        // ------------------------------------------------------------------------------------
        // Test
        // ------------------------------------------------------------------------------------

        // Reports what the probe actually found on the live rig: joint count, the C0 offset that
        // passed the orthonormal test, the arm axis before and after the write, and the restore.
        // Run it with Roblox focused and a character spawned.
        public string TungTest() {lock(tungGate){try{return TungTestCore();}finally{RestoreTung();}}}
        string TungTestCore() {
            var log = new StringBuilder();
            try {
                Thread.Sleep(300);
                if (memory == null || localModel < 0x10000) return "FAIL: local character unavailable\r\n"+Current.Status+"\r\n"+Current.Detail;
                tungModel = localModel;
                BuildJoints();
                log.AppendLine("model=0x" + localModel.ToString("X") + " joints=" + tungJoints.Count + " arms=" + tungJointCount + " C0Offset=0x" + tungJointOffset.ToString("X"));
                log.AppendLine("viewmodel=0x" + viewModelRig.ToString("X") + " \"" + viewModelLabel + "\" workspace=0x" + workspace.ToString("X"));
                for (int attempt = 0; attempt < 6 && viewModelRig < 0x10000; attempt++) {
                    viewModelAt = 0; viewModelWait = 0;
                    ResolveViewModel();
                    if (viewModelRig < 0x10000) Thread.Sleep(120);
                }
                log.AppendLine("viewmodel retry=0x" + viewModelRig.ToString("X") + " \"" + viewModelLabel + "\" walk=" + vmWalk + " dbg=" + vmDebug + " now=" + watch.Elapsed.TotalSeconds.ToString("F2", CultureInfo.InvariantCulture));
                try {
                    int named = 0, total = 0;
                    foreach (long child in memory.Children(workspace)) {
                        total++;
                        string name = (memory.Name(child) ?? "").Trim();
                        if (name == "ViewModels") { named++; log.AppendLine("  ViewModels child 0x" + child.ToString("X") + " cls=" + SafeClass(child)); }
                        else if (name.ToLowerInvariant().IndexOf("viewmodel") >= 0) log.AppendLine("  near-miss \"" + name + "\" cls=" + SafeClass(child));
                    }
                    log.AppendLine("  workspace children=" + total + " ViewModels matches=" + named);
                } catch (IOException) { log.AppendLine("  workspace walk failed"); }
                // The fade is the part of the avatar the screenshots caught failing: normal limbs
                // standing outside the log. Report what the walk found and what the client reads
                // back, then restore so the run leaves no traces on a live character.
                try {
                    int walked = Avatar(localModel, true);
                    int transparent = 0;
                    foreach (TungPart part in tungParts) {
                        if (part.Model != localModel) continue;
                        try { if (memory.Float(part.Id + PartTransparency) >= .99f) transparent++; } catch (IOException) { }
                    }
                    log.AppendLine("avatar parts=" + walked + " transparent=" + transparent + " morphed=" + TungMorphed(localModel));
                    var captured=new List<TungPart>(tungParts);
                    RestorePartsOf(localModel);
                    log.AppendLine("restored=" + (TungMorphed(localModel) ? "no" : "yes"));
                    int verified=0,expected=0;
                    foreach(TungPart part in captured){if(part.Model!=localModel||!part.Save)continue;expected++;
                        if(SameBytes(part.Id+PartTransparency,BitConverter.GetBytes(part.Transparency))&&SameBytes(part.Primitive+PrimitiveSize,part.Size)&&SameBytes(part.Id+PartColor,part.Color))verified++;
                    }
                    log.AppendLine("restored original bytes="+verified+"/"+expected);
                    tungAt = watch.Elapsed.TotalSeconds;
                } catch (Exception ex) { log.AppendLine("avatar FAIL: " + ex.GetType().Name); }
                // The gun that did not turn into the bat in the screenshots: name what the scan
                // sees before any write, so a missing Tool/viewmodel is a number, not a guess.
                try {
                    var batParts = new List<long>();
                    BatScan(batParts);
                    float extent;
                    long pick = BatBest(batParts, out extent);
                    string pickName = pick > 0x10000 ? (memory.Name(pick) ?? "?") : "-";
                    log.AppendLine("bat parts=" + batParts.Count + " pick=" + pickName + " extent=" + extent.ToString("F2", CultureInfo.InvariantCulture));
                } catch (Exception ex) { log.AppendLine("bat FAIL: " + ex.GetType().Name); }
                if (tungJoints.Count == 0) {
                    log.AppendLine("No Motor6D passed the CFrame probe. The character rig is AnimationConstraint");
                    log.AppendLine("based on this build; the arm chain on the ViewModels rig is the one that poses.");
                    return log.ToString();
                }
                foreach (TungJoint joint in tungJoints) {
                    string name = "?";
                    try { name = memory.Name(joint.Part1); } catch (IOException) { }
                    log.AppendLine("  " + name + " c0=0x" + joint.C0Offset.ToString("X") + " arm=" + joint.Arm + " side=" + joint.Side);
                }
                var arms = new List<TungJoint>();
                foreach (TungJoint joint in tungJoints) if (joint.Arm) arms.Add(joint);
                if (arms.Count == 0) { log.AppendLine("No joint named ...Arm was found; nothing to pose."); return log.ToString(); }
                log.AppendLine("Before:");
                float before = 0;
                foreach (TungJoint joint in arms) {
                    double[] down = Column(Rotation(joint.Primitive1, memory), 1);
                    log.AppendLine("  height=" + Math.Abs(down[1]).ToString("F3", CultureInfo.InvariantCulture) + " mode=" + joint.Mode);
                    before += (float)Math.Abs(down[1]);
                }
                foreach (TungJoint joint in arms) PoseJoint(joint, true);
                Thread.Sleep(320);
                log.AppendLine("After 300 ms:");
                float after = 0;
                foreach (TungJoint joint in arms) {
                    double[] down = Column(Rotation(joint.Primitive1, memory), 1);
                    log.AppendLine("  height=" + Math.Abs(down[1]).ToString("F3", CultureInfo.InvariantCulture) + " mode=" + joint.Mode + " landed=" + (Math.Abs(down[1]) < .2));
                    after += (float)Math.Abs(down[1]);
                }
                RestoreJoints();
                Thread.Sleep(120);
                log.AppendLine("Restored:");
                foreach (TungJoint joint in arms) {
                    double[] down = Column(Rotation(joint.Primitive1, memory), 1);
                    log.AppendLine("  height=" + Math.Abs(down[1]).ToString("F3", CultureInfo.InvariantCulture));
                }
                float average = after / arms.Count;
                log.AppendLine((average < .22 ? "PASS" : "NOT VERIFIED") + ": mean arm height axis " + (before / arms.Count).ToString("F3", CultureInfo.InvariantCulture) + " -> " + average.ToString("F3", CultureInfo.InvariantCulture) + " (0 = horizontal)");
                return log.ToString();
            } catch (Exception ex) {
                return "FAIL: " + ex.GetType().Name + ": " + ex.Message + "\r\n" + log;
            }
        }
    }
}
