using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.ComponentModel;

namespace Bwaa
{
    // A transparent, non-activating window. The DIB is both the paint surface
    // and the source for the compositor, so there is no per-frame bitmap copy.
    internal sealed class Surface : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Header {
            public uint size; public int w,h; public ushort planes,bpp;
            public uint compression,bytes; public int xp,yp; public uint used,important;
        }
        [StructLayout(LayoutKind.Sequential,Pack=1)]
        struct Blend { public byte op,flags,alpha,format; }
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc,ref Header h,int color,out IntPtr bits,IntPtr file,int offset);
        [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr wnd,IntPtr dest,ref Point origin,ref Size size,IntPtr src,ref Point offset,int key,ref Blend blend,int flags);
        readonly IntPtr dc,dib,old,buffer;
        Size size; Point zero;
        Blend blend=new Blend{alpha=255,format=1};
        internal IntPtr Buffer {get{return buffer;}}
        internal int Width {get{return size.Width;}}
        internal int Height {get{return size.Height;}}
        internal readonly Bitmap Image;
        internal readonly Graphics G;
        internal Surface(int w,int h)
        {
            size=new Size(w,h);
            Header info=new Header{ size=40,w=w,h=-h,bpp=32,planes=1 };
            dc=CreateCompatibleDC(IntPtr.Zero);
            dib=CreateDIBSection(dc,ref info,0,out buffer,IntPtr.Zero,0);
            if(buffer==IntPtr.Zero){DeleteDC(dc);throw new Win32Exception();}
            old=SelectObject(dc,dib);
            Image=new Bitmap(w,h,w*4,PixelFormat.Format32bppPArgb,buffer);
            G=Graphics.FromImage(Image);
        }
        internal bool Solid(int x,int y,int threshold=35)
        {
            return x>=0 && y>=0 && x<size.Width && y<size.Height &&
                Marshal.ReadByte(buffer,(y*size.Width+x)*4+3)>threshold;
        }
        internal bool Show(IntPtr window,int x,int y)
        {
            Point p=new Point(x,y);
            return UpdateLayeredWindow(window,IntPtr.Zero,ref p,ref size,dc,ref zero,0,ref blend,2);
        }
        public void Dispose()
        {
            G.Dispose(); Image.Dispose(); SelectObject(dc,old); DeleteObject(dib); DeleteDC(dc);
        }
    }

    internal static class Native
    {
        [DllImport("user32")] internal static extern bool GetCursorPos(out Point p);
        [DllImport("user32")] internal static extern int GetWindowLongW(IntPtr w,int index);
        [DllImport("user32")] internal static extern int SetWindowLongW(IntPtr w,int index,int value);
        [DllImport("user32")] internal static extern bool PostMessageW(IntPtr w,int msg,IntPtr a,IntPtr b);
        [DllImport("user32")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr mode);
        [DllImport("user32")] internal static extern bool SetProcessDPIAware();
        [DllImport("user32")] internal static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32")] static extern short GetAsyncKeyState(int code);
        [DllImport("user32")] static extern IntPtr MonitorFromPoint(Point p,uint flags);
        [DllImport("shcore")] static extern int GetDpiForMonitor(IntPtr monitor,int mode,out uint x,out uint y);
        internal static bool IsDown(int vk){return (GetAsyncKeyState(vk)&0x8000)!=0;}
        internal static int Dpi(Point point)
        {
            uint x,y;
            try {
                if(GetDpiForMonitor(MonitorFromPoint(point,2),0,out x,out y)==0 && x>=72 && x<=768)
                    return (int)x;
            } catch(DllNotFoundException){} catch(EntryPointNotFoundException){}
            return 96;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Device { public ushort page,usage; public uint flags; public IntPtr window; }
        [DllImport("user32",SetLastError=true)] static extern bool RegisterRawInputDevices(Device[] devices,uint count,uint size);
        [DllImport("user32")] static extern unsafe uint GetRawInputData(IntPtr h,uint cmd,void* data,ref uint len,uint hdr);
        internal static bool Listen(IntPtr hwnd,bool enabled)
        {
            IntPtr w=enabled?hwnd:IntPtr.Zero;
            uint flags=enabled?0x2100u:1u; // INPUTSINK | DEVNOTIFY, or REMOVE
            return RegisterRawInputDevices(new Device[]{
                new Device{page=1,usage=6,flags=flags,window=w},
                new Device{page=1,usage=2,flags=flags,window=w}},2,(uint)Marshal.SizeOf(typeof(Device)));
        }
        internal const int KeyMake=0x10000, KeyBreak=0x20000;
        internal static unsafe int Action(IntPtr raw, out int vk, out int wheelDelta,
                                          out IntPtr device, out int physical)
        {
            uint length=64, header=(uint)(8+2*IntPtr.Size);
            byte* data=stackalloc byte[64];
            uint count=GetRawInputData(raw,0x10000003,data,ref length,header);
            device=IntPtr.Zero;
            if(count>64 || count<header+8) { vk=wheelDelta=physical=0; return 0; }
            device=*(IntPtr*)(data+8);
            return DecodeAction(*(uint*)data,data+header,out vk,out wheelDelta,out physical);
        }

        // Header size depends on the process architecture. These offsets are
        // relative to the RAWKEYBOARD / RAWMOUSE union, never the header.
        internal static unsafe int DecodeAction(uint type, byte* body, out int vk, out int wheelDelta, out int physical)
        {
            vk=wheelDelta=physical=0;
            if(type==1)
            {
                int scan=*(ushort*)body, flags=*(ushort*)(body+2);
                int code=*(ushort*)(body+6);
                if(code==0 || code>=0xff || scan==0xff) return 0;
                // A layout change can alter VK between make and break. Keep
                // extended keys distinct, even when they have the same legend.
                physical=(scan==0 ? 0x10000|code : scan) | ((flags&6)<<16);
                // Keep left/right modifiers separate for the miniature keyboard.
                if(code==0x10)code=scan==0x36 ? 0xa1 : 0xa0;
                if(code==0x11)code=(flags&2)!=0 ? 0xa3 : 0xa2;
                if(code==0x12)code=(flags&2)!=0 ? 0xa5 : 0xa4;
                vk=code;
                return (flags&1)==0 ? KeyMake : KeyBreak;
            }
            if(type!=0)return 0;
            int buttons=*(ushort*)(body+4);
            if((buttons&0x0c00)!=0)wheelDelta=*(short*)(body+6);
            return buttons;
        }
    }

    // A deadline-based high resolution timer. There is only one outstanding
    // paint request, even if the UI thread is occupied by a menu or a resize.
    internal sealed class FrameClock : IDisposable
    {
        internal const int Tick=0x8009;
        [DllImport("kernel32",CharSet=CharSet.Unicode)] static extern IntPtr CreateWaitableTimerExW(IntPtr attrs,string name,uint flags,uint access);
        [DllImport("kernel32")] static extern bool SetWaitableTimer(IntPtr h,ref long due,int interval,IntPtr fn,IntPtr state,bool wake);
        [DllImport("kernel32")] static extern uint WaitForMultipleObjects(uint n,IntPtr[] handles,bool all,uint timeout);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        [DllImport("winmm")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm")] static extern uint timeEndPeriod(uint ms);
        readonly IntPtr hwnd;
        readonly Thread thread;
        readonly AutoResetEvent changed=new AutoResetEvent(false);
        volatile bool stop;
        volatile int fps;
        int pending;
        internal FrameClock(IntPtr w,int rate)
        {
            hwnd=w; fps=rate;
            // Only the short timer wake-up and message post get a scheduling
            // boost. Leave the renderer and the process at normal priority.
            thread=new Thread(Run){Name="Bwaa frame clock",IsBackground=true,
                                   Priority=ThreadPriority.AboveNormal};
            thread.Start();
        }
        internal void Set(int rate){if(rate!=fps){fps=rate;changed.Set();}}
        internal void Received(){Interlocked.Exchange(ref pending,0);}
        void Run()
        {
            IntPtr timer=CreateWaitableTimerExW(IntPtr.Zero,null,2,0x00100002);
            bool fallback=timer==IntPtr.Zero;
            if(fallback)timeBeginPeriod(1);
            IntPtr[] handles={changed.SafeWaitHandle.DangerousGetHandle(),timer};
            double freq=Stopwatch.Frequency,next=Stopwatch.GetTimestamp();
            try {
                while(!stop){
                    int rate=fps;
                    if(rate==0){changed.WaitOne();next=Stopwatch.GetTimestamp();continue;}
                    double gap=freq/rate;
                    next+=gap;
                    double delta=next-Stopwatch.GetTimestamp();
                    if(delta>0){
                        long due=-Math.Max(1L,(long)(delta*10000000.0/freq));
                        if(!fallback && SetWaitableTimer(timer,ref due,0,IntPtr.Zero,IntPtr.Zero,false)){
                            if(WaitForMultipleObjects(2,handles,false,0xffffffff)==0){next=Stopwatch.GetTimestamp();continue;}
                        } else if(changed.WaitOne(Math.Max(1,(int)Math.Round(delta*1000.0/freq)))){
                            next=Stopwatch.GetTimestamp();continue;
                        }
                    }
                    double now=Stopwatch.GetTimestamp();
                    if(now>next+gap*.85)next=now;
                    if(!stop && Interlocked.CompareExchange(ref pending,1,0)==0)
                        if(!Native.PostMessageW(hwnd,Tick,IntPtr.Zero,IntPtr.Zero))Interlocked.Exchange(ref pending,0);
                }
            } finally {if(fallback)timeEndPeriod(1);else CloseHandle(timer);}
        }
        public void Dispose(){stop=true;changed.Set();thread.Join();changed.Dispose();}
    }
}
