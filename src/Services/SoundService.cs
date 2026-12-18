using System;
using System.IO;
using System.Media;

namespace BreakReminder.Services
{
    /// <summary>
    /// Synthesizes gentle, pleasant chime tones in-memory (no external audio files required).
    /// </summary>
    public static class SoundService
    {
        private static readonly object PlayLock = new object();
        private static SoundPlayer _reminderPlayer;
        private static SoundPlayer _completePlayer;

        public static void PlayReminderChime()
        {
            try
            {
                lock (PlayLock)
                {
                    if (_reminderPlayer == null)
                    {
                        // Soft three-note ascending chime (C5 -> E5 -> G5 gentle arpeggio)
                        byte[] wav = BuildChimeWav(new double[] { 523.25, 659.25, 783.99 }, 0.14, 0.55, 0.22);
                        _reminderPlayer = CreateLoadedPlayer(wav);
                    }
                    _reminderPlayer.Play();
                }
            }
            catch
            {
                try { SystemSounds.Asterisk.Play(); } catch { }
            }
        }

        public static void PlayCompleteChime()
        {
            try
            {
                lock (PlayLock)
                {
                    if (_completePlayer == null)
                    {
                        // Warm uplifting completion chime (G5 -> C6)
                        byte[] wav = BuildChimeWav(new double[] { 783.99, 1046.50 }, 0.16, 0.60, 0.20);
                        _completePlayer = CreateLoadedPlayer(wav);
                    }
                    _completePlayer.Play();
                }
            }
            catch
            {
                try { SystemSounds.Asterisk.Play(); } catch { }
            }
        }

        private static SoundPlayer CreateLoadedPlayer(byte[] wavBytes)
        {
            using (MemoryStream ms = new MemoryStream(wavBytes))
            {
                SoundPlayer player = new SoundPlayer(ms);
                player.Load();
                return player;
            }
        }

        private static byte[] BuildChimeWav(double[] frequencies, double noteSpacingSec, double noteDecaySec, double volume)
        {
            int sampleRate = 22050;
            double totalSeconds = (frequencies.Length - 1) * noteSpacingSec + noteDecaySec + 0.05;
            int totalSamples = (int)(sampleRate * totalSeconds);
            double[] mix = new double[totalSamples];

            for (int n = 0; n < frequencies.Length; n++)
            {
                double freq = frequencies[n];
                int startSample = (int)(n * noteSpacingSec * sampleRate);
                int noteSamples = (int)(noteDecaySec * sampleRate);

                for (int i = 0; i < noteSamples; i++)
                {
                    int idx = startSample + i;
                    if (idx >= totalSamples) break;

                    double t = (double)i / sampleRate;
                    // Smooth attack (15ms) and exponential decay
                    double attack = t < 0.015 ? (t / 0.015) : 1.0;
                    double env = attack * Math.Exp(-t * 5.2);

                    // Fundamental + soft 2nd harmonic for warm bell timbre
                    double wave = Math.Sin(2.0 * Math.PI * freq * t) * 0.78
                                + Math.Sin(2.0 * Math.PI * freq * 2.0 * t) * 0.16
                                + Math.Sin(2.0 * Math.PI * freq * 3.0 * t) * 0.06;

                    mix[idx] += wave * env * volume;
                }
            }

            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                int byteRate = sampleRate * 2;
                int dataBytes = totalSamples * 2;

                // RIFF header
                bw.Write(new char[] { 'R', 'I', 'F', 'F' });
                bw.Write(36 + dataBytes);
                bw.Write(new char[] { 'W', 'A', 'V', 'E' });

                // fmt chunk
                bw.Write(new char[] { 'f', 'm', 't', ' ' });
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // Mono
                bw.Write(sampleRate);
                bw.Write(byteRate);
                bw.Write((short)2); // Block align
                bw.Write((short)16); // Bits per sample

                // data chunk
                bw.Write(new char[] { 'd', 'a', 't', 'a' });
                bw.Write(dataBytes);

                for (int i = 0; i < totalSamples; i++)
                {
                    double clamped = mix[i];
                    if (clamped > 0.95) clamped = 0.95;
                    if (clamped < -0.95) clamped = -0.95;
                    short sample = (short)(clamped * 32767.0);
                    bw.Write(sample);
                }

                bw.Flush();
                return ms.ToArray();
            }
        }
    }
}
