using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

// Runtime offset table. The engine reads these instead of compiled literals, and they are
// refreshed from offsets.imtheo.lol at startup: one small request for the live client version,
// and a full download only when that version differs from the cached one.
static class Off {
    // Compiled defaults. These are what the panel ships with and what it falls back to when the
    // service is unreachable or a key is missing from the dump.
    public static long Primitive=0x178;          // BasePart::Primitive
    public static long PrimitivePosition=0xd4;   // Primitive::Position
    public static long PrimitiveSize=0x1c4;      // Primitive::Size
    public static long PrimitiveVelocity=0xe0;   // Primitive::AssemblyLinearVelocity
    public static long Name=0x68;                // Instance::NameContainer
    public static long ChildrenStart=0x70;       // Instance::ChildrenStart
    public static long ClassDescriptor=0x18;     // Instance::ClassDescriptor
    public static long ClassName=0x8;            // ClassDescriptor::ClassName
    public static long FieldOfView=0x128;        // Camera::FieldOfView
    public static long LocalPlayer=0x118;        // Player::LocalPlayer
    public static long CurrentCamera=0x4a8;      // Workspace::CurrentCamera
    public static long HumanoidHealth=0x184;     // Humanoid::Health
    public static long HumanoidMaxHealth=0x1a0;  // Humanoid::MaxHealth
    public static long HumanoidWalkspeed=0x1c8;  // Humanoid::Walkspeed
    public static long HumanoidJumpPower=0x19c;  // Humanoid::JumpPower
    public static long HumanoidHipHeight=0x1b8;  // Humanoid::HipHeight

    public static string Version="compiled";
    public static string Status="compiled defaults";
    public static int Count;
    public static bool Fresh;

    public static void Reset(){
        Primitive=0x178;PrimitivePosition=0xd4;PrimitiveSize=0x1c4;PrimitiveVelocity=0xe0;
        Name=0x68;ChildrenStart=0x70;ClassDescriptor=0x18;ClassName=0x8;
        FieldOfView=0x128;LocalPlayer=0x118;CurrentCamera=0x4a8;
        HumanoidHealth=0x184;HumanoidMaxHealth=0x1a0;HumanoidWalkspeed=0x1c8;
        HumanoidJumpPower=0x19c;HumanoidHipHeight=0x1b8;
    }
}

static class Offsets {
    const string Host="offsets.imtheo.lol";
    const string VersionPath="/roblox/version";
    const string OffsetsPath="/offsets.json";

    static string VersionFile { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"offsets.version"); } }
    static string JsonFile { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"offsets.json"); } }

    static Dictionary<string,object> root;

    // --- WinHTTP ------------------------------------------------------------
    [System.Runtime.InteropServices.DllImport("winhttp.dll",SetLastError=true,CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr WinHttpOpen(string agent,int access,string proxy,string bypass,int flags);
    [System.Runtime.InteropServices.DllImport("winhttp.dll",SetLastError=true,CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr WinHttpConnect(IntPtr session,string host,ushort port,int reserved);
    [System.Runtime.InteropServices.DllImport("winhttp.dll",SetLastError=true,CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr WinHttpOpenRequest(IntPtr connect,string verb,string path,string version,string referrer,string[] types,int flags);
    [System.Runtime.InteropServices.DllImport("winhttp.dll",SetLastError=true)]
    static extern bool WinHttpSendRequest(IntPtr request,IntPtr headers,uint headersLength,IntPtr optional,uint optionalLength,uint totalLength,IntPtr context);
    [System.Runtime.InteropServices.DllImport("winhttp.dll",SetLastError=true)]
    static extern bool WinHttpReceiveResponse(IntPtr request,IntPtr reserved);
    [System.Runtime.InteropServices.DllImport("winhttp.dll",SetLastError=true)]
    static extern bool WinHttpQueryHeaders(IntPtr request,uint infoLevel,IntPtr name,out uint buffer,ref uint bufferLength,IntPtr index);
    [System.Runtime.InteropServices.DllImport("winhttp.dll",SetLastError=true)]
    static extern bool WinHttpQueryDataAvailable(IntPtr request,out uint available);
    [System.Runtime.InteropServices.DllImport("winhttp.dll",SetLastError=true)]
    static extern bool WinHttpReadData(IntPtr request,byte[] buffer,uint toRead,out uint read);
    [System.Runtime.InteropServices.DllImport("winhttp.dll",SetLastError=true)]
    static extern bool WinHttpCloseHandle(IntPtr handle);

    const int AccessDefaultProxy=0;
    const int FlagSecure=0x00800000;
    // WINHTTP_QUERY_STATUS_CODE (19) | WINHTTP_QUERY_FLAG_NUMBER (0x20000000)
    const uint QueryStatusCodeNumber=0x20000013;

    public static string Get(string host,string path,int timeoutMs){
        IntPtr session=WinHttpOpen("616WARE/1.0",AccessDefaultProxy,null,null,0);
        if(session==IntPtr.Zero)throw new IOException("WinHttpOpen failed");
        IntPtr connect=IntPtr.Zero,request=IntPtr.Zero;
        try{
            connect=WinHttpConnect(session,host,(ushort)443,0);
            if(connect==IntPtr.Zero)throw new IOException("WinHttpConnect failed");
            request=WinHttpOpenRequest(connect,"GET",path,null,null,null,FlagSecure);
            if(request==IntPtr.Zero)throw new IOException("WinHttpOpenRequest failed");
            if(!WinHttpSendRequest(request,IntPtr.Zero,0,IntPtr.Zero,0,0,IntPtr.Zero))throw new IOException("WinHttpSendRequest failed");
            if(!WinHttpReceiveResponse(request,IntPtr.Zero))throw new IOException("WinHttpReceiveResponse failed");

            uint status=0,bufferLength=4;
            if(!WinHttpQueryHeaders(request,QueryStatusCodeNumber,IntPtr.Zero,out status,ref bufferLength,IntPtr.Zero))
                throw new IOException("Status query failed");
            if(status!=200)throw new IOException("HTTP "+status);

            var body=new StringBuilder();
            uint available;
            while(WinHttpQueryDataAvailable(request,out available)&&available>0){
                var chunk=new byte[available];
                uint read;
                if(!WinHttpReadData(request,chunk,available,out read)||read==0)break;
                body.Append(Encoding.UTF8.GetString(chunk,0,(int)read));
            }
            return body.ToString();
        }finally{
            if(request!=IntPtr.Zero)WinHttpCloseHandle(request);
            if(connect!=IntPtr.Zero)WinHttpCloseHandle(connect);
            WinHttpCloseHandle(session);
        }
    }

    // --- cache --------------------------------------------------------------
    static string ReadCachedVersion(){
        try{return File.Exists(VersionFile)?File.ReadAllText(VersionFile).Trim():"";}catch{return "";}
    }

    // Returns the raw JSON, downloading only when the live version differs from the cache.
    static string EnsureJson(out bool downloaded){
        downloaded=false;
        string live=Get(Host,VersionPath,4000).Trim();
        if(live.Length==0)throw new IOException("empty version response");
        string cached=ReadCachedVersion();
        if(live==cached&&File.Exists(JsonFile))return File.ReadAllText(JsonFile);
        string body=Get(Host,OffsetsPath,15000);
        File.WriteAllText(JsonFile,body);
        File.WriteAllText(VersionFile,live);
        downloaded=true;
        return body;
    }

    // --- parse --------------------------------------------------------------
    static long Num(object value,long fallback){
        try{
            if(value==null)return fallback;
            if(value is int)return (int)value;
            if(value is long)return (long)value;
            if(value is double)return (long)(double)value;
            if(value is decimal)return (long)(decimal)value;
            long parsed;
            if(long.TryParse(Convert.ToString(value),out parsed))return parsed;
        }catch{}
        return fallback;
    }

    static long Pick(Dictionary<string,object> table,string field,long fallback){
        if(table==null)return fallback;
        object value;
        if(!table.TryGetValue(field,out value))return fallback;
        long parsed=Num(value,fallback);
        // A dump that reports 0 for a field means "not found in this build"; keep the compiled
        // default rather than writing through offset zero.
        return parsed==0?fallback:parsed;
    }

    static Dictionary<string,object> Namespace(string name){
        if(root==null)return null;
        object value;
        if(!root.TryGetValue("Offsets",out value))return null;
        var offsets=value as Dictionary<string,object>;
        if(offsets==null)return null;
        object entry;
        if(!offsets.TryGetValue(name,out entry))return null;
        return entry as Dictionary<string,object>;
    }

    static void ApplyTable(string ns,Action<Dictionary<string,object>> apply){
        var table=Namespace(ns);
        if(table!=null)apply(table);
    }

    public static bool Apply(){
        if(root==null)return false;
        Off.Reset();
        ApplyTable("BasePart",t=>Off.Primitive=Pick(t,"Primitive",Off.Primitive));
        ApplyTable("Primitive",t=>{
            Off.PrimitivePosition=Pick(t,"Position",Off.PrimitivePosition);
            Off.PrimitiveSize=Pick(t,"Size",Off.PrimitiveSize);
            Off.PrimitiveVelocity=Pick(t,"AssemblyLinearVelocity",Off.PrimitiveVelocity);
        });
        ApplyTable("Instance",t=>{
            Off.Name=Pick(t,"NameContainer",Off.Name);
            Off.ChildrenStart=Pick(t,"ChildrenStart",Off.ChildrenStart);
            Off.ClassDescriptor=Pick(t,"ClassDescriptor",Off.ClassDescriptor);
        });
        Off.ClassName=0x8; // ClassDescriptor::ClassName is not in the dump; it is stable.
        ApplyTable("Camera",t=>Off.FieldOfView=Pick(t,"FieldOfView",Off.FieldOfView));
        ApplyTable("Player",t=>Off.LocalPlayer=Pick(t,"LocalPlayer",Off.LocalPlayer));
        ApplyTable("Workspace",t=>Off.CurrentCamera=Pick(t,"CurrentCamera",Off.CurrentCamera));
        ApplyTable("Humanoid",t=>{
            Off.HumanoidHealth=Pick(t,"Health",Off.HumanoidHealth);
            Off.HumanoidMaxHealth=Pick(t,"MaxHealth",Off.HumanoidMaxHealth);
            Off.HumanoidWalkspeed=Pick(t,"Walkspeed",Off.HumanoidWalkspeed);
            Off.HumanoidJumpPower=Pick(t,"JumpPower",Off.HumanoidJumpPower);
            Off.HumanoidHipHeight=Pick(t,"HipHeight",Off.HumanoidHipHeight);
        });
        return true;
    }

    static readonly object gate=new object();
    static Thread worker;

    // Started from Main before WPF comes up, so the TLS handshake and the download overlap with
    // window creation instead of sitting in front of it.
    public static void Begin(){
        lock(gate){
            if(worker!=null)return;
            worker=new Thread(Load){IsBackground=true,Name="offsets"};
            worker.Start();
        }
    }

    // Returns false when the refresh is still running at the deadline. Callers keep going: the
    // compiled defaults are already correct for the shipped client, the table is a bonus.
    public static bool Wait(int timeoutMs){
        Thread t;
        lock(gate)t=worker;
        if(t==null)return false;
        return t.Join(timeoutMs);
    }

    // Called once at startup. Never throws into the caller: a failure leaves the compiled
    // defaults in place and says why in Status.
    public static void Load(){
        try{
            bool downloaded;
            string json=EnsureJson(out downloaded);
            var serializer=new JavaScriptSerializer{MaxJsonLength=int.MaxValue};
            root=serializer.Deserialize<Dictionary<string,object>>(json);
            if(root==null)throw new IOException("empty document");

            object version,count;
            Off.Version=root.TryGetValue("Roblox Version",out version)?Convert.ToString(version):"unknown";
            Off.Count=root.TryGetValue("Total Offsets",out count)?(int)Num(count,0):0;
            Off.Fresh=downloaded;
            Apply();
            Off.Status=(downloaded?"downloaded":"cached")+" "+Off.Version;
        }catch(Exception ex){
            root=null;
            Off.Reset();
            Off.Version="compiled";
            Off.Count=0;
            Off.Status="compiled defaults ("+ex.Message+")";
        }
    }

    public static string Summary(){
        return Off.Count>0?(Off.Version+" · "+Off.Count+" offsets"):Off.Status;
    }
}
