using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using M=System.Numerics.Matrix4x4;

namespace Bwaa {
    // Orbit two frozen poses. Keep the arms-up pass unobstructed for inspecting
    // the soles and the back of the jaw, then check the whole desk at rest.
    internal static class Turntable {
        static unsafe byte[] Pixels(Surface b){
            byte[] data=new byte[b.Width*b.Height*4];
            System.Runtime.InteropServices.Marshal.Copy(b.Buffer,data,0,data.Length);
            return data;
        }
        static string DeskFile(string dir,int i){
            return Path.Combine(dir,"desk"+i.ToString("D2")+".png");
        }
        static Rectangle CheckDesk(Surface b,int i){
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
            // A full-width mat alone, a floating head or an empty render must
            // fail even when none of the four edges contain opaque pixels.
            if(head<w*h/60 || baseRow<w/3 || bottom-top<h/2)
                throw new InvalidOperationException("Missing rabbit or desk in view "+i);
            if(left==0 || top==0 || right==w-1 || bottom==h-1)
                throw new InvalidOperationException("Clipped desk view "+i);
            // The keyboard is in front of the rabbit. In profile its end of
            // the mat is on the left at 90 degrees and the right at 270.
            double offset=(double)headX/head-(left+right)*.5;
            if((i==4 && offset<=0) || (i==12 && offset>=0))
                throw new InvalidOperationException("Unexpected profile direction in view "+i);
            return Rectangle.FromLTRB(left,top,right+1,bottom+1);
        }
        // Only the labelled contact sheet has a studio backdrop. The sixteen
        // source frames keep their original transparent surroundings.
        static void Floor(Graphics g,int x,int y,int width,int height){
            using(var path=new GraphicsPath()){
                path.AddEllipse(x-width*.75f,y-height*.13f,width*1.38f,height*.17f);
                using(var shade=new PathGradientBrush(path)){
                    shade.CenterColor=Color.FromArgb(44,80,64,45);
                    shade.SurroundColors=new[]{Color.FromArgb(0,80,64,45)};
                    g.FillPath(shade,path);
                }
            }
        }
        // Match the reference's two rows. Use one scale and one vertical crop
        // so the ears, wrists and the thickness of the mat can be compared.
        static void Reference(string dir,Rectangle[] frames){
            Rectangle bounds=frames[8];
            for(int i=9;i<16;i++)bounds=Rectangle.Union(bounds,frames[i]);
            int h=(int)Math.Ceiling(bounds.Height*1.36),w=Math.Max(bounds.Width+8,h*17/10);
            using(var sheet=new Bitmap(w*4,h*2,PixelFormat.Format24bppRgb))
            using(var g=Graphics.FromImage(sheet))
            using(var font=new Font("Arial",h*.10f,GraphicsUnit.Pixel))
            using(var ink=new SolidBrush(Color.FromArgb(40,37,35)))
            using(var format=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center }){
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                for(int row=0;row<2;row++){
                    Rectangle strip=new Rectangle(0,row*h,w*4,h);
                    using(var bg=new LinearGradientBrush(strip,Color.FromArgb(217,213,208),
                              Color.FromArgb(246,243,239),LinearGradientMode.Vertical))
                        g.FillRectangle(bg,strip);
                    for(int col=0;col<4;col++){
                        int i=8+row*4+col;
                        Rectangle box=frames[i];
                        int centerX=col*w+w/2,y=row*h+h/14-bounds.Top;
                        Floor(g,centerX,y+box.Bottom,box.Width,h);
                        using(var frame=new Bitmap(DeskFile(dir,i)))
                            g.DrawImageUnscaled(frame,centerX-box.X-box.Width/2,y);
                        string angle=(22.5*i).ToString("0.#",CultureInfo.InvariantCulture)+"°";
                        string label=angle+(i==8?" Back":i==12?" Left Side":"");
                        g.DrawString(label,font,ink,new PointF(centerX,row*h+.91f*h),format);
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
                var p=new Pose();p.Tick(0);p.Surprise();
                for(int i=1;i<=65;i++)p.Tick(i/120.0);
                for(int i=0;i<16;i++){
                    s.Render(b.Buffer,size,p,false,-i*Mesh.Pi/8);
                    b.Image.Save(Path.Combine(dir,"view"+i.ToString("D2")+".png"),ImageFormat.Png);
                }
                p=new Pose();p.Tick(0);
                var frames=new Rectangle[16];
                for(int i=0;i<16;i++){
                    s.Render(b.Buffer,size,p,true,-i*Mesh.Pi/8,true);
                    frames[i]=CheckDesk(b,i);
                    b.Image.Save(DeskFile(dir,i),ImageFormat.Png);
                }
                Reference(dir,frames);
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
                Console.WriteLine("16 character views, 16 unclipped desk views, 1 reference sheet, 15 lid/gaze poses. All closed-eye frames identical.");
            }
        }
    }
}
