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
        FrameProbe(PetWindow window, int count)
        {
            rounds=count;
            pet=window;
            pose=(Pose)Field("pose").GetValue(pet);
            // No physical input registration, no global singleton or OS input injection.
            Field("linked").SetValue(pet,false);
            Field("pass").SetValue(pet,true);
            pet.Shown+=delegate {
                ((NotifyIcon)Field("tray").GetValue(pet)).Visible=false;
                Console.WriteLine("{0}, {1}px, {2} logical CPUs, PID {3}",
                    ((Scene)Field("scene").GetValue(pet)).Info,pet.Width,Environment.ProcessorCount,proc.Id);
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
            intervals.Sort();
            Console.WriteLine("round={0} {1} n={2} s={3:F3} fps={4:F2} p50={5:F2}ms p95={6:F2}ms p99={7:F2}ms max={8:F2}ms CPU={9:F3}% WS={10:F1}->{11:F1}MiB GPU3D={12}",
                round,phase,intervals.Count,duration,intervals.Count/duration,P(.5),P(.95),P(.99),P(1),cpu,wsStart,wsEnd,load);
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
            if(t-start<7.0) return;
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
                using(var pet=new PetWindow()) {
                    var probe=new FrameProbe(pet,rounds);
                    try { Application.Run(pet); }
                    finally { if(probe.gpu!=null) probe.gpu.Dispose(); probe.proc.Dispose(); }
                    return probe.phase==Phase.Done?0:1;
                }
            } catch(Exception e) { Console.Error.WriteLine(e); return 2; }
        }
    }
}
