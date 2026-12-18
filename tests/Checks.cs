using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using StepSignal;

internal static partial class Checks
{
    static int passed;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("Failed: " + name);
        Console.WriteLine("OK   " + name);
        passed++;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            SoundTests();
            OtherTests();
            ViewTests();
            if (args.Contains("--devices")) Devices();
            Console.WriteLine(passed + " checks passed.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    static partial void ViewTests();

    static double Measure(Mix m, double hz, int rate, double level = 0.01)
    {
        var proc = new Processor(rate, m);
        var block = new float[rate];
        for (int i = 0; i < rate / 2; i++)
        {
            block[2 * i] = (float)(level * Math.Sin(2 * Math.PI * i * hz / rate));
            block[2 * i + 1] = block[2 * i] * 0.25f;
        }
        proc.Apply(block, rate / 2, m);
        double power = 0;
        for (int i = rate / 2; i < rate; i += 2)
        {
            if (Math.Abs(block[i] * .25 - block[i + 1]) > 0.000001) throw new Exception("Stereo shifted");
            power += block[i] * block[i];
        }
        return 10 * Math.Log10(power * 8 / rate / (level * level));
    }

    static void SoundTests()
    {
        var m = new Mix(80, 65, 60, 100);
        var bands = new Filter[5];
        foreach (int rate in new[] { 32000, 44100, 48000, 96000, 192000 })
        {
            Filter.Configure(bands, rate, 80, 65);
            double low = Measure(m, 60, rate), high = Measure(m, 2352, rate);
            Check(low < -9.9 && high > 5 && Math.Abs(low - bands.Sum(b => b.GainDb(60, rate))) < .02 &&
                Math.Abs(high - bands.Sum(b => b.GainDb(2352, rate))) < .02,
                rate + " Hz | rumble " + low.ToString("F2") + " dB, detail +" + high.ToString("F2") + " dB, plot and stereo match");
        }
        Check(Math.Abs(Measure(new Mix(100, 100, 100, 100, true), 60, 48000)) < .001, "Bypass is flat at low level");
        Check(Measure(m, 2352, 48000, .6) < Measure(new Mix(80, 65, 0, 100), 2352, 48000, .6) - 2, "Loud peak reduction");
        var clip = FieldTest.Load();
        Check(clip.Length == 768000 && clip.Max() > .05f, "Embedded stereo fixture");
        var proc = new Processor(48000, m);
        var sw = Stopwatch.StartNew();
        proc.Apply(clip, clip.Length / 2, m);
        Console.WriteLine("8 seconds of stereo processing in " + sw.ElapsedMilliseconds + " ms");
        Check(clip.All(v => Math.Abs(v) <= .841f) && clip.Max() > .05f, "Demo signal passes");
        var moving = new Processor(48000, m);
        var rng = new Random(17);
        for (int j = 0; j < 1000; j++)
        {
            var next = new Mix(rng.Next(101), rng.Next(101), rng.Next(101), rng.Next(101), j % 5 == 0);
            var packet = new float[960];
            for (int k = 0; k < packet.Length; k++) packet[k] = (float)(rng.NextDouble() * 4 - 2);
            moving.Apply(packet, 480, next);
            if (packet.Any(v => float.IsNaN(v) || Math.Abs(v) > .84001f))
                throw new InvalidOperationException("Bad sample on mix change");
        }
        Check(true, "Rapid tuning, bypass and level changes stay bounded");
        float[] burst = new float[48000];
        for (int i = 0; i < 1500; i += 2) burst[i] = i == 0 ? float.NaN : i == 2 ? float.PositiveInfinity : 6;
        proc = new Processor(48000, m);
        proc.Apply(burst, burst.Length / 2, new Mix(100, 100, 0, 100));
        Check(burst.All(v => Math.Abs(v) <= .84001f) && burst.Where((x, i) => i % 2 == 1).All(v => v == 0),
            "Bad samples contained, no channel leak or digital overshoot");
        var silent = new Mix(0, 0, 0, 0);
        new Processor(48000, silent).Apply(clip, clip.Length / 2, silent);
        Check(clip.All(v => v == 0), "Zero volume is silent");
    }

    static void OtherTests()
    {
        var q = new AudioQueue(3);
        var data = new float[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var read = new float[6];
        q.Add(data, 2); q.Take(read, 1); q.Add(data, 2);
        Check(q.Take(read, 3) == 3 && read.SequenceEqual(new float[] {3,4,1,2,3,4}), "Queue wrap preserves channel pairs");
        q.Add(data, 4);
        Check(q.Take(read, 3) == 3 && read.SequenceEqual(data.Skip(2)), "Oldest frames dropped on stalls");
        var device = new Device("a", "A", false);
        bool blocked = false;
        try { new Engine(device, device, Mix.Presets[0]); }
        catch (ArgumentException) { blocked = true; }
        Check(blocked, "Same endpoint refused");
        var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-settings.txt");
        File.WriteAllText(path, "bad input");
        Check(Preferences.Read(path).Sound.PresetIndex == 1, "Invalid preferences recover");
        var preferences = new Preferences { Sound = new Mix(50, 63, 90, 28, true), SourceId = "source", OutputId = "sink" };
        Check(preferences.Save(path), "Settings saved");
        var saved = Preferences.Read(path);
        Check(saved.Sound.Volume == 28 && saved.Sound.Peaks == 90 && saved.SourceId == "source" && !saved.Sound.Bypass,
            "Only persistent settings restored");
    }

    static void Devices()
    {
        var list = Wasapi.List();
        Console.WriteLine("Active playback devices: " + list.Count);
        var sink = list.FirstOrDefault(d => d.Headphones) ?? list.FirstOrDefault(d => d.Default);
        var source = list.FirstOrDefault(d => d != sink && !d.Default) ?? list.FirstOrDefault(d => d != sink);
        Check(sink != null, "Output enumerated");
        var mute = new Mix(80, 65, 60, 0);
        using (var preview = new Engine(null, sink, mute))
        {
            preview.Start();
            Check(SpinWait.SpinUntil(() => preview.HasSignal || preview.Done, 3000) && preview.HasSignal &&
                preview.Left == 0 && preview.Right == 0, "Silent preview through real output " + preview.Error);
            preview.Cancel();
            Check(SpinWait.SpinUntil(() => preview.Done, 2000), "Preview cancellation");
        }
        Check(source != null, "Second playback device enumerated");
        using (var gone = new Engine(null, new Device("missing-device", "Disconnected", false), mute))
        {
            gone.Start();
            Check(SpinWait.SpinUntil(() => gone.Done, 3000) && gone.Error != null, "Missing output fails without rerouting");
        }
        using (var complete = new Engine(null, sink, mute))
        {
            complete.Start();
            Check(SpinWait.SpinUntil(() => complete.Done, 12000) && complete.FramesSent == 8 * FieldTest.Rate &&
                complete.Error == null && complete.Left == 0 && complete.Right == 0, "Full silent 8-second preview");
        }
        using (var route = new Engine(source, sink, mute))
        using (var silence = new StreamPort(source, false))
        {
            route.Start();
            silence.Start();
            var zeros = new float[48000];
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 10000 && !route.Done)
            {
                silence.Ready.WaitOne(50);
                int frames = silence.Writable;
                if (frames > 0) silence.Write(zeros, frames);
            }
            route.Cancel();
            Check(SpinWait.SpinUntil(() => route.Done, 2000) && route.Error == null && route.Rate > 0 &&
                route.Left == 0 && route.Right == 0 && route.FramesSent > 9 * route.Rate, "Silent loopback to distinct output, " +
                route.FramesSent + " frames " + route.Error);
        }
    }
}
