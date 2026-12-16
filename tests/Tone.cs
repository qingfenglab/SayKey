using System;
namespace SayKey {
    class Tone {
        sealed class MockKeys:IHotkey {
            public int Held;
            public void Down(){Held++;}
            public void Up(){Held--;}
        }
        static void Main(){
            var keys=new MockKeys();
            using(var speech=new Speech(keys)) {
                if(keys.Held!=1)throw new Exception();
                for(int n=0;n<40;n++) {
                    byte[] b=new byte[640];
                    for(int i=0;i<320;i++) {
                        short v=(short)(Math.Sin(2*Math.PI*730*(n*320+i)/16000)*5400);
                        b[2*i]=(byte)v; b[2*i+1]=(byte)(v>>8);
                    }
                    speech.Audio(b);
                }
                speech.Finish();
            }
            if(keys.Held!=0) throw new Exception();
            using(var canceled=new Speech(keys)) {}
            if(keys.Held!=0) throw new Exception();
            Console.WriteLine("PASS: cable playback, drain and hotkey cleanup with test double.");
        }
    }
}
