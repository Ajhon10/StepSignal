using System;
using System.IO;
using System.Text;

namespace StepSignal
{
    internal sealed class Preferences
    {
        internal Mix Sound = Mix.Presets[1];
        internal string SourceId = "", OutputId = "";

        internal static string Location => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "StepSignal", "settings.txt");

        internal static Preferences Read(string path)
        {
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > 8192) return new Preferences();
                var lines = File.ReadAllLines(path, Encoding.UTF8);
                if (lines.Length == 7 && lines[0] == "StepSignal/1" &&
                    int.TryParse(lines[1], out int steps) && int.TryParse(lines[2], out int wind) &&
                    int.TryParse(lines[3], out int peaks) && int.TryParse(lines[4], out int volume) &&
                    steps >= 0 && steps <= 100 && wind >= 0 && wind <= 100 &&
                    peaks >= 0 && peaks <= 100 && volume >= 0 && volume <= 100)
                    return new Preferences { Sound = new Mix(steps, wind, peaks, volume),
                        SourceId = lines[5], OutputId = lines[6] };
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return new Preferences();
        }

        internal bool Save(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllLines(path + ".tmp", new[] { "StepSignal/1", Sound.Steps.ToString(),
                    Sound.Wind.ToString(), Sound.Peaks.ToString(), Sound.Volume.ToString(),
                    SourceId ?? "", OutputId ?? "" }, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
                else File.Move(path + ".tmp", path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
