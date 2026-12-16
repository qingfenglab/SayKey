using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SayKey {
    // This guide opens external destinations only after a click. No installer is run here.
    sealed class FirstRun : Form {
        internal const string Driver="https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip";
        internal const string WeType="https://z.weixin.qq.com/";
        internal const string Phone="https://github.com/qingfenglab/SayKey/releases/latest/download/SayKey.apk";
        const string Resource="SayKey.apk";
        const string Flag="guide-v1-done";
        readonly string dir;
        readonly float scale;
        readonly Color ink=Color.FromArgb(24,44,57), muted=Color.FromArgb(69,91,105),
            green=Color.FromArgb(0,106,88), light=Color.FromArgb(229,246,240);
        readonly Label stage,title,first,second,third;
        readonly Button action,extra,back,next;
        int page;
        bool offerDownload;
        readonly bool bundled;
        static bool HasPackage() {
            using(Stream stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource))
                return stream!=null;
        }
        internal static bool Completed(string path){return File.Exists(Path.Combine(path,Flag));}
        [DllImport("user32.dll")] static extern uint GetDpiForSystem();
        int D(int n){return (int)Math.Round(n*scale);}
        Font TypeFace(float size,bool bold){
            return new Font("Microsoft YaHei UI",size*scale,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        }
        Label Line(int y,int h,float size,Color color,bool bold) {
            Label l=new Label {Location=new Point(D(26),D(y)),Size=new Size(D(444),D(h)),
                Font=TypeFace(size,bold),TextAlign=ContentAlignment.MiddleLeft,ForeColor=color,
                BackColor=Color.White,UseMnemonic=false};
            Controls.Add(l);return l;
        }
        Button Command(int x,int y,int w,string text,bool primary,Action run) {
            Button b=new Button{Location=new Point(D(x),D(y)),Size=new Size(D(w),D(39)),
                Font=TypeFace(14,true),Text=text,ForeColor=primary?Color.White:green,
                FlatStyle=FlatStyle.Flat,BackColor=primary?green:light,Cursor=Cursors.Hand};
            b.FlatAppearance.BorderSize=0;
            b.Click+=delegate{run();};Controls.Add(b);return b;
        }
        internal FirstRun(string folder):this(folder,GetDpiForSystem()/96f,HasPackage()){}
        internal FirstRun(string folder,float zoom,bool hasPhone) {
            scale=zoom;dir=folder;bundled=hasPhone;
            AutoScaleMode=AutoScaleMode.None;Text="语键  ·  安装向导";
            FormBorderStyle=FormBorderStyle.FixedDialog;BackColor=Color.White;
            StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(D(496),D(398));
            MaximizeBox=false;MinimizeBox=false;ShowInTaskbar=false;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            stage=Line(18,26,14,green,true);title=Line(51,42,24,ink,true);
            first=Line(102,28,15,ink,true);
            second=Line(136,54,15,muted,false);
            action=Command(26,203,211,"",false,PrimaryAction);
            extra=Command(249,203,221,"",false,SecondaryAction);
            third=Line(251,59,14,muted,false);
            var divider=new Panel{BackColor=light,Location=new Point(D(26),D(319)),Size=new Size(D(444),D(1))};
            Controls.Add(divider);
            back=Command(26,339,126,"",false,delegate{if(page==0)Close();else Go(page-1);});
            next=Command(259,339,211,"",true,delegate{
                if(page<2){Go(page+1);return;}
                try { Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,Flag),"1"); }
                catch(IOException) {} catch(UnauthorizedAccessException) {}
                Close();
            });
            AcceptButton=next; CancelButton=null;
            Render(0,-2);
            Shown+=delegate{Go(0);};
        }
        void Go(int n){
            int ports=-1;
            if(n==0) {
                try {ports=Cable.Probe();} catch(COMException) {} catch(InvalidCastException) {}
            }
            Render(n,ports);
            next.Focus();
        }
        internal void Render(int n,int ports) {
            page=n;offerDownload=n==0&&ports==0;
            stage.Text="语键     /     第 "+(n+1)+" 步，共 3 步";
            back.Text=n==0?"稍后设置":"上一步";
            next.Text=n==0?"下一步，设置输入法":n==1?"下一步，连接手机":"回到电脑看连接码";
            if(n==0) {
                title.Text="让电脑收到手机的声音";
                if(ports==3) {
                    first.Text="已检测到 VB-CABLE，直接点下一步。";
                    second.Text="下一步只需在输入法里选 CABLE Output。";
                    action.Text="打开声音设置";
                } else if(ports!=0) {
                    first.Text=ports==-2?"正在检查虚拟声卡…":ports<0?"暂时无法检查声音设备。":"虚拟声卡的两个端口没有同时启用。";
                    second.Text="在系统声音设置里检查 CABLE Input 和 CABLE Output。\n如果已经装过驱动，先重启电脑，再重新检测。";
                    action.Text="打开声音设置";
                } else {
                    first.Text="未检测到 VB-CABLE。装过的话，先检查是否启用。";
                    second.Text="下载后右键 ZIP → 全部解压。在解压后的文件夹里，\n右键 "+(Environment.Is64BitOperatingSystem?"VBCABLE_Setup_x64.exe":"VBCABLE_Setup.exe")+" → 以管理员身份运行。";
                    action.Text="下载官方驱动 ZIP";
                }
                extra.Text="重新检测";
                third.Text=ports==3?"不需要改电脑的默认麦克风。":"首次安装点 Install Driver，重启电脑后再打开语键。\n只用粘贴和回车，可以直接跳过前两步。";
            } else if(n==1) {
                title.Text="把输入法的麦克风选对";
                first.Text="打开电脑上的微信输入法，找到语音输入设置。";
                second.Text="麦克风选 CABLE Output，别选成 Input。\n把按住说话的快捷键设为左 Ctrl + 左 Alt + 左 Shift。";
                action.Text="微信输入法官网";extra.Text="打开声音设置";
                third.Text="用其他听写软件？先在语键取消同步微信语音快捷键，\n再到听写软件里选 CABLE Output，开启听写。";
            } else {
                title.Text="装好手机端，配对电脑";
                first.Text=bundled?"手机已装好语键？直接去蓝牙配对。":"用安卓手机安装同一版本的 SayKey.apk。";
                second.Text=bundled?"点「另存安卓安装包」，用 USB 把文件传到手机后安装。\n打开两端蓝牙，添加设备，确认两边的配对数字一致。":"打开两端蓝牙，在电脑添加设备并确认配对。\n在手机上允许语键使用附近设备和麦克风。";
                action.Text=bundled?"另存安卓安装包":"下载安卓安装包";extra.Text="打开蓝牙设置";
                third.Text="手机点「选择电脑」，允许附近设备和麦克风，输入 6 位码。\n电脑点一下输入框，手机按住说话，松手看文字。";
            }
        }
        void Launch(string uri) {
            try{Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
            catch(Exception){MessageBox.Show(this,"请手动打开\n"+uri,"语键");}
        }
        void PrimaryAction(){
            if(page==0){Launch(offerDownload?Driver:"ms-settings:sound");return;}
            if(page==1){Launch(WeType);return;}
            if(!bundled){Launch(Phone);return;}
            using(var dialog=new SaveFileDialog{FileName=Resource,Filter="安卓安装包 (*.apk)|*.apk",
                    DefaultExt="apk",Title="保存后把安装包传到安卓手机",OverwritePrompt=true}) {
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                try{
                    using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource))
                    using(var target=dialog.OpenFile())source.CopyTo(target);
                    first.Text="安装包已保存。把它传到手机，打开文件完成安装。";
                }catch(Exception){MessageBox.Show(this,"保存失败，请换一个可写入的文件夹再试。","语键");}
            }
        }
        void SecondaryAction(){
            if(page==0){Go(0);return;}
            Launch(page==1?"ms-settings:sound":"ms-settings:bluetooth");
        }
    }
}
