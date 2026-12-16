using System;
using System.IO;
using System.Net;
using System.Net.Sockets;

namespace SayKey {
    // Test only: ADB reverse from a disposable emulator to loopback, never a LAN listener.
    class TransportCheck {
        sealed class TestWire : IWire {
            readonly NetworkStream stream;
            public TestWire(TcpClient c) {stream=c.GetStream();}
            public void Read(byte[] b,int ms) {
                stream.ReadTimeout=ms;
                int pos=0;
                while(pos<b.Length) {
                    int count=stream.Read(b,pos,b.Length-pos);
                    if(count<1)throw new EndOfStreamException();
                    pos+=count;
                }
            }
            public void Reply(char c){stream.WriteByte((byte)c);}
        }
        sealed class CountSpeech : ISpeech {
            int frames;
            bool finished;
            public void Audio(byte[] b){if(b.Length!=640)throw new Exception("frame size");frames++;}
            public void Finish(){System.Threading.Thread.Sleep(480);finished=true;}
            public void Dispose(){Console.WriteLine("FRAMES="+frames+" FINISHED="+finished+" DISPOSED=True");Console.Out.Flush();}
        }
        static void Main() {
            var listener=new TcpListener(IPAddress.Loopback,28461);
            listener.Start();
            try {
                using(var c=listener.AcceptTcpClient()) {
                    var session=new Session(new TestWire(c),delegate{return new CountSpeech();}, Console.WriteLine,
                        key=>{Console.WriteLine("KEY="+key);Console.Out.Flush();return 'K';});
                    if(!session.Authorize(false,code=>code=="123456"))throw new Exception("authorization failed");
                    try{session.Run();}catch(IOException){}
                }
            } finally{listener.Stop();}
        }
    }
}
