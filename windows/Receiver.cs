using System;
using System.IO;
using System.Drawing;
using System.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Forms;

[assembly:System.Reflection.AssemblyVersion("1.2.0.0")]
[assembly:System.Reflection.AssemblyFileVersion("1.2.0.0")]

namespace SayKey {
    sealed class Receiver : Form {
        [DllImport("user32.dll")] static extern uint GetDpiForSystem();
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        readonly int ownPid=Process.GetCurrentProcess().Id;
        readonly float zoom=GetDpiForSystem()/96f;
        int U(int value){return (int)Math.Round(value*zoom);}
        Font Face(float points,bool bold=false) {
            return new Font("Microsoft YaHei UI",points*zoom*96f/72f,
                bold?FontStyle.Bold:FontStyle.Regular, GraphicsUnit.Pixel);
        }
        readonly Color paper=Color.FromArgb(247,249,252), ink=Color.FromArgb(22,35,57);
        readonly Color muted=Color.FromArgb(85,101,122), accent=Color.FromArgb(0,113,96);
        readonly string dataDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SayKey");
        readonly string trustFile;
        readonly object gate=new object();
        readonly NotifyIcon tray;
        readonly Label status, pin;
        readonly CheckBox dictate;
        readonly Thread worker;
        volatile bool stopping, withKeys=true, allowShortcuts;
        bool exitRequested;
        string secret, approved;
        Radio radio;
        Radio.Peer active;
        static string NewPin() {
            byte[] sample=new byte[4];
            using(var rng=RandomNumberGenerator.Create()) rng.GetBytes(sample);
            return (100000+BitConverter.ToUInt32(sample,0)%900000).ToString();
        }
        Label TextAt(string value,float points,int x,int y,int w,int h,Color color,bool bold=false) {
            var label=new Label {Text=value,ForeColor=color,Location=new Point(U(x),U(y)),Size=new Size(U(w),U(h)),
                TextAlign=ContentAlignment.MiddleLeft,BackColor=Color.Transparent,
                Font=Face(points,bold) };
            Controls.Add(label); return label;
        }
        Button ActionAt(string text,int x,int y,int w,Action action) {
            Button button=new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=ink,
                Cursor=Cursors.Hand,Location=new Point(U(x),U(y)),Size=new Size(U(w),U(36))};
            button.FlatAppearance.BorderColor=Color.FromArgb(213,221,228);
            button.Click+=delegate{action();};
            Controls.Add(button); return button;
        }
        public Receiver() {
            Text="语键 · 蓝牙收音"; Font=Face(9.5f);
            AutoScaleMode=AutoScaleMode.None;
            BackColor=paper; FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false;
            ClientSize=new Size(U(414),U(516)); StartPosition=FormStartPosition.CenterScreen;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            trustFile=Path.Combine(dataDir,"trusted");
            Directory.CreateDirectory(dataDir);
            try { approved=File.ReadAllText(trustFile); } catch(IOException) {}
            secret=NewPin();
            TextAt("语键",21,24,15,115,51,ink,true);
            var brand=TextAt("蓝牙收音   /   Windows",9.5f,170,19,218,42,muted);
            brand.TextAlign=ContentAlignment.MiddleRight;
            status=TextAt("正在准备蓝牙…",12.5f,26,73,369,32,accent,true);
            TextAt("电脑名   "+Environment.MachineName,9.7f,26,106,365,26,muted);
            TextAt("首次连接码",10,26,151,120,33,muted);
            pin=TextAt("",25,152,137,237,58,ink,true);
            pin.TextAlign=ContentAlignment.MiddleRight;
            ShowCode();
            TextAt("先在系统蓝牙里配对，再用手机「语键」选择电脑。\n首次输入上方数字，之后会记住这部手机。",9.25f,26,199,370,51,muted);
            dictate=new CheckBox{Text="同步按住微信语音快捷键",Checked=true,ForeColor=ink,
                Location=new Point(U(26),U(267)),Size=new Size(U(350),U(28)),Cursor=Cursors.Hand};
            Controls.Add(dictate);
            dictate.CheckedChanged+=delegate{withKeys=dictate.Checked;};
            TextAt("左 Ctrl + 左 Alt + 左 Shift，松手结束。\n取消勾选后，只将声音送入 CABLE Output。",9.1f,26,297,367,48,muted);
            string keyFile=Path.Combine(dataDir,"allow-shortcuts");
            allowShortcuts=File.Exists(keyFile);
            var shortcuts=new CheckBox{Text="允许粘贴和回车",Checked=allowShortcuts,ForeColor=ink,
                Location=new Point(U(26),U(350)),Size=new Size(U(350),U(28)),Cursor=Cursors.Hand};
            Controls.Add(shortcuts);
            shortcuts.CheckedChanged+=delegate{
                allowShortcuts=shortcuts.Checked;
                try {
                    if(allowShortcuts)File.WriteAllText(keyFile,"1");
                    else File.Delete(keyFile);
                } catch(Exception) {status.Text="本次生效，未能保存快捷键设置";}
            };
            TextAt("手机可在当前窗口按 Ctrl + V 或 Enter，可能发送消息。",9.1f,26,380,370,27,muted);
            ActionAt("蓝牙设置",26,421,109,delegate{Process.Start("ms-settings:bluetooth");});
            ActionAt("忘记手机",148,421,109,Forget);
            ActionAt("退出接收",270,421,118,ExitReceiver);
            ActionAt("安装向导",26,469,109,OpenGuide);
            TextAt("关闭窗口后仍在托盘接收。",8.8f,148,469,242,36,muted);
            tray=new NotifyIcon{Icon=Icon,Text="语键 · 蓝牙收音",Visible=true};
            tray.MouseClick+=delegate(object sender,MouseEventArgs e) {
                if(e.Button==MouseButtons.Left) Restore(); };
            var menu=new ContextMenuStrip();
            menu.Items.Add("打开语键",null,delegate{Restore();});
            menu.Items.Add("断开并退出",null,delegate{ExitReceiver();});
            tray.ContextMenuStrip=menu;
            Resize+=delegate{if(WindowState==FormWindowState.Minimized) Hide();};
            worker=new Thread(Run) {IsBackground=true,Name="SayKey RFCOMM"};
            Shown+=delegate{worker.Start();};
        }
        FirstRun guide;
        void OpenGuide() {
            if(guide!=null&&!guide.IsDisposed){guide.Activate();return;}
            guide=new FirstRun(dataDir);
            guide.Show(this);
        }
        internal void OfferGuide() {
            if(!FirstRun.Completed(dataDir)) OpenGuide();
        }
        void Restore() {Show(); WindowState=FormWindowState.Normal; Activate();}
        void ExitReceiver() {exitRequested=true; Close();}
        protected override void WndProc(ref Message m) {
            if(m.Msg==Program.ActivateMessage) { Restore(); return; }
            base.WndProc(ref m);
        }
        void ShowCode(){pin.Text=secret.Substring(0,3)+"  "+secret.Substring(3);}
        void Forget() {
            lock(gate) {
                if(File.Exists(trustFile)) {
                    try {File.Delete(trustFile);}
                    catch(Exception) {status.Text="无法清除配对记录";return;}
                }
                approved=null; secret=NewPin(); ShowCode();
                if(active!=null) active.Interrupt();
            }
            Report("等待手机连接");
        }
        void Report(string message) {
            if(stopping) return;
            try {
                BeginInvoke((Action)delegate {
                    if(stopping) return;
                    status.Text=message; tray.Text="语键 · "+message.Substring(0,Math.Min(52,message.Length));
                    dictate.Enabled=!message.StartsWith("正在收音");
                    ShowCode();
                });
            } catch(InvalidOperationException) {}
        }
        bool CanUse(Radio.Peer peer) {
            return !stopping && allowShortcuts && active==peer && approved==peer.Id;
        }
        char SendShortcut(Radio.Peer peer,Shortcut key,bool justFinished) {
            IntPtr target=GetForegroundWindow();
            uint pid;
            lock(gate){if(!CanUse(peer))return 'L';}
            if(target==IntPtr.Zero || GetWindowThreadProcessId(target,out pid)==0 || pid==ownPid)return 'W';
            if(key==Shortcut.Paste) {
                char result=PasteGuard.Wait(justFinished,()=>GetForegroundWindow()==target);
                if(result!='K')return result;
            }
            lock(gate) {
                if(!CanUse(peer))return 'L';
                if(GetForegroundWindow()!=target)return key==Shortcut.Paste?'M':'W';
                return WeTypeKeys.Tap(key);
            }
        }
        void Serve(Radio.Peer peer) {
            bool trusted;
            lock(gate) { if(stopping) return; active=peer; trusted=approved==peer.Id; }
            try {
                Session session=null;
                session=new Session(peer,delegate {return new Speech(withKeys ? new WeTypeKeys() : null);},Report,
                    key=>SendShortcut(peer,key,withKeys && session.JustFinished));
                if(!session.Authorize(trusted,delegate(string provided) {
                    lock(gate) {
                        if(provided!=secret || stopping) return false;
                        File.WriteAllText(trustFile,peer.Id);
                        approved=peer.Id; secret=NewPin(); return true;
                    }
                })) { Report("连接码不正确，请重新连接"); Thread.Sleep(900); return; }
                session.Run();
            } finally {lock(gate) {active=null;} }
        }
        void Run() {
            while(!stopping) {
                try {
                    using(var server=new Radio()) {
                        lock(gate){if(stopping) return; radio=server;}
                        try {
                            while(!stopping) {
                                Report("等待手机连接");
                                using(var peer=server.Accept()) {
                                    try { Serve(peer); }
                                    catch(Exception e) {
                                        if(!stopping) {
                                            if(e.Message.Contains("CABLE") || e.Message.Contains("快捷键") || e.Message.Contains("Ctrl")) {
                                                Report(e.Message); Pause(3200);
                                            } else {Report("已断开，等待手机重连"); Pause(600);}
                                        }
                                    }
                                }
                            }
                        } finally {lock(gate){radio=null;}}
                    }
                } catch(Exception ex) {
                    if(stopping) break;
                    Report(ex.Message); Pause(3500);
                }
            }
        }
        void Pause(int ms){for(int i=0;i<ms && !stopping;i+=100) Thread.Sleep(100);}
        protected override void OnFormClosing(FormClosingEventArgs e) {
            // Keep the same RFCOMM listener and any active speech session on X or Alt+F4.
            if(e.CloseReason==CloseReason.UserClosing && !exitRequested) {
                e.Cancel=true;
                Hide();
                base.OnFormClosing(e);
                return;
            }
            base.OnFormClosing(e);
            if(e.Cancel) {exitRequested=false;return;}
            stopping=true;
            lock(gate) { if(active!=null) active.Interrupt(); if(radio!=null) radio.Stop(); }
            if(worker.IsAlive) worker.Join(4000);
            tray.Visible=false; tray.Dispose();
        }
    }
    class Program {
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        public static readonly int ActivateMessage=RegisterWindowMessage("SayKey.Restore.0dc7ecd0");
        [STAThread] static void Main() {
            bool owner;
            using(var mutex=new Mutex(true,@"Local\SayKey.0dc7ecd0",out owner)) {
                if(!owner){PostMessage((IntPtr)0xffff,ActivateMessage,IntPtr.Zero,IntPtr.Zero);return;}
                SetProcessDPIAware();
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                using(var receiver=new Receiver()) {
                    receiver.Shown+=delegate { receiver.OfferGuide(); };
                    Application.Run(receiver);
                }
            }
        }
    }
}
