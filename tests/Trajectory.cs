using System;
using System.Collections.Generic;
using V=System.Numerics.Vector3;
namespace Bwaa {
internal class Trajectory {
    readonly V pad = new V(0,17,0);
    int rate,frame;
    public Pose p;
    double now { get {return frame/(double)rate;} }
    float minGap=float.PositiveInfinity,maxGap, maxStep,maxKeyError,maxGripError,maxSeatError,maxSigned;
    double maxStamp;
    int maxKey,locked, seats, impacts;
    void Reset(){p=new Pose();frame=0;p.Tick(0);}
    void Set(int hz){rate=hz;Reset();}
    void Tick(){
        V l=p.HandL,r=p.HandR;
        frame++;p.Tick(now);
        V delta=p.HandR-p.HandL;
        float dz=delta.Z*Scene.DeskDepth/Scene.DeskScale;
        float gap=(float)Math.Sqrt(delta.X*delta.X+dz*dz);
        if(delta.X<23.999f)throw new InvalidOperationException("Crossed wrists");
        float step=Math.Max(V.Distance(l,p.HandL),V.Distance(r,p.HandR));
        if(step>maxStep){maxStep=step;maxStamp=now;}
        minGap=Math.Min(minGap,gap);
        maxGap=Math.Max(maxGap,gap);
        if(p.Grip==1f && p.ContactR==1f){
            maxGripError=Math.Max(maxGripError,V.Distance(p.HandR+pad,Desk.MouseContact(p)));
            locked++;
        }
    }
    void Emit(string test){
        Console.WriteLine("{0,-14} hz={1} maxStep={2:F2} t={3:F3} minGap={4:F3} maxGripErr={5:F6} locked={6}",test,rate,maxStep,maxStamp,minGap,maxGripError,locked);
        if(minGap<44.999f||maxGripError>.001f||float.IsNaN(maxStep))
            throw new InvalidOperationException("Invalid spacing or mouse contact: "+test);
        minGap=float.PositiveInfinity;maxStep=maxGripError=0;maxStamp=0;locked=0;
    }
    void Keys() {
        var seen=new HashSet<int>();
        double maxTime=0; int failures=0; int contacts=0;
        for(int vk=1;vk<=255;vk++){
            int key=Desk.KeyIndex(vk);if(!seen.Add(key))continue;
            Reset(); p.Key(vk,true);p.Key(vk,false);
            bool down=false;
            for(int j=0;j<rate*.33;j++){
                Tick();
                if(p.Keys[key]>.002){
                    int side=p.HandFor(key);
                    V expected=Desk.Landing(key,side)+V.UnitY*(p.Keys[key]*Desk.Travel);
                    float dist=V.Distance((side==0?p.HandL:p.HandR)+pad,expected);
                    if(dist>maxKeyError){maxKeyError=dist;maxKey=vk;maxSigned=(float)now;}
                    contacts++;
                    if(!down&&p.Keys[key]>.9f){down=true;maxTime=Math.Max(maxTime,now);impacts++;}
                }
            }
            if(!down || p.Keys[key]>.001)failures++;
        }
        Emit("singles");
        Console.WriteLine("keys={0}, strikes={1}, sampleCount={2}, maxErr={3:F5}, vk={4}, at={5:F4}, maxTimeTo90%={6:F1}ms, failed={7}",
                          seen.Count,impacts,contacts,maxKeyError,maxKey,maxSigned,maxTime*1000,failures);
        if(failures!=0||seen.Count!=Desk.Count||maxKeyError>.001f)
            throw new InvalidOperationException("Single-key contact failed at "+rate+" Hz");
        impacts=0;maxKeyError=0;
    }
    void Repeated() {
        Reset();int[] vk={'G','H','G','Y','B','N','6','T','H','A',13,'G','H','Y','B','C',32,'H',161,160,13,38,9,'P','1',32,13};
        var vkBySide=new int[]{-1,-1};
        int cursor=0;
        for(int j=0;j<rate*5;j++){
            if(cursor<vk.Length && now>=cursor*.129){
                int code=vk[cursor++];int k=Desk.KeyIndex(code);
                p.Key(code,true);p.Key(code,false);
                vkBySide[p.HandFor(k)]=k;
            }
            Tick();
            for(int side=0;side<2;side++) {
                int k=vkBySide[side];if(k<0 || p.Keys[k]<.98)continue;
                V h=side==0?p.HandL:p.HandR;
                if((side==0?p.ContactL:p.ContactR)<.99)continue;
                V expected=Desk.Landing(k,side)+V.UnitY*(p.Keys[k]*Desk.Travel);
                float err=V.Distance(h+pad,expected);
                if(err>maxSeatError){maxSeatError=err;}
                seats++;
            }
        }
        Emit("repeated");
        if(seats==0 || maxSeatError>.001f)throw new InvalidOperationException("Repeated key contact failed at "+rate+" Hz");
        Console.WriteLine("samples={0}, max seated error={1:F5}",seats,maxSeatError);seats=0;maxSeatError=0;
    }
    void Mouse() {
        Reset();p.Aim(0,0);
        for(int j=0;j<rate*5;j++){
            p.Aim((float)Math.Sin(7*now),(float)Math.Cos(3*now));
            if(j==rate/2 || j==rate*2){p.Mouse(1,0);p.Mouse(0,0);}
            if(j==rate){p.Mouse(2,0);p.Mouse(0,0);}
            if(j==rate*3/2){p.Mouse(4,0);p.Mouse(0,0);}
            if(j==rate*3)p.Mouse(0,360);
            if(j==rate*4){p.Key('U',true);p.Key('U',false);}
            Tick();
        }
        Emit("mouse");
    }
    void Rapid(){
        Reset();var r=new Random(1);int last=1;
        p.Aim(0,0);
        for(int j=0;j<rate*30;j++){
            if(j%(Math.Max(1,rate/16))==0){
                int vk=r.Next(65,91);
                p.Key(last,false);p.Key(vk,true);last=vk;
                if(j%13==0)p.Mouse(1,0);
                if(j%23==0)p.Mouse(0,0);
                if(j%7==0)p.Aim((float)r.NextDouble(),-(float)r.NextDouble());
                if(j%71==0)p.Surprise();
            }
            Tick();
        }
        Emit("stress");
    }
    void Demo(){
        Reset();p.Demo();
        for(int i=0; i<rate*8;i++)Tick();Emit("demo");
    }
    void Interrupt(){
        Reset();p.Aim(0,0);p.Aim(1,-1);
        for(int i=0;i<2*rate;i++){
            if(i==rate/3)p.Surprise();
            if(i==rate/2){p.Key('W',true);p.Key('W',false);}
            if(i==rate){p.Mouse(1,0);p.Mouse(0,0);}
            if(i==rate+rate/2)p.Surprise();
            Tick();
        }
        Emit("interrupt");
    }
    public static void Main(){
        var t=new Trajectory();
        foreach(int hz in new int[]{120,90,60,30,240}){
            t.Set(hz);t.Keys();t.Repeated();t.Mouse();t.Rapid();t.Demo();t.Interrupt();
        }
    }
}
}
