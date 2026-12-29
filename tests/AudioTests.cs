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
                audio.Lift();
                audio.Land(.5f);
                audio.Clear();
                audio.Button(false, false);
                Render(audio, 0);
                audio.Key(66);
                audio.Lift();
                audio.Configure(40, false, false, 1, 2);
                audio.Key(67);
                audio.Button(true, true);
                audio.Lift();
                audio.Land(1);
                Render(audio, 0);
                audio.PreviewKey();
                audio.PreviewMouse();
                Render(audio, 18);

                foreach (bool mute in new[] { true, false })
                {
                    audio.Configure(40, false, true, 1, 2);
                    audio.Key(65);
                    audio.Button(false, true);
                    audio.Land(1);
                    audio.Configure(mute ? 40 : 0, mute, true, 1, 2);
                    audio.Key(66);
                    audio.Button(true, true);
                    audio.Lift();
                    audio.Land(1);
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
        static long GestureClip(InputAudio audio, int blocks, string name)
        {
            int count = 0, last = 0, peak = 0, steepest = 0;
            long energy = 0;
            while (audio.Mix(block))
            {
                if (++count > blocks) throw new InvalidOperationException(name + " overran its tail.");
                if (count == 1) Check(block[0] == 0, name + " starts abruptly.");
                foreach (int v in block)
                {
                    peak = Math.Max(peak, Math.Abs(v));
                    steepest = Math.Max(steepest, Math.Abs(v - last));
                    energy += (long)v * v;
                    last = v;
                }
            }
            Check(count == blocks && last == 0, name + " duration or tail.");
            Check(peak > 2500 && peak <= 6000 && steepest < 1100, name + " peak or sharp edge.");
            Console.WriteLine("{0}: {1} ms, peak={2}, maxStep={3}, RMS100={4:F0}",
                              name, count * 10, peak, steepest, Math.Sqrt(energy / 4410.0));
            return energy;
        }
        static void DragSounds()
        {
            using (var audio = new InputAudio(true))
            {
                audio.Configure(100, false, true, 0, 0);
                audio.Key('A');
                long key = Render(audio, 18);
                audio.Button(false, true);
                long click = Render(audio, 6);
                audio.Button(false, false);
                click += Render(audio, 6);
                audio.Lift();
                long lift = GestureClip(audio, 12, "Lift");
                long soft = 0, hard = 0;
                for (int i = 0; i <= 4; i++)
                {
                    audio.Land(i / 4f);
                    long energy = GestureClip(audio, 15, "Land " + i);
                    Check(energy > hard, "Landing strength must increase energy.");
                    if (i == 0) soft = energy;
                    hard = energy;
                }
                Check(lift > click * .7 && lift < key * 1.5 && soft > key * .5 && hard < key * 2 &&
                      hard < soft * 2, "Gesture energy out of balance with keyboard and mouse.");
                audio.Land(-1);
                Check(Render(audio, 15) == soft, "Negative landing strength.");
                audio.Land(2);
                Check(Render(audio, 15) == hard, "Excess landing strength.");
                audio.Configure(20, false, true, 3, 2);
                audio.Lift();
                long quiet = Render(audio, 12);
                Check(quiet * 25 > lift * .98 && quiet * 25 < lift * 1.02, "Lift volume scaling.");
                audio.Land(1);
                quiet = Render(audio, 15);
                Check(quiet * 25 > hard * .98 && quiet * 25 < hard * 1.02, "Landing volume scaling.");

                audio.Configure(100, false, true, 0, 0);
                audio.PreviewMouse();
                for (int i = 0; i < 500; i++) audio.Lift();
                Render(audio, 16); // The delayed mouse release must survive.
                int last = 0, steepest = 0, peak = 0;
                for (int i = 0; i < 40; i++)
                {
                    if ((i & 1) == 0) audio.Lift(); else audio.Land(1);
                    if (!audio.Mix(block)) throw new InvalidOperationException("Lost overlapping gesture.");
                    foreach (int v in block)
                    {
                        peak = Math.Max(peak, Math.Abs(v));
                        steepest = Math.Max(steepest, Math.Abs(v - last));
                        last = v;
                    }
                }
                Check(peak > 0 && peak < 16000 && steepest < 2200, "Rapid drag click or overload.");
                Render(audio, 14);
                audio.Land(1);
                Check(audio.Mix(block), "Missing first landing block.");
                audio.Land(0);
                audio.Lift();
                audio.Clear(); // Also discard the short overlap fade.
                Render(audio, 0);
            }
        }
        static void Main()
        {
            Banks();
            Switches();
            DragSounds();
            Console.WriteLine("Audio: {0} offline checks passed (128 key, 64 mouse and 6 drag sounds).", checks);
        }
    }
}
