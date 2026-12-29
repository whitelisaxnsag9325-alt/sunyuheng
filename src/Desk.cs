using System;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;

namespace Bwaa
{
    // Compact 65-key layout. Both the hands and the moving caps use the
    // same switch centres. A positive Y displacement pushes into the desk.
    internal sealed class Desk
    {
        internal const int Count = 65;
        internal const float Travel = 4.2f;
        const float Pitch = 260f / 15, Step = 21.6f, Cx = -31.5f, Cz = 119;
        const int Ivory = 0xFFF6E6, Butter = 0xFFE7AF, Rose = 0xFFC2BC, Mint = 0xBAEFDB, Lilac = 0xDCCAE9;
        const float MatTop = 380.35f, SeatTop = 405.35f;
        static readonly V[] pos = new V[Count];
        static readonly float[] width = new float[Count];
        static readonly int[] hand = new int[Count];
        static readonly int[] codes = {
            27,'1','2','3','4','5','6','7','8','9','0',189,187,8,
            9,'Q','W','E','R','T','Y','U','I','O','P',219,221,220,
            20,'A','S','D','F','G','H','J','K','L',186,222,13,
            160,'Z','X','C','V','B','N','M',188,190,191,161,38,46,
            162,91,164,32,165,93,163,37,40,39
        };

        static Desk()
        {
            int at = 0, row = 0;
            foreach (int count in new int[] {14,14,13,14,10})
            {
                float edge = Cx - 130;
                for (int i = 0; i < count; i++, at++)
                {
                    float units = 1;
                    switch (codes[at])
                    {
                        case 8: case 160: units = 2; break;
                        case 9: case 220: units = 1.5f; break;
                        case 20: units = 1.75f; break;
                        case 13: units = 2.25f; break;
                        case 162: case 164: units = 1.25f; break;
                        case 32: units = 5.5f; break;
                    }
                    width[at] = Pitch * units;
                    // The staggered rows split after 5, T, G and B. The board
                    // is off-centre to leave room for the mouse.
                    hand[at] = i < (row == 4 ? 3 : 6) ? 0 : 1;
                    // In the rabbit's frame +X is its right, +Z is forward.
                    // Number keys are furthest away, space is closest.
                    pos[at] = new V(edge + width[at] * .5f, 350, Cz + Step * (2 - row));
                    edge += width[at];
                }
                row++;
            }
        }

        internal static int KeyIndex(int vk)
        {
            if (vk >= 112 && vk <= 123) return vk - 111;
            if (vk >= 96 && vk <= 105) vk -= 48;
            switch (vk)
            {
                case 16: vk = 160; break;
                case 17: vk = 162; break;
                case 18: vk = 164; break;
                case 92: vk = 93; break; // Right Win shares the right menu position.
                case 33: vk = 38; break;
                case 34: vk = 40; break;
                case 35: vk = 39; break;
                case 36: vk = 37; break;
                case 45: vk = 46; break;
                case 106: vk = '8'; break;
                case 107: vk = 187; break;
                case 109: vk = 189; break;
                case 110: vk = 190; break;
                case 111: vk = 191; break;
                case 192: vk = 27; break;
            }
            int k = Array.IndexOf(codes, vk);
            return k < 0 ? 60 : k;
        }
        internal static V KeyPos(int index) { return pos[index]; }
        internal static int KeyHand(int index) { return hand[index]; }
        internal static V Landing(int index, int side)
        {
            V at = pos[index];
            // Press the long space bar with the near thumb, inside its rim.
            if (codes[index] == 32) at.X += (side == 0 ? -.32f : .32f) * width[index];
            return at;
        }

        readonly Gpu gpu;
        readonly int board, shadow, spill, mouse, left, right, roller, indicator, rimLight;
        readonly int caps, mat, seat, ribbon, mouseEar;

        // Loft a rounded rectangle through several profiles. Rounded edges
        // and the change from a bevel to a recessed well are real geometry.
        static int Rim(Mesh m, int prev, float y, float w, float d, float radius,
                       float up, int color, int steps = 4)
        {
            int start = m.verts.Count, n = 4 * (steps + 1);
            float side = (float)Math.Sqrt(1 - up * up);
            for (int i = 0; i < n; i++)
            {
                int k = i / (steps + 1);
                float a = (k + (i % (steps + 1)) / (float)steps) * Mesh.Pi * .5f;
                float x = Mesh.Cos(a), z = Mesh.Sin(a);
                float cx = (k == 0 || k == 3 ? 1 : -1) * (.5f * w - radius);
                float cz = (k < 2 ? 1 : -1) * (.5f * d - radius);
                m.Vertex(new V(cx + radius*x, y, cz + radius*z), new V(side*x,-up,side*z), color);
            }
            if (prev >= 0) for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                m.Quad(prev+i,prev+next,start+next,start+i);
            }
            return start;
        }

        static void Close(Mesh m, int start, float y, int rgb, bool bottom = false)
        {
            int c = m.Vertex(new V(0,y,0), bottom ? V.UnitY : -V.UnitY, rgb);
            for (int i = start; i < c; i++) m.Tri(c, i, i + 1 == c ? start : i + 1);
        }

        static Mesh Mat()
        {
            var m = new Mesh();
            // A thin floating lilac slab, with a rolled highlight on the edge.
            int a = Rim(m,-1,391.85f,394,159,12,-1,0xBCA7C5,10);
            Close(m,a,391.85f,0xBCA7C5,true);
            a = Rim(m,a,391.15f,398,163,14,-.70f,0xCBB4D8,10);
            a = Rim(m,a,388.85f,400,165,15,0,0xD4BFDF,10);
            a = Rim(m,a,383.35f,400,165,15,0,0xD4BFDF,10);
            a = Rim(m,a,381.15f,398,163,14,.69f,0xEDDEF6,10);
            a = Rim(m,a,MatTop,394,159,12,1,0xE9DDF5,10);
            Close(m,a,MatTop,0xDCCEEA);
            return m;
        }

        // Radial sections for the seat, in world units. Scallops and the cream
        // border share the same vertices so the print stays flush at grazing angles.
        static int Ring(Mesh m,int prev,float radius,float y,float up,int rgb,float petals=0)
        {
            const int slices = 192;
            int start = m.verts.Count;
            float side = (float)Math.Sqrt(1-up*up);
            for (int i=0; i<slices; i++)
            {
                float a = i*2*Mesh.Pi/slices;
                V d = new V(Mesh.Cos(a),0,Mesh.Sin(a));
                float r = radius + petals*(float)Math.Sqrt(.5f+.5f*Mesh.Cos(16*a));
                m.Vertex(r*d+V.UnitY*(SeatTop+y),side*d-up*V.UnitY,rgb);
                if (prev>=0){
                    int j = (i+1)%slices;
                    m.Quad(prev+i,prev+j,start+j,start+i);
                }
            }
            return start;
        }

        static Mesh Seat()
        {
            var m = new Mesh();
            int a = Ring(m,-1,126,5,-1,0x98829E);
            Close(m,a,SeatTop+5,0x98829E,true);
            a = Ring(m,a,129,4.45f,-.65f,0xAA94B7);
            a = Ring(m,a,130,2.7f,0,0xC7B1D8);
            a = Ring(m,a,129.3f,1.1f,.68f,0xCCB5DD);
            a = Ring(m,a,126.6f,0,1,0xDCC9E8);
            a = Ring(m,a,121.5f,0,1,0xC9B0D4);
            a = Ring(m,a,120.6f,.25f,1,0xAB91B8);
            a = Ring(m,a,119.6f,0,1,0xCCECE6);
            a = Ring(m,a,97.4f,0,1,0xC0E7DF,8);
            a = Ring(m,a,96,0,1,0xFFF1CE,8);
            a = Ring(m,a,93,0,1,0xFFF1CE,8);
            a = Ring(m,a,92,0,1,0xF8C6C5,8);
            a = Ring(m,a,68,0,1,0xF6BDC5,12);
            a = Ring(m,a,66,0,1,0xFDDED9,12);
            Close(m,a,SeatTop,0xF9D4D3);
            // Daisy centres alternate with ivory inlays in the pink petals.
            var flower = new Mesh();
            for (int i=0;i<6;i++){
                var petal = new Mesh();
                petal.Ball(new V(0,0,5),new V(2.45f,.1f,4.1f),Ivory,10,4);
                flower.Add(petal,M.CreateRotationY(i*Mesh.Pi/3));
            }
            flower.Ball(V.Zero,new V(3,.17f,3),0xFFDB84,12,5);
            for (int i=0;i<16;i++){
                M rot = M.CreateRotationY(i*Mesh.Pi/8);
                if (i%2==0) m.Add(flower,M.CreateTranslation(0,SeatTop-.02f,88)*rot);
                else m.Ball(V.Transform(new V(0,SeatTop-.02f,88),rot),new V(4,.12f,4),Ivory,14,4);
            }
            return m;
        }

        internal void DrawMat()
        {
            gpu.Draw(seat,M.CreateScale(131f/130f,1,131f/130f),21,0);
            gpu.Draw(mat,M.CreateTranslation(0,0,Cz),0,0);
        }

        static Mesh Case()
        {
            var m = new Mesh();
            int a = Rim(m,-1,MatTop,261,106,8,-1,0x705972,9);
            Close(m,a,MatTop,0x705972,true);
            a = Rim(m,a,379.6f,265,110,9,-.45f,0x997D9E,9);
            a = Rim(m,a,378.4f,266,111,9.5f,0,0x725879,9);
            a = Rim(m,a,373.1f,266,111,9.5f,0,0x8E7299,9);
            a = Rim(m,a,372.7f,270,115,11,-.86f,0x6D9D9A,9);
            a = Rim(m,a,371.5f,273,118,12,-.29f,0x9BDBD0,9);
            a = Rim(m,a,363,273,118,12,.05f,0xBDEBDE,9);
            a = Rim(m,a,360.5f,271.5f,116.5f,11,.73f,0xD0F6E7,9);
            a = Rim(m,a,359.6f,267,112,9,1,0xD9FFF1,9);
            a = Rim(m,a,359.6f,261.5f,109.4f,5.4f,1,0xB4E0D6,9);
            a = Rim(m,a,360.9f,260,108,5,0,0x7AA6A1,9);
            a = Rim(m,a,363,260,108,5,1,0x766D7E,9);
            Close(m,a,363,0x635569);
            // Three little indicator windows recessed into the front rail.
            for (int i = 0; i < 3; i++)
                m.Ball(new V(97+10*i,365.6f,59),new V(3.35f,1.5f,.55f),0x9CCEBF,16,8);
            return m;
        }

        // Recessed diffuser with its own emission. Continue both ends around
        // the rounded corners instead of cutting off at the side walls.
        static Mesh Ribbon()
        {
            var m = new Mesh();
            int[] tints = {0xF9B1CC,0xC2A4FF,0x91B7F8,0x89E9DE,0xFFF6BF,0xFFAFB7,0xF4A6CE};
            for (int s=-1; s<=1; s+=2) {
                m.Grid(tints.Length-1,1,(u,v)=>new V((u-.5f)*247,373.45f+4.5f*v,s*55.8f),
                    (u,v)=>tints[(int)Math.Round(u*(tints.Length-1))],s<0);
                m.Grid(tints.Length-1,1,(u,v)=>new V(s*133.3f,373.45f+4.5f*v,(u-.5f)*92),
                    (u,v)=>tints[(int)Math.Round((s>0?1-u:u)*(tints.Length-1))],s>0);
                for (int z=-1; z<=1; z+=2)
                    m.Grid(10,1,(u,v)=>new V(s*(123.5f+9.8f*Mesh.Sin(u*Mesh.Pi/2)),
                        373.45f+4.5f*v,z*(46+9.8f*Mesh.Cos(u*Mesh.Pi/2))),
                        (u,v)=>s<0?tints[0]:tints[tints.Length-1],s*z<0);
            }
            for (int i=0;i<m.verts.Count;i++) {
                var p = m.verts[i];
                p.c = p.uv.Y<.5f ? p.c*.94f : V.Lerp(p.c,V.One,.22f);
                m.verts[i] = p;
            }
            return m;
        }

        static readonly string[] letters = {
            "062046 1434", "06003041423303 033344453606", "411001051645", "06002041452606",
            "40000646 0333","400006 0333","411001051636454323","0006 4046 0343","0040 2026 0646",
            "1040451605","0006 400346","000646","0600234046","06004640","103041453616050110",
            "06003041423303","103041453616050110 2446","06003041423303 2346","40100102133344453606",
            "0040 2026","000516364540","002640","0006234640","0046 4006","002340 2326","00400646"
        };
        static readonly string[] numbers = {
            "103041453616050110","022026 0646","0110304142050646","003041422344453606",
            "3036 300444","4000033344453606","300205163645443303","004016","103041423313020110 1304051636454433",
            "43331302011030414416"
        };
        static string Mark(int code)
        {
            if (code >= 'A' && code <= 'Z') return letters[code-'A'];
            if (code >= '0' && code <= '9') return numbers[code-'0'];
            switch (code)
            {
                case 13: return "404303 110315";
                case 8: case 37: return "4303 210325";
                case 39: return "0343 214325";
                case 160: case 161: case 38: return "2026 022042";
                case 40: return "2026 042644";
                case 9: return "0343 214325 0006";
                case 20: return "032043 0545";
                case 27: case 46: return "0046 0640";
                case 186: return "2122 2416";
                case 188: return "2416";
                case 190: return "2526";
                case 219: return "30101636";
                case 221: return "10303616";
                case 220: return "0046";
                case 222: return "2022";
                case 191: return "4006";
                case 187: return "0242 0444";
                case 189: return "0343";
                case 91: return "0040460600 2026 0343";
                case 93: return "0141 0343 0545";
                case 162: case 163: return "042144";
                default: return "06103646";
            }
        }

        static void Stamp(Mesh m, int code, int ink)
        {
            foreach (string part in Mark(code).Split(' '))
            {
                V last = V.Zero;
                for (int i = 0; i < part.Length; i += 2)
                {
                    V b = new V((part[i]-'2') * 1.1f,-.45f,(part[i+1]-'3') * 1.29f);
                    if (i > 0 && b != last)
                    {
                        V v = .57f * V.Normalize(b - last), w = new V(-v.Z,0,v.X);
                        int first = m.Vertex(last-v*.65f-w,-V.UnitY,ink);
                        m.Vertex(last-v*.65f+w,-V.UnitY,ink);
                        m.Vertex(b+v*.65f+w,-V.UnitY,ink);
                        m.Vertex(b+v*.65f-w,-V.UnitY,ink);
                        m.Quad(first,first+1,first+2,first+3);
                    }
                    last = b;
                }
            }
        }

        static Mesh Keycap(int index)
        {
            int code = codes[index];
            int top = code==32 ? Mint :
                      code==162 || code==91 || code==39 || code==13 || code==8 || code==46 ? Rose :
                      code==164 || code==9 || code==20 || code==161 ? Butter :
                      code==27 || code==160 || code==165 || code==163 || code==93 ||
                      code==37 || code==38 || code==40 || code=='1' ? Lilac : Ivory;
            int side = top == Ivory ? 0xEEDCC2 : top == Mint ? 0xACDFCC :
                       top == Lilac ? 0xC6B1D6 : top == Butter ? 0xFFDB98 : 0xF6B2B4;
            var m = new Mesh();
            float w = width[index]-1.6f;
            int a = Rim(m,-1,13.2f,w,20.6f,3.2f,0,0x988596);
            a = Rim(m,a,8.7f,w-.45f,20.1f,3.3f,.09f,side);
            a = Rim(m,a,2.4f,w-1.6f,18.2f,3.5f,.18f,side);
            a = Rim(m,a,.5f,w-2.4f,16.5f,3.5f,.74f,top);
            a = Rim(m,a,-.28f,w-4.5f,14.2f,3,1,top);
            Close(m,a,0,top);
            if (code == 32)
            {
                // An ivory rabbit on the space bar, with a white tuft and ears.
                m.Ball(new V(0,-.1f,2.2f),new V(5.4f,.58f,4.1f),Ivory,20,8);
                for (int s=-1; s<=1; s+=2)
                {
                    Mesh ear = new Mesh();
                    ear.Ball(V.Zero,new V(1.65f,.5f,3.8f),Ivory,14,8);
                    m.Add(ear,M.CreateRotationY(-s*.32f)*M.CreateTranslation(s*2.5f,-.25f,-3));
                    m.Ball(new V(s*2.1f,-.63f,2.1f),new V(.8f,.35f,1),0x98686B,10,6);
                }
            }
            else Stamp(m,code,top == Lilac ? 0x8F719B : 0xAD8482);
            return m;
        }

        const float Skirt = 23.9f, HalfWidth = 26.4f, HalfLength = 38.5f;
        static V Dome(int side, float a, float b, float inset)
        {
            float t = Mesh.Sin(b), f = Mesh.Cos(b), s = Mesh.Sin(a);
            float x = (HalfWidth-inset)*s*f*(1-.07f*t);
            x += side*.91f*(1-Math.Abs(s))*Math.Min(1,4*f);
            return new V(x,Skirt-(Skirt+.4f-inset)*Mesh.Cos(a)*f*(1-.14f*t),(HalfLength-inset)*t);
        }

        // Wrap both buttons down the nose while keeping the thumb rests high.
        // A narrow curled edge joins the top surface to the recessed chassis.
        static float EdgeAngle(float b)
        {
            float t = Mesh.Sin(b), limit = Mesh.Cos(b)*(1-.14f*t);
            return (float)Math.Acos(Mesh.Clamp((.211f+.235f*(1-t)*(1-t))/limit));
        }

        static void Shell(Mesh m, int side, float from, float to, int rgb)
        {
            m.Grid(side == 0 ? 48 : 24,28,(u,v) =>
            {
                float b = from+(to-from)*v;
                if (side == 0) return Dome(0,(u-.5f)*Mesh.Pi,b,0);
                return Dome(side,(side < 0 ? u-1 : u)*EdgeAngle(b),b,0);
            },(u,v) => rgb);
            if(side!=0) m.Grid(4,28,(u,v)=>{
                float b = from+(to-from)*v, a = EdgeAngle(b);
                float roll = u*Mesh.Pi*.5f;
                return Dome(side,side*(a+.045f*Mesh.Sin(roll)),b,2.1f*(1-Mesh.Cos(roll)));
            },(u,v)=>u<.5f ? rgb : 0xD7B894,side<0);
        }

        static Mesh MouseBase()
        {
            var m = new Mesh();
            // A stationary shell rounds into a broad sole. The front rolls
            // under the moving switches, leaving space for the downward stroke.
            m.Grid(56,14,(u,v)=>{
                float a = u*Mesh.Pi*2, b = v*Mesh.Pi*.5f;
                float r = (float)Math.Pow(Math.Max(0,Mesh.Cos(b)),.39);
                float z = r*Mesh.Cos(a);
                return new V(HalfWidth*r*Mesh.Sin(a)*(1-.07f*z),Skirt+(MatTop-350-Skirt)*Mesh.Sin(b),HalfLength*z);
            },(u,v)=>v<.12f ? 0xD5BFDF : v<.22f ? 0xFFF1CC : v<.52f ? 0xAF8DBB : 0x865D90);
            m.Grid(52,36,(u,v)=>{
                float a = (u-.5f)*Mesh.Pi, b = -.21f+(Mesh.Pi*.5f+.21f)*v;
                V p = Dome(0,a,b,0);
                float cut = Mesh.Clamp((22-p.Y)/9);
                return Dome(0,a,b,5.5f*cut*cut*(3-2*cut));
            },(u,v)=>0xC5A7CE);
            // A recessed bridge closes the hinge seam in profile without
            // connecting the moving buttons to the fixed back shell.
            m.Grid(48,8,(u,v)=>Dome(0,(u-.5f)*Mesh.Pi,-.265f+.24f*v,.9f+5.2f*v*v),
                (u,v)=>0xC5A7CE);
            m.Ball(new V(0,16.9f,12),new V(1.52f,13.2f,25),0xA38096,24,12);
            Shell(m,0,-Mesh.Pi/2,-.21f,0xFFEFD2);
            var socket = new Mesh();
            socket.Ball(V.Zero,new V(5.8f,1.15f,9.6f),0x8B6989,24,12);
            m.Add(socket,M.CreateRotationX(-.3f)*M.CreateTranslation(0,2.8f,17));
            return m;
        }

        static Mesh Wheel()
        {
            var m = new Mesh();
            m.Ball(V.Zero,new V(4.85f,7,7),0x9570A7,22,18);
            for (int i=0; i<18; i++)
            {
                float a = i*Mesh.Pi/9;
                V p = new V(0,Mesh.Cos(a)*6.7f,Mesh.Sin(a)*6.7f);
                m.Ball(p,new V(4.15f,.86f,.86f),i%6 == 0 ? 0xEBD6F0 : 0xC8A5D0,12,6);
            }
            return m;
        }

        // The two little ears are hinged at the rear of the mouse. Loft the
        // white lip into a shallow blush cup instead of painting a flat oval.
        static Mesh MouseEar()
        {
            var m = new Mesh();
            float[] radius = {0,.62f,.89f,1,.98f,.86f,.72f,.68f,.5f,0};
            float[] z = {-3.4f,-2.7f,-1.75f,0,1.1f,2.2f,2.28f,1.88f,1.15f,.8f};
            int[] rgb = {0xFFF8EF,0xFFF8EF,0xFFF8EF,0xFFF8EF,0xFFFCF6,0xFFFCF6,
                         0xFFF4E8,0xEFA6A7,0xF7B8B4,0xFFCFBF};
            const int n = 36;
            for (int j=0;j<radius.Length;j++) {
                int before = Math.Max(0,j-1), after = Math.Min(radius.Length-1,j+1);
                float dr = radius[after]-radius[before], dz = z[after]-z[before];
                for (int i=0;i<=n;i++) {
                    float a = i*Mesh.Pi*2/n, x = Mesh.Cos(a), y = Mesh.Sin(a);
                    float h = y*radius[j];
                    V p = new V(6.5f*x*radius[j]*(1-.22f*h),15*(h-1),z[j]);
                    V normal = V.Normalize(new V(x*dz/6.5f,y*dz/15,-dr));
                    int k = m.Vertex(p,normal,rgb[j]);
                    if (i*j!=0) m.Quad(k-n-2,k-n-1,k,k-1);
                }
            }
            return m;
        }

        internal Desk(Gpu gpu)
        {
            this.gpu = gpu;
            seat = Seat().Upload(gpu);
            mat = Mat().Upload(gpu);
            board = Case().Upload(gpu);
            ribbon = Ribbon().Upload(gpu);
            // A single static mesh replaces 65 draws. Reserve the unused UV
            // on each cap for its index and pass the live pressures together.
            var keys = new Mesh();
            for (int i = 0; i < Count; i++) {
                int first=keys.verts.Count;
                // Turn the legends and the space-bar rabbit with the rows.
                // Scene.OnDesk supplies the other half of the 180-degree turn.
                keys.Add(Keycap(i),M.CreateScale(1,1,-1)*M.CreateTranslation(pos[i]));
                for(int j=first;j<keys.verts.Count;j++) {
                    Mesh.Node node=keys.verts[j];
                    node.uv.X=i;
                    keys.verts[j]=node;
                }
            }
            caps=keys.Upload(gpu);
            mouse = MouseBase().Upload(gpu);
            mouseEar = MouseEar().Upload(gpu);
            var l = new Mesh(); var r = new Mesh();
            Shell(l,-1,-.17f,1.325f,0xFFEFCB);
            Shell(r,1,-.17f,1.325f,0xFFEFCB);
            left = l.Upload(gpu); right = r.Upload(gpu);
            roller = Wheel().Upload(gpu);
            var lamp = new Mesh();
            lamp.Ball(V.Zero,new V(2.55f,1.06f,.6f),0xCCFFDF,14,7);
            indicator = lamp.Upload(gpu);
            var rail = new Mesh();
            rail.Ball(V.Zero,new V(11.7f,1.74f,.99f),0xFFF776,16,8);
            rimLight = rail.Upload(gpu);
            var plane = new Mesh();
            plane.Grid(1,1,(u,v) => new V(2*u-1,0,2*v-1),(u,v) => 0x583541);
            shadow = plane.Upload(gpu);
            var light = new Mesh();
            light.Grid(1,1,(u,v) => new V(2*u-1,0,2*v-1),(u,v) => 0xFF8310);
            spill = light.Upload(gpu);
        }

        // Shadow widths track the remaining table surface at mouse extremes.
        void Shade(V center, float width, float depth, float strength)
        {
            width = Math.Min(width,197-Math.Abs(center.X));
            depth = Math.Min(depth,79-Math.Abs(center.Z-Cz));
            if (width>0 && depth>0)
                gpu.Draw(shadow,M.CreateScale(width,1,depth)*M.CreateTranslation(center),3,strength);
        }
        // Keep each soft spot entirely on the key bed. The top row and
        // the outer columns otherwise leave floating patches in profile.
        void CapSpot(int mesh, V center, float width, float depth, float strength)
        {
            float x0 = Math.Max(Cx-130,center.X-width), x1 = Math.Min(Cx+130,center.X+width);
            float z0 = Math.Max(Cz-54,center.Z-depth), z1 = Math.Min(Cz+54,center.Z+depth);
            if (x0 >= x1 || z0 >= z1) return;
            M shape = M.CreateScale((x1-x0)*.5f,1,(z1-z0)*.5f);
            gpu.Draw(mesh,shape*M.CreateTranslation((x0+x1)*.5f,center.Y,(z0+z1)*.5f),3,strength);
        }
        void Contact(V hand, float contact)
        {
            float edge = Mesh.Clamp(Math.Min(140-Math.Abs(hand.X-Cx),65-Math.Abs(hand.Z-Cz))/14);
            float h = Mesh.Clamp((339-hand.Y)/60);
            if (edge > 0 && h < 1)
                CapSpot(shadow,new V(hand.X,349.1f,hand.Z),33+12*h,44+12*h,(.27f+.22f*contact)*(1-h)*edge);
        }
        static M Button(float press, M body)
        {
            return M.CreateRotationX(-.11f*press,new V(0,18,-7))*body;
        }
        // The wrist rolls from the back of the shell onto the pressed switch.
        // Use the same surface, hinge and roller dimensions as the render.
        internal static V MouseContact(Pose p)
        {
            float pressure = Math.Max(p.Left,p.Right);
            float side = p.Right-p.Left;
            float angle = -.26f + .50f*pressure;
            V shell = Dome(0,.348f*side,angle,0);
            shell.X += .91f*side*(1-Math.Abs(Mesh.Sin(.348f*side)));
            float seam = Mesh.Clamp((angle+.21f)/.12f);
            shell = V.Transform(shell,Button(pressure*seam*seam*(3-2*seam),M.Identity));
            V wheel = new V(0,6.8f+2.3f*p.Middle-7.56f,17);
            return p.MousePos + V.Lerp(shell,wheel,Math.Max(p.Middle,p.Rolling));
        }
        internal void Draw(Pose p)
        {
            V center = new V(Cx,0,Cz);
            M body = M.CreateTranslation(p.MousePos);
            gpu.Blend(true);
            for (int s=-1;s<=1;s++){
                Shade(new V(Cx+s*89,380,Cz),90,79,.81f);
                Shade(new V(Cx+s*89,380,Cz+42),80,37,.33f);
            }
            Shade(p.MousePos+new V(-3,30,3),46,63,.49f);
            Shade(p.MousePos+new V(0,30,1),38,49,.64f);
            gpu.Blend(false);
            gpu.Draw(board,M.CreateTranslation(center),0,0);
            gpu.Draw(ribbon,M.CreateTranslation(center),2,0);
            gpu.KeyPressures(p.Keys);
            gpu.Draw(caps,M.Identity,5,Travel);
            float max = 0;
            for (int i = 0; i < Count; i++)
            {
                float hit = p.Keys[i];
                max = Math.Max(max,hit);
                if (hit > .02f)
                    gpu.Draw(rimLight,M.CreateScale(hit,hit,1)*M.CreateTranslation(pos[i].X,371.55f,178.2f),2,0);
            }
            gpu.Draw(indicator,M.CreateTranslation(Cx+97,365.6f,178.25f),2,0);
            if (max > .02f)
                gpu.Draw(indicator,M.CreateScale(max,max,1)*M.CreateTranslation(Cx+107,365.6f,178.25f),2,0);
            float click = Math.Max(p.Middle,Math.Max(p.Left,p.Right));
            if (click > .02f)
                gpu.Draw(indicator,M.CreateScale(click,click,1)*M.CreateTranslation(Cx+117,365.6f,178.25f),2,0);
            gpu.Draw(mouse,body,1,0);
            float fold = Mesh.Clamp(p.Grip*1.35f);
            fold = fold*fold*(3-2*fold);
            for(int s=-1;s<=1;s+=2){
                M hinge = M.CreateRotationZ(s*.28f)*M.CreateRotationX(.14f+1.53f*fold)
                        * M.CreateTranslation(s*7.6f,7+5*fold,-20+6*fold);
                gpu.Draw(mouseEar,hinge*body,0,0);
            }
            gpu.Draw(left,Button(p.Left,body),4,p.Left);
            gpu.Draw(right,Button(p.Right,body),4,p.Right);
            // Scrolling up moves the top of the wheel away from the rabbit.
            M spin = M.CreateRotationX(-p.Scroll*.52f)*M.CreateTranslation(0,6.8f+2.3f*p.Middle,17);
            gpu.Draw(roller,spin*body,1,0);
            gpu.Blend(true);
            Contact(p.HandL,p.ContactL); Contact(p.HandR,p.ContactR);
            // A hand completely covers a single switch. Let a little of its
            // orange backlight spill across the neighbouring caps as well.
            if (max > .02f) for (int i=0; i<Count; i++) if (p.Keys[i] > .02f)
            {
                CapSpot(spill,pos[i]+new V(0,-1.2f,8),35,52,.73f*p.Keys[i]);
            }
            gpu.Blend(false);
        }
    }
}
