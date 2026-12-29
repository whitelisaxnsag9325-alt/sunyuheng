using System;
using V = System.Numerics.Vector3;

namespace Bwaa {
    class ReachProbe {
        static float maxError;
        static int tests;
        static void Check(bool ok,string msg){tests++;if(!ok)throw new Exception(msg);}
        static Pose Prepare(bool mouse){
            var p=new Pose();
            p.Tick(0);p.Aim(0,0);
            if(mouse)p.Aim(.8f,-.3f);
            for(int i=1;i<=120;i++)p.Tick(i/120.0);
            return p;
        }
        static void Validate(Pose p,int tick){
            Check(p.HandR.X-p.HandL.X>=44.999,"overlap@"+tick);
            Check(!float.IsNaN(p.Lift(1))&&!float.IsNaN(p.Lift(-1)),"lift@"+tick);
            Check(p.ContactR>=0&&p.ContactR<=1&&p.ContactL>=0&&p.ContactL<=1,"contact@"+tick);
        }
        // Interrupt at every sample of lift, spread and recovery. Confirm
        // each palm and its switch agree 300 ms after the new command.
        public static void Main(){
            int gestures=0;
            for(int n=0;n<2;n++) {
              bool mouse=n!=0;
              var p=Prepare(mouse);
              int lead=mouse?1:-1;
              V support=mouse?p.HandL:p.HandR;
              p.Surprise();
              for(int t=1;t<=175;t++){
                p.Tick(1+t/120.0);
                Validate(p,t);
                if(t<=5) {
                    Check(p.Wave(lead)>0&&p.Wave(-lead)==0,"unload"+n+"@"+t);
                    Check(V.Distance(support,mouse?p.HandL:p.HandR)<.01,"support"+n+"@"+t);
                }
                if(t>=30 && t<=35)Check(p.HandL.Y<245&&p.HandR.Y<245,"raised"+n+"@"+t);
                if(t==65)Check(p.HandR.Y-p.HandL.Y>40,"asymmetric"+n);
                if(t==175)Check(p.ContactL==1&&p.ContactR==1,"both landed"+n);
              }
              for(int t=1;t<126;t++)for(int k=0;k<3;k++){
                p=Prepare(mouse);p.Surprise();
                for(int j=1;j<=t;j++)p.Tick(1+j/120.0);
                int vk=k==0?'A':'J';
                if(k==2)p.Mouse(1,0);else p.Key(vk,true);
                for(int j=t+1;j<=t+36;j++){
                    p.Tick(1+j/120.0);Validate(p,j);
                }
                Check(k==2?p.Left>.99:p.Keys[Desk.KeyIndex(vk)]>.99,"pressure@"+t+" k="+k);
                var at=k==2?Desk.MouseContact(p):Desk.KeyPos(Desk.KeyIndex(vk))+V.UnitY*Desk.Travel;
                var err=V.Distance(at,(k==0?p.HandL:p.HandR)+V.UnitY*17);
                maxError=Math.Max(err,maxError);
                Check(err<.001,"contact error="+err+"@"+t+" k="+k);
                gestures++;
              }
            }
            Console.WriteLine("gestures={0} checks={1} error={2:F5}",gestures,tests,maxError);
        }
    }
}
