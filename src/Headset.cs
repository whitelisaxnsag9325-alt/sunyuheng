using System;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;

namespace Bwaa
{
    internal sealed partial class Scene
    {
        // All components share the skull's bind space and one GPU draw.
        // Both ear roots sit behind the padded arch.
        const int Blush=0xf5bfb3, Porcelain=0xfff5e9, Trim=0xd59788;
        const int Cushion=0xb3acaa, Welt=0xe0d5cc, Mint=0xb9dfd6;
        const float CupY=-7, CupZ=-2;

        static void Arch(Mesh mesh,float rx,float ry,float thick,float depth,int rgb){
            // A rounded rectangular strip, with the broad face following
            // the tangent to the arch rather than a chain of cylinders.
            mesh.Grid(28,72,(u,v)=>{
                float a=(v-.5f)*2.87f,b=u*Mesh.Pi*2;
                float r=thick*Signed(Cos(b),.56f);
                return new V((rx+r)*Sin(a),CupY-(ry+r)*Cos(a),
                             CupZ+4+depth*Signed(Sin(b),.56f));
            },(u,v)=>rgb,true);
        }

        static void Cup(Mesh m,int side) {
            // Cross-section of the foam, seam, shell, chamfer and badge.
            // Keep the normals explicit for the flat rings and the two lips.
            float[,] profile={
                {47,0,-1,0},{47,17,-1,0},{48,22,-.86f,.5f},
                {51,25,-.57f,.82f},{55,26.8f,0,1},{59,26.6f,.3f,.95f},
                {62,24.9f,.82f,.58f},{62.5f,24,0,1},{63,26.2f,-.6f,.8f},
                {65,26.6f,.26f,.97f},{66,25.9f,.89f,.46f},{66.4f,25,0,1},
                {67.4f,26,-.5f,.87f},{70,26.2f,.11f,1},{73,25.6f,.36f,.93f},
                {75.4f,24.1f,.79f,.61f},{76,22.8f,1,0},{76,20.8f,1,0},
                {75.5f,20,.43f,-.9f},{76.3f,19.7f,.27f,1},{77.6f,19,.82f,.57f},
                {78.2f,17.6f,1,0},{78.1f,16.5f,1,0},{77.6f,16,1,0},
                {78.3f,11,.99f,.09f},{78.8f,0,1,0}
            };
            int[] colors={Cushion,Cushion,Welt,Welt,Cushion,0xaaa5a5,0x91898b,
                0x988688,Porcelain,Welt,Cushion,Trim,Blush,Blush,Blush,Blush,
                Blush,Trim,0xac8680,Mint,Porcelain,Porcelain,Porcelain,Trim,Blush,Blush};
            const int count=64;
            for(int j=0;j<colors.Length;j++)for(int i=0;i<=count;i++){
                float a=i*2*Mesh.Pi/count,c=Cos(a),s=Sin(a);
                V p=new V(side*profile[j,0],CupY+profile[j,1]*c*1.055f,CupZ+profile[j,1]*s);
                V n=V.Normalize(new V(side*profile[j,2],profile[j,3]*c,profile[j,3]*s));
                int k=m.Vertex(p,n,colors[j]);
                if(i*j!=0)m.Quad(k-count-2,k-count-1,k,k-1);
            }
            // Ivory bunny in relief, visible from either side.
            m.Ball(new V(side*78.65f,CupY+3.6f,CupZ),new V(1.65f,6.5f,7.15f),Porcelain);
            for(int i=-1;i<=1;i+=2){
                var badge=new Mesh();
                badge.Ball(V.Zero,new V(1.42f,6.1f,2.6f),Porcelain,16,10);
                m.Add(badge,M.CreateRotationX(i*.27f)*T(side*78.55f,CupY-5.1f,CupZ-4*i));
            }
            var slider=new Mesh();
            slider.Box(V.Zero,new V(8.9f,20,19.7f),3.2f,Blush);
            slider.Box(new V(0,-7.6f,0),new V(9.1f,1.6f,19.8f),.75f,Trim);
            slider.Box(new V(0,7.6f,0),new V(9.5f,2,20),.95f,Porcelain);
            m.Add(slider,R(-side*.39f)*T(side*59,-34,CupZ+3));
        }

        static void Boom(Mesh mesh) {
            // Run outside the turning cheek, ending just clear of the lip.
            var points=new V[25];var radii=new float[points.Length];
            for(int i=0;i<points.Length;i++) {
                float t=i/(float)(points.Length-1),s=1-t;
                points[i]=s*s*s*new V(68,6,15)+3*s*s*t*new V(70,27,27)
                         +3*s*t*t*new V(57,32,51)+t*t*t*new V(48,31,64);
                radii[i]=1.68f+.86f*s*s;
            }
            mesh.Tube(points,radii,0xe5a897,14);
            mesh.Ball(points[0],new V(4.7f,5.6f,5.6f),Trim);
            var mic=new Mesh();
            mic.Ball(V.Zero,new V(5.2f,5.35f,8.2f),Blush,28,18);
            mic.Ball(new V(0,0,-3.8f),new V(5.02f,5.12f,1.35f),Porcelain);
            mic.Ball(new V(0,0,7.65f),new V(2.18f,2.18f,.76f),0xb17e78,16,10);
            mesh.Add(mic,M.CreateRotationY(-.57f)*M.CreateTranslation(points[points.Length-1]));
        }
        int Headset() {
            var m=new Mesh();
            Arch(m,60,64,3.7f,8.8f,Cushion);
            Arch(m,63.8f,68.4f,3.1f,9.6f,Blush);
            Cup(m,-1); Cup(m,1); Boom(m);
            return m.Upload(gpu);
        }
    }
}
