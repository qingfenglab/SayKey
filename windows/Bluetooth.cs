using System;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace SayKey {
    // The Bluetooth address is packed (ws2bth.h); CSADDR_INFO and WSAQUERYSETW use native alignment.
    sealed class Radio : IDisposable {
        internal static readonly Guid Service = new Guid("0dc7ecd0-f27a-4c27-9dd5-71c88eb76ef3");
        static readonly IntPtr Invalid = new IntPtr(-1);
        const int AF_BTH=32, RFCOMM=3, NS_BTH=16;
        [StructLayout(LayoutKind.Sequential, Pack=1)]
        struct Address { public ushort family; public ulong device; public Guid service; public uint port; }
        [StructLayout(LayoutKind.Sequential)]
        struct SocketAddress { public IntPtr address; public int size; }
        [StructLayout(LayoutKind.Sequential)]
        struct CsAddr { public SocketAddress local, remote; public int type, protocol; }
        [StructLayout(LayoutKind.Sequential)]
        struct Query {
            public int size;
            public IntPtr name, serviceClass, version, comment;
            public int ns;
            public IntPtr provider, context;
            public int protocols;
            public IntPtr protoList, query;
            public int count;
            public IntPtr addresses;
            public int flags;
            public IntPtr blob;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct FdSet { public uint count; public IntPtr fd; }
        [StructLayout(LayoutKind.Sequential)]
        struct TimeVal { public int seconds, micros; }
        [DllImport("ws2_32.dll")] static extern int WSAStartup(ushort version, IntPtr data);
        [DllImport("ws2_32.dll")] static extern int WSACleanup();
        [DllImport("ws2_32.dll")] static extern int WSAGetLastError();
        [DllImport("ws2_32.dll")] static extern IntPtr socket(int af, int type, int proto);
        [DllImport("ws2_32.dll")] static extern int setsockopt(IntPtr s, int level, int option, ref int val, int len);
        [DllImport("ws2_32.dll")] static extern int bind(IntPtr s, ref Address addr, int len);
        [DllImport("ws2_32.dll")] static extern int getsockname(IntPtr s, ref Address addr, ref int len);
        [DllImport("ws2_32.dll")] static extern int listen(IntPtr s, int backlog);
        [DllImport("ws2_32.dll", ExactSpelling=true)] static extern int WSASetServiceW(ref Query query, int operation, int flags);
        [DllImport("ws2_32.dll")] static extern IntPtr accept(IntPtr s, ref Address addr, ref int len);
        [DllImport("ws2_32.dll")] static extern int select(int count, ref FdSet read, IntPtr write, IntPtr except, ref TimeVal time);
        [DllImport("ws2_32.dll")] static extern int recv(IntPtr s, IntPtr data, int len, int flags);
        [DllImport("ws2_32.dll")] static extern int send(IntPtr s, byte[] data, int len, int flags);
        [DllImport("ws2_32.dll")] static extern int shutdown(IntPtr s, int how);
        [DllImport("ws2_32.dll")] static extern int closesocket(IntPtr s);

        IntPtr server=Invalid;
        Address local;
        bool registered, initialized;
        public uint Channel { get { return local.port; } }
        static IOException Fail(string action) {
            int error = WSAGetLastError();
            return new IOException(action+"失败 ("+error+")，请检查电脑蓝牙是否已开启。");
        }
        public Radio() {
            IntPtr data=Marshal.AllocHGlobal(512);
            try {
                if (WSAStartup(0x202, data)!=0) throw new IOException("Windows 蓝牙服务初始化失败。");
                initialized=true;
                server=socket(AF_BTH, 1, RFCOMM);
                if (server==Invalid) throw Fail("打开蓝牙");
                int yes=1;
                if (setsockopt(server,RFCOMM,unchecked((int)0x80000001),ref yes,4)!=0) throw Fail("蓝牙身份验证");
                if (setsockopt(server,RFCOMM,2,ref yes,4)!=0) throw Fail("蓝牙加密");
                local.family=AF_BTH; local.port=uint.MaxValue;
                int len=Marshal.SizeOf(typeof(Address));
                if(bind(server,ref local,len)!=0) throw Fail("绑定蓝牙");
                if(getsockname(server,ref local,ref len)!=0) throw Fail("读取蓝牙通道");
                if(listen(server,1)!=0) throw Fail("监听蓝牙");
                Advertise(0);
                registered=true;
            } catch { Dispose(); throw; }
            finally { Marshal.FreeHGlobal(data); }
        }
        static IntPtr Native(object value) {
            IntPtr p=Marshal.AllocHGlobal(Marshal.SizeOf(value));
            Marshal.StructureToPtr(value,p,false);
            return p;
        }
        void Advertise(int operation) {
            Query q=new Query();
            IntPtr addr=Native(local);
            try {
                CsAddr a=new CsAddr();
                a.local.address=addr; a.local.size=Marshal.SizeOf(local);
                a.type=1; a.protocol=RFCOMM;
                q.name=Marshal.StringToHGlobalUni("SayKey PTT");
                q.serviceClass=Native(Service);
                q.addresses=Native(a);
                q.size=Marshal.SizeOf(q); q.ns=NS_BTH; q.count=1;
                if(WSASetServiceW(ref q,operation,0)!=0 && operation==0) throw Fail("发布蓝牙服务");
            } finally {
                Marshal.FreeHGlobal(addr); Marshal.FreeHGlobal(q.name);
                Marshal.FreeHGlobal(q.serviceClass); Marshal.FreeHGlobal(q.addresses);
            }
        }
        public Peer Accept() {
            Address addr=new Address();
            int len=Marshal.SizeOf(addr);
            IntPtr s=accept(server,ref addr,ref len);
            if(s==Invalid) throw Fail("接收蓝牙连接");
            return new Peer(s,addr.device);
        }
        public void Stop() {
            IntPtr s=Interlocked.Exchange(ref server,Invalid);
            if(s!=Invalid) {
                if(registered) { Advertise(2); registered=false; }
                closesocket(s);
            }
        }
        public void Dispose() {
            Stop();
            if(initialized) { WSACleanup(); initialized=false; }
        }
        internal sealed class Peer : IWire, IDisposable {
            IntPtr handle;
            readonly ulong address;
            public string Id {
                get {
                    using(var sha=System.Security.Cryptography.SHA256.Create())
                        return Convert.ToBase64String(sha.ComputeHash(BitConverter.GetBytes(address)));
                }
            }
            internal Peer(IntPtr s, ulong addr) { handle=s; address=addr; }
            public void Read(byte[] target, int timeoutMs) {
                var timer=System.Diagnostics.Stopwatch.StartNew();
                GCHandle pinned=GCHandle.Alloc(target,GCHandleType.Pinned);
                try {
                    int pos=0;
                    while(pos<target.Length) {
                        int left=timeoutMs-(int)timer.ElapsedMilliseconds;
                        if(left<=0) throw new IOException("蓝牙接收超时");
                        IntPtr s=handle;
                        var fds=new FdSet { count=1, fd=s };
                        var tv=new TimeVal { seconds=left/1000, micros=left%1000*1000 };
                        if(s==Invalid || select(0,ref fds,IntPtr.Zero,IntPtr.Zero,ref tv)<=0)
                            throw new IOException("蓝牙连接已中断");
                        int n=recv(s,IntPtr.Add(pinned.AddrOfPinnedObject(),pos),target.Length-pos,0);
                        if(n<=0) throw new IOException("手机已断开");
                        pos+=n;
                    }
                } finally { pinned.Free(); }
            }
            public void Reply(char b) {
                if(send(handle,new byte[]{(byte)b},1,0)!=1) throw new IOException("无法回应手机");
            }
            public void Interrupt() { IntPtr s=handle; if(s!=Invalid) shutdown(s,2); }
            public void Dispose() {
                IntPtr s=Interlocked.Exchange(ref handle,Invalid);
                if(s!=Invalid) { shutdown(s,2); closesocket(s); }
            }
        }
    }
}
