using System;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;

namespace Bwaa
{
    internal sealed partial class Scene
    {
        void Arm(Pose p,M torso,int side){
            // Keep the hand transform and the visible cap on the same plane.
            // The two wrists turn at different speeds when leaving a wave.
            float wave=p.Wave(side), lift=p.Lift(side);
            float grip=side>0?p.Grip:0;
            float hit=side<0?p.HitL:p.HitR, touch=side<0?p.ContactL:p.ContactR;
            V palm=side<0?p.HandL:p.HandR;
            // Transform the loaded contact, not just the wrist. A lifted
            // paw gradually returns to character space for the two-arm pose.
            V pad=V.UnitY*17;
            V raised=new V(palm.X*DeskScale,palm.Y,palm.Z);
            palm=V.Lerp(OnDesk(palm+pad)-pad,raised,wave);
            V shoulder=V.Transform(new V(side*25,77-6*wave,-6),torso);
            float crowded=Mesh.Clamp((68-(p.HandR.X-p.HandL.X))/23);
            float yaw=Math.Max(-.69f,Math.Min(.69f,(palm.X-shoulder.X)*.0063f-side*.19f));
            yaw*= (1-wave)*(1-.83f*grip)*(1-.82f*crowded);
            float pitch=-.144f+.46f*lift-.06f*hit+.035f*p.Breath+
                        grip*(.294f-.19f*hit-.22f*p.Rolling);
            float roll=side*(.068f+.13f*lift-.049f*hit+.024f*p.Breath)+grip*(p.Right-p.Left)*.21f;
            float spread=side*(float)Math.Atan2(Math.Max(70,Math.Abs(palm.X-shoulder.X)),
                                           shoulder.Y-palm.Y+122*(1-wave));
            M hm=M.CreateRotationX(pitch+(1.57f-pitch)*wave)*M.CreateRotationY(yaw)*
                 R(roll+(spread-roll)*wave);
            // Rotate around the loaded pad so banking toward a button
            // doesn't slide the contact away from the moving shell.
            palm+=(pad-V.TransformNormal(pad,hm))*touch;
            hm*=M.CreateTranslation(palm);

            V wrist=V.Transform(new V(0,0,-20),hm);
            float folded=Mesh.Clamp(1-(wrist-shoulder).Length()/198);
            V elbow=V.Lerp(shoulder,wrist,.49f)+.25f*p.FollowThrough(side);
            elbow.X+=side*(8+12*folded+7*lift)*(1-.87f*wave);
            elbow.Y+=5+2*folded+3*hit-6*wave;
            elbow.Z-=(5+7*folded)*(1-wave);

            // When reaching across the body, first come around the flank
            // and then cross in front. This also frees the feet at rest.
            V center=V.Transform(new V(0,111,0),torso);
            float inward=Mesh.Clamp((60-(wrist.X-center.X)*side)/57)*(1-wave);
            float outside=side*(elbow.X-center.X);
            elbow.X+=side*Math.Max(0,75-outside)*inward;
            float advance=Math.Max(0,52-elbow.Z)*inward;
            elbow.Z+=advance;
            elbow.Y-=advance*.37f;
            gpu.Limb(new M(shoulder.X,shoulder.Y,shoulder.Z,grip,elbow.X,elbow.Y,elbow.Z,wave,
                           wrist.X,wrist.Y,wrist.Z,touch,palm.X,palm.Y,palm.Z,hit));
            gpu.Draw(arm,hm,14,side);

            // The thumb opens away from the pad on the wave, wraps around
            // the mouse and folds back when the other paw comes close.
            float cant=.79f+.62f*wave+.23f*grip-.29f*crowded;
            M joint=S(.94f,.72f,.87f)*M.CreateRotationY(-side*cant)*R(-side*.18f)*
                    T(-side*(16.5f+wave*2-crowded*6),8+grip+lift*3,5+grip*3-wave*7);
            gpu.Draw(thumb,joint*hm,15,side);
        }
    }
}
