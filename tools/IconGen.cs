using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
class IconGen {
    static void Main(string[] args) {
        using(var stream=File.Create(args[0]))
        using(var writer=new BinaryWriter(stream))
        using(var data=new MemoryStream())
        using(var bmp=new Bitmap(128,128))
        using(var g=Graphics.FromImage(bmp))
        using(var p=new GraphicsPath())
        using(var body=new SolidBrush(Color.FromArgb(18,44,54)))
        using(var mint=new Pen(Color.FromArgb(97,226,192),25))
        using(var pen=new Pen(Color.White,7)) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            p.AddArc(2,2,58,58,180,90);p.AddArc(68,2,58,58,270,90);
            p.AddArc(68,68,58,58,0,90);p.AddArc(2,68,58,58,90,90);
            p.CloseFigure();g.FillPath(body,p);
            mint.StartCap=mint.EndCap=pen.StartCap=pen.EndCap=LineCap.Round;
            g.DrawLine(mint,64,37,64,62);g.DrawArc(pen,35,32,58,58,0,180);
            g.DrawLine(pen,64,91,64,103);g.DrawLine(pen,52,103,76,103);
            bmp.Save(data,ImageFormat.Png);
            writer.Write(new byte[]{0,0,1,0,1,0,128,128,0,0,1,0,32,0});
            writer.Write((int)data.Length);writer.Write(22);writer.Write(data.ToArray());
        }
    }
}
