using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class IconMaker
{
    static void Main(string[] args)
    {
        int[] sizes = {16,24,32,48,64,128,256};
        using (BinaryWriter output=new BinaryWriter(File.Create(args[0])))
        {
            output.Write((short)0); output.Write((short)1); output.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            foreach(int size in sizes)
            using(Bitmap b=new Bitmap(size,size,PixelFormat.Format32bppArgb))
            using(Graphics g=Graphics.FromImage(b))
            using(MemoryStream stream=new MemoryStream())
            {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.ScaleTransform(size/100f,size/100f);
                GraphicsPath box=new GraphicsPath();
                box.AddArc(1,1,44,44,180,90); box.AddArc(55,1,44,44,270,90);
                box.AddArc(55,55,44,44,0,90); box.AddArc(1,55,44,44,90,90); box.CloseFigure();
                using (var fill=new LinearGradientBrush(new Rectangle(0,0,100,100),Color.FromArgb(22,190,167),Color.FromArgb(0,111,107),70))
                    g.FillPath(fill,box);
                g.TranslateTransform(50,50); g.RotateTransform(-13); g.TranslateTransform(-50,-50);
                GraphicsPath fish=new GraphicsPath();
                fish.AddBezier(32,51,54,20,81,32,86,51);
                fish.AddBezier(86,51,77,77,46,73,32,55);
                fish.AddBezier(32,55,27,65,10,73,17,55);
                fish.AddBezier(17,55,19,52,19,52,17,48);
                fish.AddBezier(17,48,9,30,23,38,32,51);
                g.FillPath(Brushes.White,fish);
                g.FillEllipse(new SolidBrush(Color.Teal),66,43,8,8);
                g.FillEllipse(Brushes.White,80,24,8,8);
                b.Save(stream,ImageFormat.Png);
                output.Write((byte)size); output.Write((byte)size); output.Write((short)0);
                output.Write((short)1); output.Write((short)32); output.Write((int)stream.Length); output.Write(offset);
                long pos=output.BaseStream.Position;
                output.BaseStream.Position=offset; output.Write(stream.ToArray()); offset+=(int)stream.Length;
                output.BaseStream.Position=pos;
            }
        }
    }
}
