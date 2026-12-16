using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Reflection;

namespace SayKey {
    class WindowCheck {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);
        static T Field<T>(Receiver form,string name) {
            return (T)typeof(Receiver).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
        }
        static void Require(bool ok,string message) { if(!ok)throw new Exception(message); }
        [STAThread] static void Main(){
            SetProcessDPIAware();Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Check(false);
            Check(true);
            Console.WriteLine("PASS: X keeps listener and tray, restore, minimize, relaunch, exit via window and tray.");
        }
        static void Check(bool exitFromTray) {
            using(var form=new Receiver()){
                form.ShowInTaskbar=false;form.Opacity=0;
                var worker=Field<System.Threading.Thread>(form,"worker");
                var tray=Field<NotifyIcon>(form,"tray");
                var t=new Timer{Interval=850};
                t.Tick+=delegate{
                    t.Stop();
                    foreach(Control c in form.Controls)
                        if(c.Text.Contains(Environment.MachineName))c.Text="电脑名   DESKTOP";
                    Field<Label>(form,"pin").Text="123  456"; // Only sample values in the screenshot.
                    using(var b=new Bitmap(form.ClientSize.Width,form.ClientSize.Height)){
                        using(var g=Graphics.FromImage(b))g.Clear(form.BackColor);
                        foreach(Control c in form.Controls) {
                            if(!c.Visible)continue;
                            using(var part=new Bitmap(c.Width,c.Height)){
                                c.DrawToBitmap(part,c.ClientRectangle);
                                using(var g=Graphics.FromImage(b))g.DrawImageUnscaled(part,c.Left,c.Top);
                            }
                        }
                        b.Save("build/receiver.png",ImageFormat.Png);
                    }
                    var listener=Field<Radio>(form,"radio");
                    Require(listener!=null && worker.IsAlive,"Bluetooth receiver did not start");
                    SendMessage(form.Handle,0x0112,(IntPtr)0xF060,IntPtr.Zero); // WM_SYSCOMMAND / SC_CLOSE
                    Require(!form.Visible && !form.IsDisposed && tray.Visible,"Close must hide to tray");
                    Require(worker.IsAlive && listener==Field<Radio>(form,"radio"),"Listener was replaced");
                    tray.ContextMenuStrip.Items[0].PerformClick();
                    Require(form.Visible && form.WindowState==FormWindowState.Normal,"Tray restore failed");
                    form.WindowState=FormWindowState.Minimized;
                    Require(!form.Visible && tray.Visible,"Minimize must hide to tray");
                    SendMessage(form.Handle,Program.ActivateMessage,IntPtr.Zero,IntPtr.Zero);
                    Require(form.Visible && form.WindowState==FormWindowState.Normal,"Relaunch restore failed");
                    if(exitFromTray) {
                        form.Close();
                        tray.ContextMenuStrip.Items[1].PerformClick();
                    } else {
                        foreach(Control c in form.Controls)
                            if(c is Button && c.Text=="退出接收") ((Button)c).PerformClick();
                    }
                    Require(!worker.IsAlive && !tray.Visible,"Explicit exit must release the listener and icon");
                };
                t.Start();Application.Run(form);
                t.Dispose();
            }
        }
    }
}
