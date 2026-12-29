using System;
using System.IO;
using System.Drawing.Imaging;
using System.Collections.Generic;
namespace Bwaa {
 class Range {
    static int minY=500,maxY=-1,clipCount=0,count;static string which;
    static unsafe void Check(Scene s,Surface b,Pose p,string label,bool save){
        s.Render(b.Buffer,b.Width,p); count++;
        byte* v=(byte*)b.Buffer;
        int xend=b.Width*4;
        for(int y=0;y<b.Height;y++){
          for(int x=3;x<xend;x+=4){
            if(v[y*xend+x]<65)continue;
            if(y<minY){minY=y;which=label;}
            if(y>maxY)maxY=y;
            if(y==0||y==b.Height-1||x==3||x==xend-1){clipCount++;break;}
          }
        }
        if(save)b.Image.Save(Path.Combine(@"bin\poses",label+".png"),ImageFormat.Png);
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
          if(clipCount!=0) throw new InvalidOperationException("Clipped frames: "+clipCount);
          Console.WriteLine("frames="+count+" clipped="+clipCount+" y="+minY+"..."+maxY+" @"+which);
        }
    }
    static HashSet<int> tested=new HashSet<int>();
 }
}
