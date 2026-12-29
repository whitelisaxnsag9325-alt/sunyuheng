using System;
using System.Collections.Generic;

namespace Bwaa
{
    // Offline PCM checks. Never open an audio endpoint or inject input.
    internal static class AudioTests
    {
        static int checks;
        static readonly short[] block = new short[441];
        static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
            checks++;
        }
        static long Render(InputAudio audio, int blocks)
        {
            long energy = 0;
            int count = 0;
            while (audio.Mix(block))
            {
                if (++count > 24) throw new InvalidOperationException("Unexpected loop.");
                foreach (int v in block) energy += (long)v * v;
            }
            Check(count == blocks && (energy > 0) == (blocks > 0), "Unexpected PCM length or silence.");
            return energy;
        }
        static void Banks()
        {
            var keySounds = new HashSet<long>();
            var mouseSounds = new HashSet<long>();
            using (var audio = new InputAudio(true))
            {
                for (int tone = 0; tone < 4; tone++)
                {
                    audio.Configure(80, false, true, tone, tone);
                    Render(audio, 0);
                    foreach (int vk in new[] { 65, 32, 13, 8 })
                        for (int take = 0; take < (vk == 65 ? 20 : 4); take++)
                        {
                            audio.Key(vk);
                            keySounds.Add(Render(audio, 18));
                        }
                    foreach (bool right in new[] { false, true })
                        for (int take = 0; take < 4; take++)
                        {
                            audio.Button(right, true);
                            mouseSounds.Add(Render(audio, 6));
                            audio.Button(right, true); // Repeat while held.
                            Render(audio, 0);
                            audio.Button(right, false);
                            mouseSounds.Add(Render(audio, 6));
                        }
                    audio.PreviewKey();
                    Render(audio, 18);
                    audio.PreviewMouse();
                    Render(audio, 16);
                }
            }
            Check(keySounds.Count == 128 && mouseSounds.Count == 64, "Missing or repeated clip.");
            Check(InputAudio.Credits.Contains("CC BY 4.0") && InputAudio.Credits.Contains("UberBosser"),
                  "Missing recording credits.");
        }
        static void Switches()
        {
            using (var audio = new InputAudio(true))
            {
                audio.Configure(40, false, true, 0, 1);
                audio.Button(false, true);
                audio.Button(true, true);
                audio.Button(true, false);
                Render(audio, 7);
                audio.Button(false, false);
                Render(audio, 6);
                audio.Button(false, false);
                Render(audio, 0);

                audio.Button(false, true);
                audio.Key(65);
                audio.Clear();
                audio.Button(false, false);
                Render(audio, 0);
                audio.Key(66);
                audio.Configure(40, false, false, 1, 2);
                audio.Key(67);
                audio.Button(true, true);
                Render(audio, 0);
                audio.PreviewKey();
                audio.PreviewMouse();
                Render(audio, 18);

                foreach (bool mute in new[] { true, false })
                {
                    audio.Configure(40, false, true, 1, 2);
                    audio.Key(65);
                    audio.Button(false, true);
                    audio.Configure(mute ? 40 : 0, mute, true, 1, 2);
                    audio.Key(66);
                    audio.Button(true, true);
                    audio.PreviewMouse();
                    audio.PreviewKey();
                    Render(audio, 0);
                    audio.Configure(40, false, true, 1, 2);
                    audio.Button(false, false);
                    audio.Button(true, false);
                    Render(audio, 0);
                }
                audio.Configure(20, false, true, 0, 0);
                Render(audio, 0);
                audio.PreviewMouse();
                long low = Render(audio, 16);
                audio.Configure(40, false, true, 0, 0);
                Render(audio, 0);
                audio.PreviewMouse();
                long high = Render(audio, 16);
                Check(high > low * 3.9 && high < low * 4.1, "Volume scaling.");
                for (int i = 0; i < 500; i++) audio.Key(65);
                Render(audio, 18);
            }
        }
        static void Main()
        {
            Banks();
            Switches();
            Console.WriteLine("Audio: {0} offline checks passed (128 key and 64 mouse samples).", checks);
        }
    }
}
