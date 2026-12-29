using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Windows.Forms;

namespace Bwaa
{
    // Attach outside the production WndProc. Count only frames which returned
    // successfully from Show (UpdateLayeredWindow), not timer messages or DWM scans.
    internal sealed class FrameProbe : NativeWindow
    {
        readonly PetWindow pet;
        readonly Pose pose;
        readonly Process proc = Process.GetCurrentProcess();
        readonly List<double> intervals = new List<double>(1024);
        readonly int[] seconds = new int[7];
        readonly Stopwatch elapsed = new Stopwatch();
        readonly int rounds;
        int round;
        double last, start, wsStart, cpuStart, resourceStart;
        long gpuStart;
        PerformanceCounter gpu;
        enum Phase { Warmup, Idle, Demo, Done }
        Phase phase;

        FieldInfo Field(string name)
        {
            return typeof(PetWindow).GetField(name,BindingFlags.Instance | BindingFlags.NonPublic);
        }
        FrameProbe(PetWindow window, int count, int size)
        {
            rounds=count;
            pet=window;
            pose=(Pose)Field("pose").GetValue(pet);
            // No physical input registration, no global singleton or OS input injection.
            Field("linked").SetValue(pet,false);
            Field("pass").SetValue(pet,true);
            if(size!=0) {
                if(Array.IndexOf(new[]{224,320,400,480,640},size)<0)
                    throw new ArgumentOutOfRangeException("size");
                // Let the normal frame path apply the menu size and monitor DPI.
                Field("logicalSize").SetValue(pet,size);
                Field("arrange").SetValue(pet,true);
            }
            pet.Shown+=delegate {
                ((NotifyIcon)Field("tray").GetValue(pet)).Visible=false;
                Console.WriteLine("{0}, {1} logical CPUs, PID {2}",
                    ((Scene)Field("scene").GetValue(pet)).Info,Environment.ProcessorCount,proc.Id);
                try {
                    foreach(string name in new PerformanceCounterCategory("GPU Engine").GetInstanceNames())
                        if(name.StartsWith("pid_"+proc.Id+"_") && name.EndsWith("_3D",StringComparison.OrdinalIgnoreCase)) {
                            gpu=new PerformanceCounter("GPU Engine","Running Time",name,true);
                            gpuStart=gpu.RawValue;
                            Console.WriteLine("GPU engine: "+name);
                            break;
                        }
                } catch(Exception e) { gpu=null; Console.WriteLine("GPU unavailable: "+e.Message); }
                AssignHandle(pet.Handle);
                elapsed.Start();
            };
        }
        double Cpu { get { return proc.TotalProcessorTime.TotalSeconds; } }
        double MiB { get { return proc.WorkingSet64/1048576.0; } }
        void Begin(Phase next)
        {
            phase=next;
            intervals.Clear();
            Array.Clear(seconds,0,seconds.Length);
            if(round==1 && phase==Phase.Idle)
                Console.WriteLine("Window: {0}px logical, {1}px rendered",
                    Field("logicalSize").GetValue(pet),Field("side").GetValue(pet));
            if(gpu!=null) gpuStart=gpu.RawValue;
            proc.Refresh();
            wsStart=MiB;
            cpuStart=Cpu;
            resourceStart=elapsed.Elapsed.TotalSeconds;
            // The first successful submission is the starting timestamp.
            // This excludes counter setup and the idle-to-active transition.
            start=double.NaN;
        }
        double P(double q) { return intervals[(int)Math.Ceiling(intervals.Count*q)-1]; }
        void End(double duration)
        {
            double wall=elapsed.Elapsed.TotalSeconds-resourceStart;
            proc.Refresh();
            double cpu=(Cpu-cpuStart)*100/(wall*Environment.ProcessorCount);
            double wsEnd=MiB;
            // GPU Engine Running Time reports 100 ns ticks for this PID.
            string load=gpu==null?"n/a":((gpu.RawValue-gpuStart)/(1e5*wall)).ToString("F2")+"%";
            int min=seconds[0];
            foreach(int count in seconds) min=Math.Min(min,count);
            int over12=0,over16=0;
            foreach(double ms in intervals) {
                if(ms>12.5) over12++;
                if(ms>16.67) over16++;
            }
            intervals.Sort();
            Console.WriteLine("round={0} {1} n={2} s={3:F3} fps={4:F2} p50={5:F2}ms p95={6:F2}ms p99={7:F2}ms max={8:F2}ms CPU={9:F3}% WS={10:F1}->{11:F1}MiB GPU3D={12} min1s={13} >12.5ms={14} >16.67ms={15} framesBySecond=[{16}]",
                round,phase,intervals.Count,duration,intervals.Count/duration,P(.5),P(.95),P(.99),P(1),cpu,wsStart,wsEnd,load,
                min,over12,over16,string.Join(",",seconds));
        }
        protected override void WndProc(ref Message m)
        {
            bool frame=m.Msg==FrameClock.Tick && pet.Visible && elapsed.IsRunning;
            base.WndProc(ref m);
            if(!frame) return;
            double t=elapsed.Elapsed.TotalSeconds;
            if(phase==Phase.Warmup) {
                if(t>=1.5 && !pose.Busy) { round++; Begin(Phase.Idle); }
                return;
            }
            if(double.IsNaN(start)) { last=start=t; return; }
            intervals.Add((t-last)*1000);
            last=t;
            // Disjoint complete seconds (0,1], (1,2], ... . The last frame
            // may overshoot the final boundary; include it in timing only.
            double age=t-start;
            if(age>0 && age<=seconds.Length) seconds[(int)Math.Ceiling(age)-1]++;
            if(age<seconds.Length) return;
            End(t-start);
            if(phase==Phase.Idle) {
                pose.Demo();
                Begin(Phase.Demo);
            } else if(round<rounds) {
                elapsed.Restart();
                phase=Phase.Warmup;
            } else {
                phase=Phase.Done;
                elapsed.Stop();
                pet.BeginInvoke(new Action(pet.Close));
            }
        }
        [STAThread] static int Main(string[] args)
        {
            try {
                CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
                int rounds=int.Parse(args[0]);
                Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using(var deadline=new System.Threading.Timer(delegate { Environment.Exit(124); },null,30000*rounds,-1))
                using(var pet=new PetWindow(new InputOptions(),null,false)) {
                    var probe=new FrameProbe(pet,rounds,args.Length>1?int.Parse(args[1]):0);
                    try { Application.Run(pet); }
                    finally { if(probe.gpu!=null) probe.gpu.Dispose(); probe.proc.Dispose(); }
                    return probe.phase==Phase.Done?0:1;
                }
            } catch(Exception e) { Console.Error.WriteLine(e); return 2; }
        }
    }
}
