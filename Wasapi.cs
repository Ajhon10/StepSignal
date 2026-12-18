using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace StepSignal
{
    internal sealed class Device
    {
        internal readonly string Id;
        internal readonly bool Default;
        public string Name { get; }
        public override string ToString() => Name;
        internal Device(string id, string name, bool isDefault)
        {
            Id = id; Name = name; Default = isDefault;
        }
        internal bool Cable => Name.IndexOf("CABLE Input", StringComparison.OrdinalIgnoreCase) >= 0;
        internal bool Headphones => Name.IndexOf("Headphone", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    // Core Audio bindings. Method order follows mmdeviceapi.h and audioclient.h.
    internal static class Wasapi
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        internal class Enumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IDevices
        {
            void EnumAudioEndpoints(int flow, int states, out ICollection result);
            void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface ICollection
        {
            void GetCount(out uint count);
            void Item(uint index, out IDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IDevice
        {
            void Activate(ref Guid iid, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
            void OpenPropertyStore(uint mode, out IStore store);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Key { internal Guid Format; internal uint Index; }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        internal struct Variant
        {
            [FieldOffset(0)] internal ushort Type;
            [FieldOffset(8)] internal IntPtr Text;
        }

        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref Variant value);

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IStore
        {
            void GetCount(out uint count);
            void GetAt(uint index, out Key key);
            void GetValue(ref Key key, out Variant value);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IClient
        {
            void Initialize(uint share, uint flags, long duration, long periodicity, IntPtr format, IntPtr session);
            void GetBufferSize(out int frames);
            void GetStreamLatency(out long latency);
            void GetCurrentPadding(out int frames);
            void IsFormatSupported(uint share, IntPtr format, out IntPtr closest);
            void GetMixFormat(out IntPtr format);
            void GetDevicePeriod(out long normal, out long minimum);
            void Start();
            void Stop();
            void Reset();
            void SetEventHandle(IntPtr handle);
            void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        }

        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface ICapture
        {
            void GetBuffer(out IntPtr data, out int frames, out int flags, IntPtr device, IntPtr clock);
            void ReleaseBuffer(int frames);
            void GetNextPacketSize(out int frames);
        }

        [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IRender
        {
            void GetBuffer(int frames, out IntPtr data);
            void ReleaseBuffer(int frames, int flags);
        }

        static string ReadName(IDevice device)
        {
            device.OpenPropertyStore(0, out var store);
            try
            {
                var key = new Key { Format = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Index = 14 };
                store.GetValue(ref key, out var value);
                try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Text) : null; }
                finally { PropVariantClear(ref value); }
            }
            finally { Marshal.ReleaseComObject(store); }
        }

        internal static List<Device> List()
        {
            var devices = (IDevices)new Enumerator();
            var items = new List<Device>();
            try
            {
                string defaultId = null;
                try
                {
                    devices.GetDefaultAudioEndpoint(0, 1, out var preferred);
                    try { preferred.GetId(out defaultId); }
                    finally { Marshal.ReleaseComObject(preferred); }
                }
                catch (COMException) { /* Windows can have no default device. */ }
                devices.EnumAudioEndpoints(0, 1, out var endpoints); // Active playback devices only.
                try
                {
                    endpoints.GetCount(out uint count);
                    for (uint i = 0; i < count; i++)
                    {
                        endpoints.Item(i, out var endpoint);
                        try
                        {
                            endpoint.GetId(out var id);
                            string name = ReadName(endpoint);
                            items.Add(new Device(id, name ?? "Playback device " + (i + 1), id == defaultId));
                        }
                        catch (COMException) { /* Unplugged during enumeration. */ }
                        finally { Marshal.ReleaseComObject(endpoint); }
                    }
                }
                finally { Marshal.ReleaseComObject(endpoints); }
            }
            finally { Marshal.ReleaseComObject(devices); }
            return items;
        }

        internal static IClient Activate(Device info)
        {
            var devices = (IDevices)new Enumerator();
            try
            {
                devices.GetDevice(info.Id, out var endpoint);
                try
                {
                    var iid = typeof(IClient).GUID;
                    endpoint.Activate(ref iid, 23, IntPtr.Zero, out object client);
                    return (IClient)client;
                }
                finally { Marshal.ReleaseComObject(endpoint); }
            }
            finally { Marshal.ReleaseComObject(devices); }
        }
    }

    // Each stream and all of its COM objects live on the audio worker.
    internal sealed class StreamPort : IDisposable
    {
        const uint Loopback = 0x20000, EventDriven = 0x40000, ConvertPcm = 0x80000000, BestQuality = 0x08000000;
        internal readonly AutoResetEvent Ready = new AutoResetEvent(false);
        readonly Wasapi.IClient client;
        readonly Wasapi.ICapture capture;
        readonly Wasapi.IRender render;
        readonly int capacity;
        bool started;
        internal readonly int Rate;

        internal StreamPort(Device device, bool source, int desiredRate = 48000)
        {
            try
            {
                client = Wasapi.Activate(device);
                client.GetMixFormat(out IntPtr format);
                try
                {
                    int channels = Marshal.ReadInt16(format, 2);
                    int nativeRate = Marshal.ReadInt32(format, 4);
                    if (channels != 2 || nativeRate < 32000 || nativeRate > 192000)
                        throw new InvalidOperationException("Set the " + (source ? "game device" : "headphones") +
                            " to stereo at 44.1 or 48 kHz in Windows Sound settings, then retry.");
                    Rate = source ? nativeRate : desiredRate;
                    uint flags = EventDriven;
                    if (source)
                    {
                        ushort tag = (ushort)Marshal.ReadInt16(format, 0);
                        bool isFloat = tag == 3 || (tag == 0xfffe && Marshal.ReadInt16(format, 16) >= 22 &&
                            Marshal.PtrToStructure<Guid>(IntPtr.Add(format, 24)) == new Guid("00000003-0000-0010-8000-00AA00389B71"));
                        if (!isFloat || Marshal.ReadInt16(format, 14) != 32 || Marshal.ReadInt16(format, 12) != 8)
                            throw new InvalidOperationException("This device needs a stereo floating-point Windows mix. Try CABLE Input.");
                        flags |= Loopback;
                    }
                    else
                    {
                        // Shared-mode render accepts IEEE float stereo. Windows converts to the device rate.
                        flags |= ConvertPcm | BestQuality;
                        Marshal.WriteInt16(format, 0, 3);
                        Marshal.WriteInt16(format, 2, 2);
                        Marshal.WriteInt32(format, 4, Rate);
                        Marshal.WriteInt32(format, 8, Rate * 8);
                        Marshal.WriteInt16(format, 12, 8);
                        Marshal.WriteInt16(format, 14, 32);
                        Marshal.WriteInt16(format, 16, 0);
                    }
                    client.Initialize(0, flags, 500000, 0, format, IntPtr.Zero);
                }
                finally { Marshal.FreeCoTaskMem(format); }
                client.GetBufferSize(out capacity);
                client.SetEventHandle(Ready.SafeWaitHandle.DangerousGetHandle());
                Guid service = source ? typeof(Wasapi.ICapture).GUID : typeof(Wasapi.IRender).GUID;
                client.GetService(ref service, out object instance);
                if (source) capture = (Wasapi.ICapture)instance;
                else render = (Wasapi.IRender)instance;
            }
            catch { Dispose(); throw; }
        }

        internal void Start() { client.Start(); started = true; }
        internal int Padding { get { client.GetCurrentPadding(out int n); return n; } }
        internal int Writable => Math.Min(capacity, Rate * 3 / 100) - Padding;

        internal int Read(float[] block)
        {
            capture.GetNextPacketSize(out int available);
            if (available == 0) return 0;
            capture.GetBuffer(out var data, out int count, out int flags, IntPtr.Zero, IntPtr.Zero);
            if (count == 0) return 0;
            try
            {
                if (count > block.Length / 2) throw new InvalidOperationException("Audio packet too large. Try 48 kHz stereo.");
                if ((flags & 2) != 0) Array.Clear(block, 0, count * 2);
                else Marshal.Copy(data, block, 0, count * 2);
            }
            finally { capture.ReleaseBuffer(count); }
            return count;
        }

        internal void Write(float[] block, int count)
        {
            render.GetBuffer(count, out var data);
            try { Marshal.Copy(block, 0, data, count * 2); }
            finally { render.ReleaseBuffer(count, 0); }
        }

        public void Dispose()
        {
            if (started)
            {
                try { client.Stop(); }
                catch (COMException) { /* Device disappeared. */ }
            }
            if (capture != null) Marshal.ReleaseComObject(capture);
            if (render != null) Marshal.ReleaseComObject(render);
            if (client != null) Marshal.ReleaseComObject(client);
            Ready.Dispose();
        }
    }
}
