using System;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
public static class Thin {
 const string G="gdi32.dll";
 [DllImport(G)]static extern IntPtr CreateCompatibleDC(IntPtr h);
 [DllImport(G)]static extern bool DeleteDC(IntPtr h);
 [DllImport(G)]static extern bool DeleteObject(IntPtr h);
 [DllImport(G)]static extern IntPtr SelectObject(IntPtr h,IntPtr o);
 [DllImport(G)]static extern IntPtr CreateDIBSection(IntPtr h,int[] info,uint usage,out IntPtr bits,IntPtr section,uint offset);
 [DllImport(G,CharSet=CharSet.Unicode)]static extern IntPtr CreateFontW(int height,int width,int angle,int orientation,int weight,uint italic,uint underline,uint strike,uint charset,uint output,uint clip,uint quality,uint pitch,string face);
 [DllImport(G,CharSet=CharSet.Unicode)]static extern int GetTextFaceW(IntPtr h,int size,StringBuilder b);
 [DllImport(G)]static extern int SetTextColor(IntPtr h,int c);
 [DllImport(G)]static extern int SetBkMode(IntPtr h,int mode);
 [DllImport(G)]static extern bool GdiFlush();
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int DrawTextW(IntPtr h,string s,int n,[In,Out]int[] rect,int flags);
 public const int W=664,H=142;
 public static string Face;
 public static byte[] Render(string line){
 IntPtr dc=CreateCompatibleDC(IntPtr.Zero),bmp=IntPtr.Zero,font=IntPtr.Zero;
 try{
 bmp=CreateDIBSection(dc,new[]{40,W*2,H*2,2097153,0,0,0,0,0,0,0},0,out var bits,IntPtr.Zero,0);
 if(bmp==IntPtr.Zero||dc==IntPtr.Zero)throw new Exception("DIB");
 SelectObject(dc,bmp);
 font=CreateFontW(-54,0,0,0,300,0,0,0,1,0,0,4,0,"Microsoft YaHei Light");
 if(font==IntPtr.Zero)throw new Exception("font");
 SelectObject(dc,font);
 var face=new StringBuilder(100);GetTextFaceW(dc,100,face);Face=face.ToString();
 SetTextColor(dc,0xffffff);SetBkMode(dc,1);
 var data=new byte[W*H*16];Marshal.Copy(data,0,bits,data.Length);
 int[] r={4,0,2*W-4,H*2};
 const int flags=16|2048|8192;
 int height=DrawTextW(dc,line,-1,r,flags|1024);
 if(height<=0||height>2*H)throw new Exception("layout "+height);
 r[1]=(2*H-height)/2;r[2]=2*W-4;r[3]=2*H;
 DrawTextW(dc,line,-1,r,flags);GdiFlush();Marshal.Copy(bits,data,0,data.Length);
 byte[] rgba=new byte[W*H*4];int ink=0;
 for(int y=0;y<H;y++)for(int x=0;x<W;x++){
 int i=(y*2*W+x)*8,j=(y*W+x)*4;
 rgba[j]=68;rgba[j+1]=57;rgba[j+2]=54;
 ink+=rgba[j+3]=(byte)((data[i]+data[i+4]+data[i+8*W]+data[i+8*W+4])/4);
 }
 if(ink==0)throw new Exception("empty");
 return rgba;
 }finally{DeleteDC(dc);DeleteObject(font);DeleteObject(bmp);}
 }
#if CHECK
 public static void Check(){
 foreach(var l in File.ReadLines("lines.tsv"))if(l.StartsWith("10049:1\t")){
 var a=Render(l.Split('\t')[1]);Console.WriteLine(Face+" "+a.Length);
 File.WriteAllBytes("sample.rgba",a);return;}
 throw new Exception();
 }
#endif
}
