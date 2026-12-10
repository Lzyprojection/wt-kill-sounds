using System;
using System.Globalization;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace WtKillSounds
{
    /// <summary>
    /// Quick probe for the NAudio pitch renderer: decodes a source file with
    /// Media Foundation, renders the six streak levels as WAV and prints the
    /// resulting durations. Compiled by dev/probe-pitch.ps1.
    /// </summary>
    internal static class PitchProbe
    {
        private static void Main(string[] args)
        {
            try
            {
                Run(args);
            }
            catch (Exception error)
            {
                Console.WriteLine("FAILED " + error.GetType().FullName);
                Console.WriteLine(error.Message);
                Console.WriteLine(error.StackTrace);
            }
        }

        private static void Run(string[] args)
        {
            string source = args[0];
            string output = args[1];
            Directory.CreateDirectory(output);

            using (MediaFoundationReader reader = new MediaFoundationReader(source))
            {
                Console.WriteLine("source=" + reader.WaveFormat.SampleRate + "Hz ch=" + reader.WaveFormat.Channels +
                                  " dur=" + reader.TotalTime.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture));
                for (int level = 1; level <= 6; level++)
                {
                    reader.Position = 0;
                    SmbPitchShiftingSampleProvider shifter =
                        new SmbPitchShiftingSampleProvider(reader.ToSampleProvider());
                    shifter.PitchFactor = (float)Math.Pow(2.0, level * 2.0 / 12.0);
                    string path = Path.Combine(output, "p" + level.ToString(CultureInfo.InvariantCulture) + ".wav");
                    WaveFileWriter.CreateWaveFile16(path, shifter);
                    using (WaveFileReader check = new WaveFileReader(path))
                    {
                        Console.WriteLine("p" + level + " -> " + check.TotalTime.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture) +
                                          " s, " + (new FileInfo(path)).Length + " bytes");
                    }
                }
            }
        }
    }
}
