using System;
using System.Drawing;
using System.IO;
using System.Text;
using TaskbarTemps;

class LayoutTests {
    static int total,shown,auto,hidden,edge;
    static void Check(bool condition,string reason) { if(!condition)throw new Exception(reason); }
    static int Px(int logical,int scale) {return (int)Math.Round(logical*scale/100.0);}
    static void Main() {
        int[,] screens={{1024,768},{1280,720},{1366,768},{1600,900},{1920,1080},{1920,1200},
                        {2560,1440},{3440,1440},{3840,2160},{5120,2880}};
        using(var csv=new StreamWriter("layouts.csv",false,Encoding.UTF8)){
            csv.WriteLine("profile,width,height,percent,barHeight,trayStart,lastButtonRight,mode,rotation,forceCompact,outcome,compact,x,y,w,h");
            for(int i=0;i<screens.GetLength(0);i++)
            foreach(int percent in new[]{100,125,150,175,200,225,250,300})
            foreach(string profile in new[]{"Win10-bottom","Win10-small-top","Win11-left","Win11-center"}){
                int w=screens[i,0], h=screens[i,1];
                bool small=profile=="Win10-small-top",center=profile=="Win11-center";
                int bh=Px(small ? 30 : profile=="Win10-bottom" ? 40 : 48,percent);
                int trayWidth=Px(300,percent);
                var screen=new Rectangle(0,0,w,h);
                var bar=new Rectangle(0,small?0:h-bh,w,bh);
                var tray=new Rectangle(w-trayWidth,bar.Top,trayWidth,bh);
                int buttons=center ? w/2+Px(188,percent) : Px(small?390:530,percent);
                buttons=Math.Min(buttons,tray.Left);
                foreach(DisplayMode mode in Enum.GetValues(typeof(DisplayMode)))
                foreach(bool rotate in new[]{false,true})
                foreach(bool force in new[]{false,true}){
                    Rectangle target; bool compact; float factor;
                    DisplayMode frame=rotate ? DisplayMode.Frequency : mode;
                    string result=Placement.Calculate(screen,bar,tray,buttons,(uint)(96*percent/100),force,frame,
                        out target,out compact,out factor);
                    double expected=(double)Math.Min(percent/100f,bh/38f);
                    Check(Math.Abs(factor-expected)<0.0001,"wrong scaling");
                    int normal=(int)Math.Round((frame==DisplayMode.Frequency?292:250)*(float)expected);
                    int narrow=(int)Math.Round((frame==DisplayMode.Frequency?248:206)*(float)expected);
                    int available=tray.Left-(int)Math.Round(8*expected)-buttons-(int)Math.Round(6*expected);
                    if(available<narrow){
                        Check(result=="no space" && target.IsEmpty,"must avoid overlap");hidden++;
                    }else{
                        Check(result=="visible","unnecessary hiding");
                        Check(compact==(force || available<normal),"compact selection");
                        Check(bar.Contains(target) && screen.Contains(target) && !target.IntersectsWith(tray),"outside bar");
                        Check(target.Left>buttons && target.Right<tray.Left && target.Width==(compact?narrow:normal),"bad edges");
                        Check(Math.Abs(target.Top+target.Bottom-bar.Top-bar.Bottom)<=1,"not centered");
                        using(var bitmap=Meter.Paint(new Values{Cpu=100,Gpu=100,CpuUsage=100,GpuUsage=100,
                            HighestMHz=5999,GpuMHz=2895},factor,compact,false,mode,-1,rotate))
                            Check(bitmap.Size==target.Size,"bitmap bounds");
                        if(!force && compact)auto++;
                        shown++;
                    }
                    csv.WriteLine(String.Join(",",new object[]{profile,w,h,percent,bh,tray.Left,buttons,mode,rotate,force,
                        result,compact,target.X,target.Y,target.Width,target.Height}));
                    total++;
                }
            }
        }
        foreach(int x in new[]{-1920,0,1920}) {
            var s=new Rectangle(x,-200,1920,1080);
            var b=new Rectangle(x,840,1920,40);
            var t=new Rectangle(x+1600,840,320,40);
            Rectangle a; bool c; float f;
            foreach(int free in new[]{205,206,249,250,291,292}){
                string r=Placement.Calculate(s,b,t,t.Left-free-14,96,false,DisplayMode.Usage,out a,out c,out f);
                Check(free<206 ? r=="no space" : r=="visible" && c==(free<250) && s.Contains(a),"boundary");edge++;
            }
            Check(Placement.Calculate(s,b,Rectangle.Empty,x,96,false,DisplayMode.Usage,out a,out c,out f)=="no tray","no tray");edge++;
            b.Y+=35;
            Check(Placement.Calculate(s,b,t,x,96,false,DisplayMode.Usage,out a,out c,out f)=="hidden taskbar","auto hide");edge++;
            b=new Rectangle(x,-200,40,1080);
            Check(Placement.Calculate(s,b,t,x,96,false,DisplayMode.Usage,out a,out c,out f)=="hidden taskbar","vertical");edge++;
        }
        Console.WriteLine("PASS geometries {0}, bar {1}, auto compact {2}, tray fallback {3}, edge cases {4}",total,shown,auto,hidden,edge);
    }
}
