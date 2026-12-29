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
        const float Pitch = 260f / 15, Step = 21.6f, Cx = -51.5f, Cz = 119;
        const int Ivory = 0xFFF4DF, Peach = 0xFFBE98, Orange = 0xFF7D48;
        static readonly V[] pos = new V[Count];
        static readonly float[] width = new float[Count];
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
                    pos[at] = new V(edge + width[at] * .5f, 350, Cz + Step * (row - 2));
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
                case 92: vk = 91; break;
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

        readonly Gpu gpu;
        readonly int board, shadow, spill, mouse, left, right, roller, indicator, rimLight;
        readonly int caps;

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

        static Mesh Case()
        {
            var m = new Mesh();
            int a = Rim(m,-1,379,262,107,9,-1,0x873526,9);
            Close(m,a,379,0x873526,true);
            a = Rim(m,a,377.8f,269,114,11,-.54f,0xC4462C,9);
            a = Rim(m,a,374.6f,272,117,12,0,0xF76A3F,9);
            a = Rim(m,a,372.4f,272,117,12,.18f,0xFC8250,9);
            a = Rim(m,a,371.6f,270,115,11,1,0xBB5639,9);
            a = Rim(m,a,371.2f,270,115,11,-.65f,0xE8825F,9);
            a = Rim(m,a,370,273,118,12,0,0xFFB18D,9);
            a = Rim(m,a,363,273,118,12,.1f,0xFFC198,9);
            a = Rim(m,a,360.5f,271.5f,116.5f,11,.73f,0xFFDCB8,9);
            a = Rim(m,a,359.6f,267,112,9,1,0xFFEDD0,9);
            a = Rim(m,a,359.6f,261.5f,109.4f,5.4f,1,0xF7CCA8,9);
            a = Rim(m,a,360.9f,260,108,5,0,0x95543D,9);
            a = Rim(m,a,363,260,108,5,1,0x4C302B,9);
            Close(m,a,363,0x3A2324);
            // Three little indicator windows recessed into the front rail.
            for (int i = 0; i < 3; i++)
                m.Ball(new V(97+10*i,365.6f,59),new V(3.9f,1.95f,.55f),0x8B4832,16,8);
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
            int top = code == 13 || code == 27 || code == 32 ? Orange :
                (code < 32 || code > 90 && code < 187 || code >= 219 || code == 189 || code == 187) ? Peach : Ivory;
            int side = top == Ivory ? 0xD9BDA5 : top == Orange ? 0xD04E2C : 0xE59168;
            var m = new Mesh();
            float w = width[index]-1.6f;
            int a = Rim(m,-1,13.2f,w,20.6f,3.2f,0,0x734035);
            a = Rim(m,a,7.6f,w-.6f,20,3.3f,.09f,side);
            a = Rim(m,a,2.1f,w-1.7f,17.9f,3.3f,.18f,side);
            a = Rim(m,a,.5f,w-2.5f,16.3f,3.3f,.74f,top);
            a = Rim(m,a,-.24f,w-4.5f,14.2f,3,1,top);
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
                    m.Ball(new V(s*2.1f,-.63f,2.1f),new V(.8f,.35f,1),0x9A432A,10,6);
                }
            }
            else Stamp(m,code,top == Orange ? Ivory : 0x89604E);
            return m;
        }

        static V Dome(int side, float a, float b, float inset)
        {
            float t = Mesh.Sin(b), f = Mesh.Cos(b), s = Mesh.Sin(a);
            float x = (29.5f-inset)*s*f*(1-.07f*t);
            x += side*.91f*(1-Math.Abs(s))*Math.Min(1,4*f);
            return new V(x,21.3f-(21.7f-inset)*Mesh.Cos(a)*f*(1-.14f*t),(42-inset)*t);
        }

        static void Shell(Mesh m, int side, float from, float to, int rgb, float inset)
        {
            // The buttons meet along a narrow valley. A darker continuous
            // lining behind it also closes the hinge gap during a click.
            m.Grid(side == 0 ? 36 : 20,22,(u,v) =>
            {
                float a = (side == 0 ? u*2-1 : side < 0 ? u-1 : u)*Mesh.Pi*.5f;
                return Dome(side,a,from+(to-from)*v,inset);
            },(u,v) => rgb);
        }

        static Mesh MouseBase()
        {
            var m = new Mesh();
            m.Ball(new V(0,24,0),new V(29.4f,5,42),0xD85F3F,40,12);
            m.Ball(new V(0,22,0),new V(29.7f,4.3f,42.3f),Orange,40,12);
            Shell(m,0,-Mesh.Pi/2,Mesh.Pi/2,0x6D4132,5.5f);
            m.Ball(new V(0,16.9f,13),new V(1.52f,14,26),0x6D4132,24,12);
            Shell(m,0,-Mesh.Pi/2,-.21f,Peach,0);
            var socket = new Mesh();
            socket.Ball(V.Zero,new V(5.8f,1.15f,9.6f),0x713F31,24,12);
            m.Add(socket,M.CreateRotationX(-.3f)*M.CreateTranslation(0,2.8f,17));
            return m;
        }

        static Mesh Wheel()
        {
            var m = new Mesh();
            m.Ball(V.Zero,new V(4.85f,7,7),0xA7442F,22,18);
            for (int i=0; i<18; i++)
            {
                float a = i*Mesh.Pi/9;
                V p = new V(0,Mesh.Cos(a)*6.7f,Mesh.Sin(a)*6.7f);
                m.Ball(p,new V(4.15f,.86f,.86f),i%6 == 0 ? 0xFFF4CA : Orange,12,6);
            }
            return m;
        }

        internal Desk(Gpu gpu)
        {
            this.gpu = gpu;
            board = Case().Upload(gpu);
            // A single static mesh replaces 65 draws. Reserve the unused UV
            // on each cap for its index and pass the live pressures together.
            var keys = new Mesh();
            for (int i = 0; i < Count; i++) {
                int first=keys.verts.Count;
                keys.Add(Keycap(i),M.CreateTranslation(pos[i]));
                for(int j=first;j<keys.verts.Count;j++) {
                    Mesh.Node node=keys.verts[j];
                    node.uv.X=i;
                    keys.verts[j]=node;
                }
            }
            caps=keys.Upload(gpu);
            mouse = MouseBase().Upload(gpu);
            var l = new Mesh(); var r = new Mesh();
            Shell(l,-1,-.17f,Mesh.Pi/2,Ivory,0);
            Shell(r,1,-.17f,Mesh.Pi/2,Ivory,0);
            left = l.Upload(gpu); right = r.Upload(gpu);
            roller = Wheel().Upload(gpu);
            var lamp = new Mesh();
            lamp.Ball(V.Zero,new V(2.95f,1.16f,.6f),0xFFF1AB,14,7);
            indicator = lamp.Upload(gpu);
            var rail = new Mesh();
            rail.Ball(V.Zero,new V(11.7f,1.74f,.99f),0xFFF776,16,8);
            rimLight = rail.Upload(gpu);
            var plane = new Mesh();
            plane.Grid(1,1,(u,v) => new V(2*u-1,0,2*v-1),(u,v) => 0x43221F);
            shadow = plane.Upload(gpu);
            var light = new Mesh();
            light.Grid(1,1,(u,v) => new V(2*u-1,0,2*v-1),(u,v) => 0xFF8310);
            spill = light.Upload(gpu);
        }

        void Shade(V center, float width, float depth, float strength)
        {
            gpu.Draw(shadow,M.CreateScale(width,1,depth)*M.CreateTranslation(center),3,strength);
        }
        void Contact(V hand, float contact)
        {
            float edge = Mesh.Clamp(Math.Min(Math.Min(hand.X+191,89-hand.X),
                                    Math.Min(hand.Z-53,184-hand.Z))/14);
            float h = Mesh.Clamp((339-hand.Y)/60);
            if (edge > 0 && h < 1)
                Shade(new V(hand.X,349.1f,hand.Z),33+12*h,44+12*h,(.27f+.22f*contact)*(1-h)*edge);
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
            Shade(new V(Cx,380,130),196,100,.34f);
            Shade(new V(Cx-67,380,131),99,85,.29f);
            Shade(new V(Cx+67,380,131),99,85,.29f);
            Shade(p.MousePos+new V(0,30,3),52,68,.37f);
            Shade(p.MousePos+new V(0,30,1),37,48,.46f);
            gpu.Blend(false);
            gpu.Draw(board,M.CreateTranslation(center),0,0);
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
            gpu.Draw(left,Button(p.Left,body),4,p.Left);
            gpu.Draw(right,Button(p.Right,body),4,p.Right);
            M spin = M.CreateRotationX(p.Scroll*.52f)*M.CreateTranslation(0,6.8f+2.3f*p.Middle,17);
            gpu.Draw(roller,spin*body,1,0);
            gpu.Blend(true);
            Contact(p.HandL,p.ContactL); Contact(p.HandR,p.ContactR);
            V delta = p.HandR-p.MousePos;
            float grip = Mesh.Clamp(1-(delta.X*delta.X+delta.Z*delta.Z)/1156f)
                       * Mesh.Clamp(1+(delta.Y+17)/20);
            if (grip > .01f)
                Shade(p.MousePos+new V(delta.X*.55f,-.7f,12+delta.Z*.34f),27,38,
                      (.32f+.21f*p.ContactR)*grip);
            // A hand completely covers a single switch. Let a little of its
            // orange backlight spill across the neighbouring caps as well.
            if (max > .02f) for (int i=0; i<Count; i++) if (p.Keys[i] > .02f)
            {
                V at = pos[i];
                at.X = Math.Min(69,Math.Max(-172,at.X));
                at.Z = Math.Min(164,Math.Max(90,at.Z+8));
                gpu.Draw(spill,M.CreateScale(35,1,52)*M.CreateTranslation(at-V.UnitY*1.2f),3,.73f*p.Keys[i]);
            }
            gpu.Blend(false);
        }
    }
}
