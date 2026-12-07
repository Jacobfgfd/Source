// C# 5 / .NET Framework 4.8 / Windows x64
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Sixteen {
    static class Native {
        [DllImport("kernel32.dll", SetLastError=true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    // --- ntdll transport ---------------------------------------------------
    // kernel32!ReadProcessMemory is a thin wrapper over NtReadVirtualMemory and it is the
    // wrapper that gets hooked. Calling the ntdll export directly skips that layer without
    // needing a driver at all, which matters on machines where Secure Boot blocks test signing.
    [StructLayout(LayoutKind.Sequential)] public struct NtUnicodeString { public ushort Length,MaximumLength; public IntPtr Buffer; }
    [StructLayout(LayoutKind.Sequential)] public struct NtObjectAttributes { public int Length; public IntPtr RootDirectory; public IntPtr ObjectName; public uint Attributes; public IntPtr SecurityDescriptor; public IntPtr SecurityQualityOfService; }
    [StructLayout(LayoutKind.Sequential)] public struct NtClientId { public IntPtr Process; public IntPtr Thread; }

    [DllImport("ntdll.dll")] public static extern int NtOpenProcess(out IntPtr handle,uint access,ref NtObjectAttributes attributes,ref NtClientId client);
    [DllImport("ntdll.dll")] public static extern int NtReadVirtualMemory(IntPtr handle,IntPtr address,byte[] buffer,IntPtr size,out IntPtr read);
    [DllImport("ntdll.dll")] public static extern int NtWriteVirtualMemory(IntPtr handle,IntPtr address,byte[] buffer,IntPtr size,out IntPtr written);

    public static bool NtReads=true;

    public static IntPtr NtOpen(int pid,uint access){
        try{
            var attributes=new NtObjectAttributes();
            attributes.Length=Marshal.SizeOf(typeof(NtObjectAttributes));
            var client=new NtClientId();
            client.Process=new IntPtr(pid);
            IntPtr handle;
            int status=NtOpenProcess(out handle,access,ref attributes,ref client);
            return status==0?handle:IntPtr.Zero;
        }catch{return IntPtr.Zero;}
    }
    public static bool NtRead(IntPtr handle,long address,byte[] buffer,int count,out int read){
        read=0;
        try{
            IntPtr got;
            int status=NtReadVirtualMemory(handle,new IntPtr(address),buffer,new IntPtr(count),out got);
            read=(int)got.ToInt64();
            return status==0;
        }catch{return false;}
    }
    public static bool NtWrite(IntPtr handle,long address,byte[] buffer,int count){
        try{
            IntPtr wrote;
            int status=NtWriteVirtualMemory(handle,new IntPtr(address),buffer,new IntPtr(count),out wrote);
            return status==0&&wrote.ToInt64()==count;
        }catch{return false;}
    }
        [DllImport("kernel32.dll", SetLastError=true)] public static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, int size, out IntPtr read);
        [DllImport("kernel32.dll", SetLastError=true)] public static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] buffer, int size, out IntPtr written);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] public static extern IntPtr CreateWaitableTimerEx(IntPtr attributes, string name, uint flags, uint access);
        [DllImport("kernel32.dll")] public static extern bool SetWaitableTimer(IntPtr timer, ref long dueTime, int period, IntPtr callback, IntPtr argument, bool resume);
        [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll",SetLastError=true)] public static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window,int id);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint attach, uint attachTo, bool flag);
        [DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
        public static void Focus(IntPtr window){
            if(window==IntPtr.Zero)return;
            IntPtr foreground=GetForegroundWindow();
            if(foreground==window)return;
            uint processId;uint foregroundThread=GetWindowThreadProcessId(foreground,out processId),current=GetCurrentThreadId();
            bool attached=foregroundThread!=0&&foregroundThread!=current&&AttachThreadInput(current,foregroundThread,true);
            // Windows refuses foreground changes from a background process; a synthetic ALT release lifts that lock.
            keybd_event(0x12,0,0,UIntPtr.Zero);keybd_event(0x12,0,2,UIntPtr.Zero);
            try{SetForegroundWindow(window);}finally{if(attached)AttachThreadInput(current,foregroundThread,false);}
        }
        [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr window,out int pid);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
        [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr hwnd, ref Point point);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError=true)] public static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", SetLastError=true)] public static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll", EntryPoint="SetWindowLongPtrW", SetLastError=true)] public static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32.dll")] public static extern IntPtr CallWindowProc(IntPtr proc, IntPtr hwnd, uint message, IntPtr wparam, IntPtr lparam);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumChildProc callback, IntPtr param);
        public delegate bool EnumChildProc(IntPtr hwnd, IntPtr param);
        public delegate IntPtr WndProcDelegate(IntPtr hwnd, uint message, IntPtr wparam, IntPtr lparam);
        [DllImport("user32.dll", SetLastError=true)] public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
        [DllImport("user32.dll", SetLastError=true)] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr window,uint message,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll", SetLastError=true)] public static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("user32.dll")] public static extern void mouse_event(uint flags,int dx,int dy,uint data,UIntPtr extra);
        [DllImport("user32.dll", SetLastError=true)] public static extern IntPtr SetWindowsHookExW(int hook, LowLevelMouseProc proc, IntPtr module, uint threadId);
        [DllImport("user32.dll", SetLastError=true)] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetMessageW(out Msg message, IntPtr window, uint min, uint max);
        [DllImport("user32.dll")] public static extern bool TranslateMessage(ref Msg message);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr DispatchMessageW(ref Msg message);
        [DllImport("user32.dll")] public static extern bool PostThreadMessageW(uint threadId, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] public static extern uint MapVirtualKeyW(uint code, uint type);
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint milliseconds);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint milliseconds);
        [DllImport("user32.dll", SetLastError=true)] public static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
        [DllImport("kernel32.dll", SetLastError=true)] public static extern bool SetPriorityClass(IntPtr process, uint priority);
        [DllImport("dwmapi.dll")] public static extern int DwmIsCompositionEnabled(out bool enabled);
        [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);
        public const uint AffinityExcludeCapture=0x11;
        public const int ExLayered=0x80000, ExTransparent=0x20, ExToolWindow=0x80, ExNoActivate=0x08000000;
        [StructLayout(LayoutKind.Sequential)] public struct Margins { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("gdi32.dll", SetLastError=true)] public static extern IntPtr CreatePolygonRgn(Point[] points, int count, int mode);
        [DllImport("gdi32.dll", SetLastError=true)] public static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
        [DllImport("user32.dll", SetLastError=true)] public static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
        [StructLayout(LayoutKind.Sequential)] public struct Msg { public IntPtr Window; public uint Message; public UIntPtr WParam; public IntPtr LParam; public uint Time; public Point Point; public uint Private; }
        [StructLayout(LayoutKind.Sequential)] public struct MouseInput { public int dx, dy; public uint mouseData, flags, time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] public struct KeyInput { public ushort virtualKey, scanCode; public uint flags, time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] public struct InputData { [FieldOffset(0)] public MouseInput mouse; [FieldOffset(0)] public KeyInput key; }
        [StructLayout(LayoutKind.Sequential)] public struct Input { public uint type; public InputData data; }
        public delegate IntPtr LowLevelMouseProc(int code, IntPtr wParam, IntPtr lParam);
        const uint Keyboard=1, Unicode=4, KeyUp=2;
        public const int MouseLowLevel=14, LeftDown=0x0201, Quit=0x0012;
        public static bool Down(int key) { return (GetAsyncKeyState(key) & 0x8000) != 0; }
        public static bool Move(int x, int y) {
            Input input = new Input(); input.data.mouse.dx=x; input.data.mouse.dy=y; input.data.mouse.flags=1;
            if(SendInput(1, new Input[]{input}, Marshal.SizeOf(typeof(Input))) == 1)return true;
            // Older input stacks and some sandboxes reject SendInput; mouse_event is the legacy path.
            mouse_event(0x0001,x,y,0,UIntPtr.Zero);
            return true;
        }
        // Absolute input event: unlike SetCursorPos it travels the raw-input path the client reads.
        public static bool MoveTo(int screenX,int screenY) {
            int screenW=Math.Max(1,GetSystemMetrics(0)-1),screenH=Math.Max(1,GetSystemMetrics(1)-1);
            Input input = new Input();
            input.data.mouse.dx=(int)Math.Round(screenX*65535.0/screenW);
            input.data.mouse.dy=(int)Math.Round(screenY*65535.0/screenH);
            input.data.mouse.flags=0x0001|0x8000;
            if(SendInput(1, new Input[]{input}, Marshal.SizeOf(typeof(Input))) == 1)return true;
            mouse_event(0x0001|0x8000,input.data.mouse.dx,input.data.mouse.dy,0,UIntPtr.Zero);
            return true;
        }
        public static bool Click() {            Input down=new Input(), up=new Input();
            down.data.mouse.flags=0x0002;
            up.data.mouse.flags=0x0004;
            if(SendInput(2, new Input[]{down,up}, Marshal.SizeOf(typeof(Input))) == 2)return true;
            mouse_event(0x0002,0,0,0,UIntPtr.Zero);
            mouse_event(0x0004,0,0,0,UIntPtr.Zero);
            return true;
        }
        public static bool Button(int flags) {
            Input input=new Input();input.data.mouse.flags=(uint)flags;
            if(SendInput(1,new Input[]{input},Marshal.SizeOf(typeof(Input)))==1)return true;
            mouse_event((uint)flags,0,0,0,UIntPtr.Zero);
            return true;
        }
        public const int RightDown=0x0008,RightUp=0x0010;
        public static bool KeyState(ushort virtualKey,bool down) {
            Input input=new Input{type=Keyboard};
            input.data.key.virtualKey=virtualKey;input.data.key.scanCode=(ushort)MapVirtualKeyW(virtualKey,0);
            input.data.key.flags=down?0:KeyUp;
            return SendInput(1,new Input[]{input},Marshal.SizeOf(typeof(Input)))==1;
        }
        public static bool KeyPress(ushort virtualKey,int holdMs) {
            ushort scan=(ushort)MapVirtualKeyW(virtualKey,0);
            Input down=new Input{type=Keyboard}, up=new Input{type=Keyboard};
            down.data.key.virtualKey=virtualKey; down.data.key.scanCode=scan;
            up.data.key.virtualKey=virtualKey; up.data.key.scanCode=scan; up.data.key.flags=KeyUp;
            int size=Marshal.SizeOf(typeof(Input));
            bool pressed=SendInput(1,new Input[]{down},size)==1;
            if(holdMs>0)Thread.Sleep(holdMs);
            bool released=SendInput(1,new Input[]{up},size)==1;
            return pressed&&released;
        }
        public static bool Key(ushort virtualKey) { return KeyPress(virtualKey,12); }
        public static bool TypeUnicode(string text) {
            if(string.IsNullOrEmpty(text))return false;
            if(text.Length>128)text=text.Substring(0,128);
            int size=Marshal.SizeOf(typeof(Input));
            bool all=true;
            // Paced per character: Roblox drops burst unicode when the chat box is still opening.
            foreach(char character in text){
                Input down=new Input{type=Keyboard},up=new Input{type=Keyboard};
                down.data.key.scanCode=character;down.data.key.flags=Unicode;
                up.data.key.scanCode=character;up.data.key.flags=Unicode|KeyUp;
                all=SendInput(1,new[]{down},size)==1&&all;
                Thread.Sleep(2);
                all=SendInput(1,new[]{up},size)==1&&all;
            }
            return all;
        }
        public static bool Chat(string text,bool enterOpen) {
            if(string.IsNullOrEmpty(text))return false;
            KeyPress(enterOpen?(ushort)0x0D:(ushort)0xBF,18);
            Thread.Sleep(120);
            TypeUnicode(text);
            Thread.Sleep(50);
            return KeyPress(0x0D,18);
        }
    }
}
