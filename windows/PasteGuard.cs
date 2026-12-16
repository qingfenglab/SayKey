using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace SayKey {
    // Wait only before injection. A completed or uncertain Ctrl+V must never be replayed.
    sealed class PasteGuard {
        [DllImport("user32.dll")] static extern IntPtr GetOpenClipboardWindow();
        [DllImport("user32.dll")] static extern int CountClipboardFormats();
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        const int BudgetMs=650;
        readonly int settleMs;
        uint sequence;
        long stableSince;
        internal PasteGuard(bool justFinished,uint initial) {
            sequence=initial;
            settleMs=justFinished?180:0;
        }
        internal char Poll(long ms,bool sameTarget,bool busy,bool available,uint current) {
            if(!sameTarget)return 'M';
            if(ms>=BudgetMs)return busy?'U':'C';
            if(sequence!=current || busy || !available) {
                sequence=current;
                stableSince=ms;
                return '-';
            }
            if(ms<settleMs || (stableSince>0 && ms-stableSince<60))return '-';
            return 'K';
        }
        internal static char Wait(bool justFinished,Func<bool> sameTarget) {
            var clock=Stopwatch.StartNew();
            var guard=new PasteGuard(justFinished,GetClipboardSequenceNumber());
            while(true) {
                // Only inspect readiness and change counter, never clipboard data.
                bool available=GetOpenClipboardWindow()==IntPtr.Zero && CountClipboardFormats()>0;
                char status=guard.Poll(clock.ElapsedMilliseconds,sameTarget(),WeTypeKeys.PasteBusy(),
                    available,GetClipboardSequenceNumber());
                if(status!='-')return status;
                Thread.Sleep(15);
            }
        }
    }
}
