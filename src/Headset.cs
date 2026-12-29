using System;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;

namespace Bwaa
{
    internal sealed partial class Scene
    {
        // All parts use the same head-space coordinates and a single GPU draw.
        const int Blush=0xffc8c5, Porcelain=0xfff7f0, Custard=0xffe4b8;
        const int Cushion=0xc6b3dc, Mint=0xb3ebd9;
        const float CupY=-7, CupZ=-2;

        // Round the exposed ends of the foam without changing the curvature
        // of the crown. The outer band ends inside the two slider collars.
        static void Arch(Mesh mesh,float rx,float ry,float thick,float depth,float sweep,int rgb){
            mesh.Grid(24,72,(u,v)=>{
                float t=Sin((v-.5f)*Mesh.Pi),b=u*Mesh.Pi*2;
                float a=t*sweep;
                float end=Mesh.Clamp((Math.Abs(t)-.87f)/.13f);
                float r=(float)Math.Sqrt(1-end*end);
                float radius=r*thick*Signed(Cos(b),.53f);
                return new V((rx+radius)*Sin(a),CupY-(ry+radius)*Cos(a),
                             CupZ+r*depth*Signed(Sin(b),.53f));
            },(u,v)=>rgb==Cushion && Cos(u*2*Mesh.Pi)<-.35f?0x8a73a1:rgb,true);
        }

        static void Yoke(Mesh m,int side) {
            var slider=new Mesh();
            slider.Box(new V(0,8,0),new V(6.8f,20,15.8f),1.8f,0x99d2c4);
            slider.Box(new V(0,0,0),new V(10.4f,9.4f,22.2f),1.65f,Mint);
            m.Add(slider,R(-side*.35f)*T(side*64.6f,-47,CupZ));
            // The fork wraps over the upper half of the shell and stops just
            // below the centre of each cup. Its pads overlap the gold bezel.
            var fork=new Mesh();
            fork.Grid(20,48,(u,v)=>{
                float a=Sin((v-.5f)*Mesh.Pi)*1.655f,b=2*Mesh.Pi*u;
                float end=Mesh.Clamp((Math.Abs(a)-1.58f)/.075f);
                float k=(float)Math.Sqrt(1-end*end);
                float r=24.8f+2.5f*k*Signed(Cos(b),.59f);
                return new V(71.55f+3.45f*k*Signed(Sin(b),.56f),
                             CupY-r*Cos(a),CupZ+r*Sin(a));
            },(u,v)=>Mint);
            m.Add(fork,S(side,1,1));
        }

        static void Cup(Mesh m,int side) {
            // Axial section from temple to outer badge. Radius and normal
            // are independent so the seam, welt and lip can have crisp edges.
            float[,] profile={
                {47,0,-1,0},{47,20,-1,0},{48,25,-.89f,.45f},
                {49.3f,27.7f,-.68f,.74f},{51.2f,29,-.33f,.94f},
                {53.5f,29.5f,-.05f,1},{58.4f,29.6f,0,1},
                {61.4f,29.5f,.15f,1},{62,29.15f,.52f,.85f},{62.6f,29.4f,-.27f,.96f},
                {63.4f,29.36f,.28f,.96f},{65.6f,28.6f,.58f,.81f},
                {66.8f,27.3f,.85f,.53f},{67.1f,25.2f,1,0},
                {67.1f,24.6f,0,1},{68.3f,24.9f,-.27f,.96f},
                {70.8f,25.1f,0,1},{73.6f,24.8f,.28f,.96f},{75.2f,24,.69f,.73f},
                {76.4f,22.6f,.92f,.39f},{76.6f,21.5f,1,0},{76.6f,20.1f,1,0},
                {76.3f,19.4f,.43f,-.9f},{76.6f,19.1f,.27f,1},
                {77.8f,18.7f,.64f,.77f},{78.5f,17.3f,.98f,.21f},
                {78.93f,13,1,.09f},{79.2f,8,1,.05f},{79.35f,0,1,0}
            };
            int[] colors={0x817197,0x817197,0x87749a,0x9e8db5,0xb7a3d2,
                Cushion,Cushion,0xbea9d4,0x9883ae,0xcebbe6,Cushion,0xc5b4dc,
                0xb3a1c7,0x887394,0xa18481,0xf0d1a7,Custard,Custard,Custard,
                0xffe9c4,Custard,0xf9d6af,0xb18e7a,0xd99589,0xf4b3ae,Blush,
                Blush,0xf4b4ae,0xe6a198};
            const int count=112;
            for(int j=0;j<colors.Length;j++)for(int i=0;i<=count;i++){
                float a=i*2*Mesh.Pi/count,c=Cos(a),s=Sin(a);
                float r=profile[j,1],fold=0;
                if(j>=4 && j<=7) {
                    // Tiny gathers confined to the lavender fabric only.
                    float phase=25*a+.7f*Sin(7*a)+.14f*j;
                    float strength=j==6?.5f:1;
                    r-=.185f*strength*Pow(.5f+.5f*Cos(phase),2);
                    fold=-.112f*Sin(phase)*strength;
                }
                V p=new V(side*profile[j,0],CupY+r*c,CupZ+r*s);
                V n=V.Normalize(new V(side*profile[j,2],profile[j,3]*c-fold*s,profile[j,3]*s+fold*c));
                int k=m.Vertex(p,n,colors[j]);
                if(i*j!=0)m.Quad(k-count-2,k-count-1,k,k-1);
            }
            // The badge sits proud of the blush enamel, with the ears
            // tucked into the face so that its outline reads as one piece.
            m.Ball(new V(side*79.4f,CupY+4.2f,CupZ),new V(1.65f,6.52f,8.13f),Porcelain);
            for(int i=-1;i<=1;i+=2){
                var badge=new Mesh();
                badge.Ball(V.Zero,new V(1.31f,6.54f,2.48f),Porcelain,16,12);
                m.Add(badge,M.CreateRotationX(i*.28f)*T(side*79.3f,CupY-5.8f,CupZ-4.31f*i));
            }
            Yoke(m,side);
        }

        internal static readonly V MicCenter=new V(56,22,37);
        static void Boom(Mesh mesh) {
            var points=new V[29];var radii=new float[points.Length];
            for(int i=0;i<points.Length;i++) {
                float t=i/(float)(points.Length-1),s=1-t;
                points[i]=s*s*s*new V(70.3f,12,12)+3*s*s*t*new V(69.8f,21,21)
                         +3*s*t*t*new V(64,21,29.8f)+t*t*t*MicCenter;
                radii[i]=1.78f+.54f*s*s;
            }
            mesh.Tube(points,radii,0xffc6c8,16);
            mesh.Ball(points[0],new V(3.62f,3.9f,3.9f),0xe8a9a8);
            // Rounded foam windscreen oriented along the last tangent.
            var mic=new Mesh();
            const int around=24;
            for(int j=0;j<=18;j++)for(int i=0;i<=around;i++){
                float a=2*Mesh.Pi*i/around,b=Mesh.Pi*(j/18f-.5f);
                float r=5.36f*Pow(Math.Max(0,Cos(b)),.76f);
                V pos=new V(r*Sin(a),r*Cos(a),9.42f*Signed(Sin(b),.76f));
                // Analytic normals keep the highlights smooth at both poles.
                float slope=Pow(Cos(b),1.24f)/5.36f;
                V n=V.Normalize(new V(slope*Sin(a),slope*Cos(a),Signed(Sin(b),1.24f)/9.42f));
                int k=mic.Vertex(pos,n,j<4?0xb19ac7:Cushion);
                if(i*j!=0)mic.Quad(k-around-2,k-around-1,k,k-1);
            }
            mesh.Add(mic,M.CreateRotationX(-.17f)*M.CreateRotationY(-.822f)*
                         M.CreateTranslation(points[points.Length-1]));
        }
        int Headset() {
            var m=new Mesh();
            Arch(m,66.6f,73f,6.55f,8.8f,.932f,Cushion);
            Arch(m,72.4f,80.6f,2.75f,10.1f,1.18f,Blush);
            // The headband is continuous. The only upright ears belong
            // to the animated character and sit behind this strip.
            Cup(m,-1); Cup(m,1);
            Boom(m);
            return m.Upload(gpu);
        }
    }
}
