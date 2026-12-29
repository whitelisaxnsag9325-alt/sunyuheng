using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Bwaa
{
    // A private, single-threaded WGL context. The hidden HWND only supplies a DC.
    // All rendering goes to offscreen attachments; SwapBuffers is never called.
    internal sealed unsafe partial class Gpu : IDisposable
    {
        const string GL = "opengl32.dll";
        const int Fbo = 0x8D40, Rbo = 0x8D41, Color0 = 0x8CE0, Depth = 0x8D00;
        const int ColorBit = 0x4000, DepthBit = 0x100, Rgba8 = 0x8058, Bgra = 0x80E1;
        const int UByte = 0x1401, Linear = 0x2601;
        const int ArrayBuffer = 0x8892, IndexBuffer = 0x8893, Stride = 44;

        struct Mesh { internal int vao, vertex, length, count; }
        struct Target { internal int fbo, color, depth; }
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly int owner = Thread.CurrentThread.ManagedThreadId;
        readonly string className = "Bwaa.GL." + Guid.NewGuid().ToString("N");
        IntPtr instance, window, dc, rc;
        bool registered;
        int program, modelLocation, materialLocation, argLocation, stateLocation, torsoLocation, moodLocation, limbLocation;
        int keyLocation, faceLocation, leftArmLocation, rightArmLocation;
        int width, height, scale;
        Target main, resolve;
        internal string Info { get; private set; }

        internal Gpu(string vertexSource, string fragmentSource)
        {
            try
            {
                CreateContext();
                LoadApi();
                int vs = Compile(0x8B31, vertexSource, "vertex");
                int fs = Compile(0x8B30, fragmentSource, "fragment");
                program = CreateProgram();
                AttachShader(program, vs);
                AttachShader(program, fs);
                LinkProgram(program);
                Verify(program, false, "program link");
                DeleteShader(vs);
                DeleteShader(fs);
                UseProgram(program);
                modelLocation = UniformLocation(program, "uModel");
                materialLocation = UniformLocation(program, "uMaterial");
                argLocation = UniformLocation(program, "uArg");
                stateLocation = UniformLocation(program, "uState");
                torsoLocation=UniformLocation(program,"uTorso");
                moodLocation=UniformLocation(program,"uMood");
                limbLocation=UniformLocation(program,"uLimb");
                faceLocation=UniformLocation(program,"uFace");
                leftArmLocation=UniformLocation(program,"uArms[0]");
                rightArmLocation=UniformLocation(program,"uArms[1]");
                keyLocation=UniformLocation(program,"uKeys[0]");
                if(keyLocation<0) throw new InvalidOperationException("Missing keycap pressure array.");
                glEnable(0x0B71); // GL_DEPTH_TEST
                glDepthFunc(0x0201); // GL_LESS
                glDepthMask(1);
                glDisable(0x0BE2); // GL_BLEND
                glBlendFunc(1,0x0303); // premultiplied alpha, ONE / ONE_MINUS_SRC_ALPHA
                glDisable(0x0B44); // GL_CULL_FACE
                glDisable(0x0BD0); // GL_DITHER
                glClearColor(0, 0, 0, 0);
                Check("initialization");
            }
            catch { Dispose(); throw; }
        }

        int Compile(int type, string source, string label)
        {
            int shader = CreateShader(type);
            byte[] utf8 = Encoding.UTF8.GetBytes(source);
            fixed (byte* s = utf8)
            {
                IntPtr text = (IntPtr)s;
                int size = utf8.Length;
                ShaderSource(shader, 1, ref text, ref size);
            }
            CompileShader(shader);
            Verify(shader, true, label + " shader");
            return shader;
        }

        void Verify(int obj, bool shader, string label)
        {
            IntQuery get = shader ? GetShaderiv : GetProgramiv;
            LogCall log = shader ? GetShaderInfoLog : GetProgramInfoLog;
            int ok, size;
            get(obj, shader ? 0x8B81 : 0x8B82, out ok);
            if (ok != 0) return;
            get(obj, 0x8B84, out size);
            var message = new StringBuilder(Math.Max(512, size + 1));
            log(obj, message.Capacity, IntPtr.Zero, message);
            throw new InvalidOperationException("OpenGL " + label + " failed (" + Info + "): " + message);
        }

        void Check(string label)
        {
            int err = glGetError();
            if (err != 0) throw new InvalidOperationException("OpenGL " + label + " failed, 0x" + err.ToString("X") + " (" + Info + ")");
        }

        internal void Blend(bool enable)
        {
            if(enable) { glEnable(0x0BE2); glDepthMask(0); }
            else { glDepthMask(1); glDisable(0x0BE2); }
        }

        internal int Upload(float[] vertices, int[] indices)
        {
            Activate();
            if (vertices == null || vertices.Length % 11 != 0) throw new ArgumentException("Expected 11 floats/vertex.");
            if (indices == null || indices.Length % 3 != 0) throw new ArgumentException("Expected triangle indices.");
            int count = vertices.Length / 11;
            for (int i = 0; i < indices.Length; i++)
                if ((uint)indices[i] >= (uint)count) throw new ArgumentException("Out of bounds mesh index at " + i);
            Mesh mesh = new Mesh { length = vertices.Length, count = indices.Length };
            int ibo;
            GenVertexArrays(1, out mesh.vao);
            BindVertexArray(mesh.vao);
            GenBuffers(1, out mesh.vertex);
            BindBuffer(ArrayBuffer, mesh.vertex);
            fixed (float* ptr = vertices)
                BufferData(ArrayBuffer, (IntPtr)checked(vertices.Length * 4), (IntPtr)ptr, 0x88E8); // dynamic draw
            GenBuffers(1, out ibo);
            BindBuffer(IndexBuffer, ibo);
            fixed (int* ptr = indices)
                BufferData(IndexBuffer, (IntPtr)checked(indices.Length * 4), (IntPtr)ptr, 0x88E4); // static draw
            for (int a = 0; a < 4; a++)
            {
                EnableVertexAttribArray(a);
                VertexAttribPointer(a, a == 3 ? 2 : 3, 0x1406, 0, Stride, (IntPtr)(a * 12));
            }
            Check("mesh upload");
            meshes.Add(mesh);
            return meshes.Count;
        }

        internal void Update(int mesh, float[] vertices)
        {
            Activate();
            Mesh m = meshes[mesh - 1];
            if (vertices == null || vertices.Length != m.length) throw new ArgumentException("Mesh size changed.");
            BindBuffer(ArrayBuffer, m.vertex);
            fixed (float* ptr = vertices)
                BufferSubData(ArrayBuffer, IntPtr.Zero, (IntPtr)(vertices.Length * 4), (IntPtr)ptr);
        }

        void Resize(ref Target t, int w, int h, bool depth)
        {
            // Keep object names and reallocate their storage only on a size change.
            if (t.fbo == 0)
            {
                GenFramebuffers(1, out t.fbo);
                GenRenderbuffers(1, out t.color);
                if (depth) GenRenderbuffers(1, out t.depth);
            }
            BindFramebuffer(Fbo, t.fbo);
            BindRenderbuffer(Rbo, t.color);
            RenderbufferStorage(Rbo, Rgba8, w, h);
            FramebufferRenderbuffer(Fbo, Color0, Rbo, t.color);
            if (depth)
            {
                BindRenderbuffer(Rbo, t.depth);
                RenderbufferStorage(Rbo, 0x81A6, w, h); // depth24
                FramebufferRenderbuffer(Fbo, Depth, Rbo, t.depth);
            }
            Check("framebuffer storage " + w + "x" + h);
            int status = CheckFramebufferStatus(Fbo);
            if (status != 0x8CD5) throw new InvalidOperationException("Incomplete OpenGL framebuffer: 0x" + status.ToString("X"));
        }

        internal void Begin(int width, int height, int supersample)
        {
            Activate();
            if (width <= 0 || height <= 0 || (supersample != 1 && supersample != 2))
                throw new ArgumentException("Expected positive dimensions and 1x or 2x sampling.");
            int w = checked(width * supersample), h = checked(height * supersample);
            if (this.width != width || this.height != height || scale != supersample)
            {
                Resize(ref main, w, h, true);
                if (supersample > 1) Resize(ref resolve, width, height, false);
                this.width = width; this.height = height; scale = supersample;
            }
            BindFramebuffer(Fbo, main.fbo);
            glViewport(0, 0, w, h);
            glClear(ColorBit | DepthBit);
            UseProgram(program);
        }

        internal void State(Matrix4x4 values)
        {
            UniformMatrix4fv(stateLocation,1,0,(IntPtr)(&values));
        }

        internal void Rig(Matrix4x4 torso,Matrix4x4 mood,Matrix4x4 face,Matrix4x4 leftArm,Matrix4x4 rightArm) {
            UniformMatrix4fv(faceLocation,1,0,(IntPtr)(&face));
            UniformMatrix4fv(leftArmLocation,1,0,(IntPtr)(&leftArm));
            UniformMatrix4fv(rightArmLocation,1,0,(IntPtr)(&rightArm));
            UniformMatrix4fv(torsoLocation,1,0,(IntPtr)(&torso));
            UniformMatrix4fv(moodLocation,1,0,(IntPtr)(&mood));
        }
        internal void Limb(Matrix4x4 points) {
            UniformMatrix4fv(limbLocation,1,0,(IntPtr)(&points));
        }
        internal void KeyPressures(float[] pressure) {
            fixed(float* data=pressure) Uniform1fv(keyLocation,pressure.Length,(IntPtr)data);
        }
        internal void Draw(int mesh, Matrix4x4 model, int material, float arg)
        {
            Mesh m = meshes[mesh - 1];
            // System.Numerics row vectors become GLSL column vectors without transposition.
            UniformMatrix4fv(modelLocation, 1, 0, (IntPtr)(&model));
            Uniform1i(materialLocation, material);
            Uniform1f(argLocation, arg);
            BindVertexArray(m.vao);
            glDrawElements(0x0004, m.count, 0x1405, IntPtr.Zero);
        }

        internal void End(IntPtr dst)
        {
            if (dst == IntPtr.Zero) throw new ArgumentNullException("dst");
            if (scale > 1)
            {
                BindFramebuffer(0x8CA9, resolve.fbo); // DRAW_FRAMEBUFFER, read still main
                BlitFramebuffer(0, 0, width * scale, height * scale, 0, 0, width, height, ColorBit, Linear);
                BindFramebuffer(0x8CA8, resolve.fbo); // READ_FRAMEBUFFER
            }
            // Shaders write opaque or premultiplied fragments. Linear reduction against
            // transparent black produces PArgb coverage for the top-down DIB directly.
            glReadPixels(0, 0, width, height, Bgra, UByte, dst);
            Check("draw / readback");
        }

        // WGL bootstrap. Register CS_OWNDC so that this tiny invisible window keeps its
        // DC and pixel format independent of the layered desktop-pet window.
        void CreateContext()
        {
            instance = GetModuleHandleW(null);
            var wc = new WindowClass
            {
                style = 0x0020, instance = instance, name = className,
                proc = GetProcAddress(GetModuleHandleW("user32.dll"), "DefWindowProcW")
            };
            if (wc.proc == IntPtr.Zero || RegisterClassW(ref wc) == 0) throw Last("RegisterClass");
            registered = true;
            window = CreateWindowExW(0x08000080, className, "", 0x80000000u, 0, 0, 8, 8,
                IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
            if (window == IntPtr.Zero) throw Last("CreateWindow");
            dc = GetDC(window);
            if (dc == IntPtr.Zero) throw Last("GetDC");
            var pfd = new PixelFormatDescriptor
            {
                size = (ushort)Marshal.SizeOf(typeof(PixelFormatDescriptor)), version = 1,
                flags = 0x40000024, colorBits = 32, alphaBits = 8, depthBits = 24
            };
            int format = ChoosePixelFormat(dc, ref pfd);
            if (format == 0 || !SetPixelFormat(dc, format, ref pfd)) throw Last("SetPixelFormat");
            rc = wglCreateContext(dc);
            if (rc == IntPtr.Zero || !wglMakeCurrent(dc, rc)) throw Last("wglCreateContext");

            // The compatibility context often already exposes the full device version.
            IntPtr modern = wglGetProcAddress("wglCreateContextAttribsARB");
            if (Valid(modern))
            {
                var create = (NewContext)Marshal.GetDelegateForFunctionPointer(modern, typeof(NewContext));
                int[] attributes = { 0x2091, 3, 0x2092, 3, 0x9126, 1, 0 }; // 3.3 core
                IntPtr core = create(dc, IntPtr.Zero, attributes);
                if (core != IntPtr.Zero)
                {
                    if (wglMakeCurrent(dc, core)) { wglDeleteContext(rc); rc = core; }
                    else
                    {
                        wglDeleteContext(core);
                        if (!wglMakeCurrent(dc, rc)) throw Last("wglMakeCurrent");
                    }
                }
            }
            Info = Marshal.PtrToStringAnsi(glGetString(0x1F01)) + " / OpenGL " + Marshal.PtrToStringAnsi(glGetString(0x1F02));
            int major, minor;
            glGetIntegerv(0x821B, out major); glGetIntegerv(0x821C, out minor);
            if (glGetError() != 0 || major < 3 || (major == 3 && minor < 3))
                throw new NotSupportedException("OpenGL 3.3 or newer required. Device: " + Info);
        }

        void Activate()
        {
            if (rc == IntPtr.Zero) throw new ObjectDisposedException("Gpu");
            if (Thread.CurrentThread.ManagedThreadId != owner) throw new InvalidOperationException("GPU context used on a different thread.");
            if (wglGetCurrentContext() != rc && !wglMakeCurrent(dc, rc)) throw Last("wglMakeCurrent");
        }

        public void Dispose()
        {
            if (Thread.CurrentThread.ManagedThreadId != owner) throw new InvalidOperationException("Dispose GPU on its render thread.");
            // The context is never shared. Its destruction releases every shader, program,
            // VAO, VBO, index buffer, target and texture, even after partial initialization.
            if (rc != IntPtr.Zero)
            {
                if (wglGetCurrentContext() == rc) wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                wglDeleteContext(rc); rc = IntPtr.Zero;
            }
            meshes.Clear();
            if (dc != IntPtr.Zero) { ReleaseDC(window, dc); dc = IntPtr.Zero; }
            if (window != IntPtr.Zero) { DestroyWindow(window); window = IntPtr.Zero; }
            if (registered) { UnregisterClassW(className, instance); registered = false; }
        }

        static Exception Last(string call)
        {
            int err = Marshal.GetLastWin32Error();
            return new Win32Exception(err, call + " failed (" + err + "): " + new Win32Exception(err).Message);
        }

        static bool Valid(IntPtr p) { return p.ToInt64() > 3 || p.ToInt64() < -1; }
        T Load<T>(string name) where T : class
        {
            IntPtr p = wglGetProcAddress("gl" + name);
            if (!Valid(p)) throw new NotSupportedException("Missing OpenGL entry point gl" + name + " on " + Info);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }
        delegate int IntCall(int type);
        delegate void VoidCall(int id);
        delegate int CreateCall();
        delegate void TwoInts(int a,int b);
        delegate void IntQuery(int id,int property,out int value);
        delegate void LogCall(int id,int size,IntPtr length,StringBuilder message);
        delegate void SourceCall(int id,int count,ref IntPtr text,ref int length);
        delegate int LocationCall(int program,string name);
        delegate void FloatCall(int loc,float number);
        delegate void FloatArrayCall(int loc,int count,IntPtr data);
        delegate void MatrixCall(int loc,int count,byte transpose,IntPtr data);
        delegate void GenerateCall(int count,out int id);
        delegate void BufferCall(int target,IntPtr size,IntPtr data,int usage);
        delegate void SubCall(int target,IntPtr offset,IntPtr size,IntPtr data);
        delegate void AttribCall(int index,int size,int type,byte normalized,int stride,IntPtr offset);
        delegate void FourInts(int a,int b,int c,int d);
        delegate void BlitCall(int x0,int y0,int x1,int y1,int u0,int v0,int u1,int v1,int mask,int filter);
        IntCall CreateShader, CheckFramebufferStatus;
        VoidCall CompileShader, LinkProgram, DeleteShader, UseProgram, BindVertexArray, EnableVertexAttribArray;
        CreateCall CreateProgram;
        TwoInts AttachShader, Uniform1i, BindBuffer, BindFramebuffer, BindRenderbuffer;
        IntQuery GetShaderiv, GetProgramiv;
        LogCall GetShaderInfoLog, GetProgramInfoLog;
        SourceCall ShaderSource;
        LocationCall UniformLocation;
        FloatCall Uniform1f;
        FloatArrayCall Uniform1fv;
        MatrixCall UniformMatrix4fv;
        GenerateCall GenVertexArrays, GenBuffers, GenFramebuffers, GenRenderbuffers;
        BufferCall BufferData;
        SubCall BufferSubData;
        AttribCall VertexAttribPointer;
        FourInts RenderbufferStorage, FramebufferRenderbuffer;
        BlitCall BlitFramebuffer;

        void LoadApi()
        {
            CreateShader = Load<IntCall>("CreateShader");
            CheckFramebufferStatus = Load<IntCall>("CheckFramebufferStatus");
            CompileShader = Load<VoidCall>("CompileShader");
            LinkProgram = Load<VoidCall>("LinkProgram");
            DeleteShader = Load<VoidCall>("DeleteShader");
            UseProgram = Load<VoidCall>("UseProgram");
            BindVertexArray = Load<VoidCall>("BindVertexArray");
            EnableVertexAttribArray = Load<VoidCall>("EnableVertexAttribArray");
            CreateProgram = Load<CreateCall>("CreateProgram");
            AttachShader = Load<TwoInts>("AttachShader");
            Uniform1i = Load<TwoInts>("Uniform1i");
            BindBuffer = Load<TwoInts>("BindBuffer");
            BindFramebuffer = Load<TwoInts>("BindFramebuffer");
            BindRenderbuffer = Load<TwoInts>("BindRenderbuffer");
            GetShaderiv = Load<IntQuery>("GetShaderiv");
            GetProgramiv = Load<IntQuery>("GetProgramiv");
            GetShaderInfoLog = Load<LogCall>("GetShaderInfoLog");
            GetProgramInfoLog = Load<LogCall>("GetProgramInfoLog");
            ShaderSource = Load<SourceCall>("ShaderSource");
            UniformLocation = Load<LocationCall>("GetUniformLocation");
            Uniform1f = Load<FloatCall>("Uniform1f");
            Uniform1fv = Load<FloatArrayCall>("Uniform1fv");
            UniformMatrix4fv = Load<MatrixCall>("UniformMatrix4fv");
            GenVertexArrays = Load<GenerateCall>("GenVertexArrays");
            GenBuffers = Load<GenerateCall>("GenBuffers");
            GenFramebuffers = Load<GenerateCall>("GenFramebuffers");
            GenRenderbuffers = Load<GenerateCall>("GenRenderbuffers");
            BufferData = Load<BufferCall>("BufferData");
            BufferSubData = Load<SubCall>("BufferSubData");
            VertexAttribPointer = Load<AttribCall>("VertexAttribPointer");
            RenderbufferStorage = Load<FourInts>("RenderbufferStorage");
            FramebufferRenderbuffer = Load<FourInts>("FramebufferRenderbuffer");
            BlitFramebuffer = Load<BlitCall>("BlitFramebuffer");
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WindowClass
        {
            public uint style;
            public IntPtr proc;
            public int clsBytes, wndBytes;
            public IntPtr instance, icon, cursor, brush, menu;
            public string name;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct PixelFormatDescriptor
        {
            public ushort size, version;
            public uint flags;
            public byte type, colorBits, red, redShift, green, greenShift, blue, blueShift, alphaBits, alphaShift;
            public byte accum, accumRed, accumGreen, accumBlue, accumAlpha, depthBits, stencil, aux, layer, reserved;
            public uint layerMask, visible, damage;
        }
        delegate IntPtr NewContext(IntPtr dc, IntPtr share, int[] attributes);
        [DllImport("kernel32", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32", ExactSpelling = true, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr library, string name);
        [DllImport("user32", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        static extern ushort RegisterClassW(ref WindowClass wc);
        [DllImport("user32", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool UnregisterClassW(string name, IntPtr instance);
        [DllImport("user32", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowExW(uint ex, string name, string title, uint style, int x, int y, int w, int h,
            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr data);
        [DllImport("user32", SetLastError = true)] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("user32")] static extern bool DestroyWindow(IntPtr window);
        [DllImport("gdi32", SetLastError = true)] static extern int ChoosePixelFormat(IntPtr dc, ref PixelFormatDescriptor pfd);
        [DllImport("gdi32", SetLastError = true)] static extern bool SetPixelFormat(IntPtr dc, int format, ref PixelFormatDescriptor pfd);
        [DllImport(GL, SetLastError = true)] static extern IntPtr wglCreateContext(IntPtr dc);
        [DllImport(GL, SetLastError = true)] static extern bool wglMakeCurrent(IntPtr dc, IntPtr rc);
        [DllImport(GL)] static extern IntPtr wglGetCurrentContext();
        [DllImport(GL)] static extern bool wglDeleteContext(IntPtr rc);
        [DllImport(GL, ExactSpelling = true)] static extern IntPtr wglGetProcAddress(string name);
        [DllImport(GL)] static extern IntPtr glGetString(int key);
        [DllImport(GL)] static extern void glGetIntegerv(int key, out int result);
        [DllImport(GL)] static extern int glGetError();
        [DllImport(GL)] static extern void glEnable(int key);
        [DllImport(GL)] static extern void glDisable(int key);
        [DllImport(GL)] static extern void glDepthMask(byte write);
        [DllImport(GL)] static extern void glBlendFunc(int src,int dest);
        [DllImport(GL)] static extern void glDepthFunc(int func);
        [DllImport(GL)] static extern void glClearColor(float r, float g, float b, float a);
        [DllImport(GL)] static extern void glClear(int mask);
        [DllImport(GL)] static extern void glViewport(int x, int y, int w, int h);
        [DllImport(GL)] static extern void glTexImage2D(int target, int level, int format, int w, int h,
            int border, int sourceFormat, int type, IntPtr data);
        [DllImport(GL)] static extern void glTexSubImage2D(int target, int level, int x, int y, int w, int h,
            int sourceFormat, int type, IntPtr data);
        [DllImport(GL)] static extern void glDrawElements(int mode, int count, int type, IntPtr offset);
        [DllImport(GL)] static extern void glReadPixels(int x, int y, int w, int h, int format, int type, IntPtr dst);
    }
}
