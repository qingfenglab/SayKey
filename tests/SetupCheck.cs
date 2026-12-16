using System;
using System.IO;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using System.Security.Cryptography;

namespace SayKey {
    static class SetupCheck {
        static void Check(bool ok,string what) {if(!ok)throw new InvalidDataException(what);}
        static string Hash(Stream data){using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(data));}
        [STAThread] static void Main(string[] args){
            try {RunChecks(args);}
            catch(Exception e) { Console.Error.WriteLine(e.Message);Environment.ExitCode=1; }
        }
        static void RunChecks(string[] args) {
            Check(Cable.MatchesPort(0,"CABLE Input (VB-Audio Virtual Cable)"),"playback");
            Check(Cable.MatchesPort(1,"CABLE Output (VB-Audio Virtual Cable)"),"recording");
            Check(!Cable.MatchesPort(0,"CABLE Output (VB-Audio Virtual Cable)"),"wrong port");
            Check(!Cable.MatchesPort(0,"Speakers")&&!Cable.MatchesPort(1,null),"unrelated");
            var app=Assembly.Load(File.ReadAllBytes(@"out\SayKey.exe"));
            using(var inExe=app.GetManifestResourceStream("SayKey.apk"))
            using(var file=File.OpenRead(@"out\SayKey.apk"))
                Check(inExe!=null&&Hash(inExe)==Hash(file),"embedded APK");
            Console.WriteLine("PASS: endpoint names, embedded APK matches the standalone file.");
            if(Array.IndexOf(args,"--preview")<0)return;
            Application.EnableVisualStyles();
            foreach(float zoom in new float[]{1,1.25f,1.5f,2}) {
                using(var guide=new FirstRun("build",zoom,true)) {
                    guide.StartPosition=FormStartPosition.Manual;
                    guide.Location=new Point(-20000,-20000);
                    guide.Opacity=0;
                    guide.Show();
                    for(int i=0;i<6;i++) {
                        int[] states={0,1,3,-1,0,0};
                        guide.Render(Math.Max(0,i-3),states[i]);
                        using(var bmp=new Bitmap(guide.Width,guide.Height)){
                            guide.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));
                            if(zoom==1)bmp.Save("build/guide-"+i+".png");
                        }
                        foreach(Control control in guide.Controls) {
                            if(!(control is Label || control is Button)) continue;
                            var flags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix;
                            if(control is Button)flags=TextFormatFlags.SingleLine;
                            var size=TextRenderer.MeasureText(control.Text,control.Font,new Size(control.Width,10000),flags);
                            Check(size.Height<=control.Height+1 && size.Width<=control.Width+1,"clipping "+i+" "+zoom+" "+size+" "+control.Size+" "+control.Text);
                        }
                    }
                }
            }
            Console.WriteLine("PASS: six guide states at 100, 125, 150 and 200 percent.");
        }
    }
}
