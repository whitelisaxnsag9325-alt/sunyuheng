using System;
using System.IO;
using System.Text;

namespace Bwaa
{
    // Only the seven preferences below survive a restart.
    internal sealed class InputOptions
    {
        internal static readonly string[] Keys = { "原声", "麻将", "磁轴", "青轴" };
        internal static readonly string[] Buttons = { "常规微动", "轻静音", "电竞短程", "清脆微动" };
        internal bool ShowKeys=true, ShowMouse=true, Sound=true, Mute;
        internal int Volume=20, KeyTone, MouseTone;
        readonly string path;
        bool readFailed;

        internal InputOptions(string file = null)
        {
            path=file;
            if(file==null) return;
            try
            {
                foreach(string line in File.ReadLines(file))
                {
                    int eq=line.IndexOf('='), v;
                    if(eq<=0 || !int.TryParse(line.Substring(eq+1),out v) || v<0) continue;
                    switch(line.Substring(0,eq))
                    {
                        case "showKeys": ShowKeys=v!=0; break;
                        case "showMouse": ShowMouse=v!=0; break;
                        case "sound": Sound=v!=0; break;
                        case "mute": Mute=v!=0; break;
                        case "volume": if(v<=100) Volume=v; break;
                        case "keyTone": if(v<Keys.Length) KeyTone=v; break;
                        case "mouseTone": if(v<Buttons.Length) MouseTone=v; break;
                    }
                }
            }
            catch(FileNotFoundException) {}
            catch(DirectoryNotFoundException) {}
            catch(IOException) { readFailed=true; }
            catch(UnauthorizedAccessException) { readFailed=true; }
        }
        internal static InputOptions Load()
        {
            return new InputOptions(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                                 "Bwaa","input.ini"));
        }
        internal bool Save()
        {
            if(path==null) return true;
            if(readFailed) return false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string tmp=path+".tmp";
                File.WriteAllLines(tmp,new[] {
                    "showKeys="+(ShowKeys?1:0),"showMouse="+(ShowMouse?1:0),
                    "sound="+(Sound?1:0),"mute="+(Mute?1:0),
                    "volume="+Volume,"keyTone="+KeyTone,"mouseTone="+MouseTone
                },new UTF8Encoding(false));
                if(File.Exists(path)) File.Replace(tmp,path,null);
                else File.Move(tmp,path);
                return true;
            }
            catch(IOException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
        }
    }

    // Pose provides debounced edges for both the real switches and the built-in demo.
    internal sealed class Feedback : IDisposable
    {
        internal readonly InputOptions Options;
        internal readonly InputHints Hints;
        internal readonly InputAudio Audio;
        internal Feedback(InputOptions options, Func<IntPtr> focus=null, bool sound=true)
        {
            Options=options;
            Hints=new InputHints(focus);
            if(sound) Audio=new InputAudio();
            Apply();
        }
        internal void Apply()
        {
            Hints.Clear(!Options.ShowKeys,!Options.ShowMouse);
            if(Audio!=null) Audio.Configure(Options.Volume,Options.Mute,Options.Sound,Options.KeyTone,Options.MouseTone);
        }
        internal void Key(double t,int vk,bool down,bool demo)
        {
            if(Options.ShowKeys) Hints.Key(t,vk,down,demo);
            if(down && Audio!=null && Options.Sound) Audio.Key(vk);
        }
        internal void Mouse(double t,int before,int after,int wheel,bool horizontal)
        {
            if(Options.ShowMouse) Hints.Mouse(t,before,after,wheel,horizontal);
            if(Audio==null || !Options.Sound) return;
            int edges=before^after;
            if((edges&1)!=0) Audio.Button(false,(after&1)!=0);
            if((edges&2)!=0) Audio.Button(true,(after&2)!=0);
        }
        internal void Lift()
        {
            if(Audio!=null && Options.Sound) Audio.Lift();
        }
        internal void Land(float strength)
        {
            if(Audio!=null && Options.Sound) Audio.Land(strength);
        }
        internal void Clear()
        {
            Hints.Clear(true,true);
            if(Audio!=null) Audio.Clear();
        }
        public void Dispose() { if(Audio!=null) Audio.Dispose(); }
    }
}
