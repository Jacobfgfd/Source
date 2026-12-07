using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Kernel bridge. The driver keeps a referenced EPROCESS and copies with MmCopyVirtualMemory, so
// no handle is ever opened in the game and nothing that strips handles can see us. Everything
// here degrades to "unavailable" with a reason instead of throwing into the sampler.
static class Kdrv {
    const uint GENERIC_READ=0x80000000,GENERIC_WRITE=0x40000000;
    const uint OPEN_EXISTING=3;
    const uint IOCTL_SET_PID=0x00222000,IOCTL_READ=0x00222004,IOCTL_WRITE=0x00222008,IOCTL_BASE=0x0022200C;
    const int Header=16, MaxXfer=0x10000;
    const string DevicePath=@"\\.\616ware";
    const string ServiceName="616ware";

    [DllImport("kernel32",SetLastError=true,CharSet=CharSet.Unicode)]
    static extern IntPtr CreateFileW(string name,uint access,uint share,IntPtr sa,uint disp,uint flags,IntPtr tmpl);
    [DllImport("kernel32",SetLastError=true)]
    static extern bool DeviceIoControl(IntPtr h,uint code,byte[] inBuf,uint inSize,byte[] outBuf,uint outSize,out uint returned,IntPtr overlapped);
    [DllImport("kernel32",SetLastError=true)]
    static extern bool CloseHandle(IntPtr h);

    static readonly object gate=new object();
    static IntPtr device=IntPtr.Zero;

    public static volatile bool Live;
    public static volatile int Pid;
    public static string Status="off";
    public static string Detail="";

    public static string DriverPath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,ServiceName+".sys"); } }
    public static bool DriverPresent { get { return File.Exists(DriverPath); } }

    static void Set(string status,string detail){Status=status;Detail=detail??"";}

    // ── device ──────────────────────────────────────────────────────────────
    public static bool Open(){
        lock(gate){
            if(device!=IntPtr.Zero)return true;
            IntPtr h=CreateFileW(DevicePath,GENERIC_READ|GENERIC_WRITE,0,IntPtr.Zero,OPEN_EXISTING,0,IntPtr.Zero);
            if(h==IntPtr.Zero||h==new IntPtr(-1)){
                int err=Marshal.GetLastWin32Error();
                Live=false;
                Set("no device","\\\\.\\616ware not openable ("+Describe(err)+").");
                return false;
            }
            device=h;Live=true;
            return true;
        }
    }
    public static void Close(){
        lock(gate){
            if(device!=IntPtr.Zero){CloseHandle(device);device=IntPtr.Zero;}
            Live=false;Pid=0;Set("off","");
        }
    }

    static string Describe(int err){
        switch(err){
            case 2:return "error 2, driver service not installed";
            case 5:return "error 5, access denied, run as administrator";
            case 32:return "error 32, device busy";
            case 577:return "error 577, image signature rejected, enable test signing";
            case 1275:return "error 1275, driver blocked by the loader";
            default:return "error "+err;
        }
    }

    // ── service ─────────────────────────────────────────────────────────────
    static string Run(string file,string args){
        try{
            var info=new ProcessStartInfo(file,args){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
            using(var p=Process.Start(info)){
                string output=p.StandardOutput.ReadToEnd()+p.StandardError.ReadToEnd();
                p.WaitForExit(8000);
                return output.Trim();
            }
        }catch(Exception ex){return ex.Message;}
    }

    public static bool Install(out string message){
        if(!DriverPresent){message="616ware.sys is not next to the exe. Build it with kernel\\build.ps1 first.";Set("no image",message);return false;}
        Run("sc.exe","stop "+ServiceName);
        Run("sc.exe","delete "+ServiceName);
        string create=Run("sc.exe","create "+ServiceName+" type= kernel start= demand binPath= \""+DriverPath+"\"");
        if(create.IndexOf("FAILED",StringComparison.OrdinalIgnoreCase)>=0){message=create;Set("install failed",create);return false;}
        string start=Run("sc.exe","start "+ServiceName);
        if(start.IndexOf("FAILED",StringComparison.OrdinalIgnoreCase)>=0){
            int code=ParseScError(start);
            message=start+"  ("+Describe(code)+")";
            Set("start failed",message);
            return false;
        }
        message="service started";
        Set("installed","Service started. Open the device to read.");
        return Open();
    }
    static int ParseScError(string text){
        try{
            int at=text.IndexOf("error",StringComparison.OrdinalIgnoreCase);
            if(at<0)return 0;
            var digits=new StringBuilder();
            for(int i=at+5;i<text.Length&&digits.Length<6;i++){
                if(char.IsDigit(text[i]))digits.Append(text[i]);
                else if(digits.Length>0)break;
            }
            int value;if(int.TryParse(digits.ToString(),out value))return value;
        }catch{}
        return 0;
    }

    public static bool Uninstall(out string message){
        Close();
        Run("sc.exe","stop "+ServiceName);
        string del=Run("sc.exe","delete "+ServiceName);
        bool ok=del.IndexOf("FAILED",StringComparison.OrdinalIgnoreCase)<0;
        message=ok?"service removed":del;
        Set(ok?"off":"remove failed",message);
        return ok;
    }

    // ── target ──────────────────────────────────────────────────────────────
    public static bool Bind(int pid){
        if(!Live&&!Open())return false;
        var input=new byte[4];
        Buffer.BlockCopy(BitConverter.GetBytes(pid),0,input,0,4);
        uint returned=0;
        bool ok;
        lock(gate){ok=device!=IntPtr.Zero&&DeviceIoControl(device,IOCTL_SET_PID,input,4,input,4,out returned,IntPtr.Zero);}
        if(!ok){
            int err=Marshal.GetLastWin32Error();
            Set("bind failed",Describe(err));
            return false;
        }
        Pid=pid;
        Set("attached","pid "+pid+" bound in kernel");
        return true;
    }

    public static bool Read(long address,byte[] buffer,int length){
        if(!Live||device==IntPtr.Zero||length<=0||length>MaxXfer)return false;
        int size=Math.Max(Header,length);
        var packet=new byte[size];
        Buffer.BlockCopy(BitConverter.GetBytes((ulong)address),0,packet,0,8);
        Buffer.BlockCopy(BitConverter.GetBytes((uint)length),0,packet,8,4);
        uint returned=0;
        bool ok;
        lock(gate){ok=device!=IntPtr.Zero&&DeviceIoControl(device,IOCTL_READ,packet,Header,packet,(uint)length,out returned,IntPtr.Zero);}
        if(!ok||returned<(uint)length)return false;
        Buffer.BlockCopy(packet,0,buffer,0,length);
        return true;
    }

    public static bool Write(long address,byte[] data,int length){
        if(!Live||device==IntPtr.Zero||length<=0||length>MaxXfer)return false;
        var packet=new byte[Header+length];
        Buffer.BlockCopy(BitConverter.GetBytes((ulong)address),0,packet,0,8);
        Buffer.BlockCopy(BitConverter.GetBytes((uint)length),0,packet,8,4);
        Buffer.BlockCopy(data,0,packet,Header,length);
        uint returned=0;
        bool ok;
        lock(gate){ok=device!=IntPtr.Zero&&DeviceIoControl(device,IOCTL_WRITE,packet,(uint)(Header+length),packet,0,out returned,IntPtr.Zero);}
        if(!ok){
            int err=Marshal.GetLastWin32Error();
            if(err!=0)Set("write failed",Describe(err));
            return false;
        }
        return true;
    }

    public static bool SecureBootOn(){
        try{
            using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State"))
                return key!=null&&Convert.ToInt32(key.GetValue("UEFISecureBootEnabled",0))==1;
        }catch{return false;}
    }
    public static string Summary(){
        if(!DriverPresent)return "driver image missing";
        if(!Live){
            if(SecureBootOn())return "Secure Boot is on - testsigning cannot be enabled, driver stays unloaded";
            return Status=="off"?"driver present, not attached":Status;
        }
        return Pid!=0?"attached to pid "+Pid:"device open, no target";
    }
}
