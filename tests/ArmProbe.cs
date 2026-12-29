using System;
using System.Collections.Generic;
using V=System.Numerics.Vector3;

namespace Bwaa {
    // Sample the same shoulder, guide and tangent that the GPU consumes.
    // Correct key contacts alone cannot detect a loop in the forearm.
    internal class ArmProbe {
        static int paths;
        static double maxTurn,maxLength,maxStretch,maxSingle;
        static double Turn(V a,V b){
            return Math.Atan2(V.Cross(a,b).Length(), V.Dot(a,b))*180/Math.PI;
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
                float t=(float)i/steps, u=1-t;
                V v=a.root*(u*u*u)+3*t*u*(u*a.guide+t*e)+a.wrist*(t*t*t);
                length+=V.Distance(q,v);
                if(i==steps/2)mid=v;
                q=v;
            }
            double turn=Turn(mid-a.root,a.wrist-mid);
            double stretch=length/chord.Length();
            if(!(turn<45 && stretch<1.15 && length<165 && Turn(third,a.front)<.01))
                throw new Exception("Arm length, bend, arc/chord or wrist alignment: "+length+" "+turn+" "+stretch);
            maxStretch=Math.Max(maxStretch,stretch);
            maxTurn=Math.Max(maxTurn,turn);maxLength=Math.Max(maxLength,length);
            paths++;
            return length;
        }
        static void Pair(Pose p){Check(p,-1);Check(p,1);}
        static V WorldKey(int vk){return Scene.OnDesk(Desk.KeyPos(Desk.KeyIndex(vk)));}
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
            var keys=new HashSet<int>();
            for(int vk=1;vk<=255;vk++){
                int k=Desk.KeyIndex(vk);
                if(!keys.Add(k))continue;
                var p=new Pose();p.Tick(0);p.Key(vk,true);
                for(int i=1;i<=24;i++){p.Tick(i/120.0);Pair(p);}
                int side=Desk.KeyPos(k).X<Pose.Split?-1:1;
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
        }
    }
}
