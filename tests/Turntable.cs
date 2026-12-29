using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using M=System.Numerics.Matrix4x4;

namespace Bwaa {
    // Orbit two frozen poses. Hide the desk during the expression for inspecting
    // the soles and the back of the jaw, then check the whole desk at rest.
    internal static class Turntable {
        static unsafe byte[] Pixels(Surface b){
            byte[] data=new byte[b.Width*b.Height*4];
            System.Runtime.InteropServices.Marshal.Copy(b.Buffer,data,0,data.Length);
            return data;
        }
        // Sample an unobstructed strip across both shoulders, between
        // the chin and belly. A contour cut into the chest leaves a
        // large step between neighbouring pixels even with valid IK.
        static void CheckShoulders(Scene scene){
            using(var frame=new Surface(1024,1024)){
                foreach(bool mouse in new[]{false,true}){
                    var p=new Pose();p.Tick(0);
                    if(mouse){p.Aim(.6f,0);p.Mouse(1,0);}
                    for(int i=1;i<=48;i++)p.Tick(i/120.0);
                    scene.Render(frame.Buffer,1024,p,true,0);
                    byte[] data=Pixels(frame);
                    // At this fixed reach the chest shifts towards the mouse.
                    int cx=mouse?463:512;
                    int peak=0;
                    for(int y=625;y<669;y++)for(int x=cx-85;x<cx+85;x++){
                        int i=4*(1024*y+x);
                        if(data[i+3]!=255 || data[i+1]<120)
                            throw new Exception("Missing shoulder or broken shading");
                        int dx=Math.Abs(data[i+1]-data[i+5]);
                        int dy=Math.Abs(data[i+1]-data[i+4097]);
                        peak=Math.Max(peak,Math.Max(dx,dy));
                    }
                    Console.WriteLine("Shoulder peak green step (front, {0}): {1}/255",mouse?"mouse":"idle",peak);
                    if(peak>16)throw new Exception("Sharp edge along shoulder or chest");
                }
            }
        }
        static string DeskFile(string dir,int i){
            return Path.Combine(dir,"desk"+i.ToString("D2")+".png");
        }
        static Point CheckDesk(Surface b,double degrees){
            byte[] pixels=Pixels(b);
            int w=b.Width,h=b.Height,left=w,right=-1,top=h,bottom=-1;
            int head=0,baseRow=0;
            long headX=0;
            for(int y=0;y<h;y++){
                int solid=0;
                for(int x=0;x<w;x++){
                    if(pixels[(y*w+x)*4+3]<65)continue;
                    left=Math.Min(left,x);right=Math.Max(right,x);
                    top=Math.Min(top,y);bottom=y;
                    if(y<h/2)headX+=x;
                    solid++;
                }
                if(y<h/2)head+=solid;
                else baseRow=Math.Max(baseRow,solid);
            }
            // A desk alone, a floating head or an empty render must
            // fail even when none of the four edges contain opaque pixels.
            if(head<w*h/60 || baseRow<w/3 || bottom-top<h/2)
                throw new InvalidOperationException("Missing rabbit or desk at "+degrees+"°");
            if(left==0 || top==0 || right==w-1 || bottom==h-1)
                throw new InvalidOperationException("Clipped desk view at "+degrees+"°");
            // The keyboard is in front of the rabbit, on the left in the
            // 90-degree profile and on the right at 270 degrees.
            double offset=(double)headX/head-(left+right)*.5;
            if((degrees==90 && offset<=0) || (degrees==270 && offset>=0))
                throw new InvalidOperationException("Unexpected profile direction at "+degrees+"°");

            // The round cushion is rotationally symmetric. Register its lower
            // edge, not the bounding box of the projecting keyboard or ears.
            long sum=0,count=0;
            for(int y=bottom;y>=bottom-h/64;y--)for(int x=left;x<=right;x++){
                if(pixels[(y*w+x)*4+3]<65)continue;
                sum+=x;count++;
            }
            return new Point((int)Math.Round((double)sum/count),bottom);
        }
        // Measure the rendered silhouette, not just the nominal mesh size.
        // The comparison sheet uses one 680 x 510 cell per view. Its 512 px
        // source has exactly the same pixel scale, with transparent margins.
        static void Compare(string feature,double measured,int target,int tolerance=3){
            if(double.IsNaN(measured) || Math.Abs(measured-target)>tolerance)
                throw new InvalidOperationException(feature+" outside reference range: "+measured+" vs "+target);
            Console.WriteLine("{0}: {1:F1} px (reference {2})",feature,measured,target);
        }
        static void CheckScale(Surface frame,int degrees){
            if(frame.Width!=512 || degrees%90!=0)return;
            var data=Pixels(frame);
            int top=512,bottom=0;
            int[] left={512,512,512,512,512},right={-1,-1,-1,-1,-1};
            double[] pupil={0,0},weight={0,0};
            for(int y=0;y<512;y++)for(int x=0;x<512;x++){
                int index=(y*512+x)*4;
                if(data[index+3]<128)continue;
                top=Math.Min(top,y);bottom=Math.Max(bottom,y);
                int blue=data[index],green=data[index+1],red=data[index+2];
                int band=y<130?0:y>=185 && y<258?1:y>430?2:
                         y>=340 && y<400 && blue>green+13 && red>green+8 && red>.79*blue?3:
                         y>=340 && y<380 && green>red+14 && green>blue+4?4:-1;
                if(band>=0){
                    left[band]=Math.Min(left[band],x);
                    right[band]=Math.Max(right[band],x);
                }
                if(y>192 && y<223 && Math.Abs(x-256)<63 && red<95 && blue>red+8 && green<130){
                    int side=x<256?0:1;
                    pupil[side]+=x;weight[side]++;
                }
            }
            if(degrees==0){
                Compare("Ear tips to cushion",bottom-top+1,403);
                Compare("Ear span",right[0]-left[0]+1,178);
                Compare("Headset",right[1]-left[1]+1,192);
                Compare("Pupil spacing",pupil[1]/weight[1]-pupil[0]/weight[0],89,2);
                Compare("Cushion",right[2]-left[2]+1,260);
                Compare("Keyboard",right[4]-left[4]+1,246);
            }
            Compare("Desk at "+degrees+" degrees",right[3]-left[3]+1,
                    degrees==0?362:degrees==180?340:130);
        }
        static void Shadow(Graphics g,float cx,float cy,float rx,float ry,int opacity){
            using(var path=new GraphicsPath()){
                path.AddEllipse(cx-rx,cy-ry,rx*2,ry*2);
                using(var shade=new PathGradientBrush(path)){
                    shade.CenterColor=Color.FromArgb(opacity,68,51,64);
                    shade.SurroundColors=new[]{Color.FromArgb(0,68,51,64)};
                    g.FillPath(shade,path);
                }
            }
        }
        // Render at exact 30-degree intervals, independently of the desktop menu.
        // Only the sheet gets a backdrop. Every PNG keeps the same scale.
        static void Reference(string dir,Scene scene,Pose pose,Surface b){
            float scale=b.Width/512f;
            int w=(int)Math.Round(680*scale),h=(int)Math.Round(510*scale);
            using(var sheet=new Bitmap(w*4,h*3,PixelFormat.Format24bppRgb))
            using(var g=Graphics.FromImage(sheet))
            using(var font=new Font("Arial",42*scale,GraphicsUnit.Pixel))
            using(var ink=new SolidBrush(Color.FromArgb(26,24,24)))
            using(var format=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center }){
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                for(int row=0;row<3;row++){
                    Rectangle strip=new Rectangle(0,row*h,w*4,h);
                    using(var bg=new LinearGradientBrush(strip,Color.FromArgb(218,213,207),
                              Color.FromArgb(245,242,237),LinearGradientMode.Vertical))
                        g.FillRectangle(bg,strip);
                    for(int col=0;col<4;col++){
                        int degrees=(row*4+col)*30;
                        scene.Render(b.Buffer,b.Width,pose,true,-degrees*Mesh.Pi/180,true);
                        Point anchor=CheckDesk(b,degrees);
                        CheckScale(b,degrees);
                        b.Image.Save(Path.Combine(dir,"ref"+degrees.ToString("D3",CultureInfo.InvariantCulture)+".png"),ImageFormat.Png);
                        int x=col*w+w/2,y=row*h+(int)Math.Round(444*scale);
                        Shadow(g,x-78*scale,y-17*scale,245*scale,25*scale,47);
                        Shadow(g,x-16*scale,y-14*scale,169*scale,22*scale,80);
                        Shadow(g,x,y-10*scale,145*scale,14*scale,115);
                        g.DrawImageUnscaled(b.Image,x-anchor.X,y-anchor.Y);
                        string side=degrees==0?" Front":degrees==90?" Right Side":
                                    degrees==180?" Back":degrees==270?" Left Side":"";
                        g.DrawString(degrees+"°"+side,font,ink,new PointF(x,row*h+479*scale),format);
                    }
                }
                sheet.Save(Path.Combine(dir,"desk-reference.png"),ImageFormat.Png);
            }
        }
        [STAThread] static void Main(string[] args){
            string dir=Directory.CreateDirectory(args.Length==0?@"bin\angles":args[0]).FullName;
            int size=args.Length>1?int.Parse(args[1]):512;
            if(size<64||size>2048)throw new ArgumentOutOfRangeException("size","Choose 64 to 2048 pixels.");
            using(var s=new Scene())using(var b=new Surface(size,size)){
                if(size==512)CheckShoulders(s);
                var p=new Pose();p.Tick(0);p.Surprise();
                for(int i=1;i<=65;i++)p.Tick(i/120.0);
                for(int i=0;i<Scene.ViewCount;i++){
                    s.Render(b.Buffer,size,p,false,Scene.Orbit(i));
                    b.Image.Save(Path.Combine(dir,"view"+i.ToString("D2")+".png"),ImageFormat.Png);
                }
                p=new Pose();p.Tick(0);
                for(int i=0;i<Scene.ViewCount;i++){
                    s.Render(b.Buffer,size,p,true,Scene.Orbit(i),true);
                    CheckDesk(b,Scene.ViewDegrees(i));
                    b.Image.Save(DeskFile(dir,i),ImageFormat.Png);
                }
                Reference(dir,s,p,b);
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
                Console.WriteLine("17 character views, 17 desk views, 12 reference views and sheet, 15 lid/gaze poses. No desk clipping. All closed-eye frames identical.");
            }
        }
    }
}
