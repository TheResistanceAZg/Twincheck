using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
internal static class IconArt {
    static GraphicsPath R(float x,float y,float w,float h,float r){
        var p=new GraphicsPath();float d=r*2;
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
        p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
    }
    static byte[] ImageAt(int size){
        using(var img=new Bitmap(size,size))
        using(var g=Graphics.FromImage(img))
        using(var data=new MemoryStream()){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(size/36f,size/36f);
            using(var fill=new SolidBrush(Color.FromArgb(0,110,98)))
            using(var white=new Pen(Color.White,size>=32?2.1f:2.5f))
            using(var pale=new Pen(Color.FromArgb(165,244,212),2.15f))
            using(var backing=R(0.5f,0.5f,35,35,9))
            using(var one=R(7.7f,6.6f,14,18,3))
            using(var two=R(14,12,14,18,3)){
                g.FillPath(fill,backing);g.DrawPath(pale,one);g.FillPath(fill,two);g.DrawPath(white,two);
                white.LineJoin=LineJoin.Round;
                g.DrawLines(white,new[]{new PointF(17,21),new PointF(20,24),new PointF(25,18)});
            }
            img.Save(data,ImageFormat.Png);return data.ToArray();
        }
    }
    public static void Main(){
        int[] sizes={16,20,24,32,40,48,64,128,256};
        using(var output=new BinaryWriter(File.Create("Twincheck.ico"))){
            output.Write((short)0);output.Write((short)1);output.Write((short)sizes.Length);
            int off=6+16*sizes.Length;
            byte[][] images=new byte[sizes.Length][];
            for(int i=0;i<sizes.Length;i++){
                images[i]=ImageAt(sizes[i]);byte n=(byte)sizes[i];
                output.Write(n);output.Write(n);output.Write((short)0);output.Write((short)1);output.Write((short)32);
                output.Write(images[i].Length);output.Write(off);off+=images[i].Length;
            }
            foreach(var data in images)output.Write(data);
        }
    }
}
