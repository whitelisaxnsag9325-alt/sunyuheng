using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Bwaa
{
    // Adapted from Huibao's keyboard and switch mixer. Only sample indices
    // reach the playback thread. All gain changes apply to this stream alone.
    internal sealed class InputAudio : IDisposable
    {
        const int Rate = 44100, Frames = Rate / 100, Buffers = 3;
        const int KeyTakes = 32, MouseTakes = 16, MouseBase = 4 * KeyTakes;
        const int LiftClip = MouseBase + 4 * MouseTakes, LandClip = LiftClip + 1, LandTakes = 5;
        const int KeyVoices = 12, DragVoice = KeyVoices + 8, Voices = DragVoice + 4;
        static readonly string[] keyboard = { "standard", "mahjong", "magnetic", "blue" };
        static readonly string[] mouse = { "regular", "silent", "gaming", "crisp" };
        readonly short[][] clips = new short[LandClip + LandTakes][];
        readonly int[] keyCursor = new int[4], mouseCursor = new int[2], held = new int[2];
        readonly int[] sum = new int[Frames];
        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Thread worker;
        struct Voice
        {
            internal int Clip, Position;
            internal long Started;
        }
        readonly Voice[] active = new Voice[Voices];
        int keyTone, mouseTone, nextKey, nextMouse;
        volatile int revision;
        volatile bool stopped;
        bool enabled;
        float level, gain;
        bool mixing;

        internal static string Credits
        {
            get { return "提起与放下音效由桌宠在本机合成。\r\n\r\n" + ReadNotice("keys") + "\r\n\r\n" + ReadNotice("mouse"); }
        }
        static string ReadNotice(string group)
        {
            using (var stream = typeof(InputAudio).Assembly.GetManifestResourceStream(group + ".CREDITS.txt"))
            {
                if (stream == null) return "";
                using (var reader = new StreamReader(stream)) return reader.ReadToEnd().Trim();
            }
        }

        internal InputAudio() : this(false) { }
        internal InputAudio(bool offline)
        {
            if (offline) LoadClips();
            else
            {
                worker = new Thread(Run) { Name = "Bwaa.Audio", IsBackground = true };
                worker.Start();
            }
        }

        internal void Configure(int volume, bool mute, bool enabled, int keyTone, int mouseTone)
        {
            lock (gate)
            {
                if (stopped) return;
                level = mute ? 0 : Math.Max(0, Math.Min(100, volume)) * .01f;
                if (level == 0 || (this.enabled && !enabled)) Clear();
                this.enabled = enabled;
                this.keyTone = Math.Max(0, Math.Min(3, keyTone));
                this.mouseTone = Math.Max(0, Math.Min(3, mouseTone));
            }
        }

        internal void Clear()
        {
            lock (gate)
            {
                if (stopped) return;
                held[0] = held[1] = 0;
                Array.Clear(active, 0, active.Length);
                mixing = false;
                revision++; // Flush any blocks already handed to the sound card.
                wake.Set();
            }
        }

        // Slots 0..19 are ordinary keys, followed by three sets of four large keys.
        internal void Key(int vk)
        {
            int group = vk == 32 ? 1 : vk == 13 ? 2 :
                vk == 8 || vk == 9 || vk == 16 || vk == 20 || vk == 160 || vk == 161 ? 3 : 0;
            PlayKey(group, false);
        }
        internal void PreviewKey() { PlayKey(0, true); }
        void PlayKey(int group, bool preview)
        {
            lock (gate)
            {
                if (stopped || level == 0 || (!enabled && !preview)) return;
                int take = keyCursor[group];
                keyCursor[group] = group == 0 ? (take + 7) % 20 : (take + 1) % 4;
                Start(keyTone * KeyTakes + (group == 0 ? 0 : 16 + group * 4) + take, 0);
            }
        }

        internal void Button(bool right, bool down)
        {
            lock (gate)
            {
                if (stopped || level == 0 || !enabled) return;
                int side = right ? 1 : 0;
                if (down)
                {
                    if (held[side] != 0) return;
                    int take = mouseCursor[side];
                    mouseCursor[side] = (take + 1) % 4;
                    held[side] = MouseBase + mouseTone * MouseTakes + 8 * side + 2 * take;
                    Start(held[side], 0);
                }
                else if (held[side] != 0)
                {
                    // Preserve the matched release even if the tone changed during a drag.
                    int delay = 0;
                    for (int i = KeyVoices; i < DragVoice; i++)
                        if (active[i].Clip == held[side] && active[i].Position == 0) delay = Frames;
                    Start(held[side] + 1, delay);
                    held[side] = 0;
                }
            }
        }
        internal void PreviewMouse()
        {
            lock (gate)
            {
                if (stopped || level == 0) return;
                int first = MouseBase + mouseTone * MouseTakes;
                Start(first, 0);
                Start(first + 1, 10 * Frames);
            }
        }

        internal void Lift() { Gesture(LiftClip); }
        internal void Land(float strength)
        {
            float weight = strength > 0 ? Math.Min(1, strength) : 0;
            Gesture(LandClip + (int)(weight * (LandTakes - 1) + .5f));
        }
        void Gesture(int clip)
        {
            lock (gate)
            {
                if (stopped || level == 0 || !enabled) return;
                Start(clip, 0);
            }
        }

        void Start(int clip, int delay)
        {
            // Independent circular pools bound latency during overlapping keystrokes.
            int slot;
            if (clip < MouseBase) { slot = nextKey; nextKey = (nextKey + 1) % KeyVoices; }
            else if (clip < LiftClip) { slot = KeyVoices + nextMouse; nextMouse = (nextMouse + 1) % (DragVoice - KeyVoices); }
            else
            {
                // Keep lift and landing independent. On rapid re-grabs fade the
                // previous copy over one block instead of cutting at a nonzero sample.
                slot = DragVoice + (clip == LiftClip ? 0 : 1);
                if (active[slot].Position > 0) active[slot + 2] = active[slot];
            }
            active[slot] = new Voice { Clip = clip, Position = -delay, Started = Stopwatch.GetTimestamp() };
            wake.Set();
        }

        // Fixed-format embedded banks: mono PCM, 16 bit, 44.1 kHz, 44-byte WAV header.
        void LoadBank(string name, int offset, int count, int length)
        {
            using (var stream = typeof(InputAudio).Assembly.GetManifestResourceStream(name + ".wav"))
            {
                if (stream == null || stream.Length != 44 + count * length * 2) return;
                using (var reader = new BinaryReader(stream))
                {
                    stream.Position = 20;
                    if (reader.ReadUInt16() != 1 || reader.ReadUInt16() != 1 || reader.ReadUInt32() != Rate) return;
                    stream.Position = 34;
                    if (reader.ReadUInt16() != 16 || reader.ReadUInt32() != 0x61746164 ||
                        reader.ReadUInt32() != count * length * 2) return;
                    for (int i = 0; i < count; i++)
                    {
                        byte[] bytes = reader.ReadBytes(length * 2);
                        var samples = new short[length];
                        Buffer.BlockCopy(bytes, 0, samples, 0, bytes.Length);
                        clips[offset + i] = samples;
                    }
                }
            }
        }
        void LoadClips()
        {
            for (int tone = 0; tone < 4; tone++)
            {
                LoadBank("keys." + keyboard[tone], tone * KeyTakes, KeyTakes, 18 * Frames);
                LoadBank("mouse." + mouse[tone], MouseBase + tone * MouseTakes, MouseTakes, 6 * Frames);
            }
            clips[LiftClip] = MakeGesture(true, 0);
            for (int i = 0; i < LandTakes; i++)
                clips[LandClip + i] = MakeGesture(false, i / (LandTakes - 1.0));
        }

        // A small suction pop on release and a damped cushion on contact.
        // Generate these once on the audio thread, never in a mouse callback.
        static short[] MakeGesture(bool lift, double weight)
        {
            var noise = new Random(lift ? 7487 : 1931);
            var x = new double[(lift ? 12 : 15) * Frames];
            double low = 0, mid = 0, soft = 0, phase = 0, energy = 0, peak = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double t = i / (double)Rate;
                // Two low-pass stages roll off the hiss above the felt rustle.
                mid += (lift ? .21 : .15) * (2 * noise.NextDouble() - 1 - mid);
                soft += .18 * (mid - soft);
                low += .039 * (soft - low);
                double cloth = soft - low;
                double hz = lift ? 685 - 425 * Math.Exp(-t / .037)
                                 : 127 - 14 * weight + 107 * Math.Exp(-t / .019);
                phase += 2 * Math.PI * hz / Rate;
                double body = Math.Sin(phase) + .31 * Math.Sin(1.79 * phase + .32) * Math.Exp(-t / .019);
                double air = lift ? 3.4 * Math.Min(1, t / .017) * Math.Exp(-t / .039)
                                  : 4.2 * Math.Exp(-t / .023);
                double edge = Math.Min(1, t / .004) * Math.Min(1, (x.Length - 1 - i) / (.009 * Rate));
                x[i] = edge * (body * Math.Exp(-t / (lift ? .021 : .028 + .005 * weight)) + air * cloth);
                energy += x[i] * x[i];
                peak = Math.Max(peak, Math.Abs(x[i]));
            }
            // Match integrated energy to a single key tap, with a gentler peak.
            double rms100 = lift ? 870 : 890 + 300 * weight;
            double scale = Math.Min(6000 / peak, rms100 * Math.Sqrt((Rate / 10.0) / energy));
            var pcm = new short[x.Length];
            for (int i = 0; i < x.Length; i++) pcm[i] = (short)Math.Round(x[i] * scale);
            return pcm;
        }

        // Mix one 10 ms block. Also used by offline tests without opening a device.
        internal bool Mix(short[] pcm) { return Mix(pcm, revision); }
        bool Mix(short[] pcm, int epoch)
        {
            lock (gate)
            {
                if (stopped || epoch != revision) return false;
                Array.Clear(sum, 0, Frames);
                bool playing = false;
                long limit = Stopwatch.GetTimestamp() - Stopwatch.Frequency / 4;
                for (int i = 0; i < Voices; i++)
                {
                    if (active[i].Started == 0) continue;
                    var clip = clips[active[i].Clip];
                    int p = active[i].Position;
                    if (clip == null || (p == 0 && active[i].Started < limit))
                    {
                        active[i] = new Voice();
                        continue;
                    }
                    playing = true;
                    if (i >= DragVoice + 2)
                    {
                        for (int j = 0; j < Frames; j++) sum[j] += clip[p + j] * (Frames - 1 - j) / Frames;
                        active[i] = new Voice();
                        continue;
                    }
                    if (p >= 0)
                        for (int j = 0; j < Frames; j++) sum[j] += clip[p + j];
                    active[i].Position += Frames;
                    if (active[i].Position >= clip.Length) active[i] = new Voice();
                }
                if (!playing) { mixing = false; return false; }
                if (!mixing) gain = level; // Preserve the attack of the first tap.
                mixing = true;
                float step = (level - gain) / Frames;
                for (int j = 0; j < Frames; j++)
                {
                    gain += step;
                    float value = gain * sum[j];
                    float extra = Math.Abs(value) - 23000;
                    if (extra > 0) value = Math.Sign(value) * (23000 + 9600 * extra / (9600 + extra));
                    pcm[j] = (short)value;
                }
                gain = level;
                return true;
            }
        }

        void Run()
        {
            try
            {
                LoadClips();
                var pcm = new short[Frames];
                while (!stopped)
                {
                    int epoch = revision;
                    if (!Mix(pcm, epoch)) { wake.WaitOne(); continue; }
                    using (var output = new Output())
                    {
                        if (!output.Open(wake) || (!stopped && revision == epoch && !output.Queue(pcm)))
                        {
                            Clear();
                            if (!stopped) Thread.Sleep(150);
                            continue;
                        }
                        while (!stopped && epoch == revision)
                        {
                            output.Retire();
                            bool ok = true;
                            while (output.Count < Buffers && Mix(pcm, epoch))
                                if (!output.Queue(pcm)) { ok = false; break; }
                            if (!ok || stopped || epoch != revision) break;
                            if (!wake.WaitOne(output.Count == 0 ? 30000 : 500)) break;
                        }
                    }
                }
            }
            catch (Exception) { /* Missing audio hardware must not stop animation. */ }
            finally { lock (gate) { stopped = true; wake.Dispose(); } }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (stopped) return;
                stopped = true;
                if (worker == null) { wake.Dispose(); return; }
                wake.Set();
            }
            worker.Join(250);
        }

        sealed class Output : IDisposable
        {
            [StructLayout(LayoutKind.Sequential, Pack = 2)]
            struct Format
            {
                public ushort tag, channels;
                public uint rate, bytesPerSecond;
                public ushort align, bits, extra;
            }

            [StructLayout(LayoutKind.Sequential)]
            struct Header
            {
                public IntPtr data;
                public uint length, recorded;
                public IntPtr user;
                public uint flags, loops;
                public IntPtr next, reserved;
            }

            [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr dev, uint id, ref Format f, IntPtr callback, IntPtr instance, uint flags);
            [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr dev, IntPtr hdr, int size);
            [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr dev, IntPtr hdr, int size);
            [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr dev, IntPtr hdr, int size);
            [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr dev);
            [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr dev);

            static readonly int headerSize = Marshal.SizeOf(typeof(Header));
            static readonly int flagOffset = Marshal.OffsetOf(typeof(Header), "flags").ToInt32();
            readonly IntPtr[] headers = new IntPtr[Buffers];
            IntPtr device;
            int next, prepared;
            internal int Count { get; private set; }

            internal bool Open(AutoResetEvent ready)
            {
                var f = new Format { tag = 1, channels = 1, rate = Rate, bytesPerSecond = Rate * 2, align = 2, bits = 16 };
                // WAVE_MAPPER and CALLBACK_EVENT. The driver signals the same event as the producer.
                if (waveOutOpen(out device, uint.MaxValue, ref f, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000) != 0)
                {
                    device = IntPtr.Zero;
                    return false;
                }
                for (int i = 0; i < Buffers; i++)
                {
                    IntPtr ptr = headers[i] = Marshal.AllocHGlobal(headerSize + Frames * 2);
                    var h = new Header { data = IntPtr.Add(ptr, headerSize), length = Frames * 2 };
                    Marshal.StructureToPtr(h, ptr, false);
                    if (waveOutPrepareHeader(device, ptr, headerSize) != 0) return false;
                    prepared++;
                }
                return true;
            }

            internal void Retire()
            {
                while (Count > 0 && (Marshal.ReadInt32(headers[(next + Buffers - Count) % Buffers], flagOffset) & 1) != 0)
                    Count--; // WHDR_DONE
            }

            internal bool Queue(short[] data)
            {
                IntPtr ptr = headers[next];
                Marshal.Copy(data, 0, IntPtr.Add(ptr, headerSize), Frames);
                if (waveOutWrite(device, ptr, headerSize) != 0) return false;
                next = (next + 1) % Buffers;
                Count++;
                return true;
            }

            public void Dispose()
            {
                if (device == IntPtr.Zero) return;
                waveOutReset(device);
                for (int i = 0; i < prepared; i++) waveOutUnprepareHeader(device, headers[i], headerSize);
                if (waveOutClose(device) == 0)
                    foreach (IntPtr ptr in headers) if (ptr != IntPtr.Zero) Marshal.FreeHGlobal(ptr);
                device = IntPtr.Zero;
            }
        }
    }
}
