using System;
namespace SayKey {
    class RadioCheck {
        static int Main() {
            try {
                using(var radio=new Radio()) {
                    Console.WriteLine("Authenticated + encrypted RFCOMM, service registered, channel " + radio.Channel);
                }
                return 0;
            } catch(Exception e) { Console.WriteLine(e.ToString()); return 1; }
        }
    }
}
