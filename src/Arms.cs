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
            internal float handle,grip,thumb,touch,hit;
            // XYZ holds the four control points. W carries the hand shape.
            internal M Controls { get {
                V end=EndGuide;
                return new M(root.X,root.Y,root.Z,grip,guide.X,guide.Y,guide.Z,thumb,
                             end.X,end.Y,end.Z,touch,wrist.X,wrist.Y,wrist.Z,hit);
            } }
            internal M hand;
            internal V EndGuide { get { return wrist-front*handle; } }
        }
        internal static ArmPath TraceArm(Pose p,M torso,int side){
            // side selects the rabbit's own arm. Shoulder and palm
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
            float crowded=Mesh.Clamp((68-(p.HandR.X-p.HandL.X))/23);
            return new ArmPath {root=root,guide=root+chord*.34f+bow,wrist=wrist,
                                handle=length*.32f,palm=palm,hand=hand,front=front,
                                grip=grip,thumb=1-.82f*crowded,touch=touch,hit=hit};
        }
    }
}
