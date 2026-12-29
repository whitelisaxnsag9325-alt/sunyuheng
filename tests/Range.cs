using System;
using System.IO;
using System.Drawing.Imaging;
using System.Collections.Generic;
namespace Bwaa {
 class Range {
    static int minY=500,maxY=-1,clipCount=0,count;static string which;
    static unsafe void Check(Scene s,Surface b,Pose p,string label,bool save){
        for(int view=0;view<Scene.ViewCount;view++){
          s.Render(b.Buffer,b.Width,p,true,Scene.Orbit(view)); count++;
          byte* v=(byte*)b.Buffer+3;
          int stride=b.Width*4;
          // Check all four sides at every angle. Sample only rows that
          // could expand the global vertical bounds.
          bool clipped=false;
          for(int y=0;y<b.Height;y++){
            byte* row=v+y*stride;
            if(row[0]>=65 || row[stride-4]>=65)clipped=true;
            if(y>=minY && y<=maxY && y!=0 && y!=b.Height-1)continue;
            for(int x=0;x<stride;x+=4)if(row[x]>=65){
              if(y<minY){minY=y;which=label+" view="+view;}
              if(y>maxY)maxY=y;
              if(y==0 || y==b.Height-1)clipped=true;
              break;
            }
          }
          if(clipped && ++clipCount<=5)Console.WriteLine("Clip: {0} view={1}",label,view);
          if(save && view==Scene.DefaultView)b.Image.Save(Path.Combine(@"bin\poses",label+".png"),ImageFormat.Png);
        }
    }
    [STAThread]static void Main(){
        Directory.CreateDirectory(@"bin\poses");
        using(var s=new Scene())using(var b=new Surface(368,368)){
          foreach(float x in new[]{-1f,0f,1f})foreach(float y in new[]{-1f,1f}){
             var p=new Pose();p.Tick(0);p.Aim(0,0); p.Aim(x,y);
             for(int j=1;j<620;j++){
               if(j==45||j==289||j==460)p.Surprise();
               if(j==305)p.Key(71,true);
               if(j==330)p.Key(71,false);
               p.Tick(j/120.0);
               if(j%2==1)Check(s,b,p,"range"+x+"_"+y+"_"+j,j==35||j==71||j==301||j==317);
             }
          }
          for(int vk=1;vk<256;vk++){
             int k=Desk.KeyIndex(vk);
             if(!tested.Add(k))continue;
             var p=new Pose();p.Tick(0);p.Key(vk,true);
             for(int j=1;j<=26;j++){p.Tick(j/120.0);if(j==24)Check(s,b,p,"key"+k.ToString("D2"),true);}
          }
          // Reverse direction at full speed. Combine lift and touchdown with
          // the tallest poses and far reaches, at every production viewpoint.
          foreach(int d in new[]{-1,1}){
             var p=new Pose();p.Tick(0);p.Aim(0,0);p.Aim(d,-1);
             for(int j=1;j<=240;j++){
               double t=j/120.0;
               if(j==25)p.Surprise();
               if(j==68)p.Key(27,true);
               if(j==97)p.Key(27,false);
               if(j<=128)p.CarryBy(t,(j>62?-d:d)*.034f,(j>88?-d:d)*.027f);
               if(j==129)p.Carry.Release(t);
               p.Tick(t);
               if(j%2==0)Check(s,b,p,"carry"+d+"_"+j,j==40||j==84||j==146);
             }
          }
          // Sample the complete idle timeline and both directions of the tap.
          // Each timestamp is rendered through every production camera.
          for(int k=0;k<5;k++){
            var p=new Pose();p.Tick(0);p.Aim(0,0);
            if(k>0){p.Aim(k%2==1?-.92f:.92f,.86f); p.Pet(k%2==1?-1:1);}
            for(int j=1;j<=(k==0?5280:240);j++){
              if(k>=3 && j==32)p.Surprise();
              p.Tick(j/120.0);
              if((k==0 && j>=1200 && j%5==0) || (k>0 && j%2==0))
                Check(s,b,p,"act"+k+"_"+j,false);
            }
          }
          if(clipCount!=0) throw new InvalidOperationException("Clipped frames: "+clipCount);
          Console.WriteLine("frames="+count+" clipped="+clipCount+" y="+minY+"..."+maxY+" @"+which);
        }
    }
    static HashSet<int> tested=new HashSet<int>();
 }
}
