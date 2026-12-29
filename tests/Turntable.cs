using System;
using System.IO;
using System.Drawing.Imaging;
using M=System.Numerics.Matrix4x4;

namespace Bwaa {
    // Freeze a single animated pose, then orbit the actual skinned mesh.
    // No desk, flash or extra lighting can hide the soles and back of the jaw.
    internal static class Turntable {
        static unsafe byte[] Pixels(Surface b){
            byte[] data=new byte[b.Width*b.Height*4];
            System.Runtime.InteropServices.Marshal.Copy(b.Buffer,data,0,data.Length);
            return data;
        }
        [STAThread] static void Main(string[] args){
            string dir=Directory.CreateDirectory(args.Length==0?@"bin\angles":args[0]).FullName;
            int size=args.Length>1?int.Parse(args[1]):512;
            using(var s=new Scene())using(var b=new Surface(size,size)){
                var p=new Pose();p.Tick(0);p.Surprise();
                for(int i=1;i<=65;i++)p.Tick(i/120.0);
                for(int i=0;i<16;i++){
                    s.Render(b.Buffer,size,p,false,-i*Mesh.Pi/8);
                    b.Image.Save(Path.Combine(dir,"view"+i.ToString("D2")+".png"),ImageFormat.Png);
                }
                p=new Pose();p.Tick(0);
                byte[] shut=null;
                foreach(float blink in new[]{0f,.5f,1f}){
                    M values=p.Expression.Values;
                    values.M21=values.M22=p.Blink=blink;p.Expression.Values=values;
                    for(int i=0;i<5;i++){
                        p.LookX=i==1?-1:i==2?1:0;p.LookY=i==3?-1:i==4?1:0;
                        s.Render(b.Buffer,size,p,false);
                        b.Image.Save(Path.Combine(dir,"blink"+(int)(blink*2)+"_"+i+".png"),ImageFormat.Png);
                        if(blink<1)continue;
                        var pixels=Pixels(b);
                        if(shut!=null)for(int k=0;k<pixels.Length;k++)
                            if(shut[k]!=pixels[k])throw new Exception("Gaze changes the closed lids at byte "+k);
                        shut=pixels;
                    }
                }
                Console.WriteLine("16 orbit views, 15 lid/gaze poses. All closed-eye frames identical.");
            }
        }
    }
}
