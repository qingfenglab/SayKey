using System;
using System.IO;
using System.Threading;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace SayKey {
    // Shared-mode WASAPI, pinned to the cable. A missing endpoint never redirects audio to speakers.
    sealed class Cable : IDisposable {
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator {}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices { void EnumAudioEndpoints(int flow,uint mask,out ICollection result); }
        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICollection { void GetCount(out uint count); void Item(uint index,out IDevice value); }
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice {
            void Activate(ref Guid iid,uint ctx,IntPtr param,[MarshalAs(UnmanagedType.IUnknown)]out object result);
            void OpenPropertyStore(uint mode,out IProperties properties);
        }
        [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid set; public uint key; }
        [StructLayout(LayoutKind.Explicit,Size=24)] struct Variant {
            [FieldOffset(0)] public ushort type;
            [FieldOffset(8)] public IntPtr value;
        }
        [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IProperties {
            void GetCount(out uint count);
            void GetAt(uint index,out PropertyKey key);
            void GetValue(ref PropertyKey key,out Variant value);
        }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);
        [StructLayout(LayoutKind.Sequential,Pack=2)]
        struct Format {
            public ushort tag,channels; public int rate,bytesPerSecond;
            public ushort align,bits,extra;
        }
        [ComImport,Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient {
            void Initialize(int mode,uint flags,long duration,long period,ref Format format,IntPtr session);
            void GetBufferSize(out uint count);
            void GetStreamLatency(out long latency);
            void GetCurrentPadding(out uint frames);
            void IsFormatSupported();
            void GetMixFormat();
            void GetDevicePeriod();
            void Start();
            void Stop();
            void Reset();
            void SetEventHandle(IntPtr value);
            void GetService(ref Guid service,[MarshalAs(UnmanagedType.IUnknown)]out object result);
        }
        [ComImport,Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IRender {
            void GetBuffer(uint count,out IntPtr data);
            void ReleaseBuffer(uint count,uint flags);
        }
        static void Release(object o){if(o!=null) Marshal.ReleaseComObject(o);}
        internal static bool MatchesPort(int flow,string name) {
            string prefix=flow==0?"CABLE Input (VB-Audio":"CABLE Output (VB-Audio";
            return name!=null && name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase);
        }
        // Read both endpoints without opening a stream or changing the default microphone.
        internal static int Probe() {
            bool playback,recording;
            FindPort(0,false,out playback);
            FindPort(1,false,out recording);
            return (playback?1:0) | (recording?2:0);
        }
        static IAudioClient FindPort(int flow,bool activate,out bool present) {
            present=false;
            IDevices devices=(IDevices)new Enumerator();
            ICollection endpoints=null;
            try {
                devices.EnumAudioEndpoints(flow,1,out endpoints);
                uint count; endpoints.GetCount(out count);
                var key=new PropertyKey {set=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),key=14};
                for(uint i=0;i<count;i++) {
                    IDevice device=null;
                    IProperties props=null;
                    Variant value=new Variant();
                    try {
                        endpoints.Item(i,out device); device.OpenPropertyStore(0,out props);
                        props.GetValue(ref key,out value);
                        string name=value.type==31 ? Marshal.PtrToStringUni(value.value) : "";
                        if(!MatchesPort(flow,name)) continue;
                        present=true;
                        if(!activate)return null;
                        Guid id=typeof(IAudioClient).GUID; object client;
                        device.Activate(ref id,23,IntPtr.Zero,out client);
                        return (IAudioClient)client;
                    } finally {PropVariantClear(ref value);Release(props);Release(device);}
                }
            } finally {Release(endpoints);Release(devices);}
            if(activate) throw new IOException("找不到 VB-CABLE 的 CABLE Input。");
            return null;
        }
        IAudioClient client;
        IRender render;
        uint capacity;
        bool started;
        public Cable() {
            try {
                bool found;
                client=FindPort(0,true,out found);
                var fmt=new Format {tag=1,channels=2,rate=48000,bytesPerSecond=192000,align=4,bits=16};
                // Shared format conversion lets Windows handle a different cable mix format.
                client.Initialize(0,0x88000000u,1800000,0,ref fmt,IntPtr.Zero);
                client.GetBufferSize(out capacity);
                Guid id=typeof(IRender).GUID;object output;
                client.GetService(ref id,out output); render=(IRender)output;
            } catch(Exception e) {Dispose();throw new IOException("无法打开 CABLE Input ("+e.HResult.ToString("X")+")",e);}
        }
        short last=0;
        readonly short[] stereo=new short[320*6];
        public void Write(byte[] pcm) {
            if(pcm.Length==0 || (pcm.Length&1)!=0) throw new ArgumentException("PCM16");
            for(int pos=0;pos<pcm.Length;) {
                int samples=Math.Min(320,(pcm.Length-pos)/2);
                for(int i=0;i<samples;i++) {
                    short current=(short)(pcm[pos]|(pcm[pos+1]<<8)); pos+=2;
                    int n=i*6;
                    stereo[n]=stereo[n+1]=(short)((2*last+current)/3);
                    stereo[n+2]=stereo[n+3]=(short)((last+2*current)/3);
                    stereo[n+4]=stereo[n+5]=current; last=current;
                }
                int offset=0;
                var timer=Stopwatch.StartNew();
                while(offset<samples*3) {
                    uint used; client.GetCurrentPadding(out used);
                    int count=Math.Min(samples*3-offset,(int)(capacity-used));
                    if(count==0){
                        if(timer.ElapsedMilliseconds>1100) throw new IOException("CABLE Input 响应超时。");
                        Thread.Sleep(3);continue;
                    }
                    IntPtr p;render.GetBuffer((uint)count,out p);
                    Marshal.Copy(stereo,offset*2,p,count*2);
                    render.ReleaseBuffer((uint)count,0); offset+=count;
                    if(!started){client.Start();started=true;}
                }
            }
        }
        public void Drain() {
            var timer=Stopwatch.StartNew();
            for(;;) {
                uint padding; client.GetCurrentPadding(out padding);
                if(padding==0) return;
                if(timer.ElapsedMilliseconds>1400) throw new IOException("CABLE Input 响应超时。");
                Thread.Sleep(5);
            }
        }
        public void Dispose() {
            if(client==null) return;
            if(started) try{client.Stop();}catch(COMException){}
            Release(render); Release(client); client=null;render=null;
        }
    }

    interface IHotkey { void Down(); void Up(); }
    sealed class WeTypeKeys : IHotkey {
        [StructLayout(LayoutKind.Sequential)]
        struct Key { public ushort vk,scan; public uint flags,time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct Mouse { public int x,y; public uint data,flags,time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Explicit)]
        struct InputUnion { [FieldOffset(0)] public Key key; [FieldOffset(0)] public Mouse mouse; }
        [StructLayout(LayoutKind.Sequential)]
        struct Input { public uint type; public InputUnion data; }
        [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] inputs,int size);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        // Left Ctrl, left Alt, left Shift. Match MoteDeck's scan codes.
        static readonly ushort[] Scans={0x1D,0x38,0x2A};
        static readonly int[] Modifiers={0x10,0x11,0x12,0x5B,0x5C};
        static bool IsDown(int vk) { return (GetAsyncKeyState(vk)&0x8000)!=0; }
        internal static bool PasteBusy() {
            foreach(int vk in Modifiers)if(IsDown(vk))return true;
            return IsDown(0x56);
        }
        // Positive virtual key = down, negative = up. Always submit an entire tap in one batch.
        static int SendBatch(int[] events) {
            var inputs=new Input[events.Length];
            for(int i=0;i<inputs.Length;i++) {
                inputs[i].type=1;
                inputs[i].data.key.vk=(ushort)Math.Abs(events[i]);
                inputs[i].data.key.flags=events[i]<0 ? 2u : 0u;
            }
            return (int)SendInput((uint)inputs.Length,inputs,Marshal.SizeOf(typeof(Input)));
        }
        internal static char Tap(Shortcut key) { return Tap(key,IsDown,SendBatch); }
        internal static char Tap(Shortcut key, Func<int,bool> down, Func<int[],int> send) {
            const int Ctrl=0x11,V=0x56,Enter=0x0D;
            foreach(int vk in Modifiers) if(down(vk))return 'U';
            int[] batch;
            if(key==Shortcut.Paste)batch=new[]{Ctrl,V,-V,-Ctrl};
            else if(key==Shortcut.Enter)batch=new[]{Enter,-Enter};
            else return 'F';
            if(down(key==Shortcut.Paste?V:Enter))return 'U';
            int count=send(batch);
            if(count==batch.Length)return 'K';
            // If injection stopped partway, only release keys. Never repeat a press.
            int held=Math.Min(count,batch.Length-count);
            for(int attempt=0;held>0 && attempt<4;attempt++) {
                var release=new int[held];
                for(int i=0;i<held;i++)release[i]=-batch[held-i-1];
                held-=send(release);
            }
            return 'F';
        }
        int owned;
        static Input Entry(int index,bool up) {
            Input i=new Input(); i.type=1;
            i.data.key.scan=Scans[index]; i.data.key.flags=up ? 10u : 8u;
            return i;
        }
        public void Down() {
            foreach(int vk in Modifiers) if(IsDown(vk)) throw new BusyException();
            var keys=new Input[]{Entry(0,false),Entry(1,false),Entry(2,false)};
            owned=(int)SendInput(3,keys,Marshal.SizeOf(typeof(Input)));
            if(owned!=3) { Up(); throw new IOException("微信语音快捷键未能触发。"); }
        }
        public void Up() {
            for(int attempt=0;owned>0 && attempt<4;attempt++) {
                var keys=new Input[owned];
                for(int i=0;i<owned;i++) keys[i]=Entry(owned-i-1,true);
                owned-=(int)SendInput((uint)owned,keys,Marshal.SizeOf(typeof(Input)));
                if(owned>0) Thread.Sleep(12);
            }
            if(owned>0) throw new IOException("请手动松开 Ctrl、Alt 和 Shift。");
        }
    }
    sealed class Speech : ISpeech {
        Cable cable;
        IHotkey keys;
        public Speech(IHotkey hotkey) {
            cable=new Cable(); keys=hotkey;
            try {
                if(keys!=null) {
                    keys.Down();
                    // Arm the IME with silence first. The phone buffers speech during setup.
                    cable.Write(new byte[16*2*260]);
                }
            } catch { Dispose(); throw; }
        }
        public void Audio(byte[] frame) { cable.Write(frame); }
        public void Finish() {
            cable.Write(new byte[keys==null ? 640 : 5760]);
            cable.Drain();
        }
        public void Dispose() {
            try { if(keys!=null) {keys.Up(); keys=null;} }
            finally { if(cable!=null) {cable.Dispose(); cable=null;} }
        }
    }
}
