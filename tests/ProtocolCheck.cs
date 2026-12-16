using System;
using System.Text;
using System.IO;
using System.Collections.Generic;

namespace SayKey {
    class Checks {
        sealed class Wire : IWire {
            readonly MemoryStream input;
            public string Replies="";
            public Wire(byte[] incoming) { input=new MemoryStream(incoming); }
            public void Read(byte[] b,int timeout) {
                if(input.Read(b,0,b.Length)!=b.Length) throw new EndOfStreamException();
            }
            public void Reply(char code){Replies+=code;}
        }
        sealed class Output : ISpeech {
            public bool Closed,Flushed;
            public int Frames;
            public void Audio(byte[] b){if(b.Length!=640)throw new Exception(); Frames++;}
            public void Finish(){Flushed=true;}
            public void Dispose(){Closed=true;}
        }
        static void Confirm(bool ok){if(!ok) throw new Exception("Protocol contract failed");}
        static void Check(string commands, string replies, int frames, bool flush) {
            var input=new List<byte>(Encoding.ASCII.GetBytes("QYM1123456"));
            foreach(char c in commands) {input.Add((byte)c);if(c=='A')input.AddRange(new byte[640]);}
            var wire=new Wire(input.ToArray()); var output=new Output();
            var session=new Session(wire,delegate{return output;},delegate{});
            Confirm(session.Authorize(false,c=>c=="123456"));
            try {session.Run();}catch(EndOfStreamException){}catch(InvalidDataException){}
            Confirm(wire.Replies==replies && output.Frames==frames && output.Flushed==flush && output.Closed);
        }
        static void CheckShortcuts(){
            var commands=new Wire(Encoding.ASCII.GetBytes("QYM1VJJVBVJE"));
            var received=new List<Shortcut>();
            var output=new Output();
            var session=new Session(commands,()=>output,delegate{},key=>{received.Add(key);return 'K';});
            Confirm(session.Authorize(true,null));
            try{session.Run();}catch(EndOfStreamException){}
            Confirm(commands.Replies=="KKKUKRUUD" && output.Flushed && output.Closed);
            Confirm(received.Count==3 && received[0]==Shortcut.Paste && received[1]==Shortcut.Enter && received[2]==Shortcut.Paste);
            var locked=new Wire(Encoding.ASCII.GetBytes("QYM1VJ"));
            var disabled=new Session(locked,null,delegate{});
            Confirm(disabled.Authorize(true,null));
            try{disabled.Run();}catch(EndOfStreamException){}
            Confirm(locked.Replies=="KLL");
            var unpaired=new Session(new Wire(new byte[]{(byte)'J'}),null,delegate{},key=>{throw new Exception();});
            bool rejected=false;
            try{unpaired.Run();}catch(InvalidOperationException){rejected=true;}
            Confirm(rejected);
            // No real keyboard calls. Verify both batches and recovery from partial SendInput.
            var sent=new List<string>();
            Func<int[],int> send=keys=>{sent.Add(String.Join(",",keys));return keys.Length;};
            Confirm(WeTypeKeys.Tap(Shortcut.Paste,v=>false,send)=='K');
            Confirm(WeTypeKeys.Tap(Shortcut.Enter,v=>false,send)=='K');
            Confirm(WeTypeKeys.Tap(Shortcut.Enter,v=>v==0x10,send)=='U');
            Confirm(WeTypeKeys.Tap(Shortcut.Paste,v=>v==0x56,send)=='U');
            Confirm(sent.Count==2 && sent[0]=="17,86,-86,-17" && sent[1]=="13,-13");
            sent.Clear();
            Confirm(WeTypeKeys.Tap(Shortcut.Paste,v=>false,keys=>Math.Min(2,send(keys)))=='F');
            Confirm(sent.Count==2 && sent[1]=="-86,-17");
            sent.Clear();
            Confirm(WeTypeKeys.Tap(Shortcut.Enter,v=>false,keys=>Math.Min(1,send(keys)))=='F');
            Confirm(sent.Count==2 && sent[1]=="-13");
        }
        static void Main(){
            CheckShortcuts();
            Confirm(Session.MaxFrames==15000 && Session.MaxSessionMs==305000);
            Check("B"+new string('A',15000)+"EP","NKRDP",15000,true);
            Check("B"+new string('A',15001),"NKR",15000,false);
            var fast=new PasteGuard(false,42);
            Confirm(fast.Poll(0,true,false,true,42)=='K');
            var guard=new PasteGuard(true,42);
            Confirm(guard.Poll(0,true,true,true,42)=='-');
            Confirm(guard.Poll(130,true,false,false,42)=='-');
            Confirm(guard.Poll(150,true,false,true,43)=='-');
            Confirm(guard.Poll(195,true,false,true,43)=='-');
            Confirm(guard.Poll(215,true,false,true,43)=='K');
            Confirm(guard.Poll(220,false,false,true,43)=='M');
            Confirm(guard.Poll(660,true,true,true,43)=='U');
            Confirm(guard.Poll(660,true,false,false,43)=='C');
            var post=new Wire(Encoding.ASCII.GetBytes("QYM1BEV"));
            Session finished=null;
            int pasted=0;
            finished=new Session(post,()=>new Output(),delegate{},key=>{
                Confirm(finished.JustFinished && key==Shortcut.Paste);pasted++;return 'K';
            });
            Confirm(finished.Authorize(true,null));
            try{finished.Run();}catch(EndOfStreamException){}
            Confirm(post.Replies=="KRDK" && pasted==1);
            Check("PBAAEP","NKPRDP",2,true);
            Check("BA","NKR",1,false);
            Check("BB","NKR",0,false);
            Check("BP","NKR",0,false);
            var invalid=new Wire(Encoding.ASCII.GetBytes("QYM1000000"));
            Confirm(!new Session(invalid,null,delegate{}).Authorize(false,c=>false));
            Confirm(invalid.Replies=="NX");
            var trusted=new Wire(Encoding.ASCII.GetBytes("QYM1B"));
            var session=new Session(trusted,delegate {throw new BusyException();},delegate{});
            Confirm(session.Authorize(true,null));
            try{session.Run();}catch(EndOfStreamException){}
            Confirm(trusted.Replies=="KU");
            Console.WriteLine("PASS: pairing, heartbeat, 5-minute limit, overrun, drain, disconnect, single paste, focus, busy, Enter, partial input.");
        }
    }
}
