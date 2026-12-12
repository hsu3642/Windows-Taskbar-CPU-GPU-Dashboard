using System;
using System.Reflection;
using System.Drawing;
using TaskbarTemps;
class GlassCheck {
  static void Main(){
    var bg=typeof(Meter).GetMethod("Glass",BindingFlags.Static|BindingFlags.NonPublic);
    var v=new Values{Cpu=100,Gpu=100,CpuUsage=100,GpuUsage=100,HighestMHz=5586,GpuMHz=1935};
    int cases=0;
    foreach(float s in new[]{30f/38,38f/38,45f/38,52f/38,60f/38,68f/38,75f/38,90f/38,1.25f,1.5f,1.75f,2f,2.25f,2.5f,3f}){
      float min=999;
      foreach(bool light in new[]{false,true})foreach(bool compact in new[]{false,true})
      foreach(DisplayMode mode in Enum.GetValues(typeof(DisplayMode)))foreach(bool rotating in new[]{false,true})foreach(int number in new[]{-1,9,25,99,100}){v.Cpu=v.Gpu=v.CpuUsage=v.GpuUsage=number;
        v.HighestMHz=number<0 ? -1 : 5999;v.GpuMHz=number<0 ? -1 : 2895;
        int w=Meter.Width(rotating?DisplayMode.Frequency:mode,compact);
        using(var m=Meter.Paint(v,s,compact,light,mode,-1,rotating))
        using(var b=(Bitmap)bg.Invoke(null,new object[]{w,s,light})){
          if(m.Width!=Math.Round(w*s)||m.Height!=Math.Round(Meter.Height*s))throw new Exception("dimensions");
          if(m.GetPixel(0,0).A>0||m.GetPixel(m.Width-1,m.Height-1).A>0)throw new Exception("corner");
          if(m.GetPixel((int)(10*s),m.Height/2).A==0)throw new Exception("hit area");
          int count=0;
          for(int x=(int)(m.Width/2-3*s);x<=m.Width/2;x++)
            for(int y=0;y<m.Height;y++)
              if(m.GetPixel(x,y).ToArgb()!=b.GetPixel(x,y).ToArgb())throw new Exception("unexpected divider");
          int tone=b.GetPixel(b.Width/2,b.Height/2).ToArgb();
          for(int p=b.Width/4;p<3*b.Width/4;p+=5)
            for(int y=(int)Math.Ceiling(4*s); y<b.Height-4*s; y++)
              if(b.GetPixel(p,y).ToArgb()!=tone)throw new Exception("nonuniform fill");
          for(int y=0;y<m.Height;y++)for(int x=0;x<m.Width;x++){
            if(m.GetPixel(x,y).ToArgb()==b.GetPixel(x,y).ToArgb())continue;
            float dx=Math.Max(0,Math.Abs(x+.5f-m.Width/2f)-(m.Width-m.Height)/2f);
            float dy=y+.5f-m.Height/2f;
            min=Math.Min(min,(float)((m.Height/2f-Math.Sqrt(dx*dx+dy*dy))/s)-1.5f);
            count++;
          }
          if(count<250)throw new Exception("missing text");
          cases++;
        }
      }
      Console.WriteLine("Scale {0}: minimum clearance from rim {1:F1}px",s,min);
      if(min<2)throw new Exception("near rim");
    }
    Console.WriteLine("Verified "+cases+" layouts");
  }
}
