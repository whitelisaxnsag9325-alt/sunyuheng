using System;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("疯狂的兔子")]
[assembly: AssemblyProduct("疯狂的兔子 · Windows 桌宠")]
[assembly: AssemblyDescription("鼠标与键盘同步的实时 3D 桌宠")]
[assembly: AssemblyVersion("1.0.0.8")]
[assembly: AssemblyFileVersion("1.0.0.8")]

namespace Bwaa
{
    internal static class Program
    {
        [STAThread]
        static int Main()
        {
            try {
                try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
                catch(EntryPointNotFoundException) { Native.SetProcessDPIAware(); }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Host.Run();
                return 0;
            } catch(Exception ex){
                MessageBox.Show("桌宠无法启动或绘制。请检查显卡是否支持 OpenGL 3.3，并确认驱动已安装。\n\n"+ex.Message,
                                "疯狂的兔子",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return 1;
            }
        }
    }
}
