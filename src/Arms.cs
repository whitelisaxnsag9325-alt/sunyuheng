using System;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;

namespace Bwaa
{
    internal sealed partial class Scene
    {
        // The CPU probe and shader share this cubic, including the wrist tangent.
        internal struct ArmPath {
            internal V root, guide, wrist, palm, front;
            internal float handle;
            internal M hand;
            internal V EndGuide { get { return wrist-front*handle; } }
        }
        internal static ArmPath TraceArm(Pose p,M torso,int side){
            // side selects the rabbit's own arm. Shoulder, palm and thumb
            // transforms use world coordinates, where the X axis is reversed.
            int worldSide=-side;
            float lift=p.Lift(side), grip=side>0?p.Grip:0;
            float hit=side<0?p.HitL:p.HitR, touch=side<0?p.ContactL:p.ContactR;
            V pad=V.UnitY*17;
            V palm=OnDesk((side<0?p.HandL:p.HandR)+pad)-pad;
            // Keep the shoulder embedded in the chest. The paw turns towards
            // its target instead of making the wrist reverse at the last ring.
            V root=V.Transform(new V(worldSide*23,75,5),torso);
            V reach=palm-root;
            float yaw=.76f*(float)Math.Atan2(reach.X,Math.Max(36,reach.Z))-.07f*worldSide;
            yaw*=1-.48f*grip;
            float pitch=-.105f+.32f*lift-.055f*hit+.025f*p.Breath+
                        grip*(.23f-.15f*hit-.15f*p.Rolling);
            float roll=worldSide*(.05f+.08f*lift-.03f*hit+.02f*p.Breath)+grip*(p.Left-p.Right)*.18f;
            M hand=M.CreateRotationX(pitch)*M.CreateRotationY(yaw)*R(roll);
            // Banking around the loaded pad preserves the point of contact.
            palm+=(pad-V.TransformNormal(pad,hand))*touch;
            hand*=M.CreateTranslation(palm);
            V front=V.TransformNormal(V.UnitZ,hand);
            V wrist=palm-front*16;
            V chord=wrist-root;
            float length=chord.Length();
            V axis=chord/length;
            // The elbow bows in the plane perpendicular to the reach. Limit
            // both lag and bow relative to the current length so the arm can
            // neither kink on near keys nor turn backwards during a reversal.
            V lag=p.FollowThrough(side);
            lag.X=-lag.X;
            V bow=new V(worldSide*14,4+2*hit,-3)+lag*.065f;
            bow-=axis*V.Dot(axis,bow);
            float limit=Math.Min(19,length*.36f);
            bow*=limit/(float)Math.Sqrt(limit*limit+bow.LengthSquared());
            return new ArmPath {root=root,guide=root+chord*.34f+bow,wrist=wrist,
                                handle=length*.32f,palm=palm,hand=hand,front=front};
        }
        void Arm(Pose p,M torso,int side){
            int worldSide=-side;
            ArmPath a=TraceArm(p,torso,side);
            float grip=side>0?p.Grip:0;
            float hit=side<0?p.HitL:p.HitR, touch=side<0?p.ContactL:p.ContactR;
            gpu.Limb(new M(a.root.X,a.root.Y,a.root.Z,grip,a.guide.X,a.guide.Y,a.guide.Z,a.handle,
                           a.wrist.X,a.wrist.Y,a.wrist.Z,touch,a.palm.X,a.palm.Y,a.palm.Z,hit));
            gpu.Draw(arm,a.hand,14,worldSide);
            float crowded=Mesh.Clamp((68-(p.HandR.X-p.HandL.X))/23);
            float cant=.79f+.23f*grip-.29f*crowded;
            M joint=S(.91f,.70f,.78f)*M.CreateRotationY(-worldSide*cant)*R(-worldSide*.18f)*
                    T(-worldSide*(16.5f-crowded*6),7+grip+p.Lift(side)*2,4+grip*3);
            gpu.Draw(thumb,joint*a.hand,15,worldSide);
        }
    }
}
