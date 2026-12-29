using System;using System.IO;using System.Drawing;using System.Drawing.Drawing2D;
class IconBuild{
 static void Main(){
 int[] sizes={16,20,24,32,40,48,64,128,256};
 using(var w=new BinaryWriter(File.Create("Chark.ico"))){
 w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);int offset=6+16*sizes.Length;
 foreach(int n in sizes){
 using(var b=new Bitmap(n,n))using(var g=Graphics.FromImage(b)){
 g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(n/256f,n/256f);
 var r=new GraphicsPath();r.AddArc(4,4,64,64,180,90);r.AddArc(188,4,64,64,270,90);r.AddArc(188,188,64,64,0,90);r.AddArc(4,188,64,64,90,90);r.CloseFigure();
 g.FillPath(new LinearGradientBrush(new Point(35,5),new Point(210,252),Color.FromArgb(16,183,255),Color.FromArgb(32,48,228)),r);
 var pen=new Pen(Color.White,n<32?26:22){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
 var a=new GraphicsPath();a.AddLine(67,68,67,119);a.AddArc(67,86,66,66,180,-90);a.AddLine(100,152,194,152);g.DrawPath(pen,a);
 g.DrawLines(pen,new Point[]{new Point(151,109),new Point(194,152),new Point(151,195)});
 g.FillEllipse(new SolidBrush(Color.White),48,44,38,38);
 var m=new MemoryStream();b.Save(m,System.Drawing.Imaging.ImageFormat.Png);var bytes=m.ToArray();
 w.Write((byte)n);w.Write((byte)n);w.Write((short)0);w.Write((short)1);w.Write((short)32);w.Write(bytes.Length);w.Write(offset);
 long pos=w.BaseStream.Position;w.BaseStream.Position=offset;w.Write(bytes);offset+=bytes.Length;w.BaseStream.Position=pos;
 }}}
 }}
