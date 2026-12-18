using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace StepSignal
{
    // Cap queued audio at 40 ms. After a stall, prefer the newest frames.
    internal sealed class AudioQueue
    {
        readonly float[] data;
        int head;
        internal int Count { get; private set; }
        internal AudioQueue(int frames) { data = new float[frames * 2]; }

        internal void Add(float[] block, int frames)
        {
            int size = data.Length / 2;
            int keep = Math.Min(frames, size);
            int offset = frames - keep;
            int drop = Math.Max(0, Count + keep - size);
            head = (head + drop) % size;
            Count -= drop;
            int tail = (head + Count) % size;
            int first = Math.Min(keep, size - tail);
            Array.Copy(block, offset * 2, data, tail * 2, first * 2);
            Array.Copy(block, (offset + first) * 2, data, 0, (keep - first) * 2);
            Count += keep;
        }

        internal int Take(float[] block, int frames)
        {
            int take = Math.Min(Count, frames);
            int size = data.Length / 2;
            int first = Math.Min(take, size - head);
            Array.Copy(data, head * 2, block, 0, first * 2);
            Array.Copy(data, 0, block, first * 2, (take - first) * 2);
            head = (head + take) % size;
            Count -= take;
            return take;
        }
    }

    internal sealed class Engine : IDisposable
    {
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly Thread worker;
        readonly Device source, output;
        internal volatile Mix Settings;
        internal volatile float Left, Right;
        internal volatile int Rate;
        internal long FramesSent { get; private set; }
        internal volatile bool Done;
        internal string Error { get; private set; }
        internal bool Preview => source == null;
        int lastSignal = unchecked(Environment.TickCount - 2000);
        internal bool HasSignal => unchecked(Environment.TickCount - Volatile.Read(ref lastSignal)) < 1400;

        internal Engine(Device source, Device output, Mix settings)
        {
            if (output == null) throw new ArgumentException("Choose your headphones.");
            if (source != null && string.Equals(source.Id, output.Id, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose two different devices to prevent an audio feedback loop.");
            this.source = source; this.output = output; Settings = settings;
            worker = new Thread(Run) { IsBackground = true, Name = "StepSignal audio", Priority = ThreadPriority.AboveNormal };
            worker.SetApartmentState(ApartmentState.MTA);
        }

        internal void Start() => worker.Start();
        internal void Cancel() => stop.Set();
        public void Dispose()
        {
            Cancel();
            if (worker.IsAlive && !worker.Join(1200)) return;
            stop.Dispose();
        }

        void Run()
        {
            try
            {
                float[] clip = Preview ? FieldTest.Load() : null;
                using (var input = Preview ? null : new StreamPort(source, true))
                using (var sink = new StreamPort(output, false, input?.Rate ?? FieldTest.Rate))
                {
                    Pump(input, sink, clip);
                }
            }
            catch (InvalidOperationException e) { Error = e.Message; }
            catch (COMException e)
            {
                Error = "Audio device unavailable. Refresh devices or try 48 kHz stereo. Windows " + e.HResult.ToString("X8");
            }
            catch (Exception e) { Error = "Audio stopped. Check both devices and retry. " + e.GetType().Name; }
            finally { Done = true; }
        }

        void Pump(StreamPort input, StreamPort sink, float[] clip)
        {
            int rate = sink.Rate;
            var processor = new Processor(rate, Settings);
            var block = new float[rate / 4];
            var queue = new AudioQueue(rate / 25);
            var events = Preview ? new WaitHandle[] { stop, sink.Ready } :
                                   new WaitHandle[] { stop, sink.Ready, input.Ready };
            int position = 0;
            bool primed = false;
            var waiting = Stopwatch.StartNew();
            input?.Start();
            sink.Start();
            Rate = rate;
            while (WaitHandle.WaitAny(events, 250) != 0)
            {
                int writable = sink.Writable;
                int count;
                if (Preview)
                {
                    if (position >= clip.Length)
                    {
                        if (sink.Padding == 0) return;
                        continue;
                    }
                    if (writable <= 0) continue;
                    count = Math.Min(writable, (clip.Length - position) / 2);
                    Array.Copy(clip, position, block, 0, count * 2);
                    position += count * 2;
                }
                else
                {
                    // Drain whole capture packets even when the headphone buffer is full.
                    for (int i = 0; i < 16; i++)
                    {
                        int received = input.Read(block);
                        if (received == 0) break;
                        if (queue.Count == 0) waiting.Restart();
                        queue.Add(block, received);
                    }
                    if (queue.Count == 0)
                    {
                        if (sink.Padding == 0) { primed = false; Left = Right = 0; }
                        continue;
                    }
                    if (writable <= 0) continue;
                    // A short lead absorbs the phase difference between the two device clocks.
                    if (!primed && queue.Count < rate * 15 / 1000 && waiting.ElapsedMilliseconds < 15) continue;
                    primed = true;
                    count = queue.Take(block, writable);
                }

                float raw = 0;
                for (int i = 0; i < count * 2; i++) raw = Math.Max(raw, Math.Abs(block[i]));
                if (raw > 0.00001f) Volatile.Write(ref lastSignal, Environment.TickCount);
                processor.Apply(block, count, Settings);
                sink.Write(block, count);
                FramesSent += count;
                float l = 0, r = 0;
                for (int i = 0; i < count * 2; i += 2)
                {
                    l = Math.Max(l, Math.Abs(block[i]));
                    r = Math.Max(r, Math.Abs(block[i + 1]));
                }
                float fade = (float)Math.Exp(-count / (0.18 * rate));
                Left = Math.Max(l, Left * fade);
                Right = Math.Max(r, Right * fade);
            }
        }
    }
}
