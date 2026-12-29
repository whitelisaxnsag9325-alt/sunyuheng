using System;
using System.Collections.Generic;
using V=System.Numerics.Vector3;

namespace Bwaa {
    // Sample the same shoulder, guide and tangent that the GPU consumes.
    // Correct key contacts alone cannot detect a loop in the forearm.
    internal class ArmProbe {
        static int paths;
        static double maxTurn,maxLength,maxStretch,maxSingle,maxWristYaw,maxPadError;
        static int padChecks;
        static double Turn(V a,V b){
            return Math.Atan2(V.Cross(a,b).Length(), V.Dot(a,b))*180/Math.PI;
        }
        static V Point(Scene.ArmPath a,float t){
            float u=1-t;
            return a.root*(u*u*u)+3*t*u*(u*a.guide+t*a.EndGuide)+a.wrist*(t*t*t);
        }
        // Same orbit, pitch, horizontal pivot and perspective as the live
        // camera in Scene.Render and bwaa.vert, in pixels at a 512 px window.
        static V Project(V point,int view){
            float orbit=Scene.Orbit(view),c=(float)Math.Cos(orbit),s=(float)Math.Sin(orbit);
            const float b=.126f;
            float a=(float)Math.Sqrt(1-b*b),y=point.Y-226,z=c*point.Z-s*point.X;
            float w=1-(a*z-b*y)/3000;
            return new V(c*point.X+s*(point.Z-46),a*y+b*z,0)*(1.08f/w);
        }
        static double ScreenArc(Scene.ArmPath arm,int view){
            V q=Project(arm.root,view);
            double length=0;
            for(int i=1;i<=32;i++){
                V v=Project(Point(arm,i/32f),view);
                length+=V.Distance(q,v);
                q=v;
            }
            return length;
        }
        static double Check(Pose p,int side){
            var a=Scene.TraceArm(p,Scene.Torso(p),side);
            V chord=a.wrist-a.root, q=a.root, mid=q;
            V e=a.EndGuide, first=a.guide-a.root, second=e-a.guide, third=a.wrist-e;
            // A Bezier derivative is a positive blend of these differences.
            if(!(V.Dot(first,chord)>0 && V.Dot(second,chord)>0 && V.Dot(third,chord)>0))
                throw new Exception("Reversed arm segment");
            double length=0;
            const int steps=32;
            for(int i=1;i<=steps;i++){
                V v=Point(a,(float)i/steps);
                length+=V.Distance(q,v);
                if(i==steps/2)mid=v;
                q=v;
            }
            double turn=Turn(mid-a.root,a.wrist-mid);
            double stretch=length/chord.Length();
            if(!(turn<45 && stretch<1.15 && length<165 && Turn(third,a.front)<.01))
                throw new Exception("Arm length, bend, arc/chord or wrist alignment: "+length+" "+turn+" "+stretch);
            if(side<0){
                // A C1 join can still curl the hand inward. Compare the paw
                // against the forearm in the desk plane, ignoring lift pitch.
                V forearm=a.wrist-mid,front=a.front;
                forearm.Y=front.Y=0;
                double yaw=Turn(forearm,front);
                if(!(yaw<13))throw new Exception("Left wrist yaw: "+yaw);
                maxWristYaw=Math.Max(maxWristYaw,yaw);
            }
            maxStretch=Math.Max(maxStretch,stretch);
            maxTurn=Math.Max(maxTurn,turn);maxLength=Math.Max(maxLength,length);
            paths++;
            return length;
        }
        static void Pair(Pose p){Check(p,-1);Check(p,1);}
        static V WorldKey(int vk){return Scene.OnDesk(Desk.KeyPos(Desk.KeyIndex(vk)));}
        static void CheckPad(Pose p,int vk){
            int k=Desk.KeyIndex(vk);
            var arm=Scene.TraceArm(p,Scene.Torso(p),-1);
            V pad=V.Transform(17*V.UnitY,arm.hand);
            V cap=Scene.OnDesk(Desk.KeyPos(k)+V.UnitY*(Desk.Travel*p.Keys[k]));
            double error=V.Distance(pad,cap);
            if(!(p.Keys[k]>.999 && arm.hit>.999 && arm.touch>.999 && error<.001))
                throw new Exception("Left pad missed VK "+vk+" by "+error);
            maxPadError=Math.Max(maxPadError,error);
            padChecks++;
        }
        static void RestingArms(){
            var p=new Pose();p.Tick(0);
            for(int i=1;i<=48;i++)p.Tick(i/120.0);
            var torso=Scene.Torso(p);
            var l=Scene.TraceArm(p,torso,-1);
            var r=Scene.TraceArm(p,torso,1);
            double left=ScreenArc(l,Scene.DefaultView),right=ScreenArc(r,Scene.DefaultView);
            double gap=Math.Abs(left-right);
            Console.WriteLine("rest (512px) default L/R={0:F2}/{1:F2} gap={2:F2} front L/R={3:F2}/{4:F2}",
                              left,right,gap,ScreenArc(l,0),ScreenArc(r,0));
            if(!(left<58 && gap<28 && V.Distance(V.Transform(17*V.UnitY,l.hand),WorldKey('F'))<.001 &&
                 V.Distance(V.Transform(17*V.UnitY,r.hand),WorldKey(13))<.001))
                throw new Exception("Unbalanced home pose or palms off F/Enter");
        }
        static void MouseCorners(){
            // One continuous take per corner/button. Hold the same mouse
            // through Esc, left Ctrl, a surprise and a far-to-near row change.
            int[] sequence={27,162,'1','B'};
            foreach(int x in new[]{-1,1})foreach(int y in new[]{-1,1})foreach(int button in new[]{1,2}){
                var p=new Pose();p.Tick(0);p.Aim(0,0);p.Aim(x,y);p.Mouse(button,0);
                double maxL=0,maxR=0,maxScreen=0;
                double[] seated=new double[sequence.Length];
                for(int i=1;i<=480;i++){
                    if(i==60)p.Key(27,true);
                    if(i==120){p.Key(27,false);p.Key(162,true);}
                    if(i==180)p.Surprise();
                    if(i==330){p.Key(162,false);p.Key('1',true);}
                    if(i==390){p.Key('1',false);p.Key('B',true);}
                    p.Tick(i/120.0);
                    try {
                        double length=Check(p,-1);
                        maxL=Math.Max(maxL,length);
                        maxR=Math.Max(maxR,Check(p,1));
                        int n=i==108?0:i==168?1:i==378?2:i==438?3:-1;
                        if(n<0)continue;
                        CheckPad(p,sequence[n]);
                        seated[n]=length;
                        var torso=Scene.Torso(p);
                        var left=Scene.TraceArm(p,torso,-1);
                        var right=Scene.TraceArm(p,torso,1);
                        if(right.grip<.999 || V.Distance(V.Transform(17*V.UnitY,right.hand),
                                                        Scene.OnDesk(Desk.MouseContact(p)))>.001)
                            throw new Exception("Lost mouse contact");
                        for(int view=0;view<Scene.ViewCount;view++){
                            double screen=ScreenArc(left,view);
                            V l=Project(left.palm,view),r=Project(right.palm,view);
                            // Reserve 24 px around the palm centres for the paw silhouettes.
                            if(!(screen>0 && screen<1.25*length && Math.Abs(l.X)<232 && Math.Abs(l.Y)<232 &&
                                 Math.Abs(r.X)<232 && Math.Abs(r.Y)<232))
                                throw new Exception("Invalid projected arm or palm margin at view "+view);
                            maxScreen=Math.Max(maxScreen,screen);
                        }
                    }catch(Exception e){
                        throw new Exception("Mouse ("+x+","+y+") button "+button+" frame "+i+": "+e.Message);
                    }
                }
                double change=Math.Abs(seated[2]-seated[3]);
                Console.WriteLine("mouse ({0},{1}) button={2} max L/R={3:F2}/{4:F2} Esc/Ctrl/1/B={5:F2}/{6:F2}/{7:F2}/{8:F2} delta(1,B)={9:F2} maxScreenL={10:F2}",
                                  x,y,button,maxL,maxR,seated[0],seated[1],seated[2],seated[3],change,maxScreen);
                if(!(change<60))throw new Exception("Excessive left arm length change: "+change);
            }
        }
        static void KeyBeforeMouse(){
            // Reverse the order: the body already leans over an outer key
            // as the opposite arm starts travelling to the mouse.
            double longest=0;
            foreach(int vk in new[]{162,160,27,9}) {
                var p=new Pose();p.Tick(0);p.Aim(-1,1);
                for(int i=1;i<=120;i++)p.Tick(i/120.0);
                p.Key(vk,true);
                for(int i=121;i<=192;i++)p.Tick(i/120.0);
                p.Mouse(2,0);
                for(int i=193;i<=312;i++){
                    p.Tick(i/120.0);
                    Check(p,-1);
                    longest=Math.Max(longest,Check(p,1));
                }
                CheckPad(p,vk);
                if(p.Grip<.999 || p.Right<.999)throw new Exception("Right mouse hold lost");
            }
            Console.WriteLine("key before mouse: max right arc={0:F2}",longest);
        }
        static void CheckDeskOrientation(){
            var p=new Pose();p.Tick(0);
            // Face the rabbit from the front. Its right hand and mouse
            // appear on the left. In depth, numbers are beyond space.
            if(!(Scene.OnDesk(p.MousePos).X<WorldKey(8).X && WorldKey(8).X<WorldKey(27).X &&
                 WorldKey('1').Z>WorldKey('Q').Z && WorldKey('Q').Z>WorldKey('A').Z &&
                 WorldKey('A').Z>WorldKey('Z').Z && WorldKey('Z').Z>WorldKey(32).Z))
                throw new Exception("Keyboard or mouse faces away from the rabbit");
            var torso=Scene.Torso(p);
            var left=Scene.TraceArm(p,torso,-1);
            var right=Scene.TraceArm(p,torso,1);
            if(left.root.X<=right.root.X || left.palm.X<=right.palm.X)
                throw new Exception("Crossed shoulders or palms");
            p.Aim(0,0);
            float middle=Scene.OnDesk(p.MousePos).X;
            for(int i=0;i<2;i++){
                int sign=i==0?1:-1;
                p.Aim(sign,0);p.Mouse(1<<i,0);
                for(int j=1;j<=60;j++)p.Tick((i*60+j)/120.0);
                V mouse=Scene.OnDesk(p.MousePos),target=Scene.OnDesk(Desk.MouseContact(p));
                var arm=Scene.TraceArm(p,Scene.Torso(p),1);
                V pad=V.Transform(17*V.UnitY,arm.hand);
                if((mouse.X-middle)*sign<=0 || p.LookX*sign<=0 ||
                   (target.X-mouse.X)*sign<=0 || V.Distance(pad,target)>.001)
                    throw new Exception("Cursor, gaze or mouse pad direction is inconsistent");
            }
        }
        static void Main(){
            try { Run(); }
            catch(Exception e){Console.Error.WriteLine(e.Message);Environment.ExitCode=1;}
        }
        static void Run(){
            CheckDeskOrientation();
            RestingArms();
            MouseCorners();
            KeyBeforeMouse();
            var keys=new HashSet<int>();
            for(int vk=1;vk<=255;vk++){
                int k=Desk.KeyIndex(vk);
                if(!keys.Add(k))continue;
                var p=new Pose();p.Tick(0);p.Key(vk,true);
                for(int i=1;i<=24;i++){p.Tick(i/120.0);Pair(p);}
                int side=p.HandFor(k)==0?-1:1;
                if(side<0)CheckPad(p,vk);
                double length=Check(p,side);
                maxSingle=Math.Max(length,maxSingle);
                if(vk=='H'||vk=='J'||vk=='8'||vk==17)
                    Console.WriteLine("vk={0} hand={1} arc={2:F2}",vk,side,length);
            }
            if(keys.Count!=65)throw new Exception("Incomplete key coverage");
            foreach(int wait in new[]{0,24,60}){
                var p=new Pose();p.Tick(0);p.Mouse(1,0);
                for(int i=1;i<=wait;i++)p.Tick(i/120.0);
                p.Key(13,true);
                for(int i=1;i<=90;i++){
                    p.Tick((wait+i)/120.0);Pair(p);
                    if(i==24){
                        V goal=Desk.KeyPos(Desk.KeyIndex(13))+V.UnitY*(Desk.Travel-17);
                        if(V.Distance(p.HandR,goal)>.001 || p.HandL.X>0)
                            throw new Exception("Mouse hold caused a cross-body reach");
                    }
                }
                if(p.Grip<.99 || p.Left<.99)throw new Exception("Failed to resume mouse hold");
            }
            var click=new Pose();click.Tick(0);click.Key('K',true);
            click.Tick(.04);click.Mouse(1,0);
            for(int i=1;i<=24;i++)click.Tick(.04+i/120.0);
            if(click.Grip<.99 || click.Left<.99)throw new Exception("New click did not take priority");
            int[] seq={162,8,13,'H','J','Y','8',27,32,39,160,188,'B','N',13,'K','2','M'};
            foreach(int hz in new[]{30,60,90,120,240}){
                var p=new Pose();p.Tick(0);p.Aim(0,0);
                int last=-1;
                for(int i=1;i<=hz*10;i++){
                    int n=17*i/hz;
                    if(n!=last){
                        int vk=seq[n%seq.Length];
                        if(n%13==0)p.Mouse(1,0);
                        if(n%13==7)p.Mouse(0,0);
                        if(n%7==3)p.Aim((float)Math.Cos(n),(float)Math.Sin(n));
                        if(n%31==9)p.Surprise();
                        p.Key(vk,true);p.Key(vk,false);
                        last=n;
                    }
                    p.Tick((double)i/hz);Pair(p);
                }
            }
            Console.WriteLine("arms={0} keys={1} maxSingleArc={2:F2} maxArc={3:F2} maxMidTurn={4:F2} maxArcChord={5:F4}",
                              paths,keys.Count,maxSingle,maxLength,maxTurn,maxStretch);
            Console.WriteLine("left pad checks={0} maxWorldError={1:F6} maxForearmYaw={2:F2} views={3}",
                              padChecks,maxPadError,maxWristYaw,Scene.ViewCount);
        }
    }
}
