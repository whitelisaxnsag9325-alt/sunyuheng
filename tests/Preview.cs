using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Bwaa {
    internal static class Preview {
        [STAThread] static int Main(string[] args){
            try{
                if(args.Length==0) throw new ArgumentException("Preview.exe OUTPUT_DIR [size] [fps]. Set fps=0 for stills.");
                string dir=Path.GetFullPath(args[0]);
                Directory.CreateDirectory(dir);
                int size=args.Length>1?int.Parse(args[1]):640;
                int fps=args.Length>2?int.Parse(args[2]):0;
                if(size<64||size>2048||fps<0||fps>120||(fps>0&&120%fps!=0))
                    throw new ArgumentException("Choose 64 to 2048 pixels and an fps that divides 120.");
                using(var scene=new Scene())
                using(var feedback=new Feedback(new InputOptions(),null,false))
                using(var art=new HintArt())
                using(var surface=new Surface(size,size)){
                    Console.WriteLine(scene.Info);
                    var p=new Pose { Feedback=feedback };
                    surface.G.ScaleTransform(size/320f,size/320f);
                    surface.G.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    // For repeating previews, start in the part of the idle
                    // cycle that most closely matches the end of the expression.
                    // Keep stills at t=0 for comparisons with older builds.
                    int start=fps>0 ? 1400 : 0;
                    for(int j=Math.Max(0,start-120);j<=start;j++)p.Tick(j/120.0);
                    p.Demo();
                    var sw=Stopwatch.StartNew();
                    int total=0;
                    int minX=size, minY=size, maxX=0, maxY=0;
                    for(int i=0;i<900;i++){
                        p.Tick((start+i)/120.0);
                        if(fps>0 ? i%(120/fps)!=0 : Array.IndexOf(new[]{0,82,241,333,451,555,704,760,816},i)<0)continue;
                        scene.Render(surface.Buffer,size,p,true,Scene.Orbit(Scene.DefaultView));
                        double t=(start+i)/120.0;
                        if(feedback.Hints.Visible(t)){
                            feedback.Hints.Draw(surface.G,t,p,Scene.DefaultView,art);
                            surface.G.Flush();
                        }
                        {
                            unsafe {
                                byte* b=(byte*)surface.Buffer;
                                for(int y=0;y<size;y++)
                                    for(int x=0;x<size;x++)
                                        if (b[(y*size+x)*4+3]>10) {
                                            minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);
                                            minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
                                        }
                            }
                        }
                        surface.Image.Save(Path.Combine(dir,(fps>0?total:i).ToString("D4")+".png"),ImageFormat.Png);
                        total++;
                    }
                    Console.WriteLine("Frames={0} bounds={1},{2}–{3},{4} elapsed={5}ms",total,minX,minY,maxX,maxY,sw.ElapsedMilliseconds);
                    if(fps==0) {
                        sw.Restart();
                        for(int j=0;j<180;j++){
                            p.Tick(7.51+j/120.0);
                            scene.Render(surface.Buffer,size,p,true,Scene.Orbit(Scene.DefaultView));
                        }
                        Console.WriteLine("Draw + readback {0:F2} ms/frame @ {1}",sw.Elapsed.TotalMilliseconds/180,size);
                    }
                }
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
