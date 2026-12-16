using System;
using System.IO;
using System.Diagnostics;
using System.Text;

namespace SayKey {
    enum Shortcut { Paste, Enter }
    interface IWire { void Read(byte[] target,int timeout); void Reply(char response); }
    interface ISpeech : IDisposable { void Audio(byte[] frame); void Finish(); }
    sealed class Session {
        internal const int FrameBytes=640; // PCM16 LE, 16 kHz, mono, 20 ms
        internal const int MaxFrames=5*60*1000/20;
        internal const int MaxSessionMs=MaxFrames*20+5000;
        readonly IWire wire;
        readonly Func<ISpeech> begin;
        readonly Action<string> update;
        readonly Func<Shortcut,char> shortcut;
        readonly Stopwatch afterSpeech=new Stopwatch();
        internal bool JustFinished {get {return afterSpeech.IsRunning && afterSpeech.ElapsedMilliseconds<650;}}
        bool authorized;
        internal Session(IWire wire, Func<ISpeech> begin, Action<string> update, Func<Shortcut,char> shortcut=null) {
            this.wire=wire; this.begin=begin; this.update=update; this.shortcut=shortcut;
        }
        internal bool Authorize(bool trusted,Func<string,bool> match) {
            authorized=false;
            byte[] hello=new byte[4];
            wire.Read(hello,5000);
            if(Encoding.ASCII.GetString(hello)!="QYM1") return false;
            if(!trusted) {
                wire.Reply('N');
                update("请在手机上输入配对码");
                byte[] code=new byte[6];
                wire.Read(code,60000);
                if(!match(Encoding.ASCII.GetString(code))) {
                    wire.Reply('X'); return false;
                }
            }
            wire.Reply('K');
            authorized=true; return true;
        }
        internal void Run() {
            if(!authorized)throw new InvalidOperationException("Not paired");
            byte[] flag=new byte[1];
            byte[] pcm=new byte[FrameBytes];
            ISpeech speech=null;
            Stopwatch duration=new Stopwatch();
            Stopwatch lastTap=new Stopwatch();
            Shortcut lastKey=Shortcut.Paste;
            int frames=0;
            try {
                update("已连接，按住手机按钮说话");
                while(true) {
                    wire.Read(flag, speech==null ? 15000 : 2500);
                    if(speech!=null && duration.ElapsedMilliseconds>MaxSessionMs) {
                        wire.Reply('T'); return;
                    }
                    switch((char)flag[0]) {
                        case 'V':
                        case 'J':
                            Shortcut key=flag[0]=='V' ? Shortcut.Paste : Shortcut.Enter;
                            if(speech!=null || (lastTap.IsRunning && key==lastKey && lastTap.ElapsedMilliseconds<400)) {
                                wire.Reply('U');break;
                            }
                            if(shortcut==null){wire.Reply('L');break;}
                            lastKey=key;lastTap.Restart();
                            wire.Reply(shortcut(key));break;
                        case 'P':
                            if(speech!=null) throw new InvalidDataException();
                            wire.Reply('P'); break;
                        case 'B':
                            if(speech!=null) throw new InvalidDataException();
                            try { speech=begin(); }
                            catch(BusyException) { wire.Reply('U'); break; }
                            catch(Exception) { wire.Reply('F'); throw; }
                            duration.Restart(); frames=0;
                            update("正在收音，松手结束");
                            wire.Reply('R'); break;
                        case 'A':
                            if(speech==null || ++frames>MaxFrames) throw new InvalidDataException();
                            wire.Read(pcm,1800);
                            speech.Audio(pcm); break;
                        case 'E':
                            if(speech==null) throw new InvalidDataException();
                            speech.Finish();
                            speech.Dispose(); speech=null;
                            afterSpeech.Restart();
                            update("已连接，按住手机按钮说话");
                            wire.Reply('D'); break;
                        default: throw new InvalidDataException();
                    }
                }
            } finally {
                if(speech!=null) speech.Dispose();
            }
        }
    }
    sealed class BusyException : Exception { }
}
