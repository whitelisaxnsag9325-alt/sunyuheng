using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using V=System.Numerics.Vector3;

namespace Bwaa {
    static class ActingProbe {
        static Pose Sample(int shot,double time)
        {
            Pose p=new Pose(); p.Tick(0);
            if(shot<2)p.Pet(shot==0?-1:1);
            for(int i=1;i<=Math.Round(time*120);i++)
            {
                if(shot==1 && i==24)p.Surprise();
                p.Tick(i/120.0);
            }
            return p;
        }
        static void Board(Scene scene,Surface b,int view,string path)
        {
            double[][] times={new[]{.0,.17,.36,.56,.79,1.12},
                              new[]{.29,.50,.71,.90,1.21,1.61},
                              new[]{10.91,12.76,13.6,15.13,16.95,18.52},
                              new[]{31.45,33.9,36.34,37.02,38.6,41.3}};
            int w=b.Width;
            using(var image=new Bitmap(w*6,4*w))
            using(var g=Graphics.FromImage(image))
            {
                g.Clear(Color.FromArgb(237,236,248));
                for(int i=0;i<4;i++)for(int j=0;j<6;j++){
                    Pose p=Sample(i,times[i][j]);
                    scene.Render(b.Buffer,w,p,true,Scene.Orbit(view));
                    g.DrawImageUnscaled(b.Image,j*w,i*w);
                }
                image.Save(path,ImageFormat.Png);
            }
        }
        // Conservative estimate: the microphone foam fits in a sphere,
        // and the arm shaft fits within the sampled radius along its cubic.
        static float FoamGap(Pose p)
        {
            float earsL,earsR;
            var face=Scene.Head(p,Scene.Orbit(Scene.DefaultView),out earsL,out earsR);
            var mic=V.Transform(Scene.MicCenter,face);
            var arm=Scene.TraceArm(p,Scene.Torso(p),-1);
            float min=float.MaxValue;
            for(int j=0;j<=48;j++)
            {
                float u=j/48f,v=1-u;
                V center=arm.root*v*v*v+3*v*u*(arm.guide*v+arm.EndGuide*u)+arm.wrist*u*u*u;
                float f=Mesh.Clamp((u-.05f)/.71f);
                float radius=15.4f+4.6f*(1-f*f*(3-2*f))+.38f;
                min=Math.Min(min,V.Distance(mic,center)-radius-11.9f);
            }
            return Math.Min(min,V.Distance(mic,arm.palm)-30);
        }
        static void CheckSupport()
        {
            float min=float.MaxValue;
            double at=0;
            int frames=0;
            for(int k=0;k<12;k++){
                Pose p=new Pose();
                double t0=k*.43;
                p.Tick(t0);p.Touch();p.Aim(k%2==0?1:-1,.93f);
                for(int i=1;i<=120*45;i++){
                    p.Tick(t0+i/120.0);
                    if(i<1200)continue;
                    float gap=FoamGap(p);
                    if(gap<min){ min=gap; at=t0+i/120.0; }
                    frames++;
                }
            }
            Console.WriteLine("Foam support samples={0}, minimum clearance estimate={1:F2} at {2:F3}s",frames,min,at);
            if(min<0)throw new Exception("Microphone intersects arm envelope");
        }
        static void Moments(Scene scene)
        {
            using(var b=new Surface(480,480))
            {
                foreach(int v in new[]{Scene.DefaultView,4,12,8}){
                    using(var image=new Bitmap(b.Width*4,b.Height*2))
                    using(var g=Graphics.FromImage(image)){
                        g.Clear(Color.FromArgb(242,240,250));
                        int k=0;
                        foreach(double t in new[]{16.175,31.6,36.375,37.9,38.4,38.9,39.4,43.025}){
                            scene.Render(b.Buffer,b.Width,Sample(2,t),true,Scene.Orbit(v));
                            g.DrawImageUnscaled(b.Image,k%4*b.Width,k/4*b.Height);
                            k++;
                        }
                        image.Save(@"bin\acting\detail"+v+".png",ImageFormat.Png);
                    }
                }
                int n=0;
                foreach(double t in new[]{.36,.5,13.6,41.3}){
                    scene.Render(b.Buffer,b.Width,Sample(n,t),true,Scene.Orbit(Scene.DefaultView));
                    b.Image.Save(@"bin\acting\moment"+n+".png",ImageFormat.Png); n++;
                }
            }
        }
        // Optional documentation reel. All four cells render the live pose,
        // advancing 4 simulation steps per output frame at 30 fps.
        static void Reel(Scene scene)
        {
            const int w=256,h=282;
            var pets=new[]{new Pose(),new Pose(),new Pose(),new Pose()};
            int[] start={0,0,1200,3600};
            for(int k=0;k<4;k++)
                for(int f=0;f<=start[k];f++)pets[k].Tick(f/120.0);
            string[] captions={"单击  ·  歪头眨眼","双击  ·  仰头欢呼","待机  ·  听歌打拍","待机  ·  打盹入睡"};
            Directory.CreateDirectory(@"bin\reel");
            using(var b=new Surface(w,w))
            using(var image=new Bitmap(2*w,2*h))
            using(var g=Graphics.FromImage(image))
            using(var font=new Font("Microsoft YaHei UI",14,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var ink=new SolidBrush(Color.FromArgb(75,62,93)))
            using(var format=new StringFormat{Alignment=StringAlignment.Center}){
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                for(int j=0;j<1440;j++){
                    if(j%360==57)pets[0].Pet(j%720<360?-1:1);
                    if(j%480==98)pets[1].Pet(1);
                    if(j%480==121)pets[1].Surprise();
                    if(j==1332)pets[3].Touch();
                    if(j%4==0)g.Clear(Color.FromArgb(245,242,251));
                    for(int k=0;k<4;k++){
                        pets[k].Tick((start[k]+j)/120.0);
                        if(j%4!=0)continue;
                        int x=k%2*w,y=k/2*h;
                        scene.Render(b.Buffer,w,pets[k],true,Scene.Orbit(Scene.DefaultView));
                        g.DrawImageUnscaled(b.Image,x,y);
                        g.DrawString(captions[k],font,ink,x+w/2,y+w-6,format);
                    }
                    if(j%4==0)image.Save(@"bin\reel\"+(j/4).ToString("D4")+".png",ImageFormat.Png);
                }
            }
        }
        [STAThread] static void Main(string[] args)
        {
            Directory.CreateDirectory(@"bin\acting");
            using(var scene=new Scene())using(var b=new Surface(288,288)){
                if(args.Length==1 && args[0]=="--reel"){Reel(scene);return;}
                Moments(scene);
                foreach(int v in new[]{Scene.DefaultView,0,3,8,12,14})
                    Board(scene,b,v,@"bin\acting\view"+v+".png");
            }
            CheckSupport();
            Console.WriteLine("Six live-rig contact sheets in bin/acting");
        }
    }
}
