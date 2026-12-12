using System;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace TaskbarTemps {
    internal static class Taskbar {
        [StructLayout(LayoutKind.Sequential)] internal struct Rect {
            public int l,t,r,b;
            internal int Width {get{return r-l;}}
            internal int Height {get{return b-t;}}
        }
        [StructLayout(LayoutKind.Sequential, Pack=1)]
        struct Blend { public byte op,flags,alpha,format; }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string name);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent, IntPtr prev,string cls,string name);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr w,out Rect r);
        [DllImport("user32.dll")]internal static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr w);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr w,StringBuilder n,int size);
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr h,IntPtr dc);
        [DllImport("user32.dll")]static extern bool UpdateLayeredWindow(IntPtr w,IntPtr dst,ref Point pos,ref Size size,IntPtr src,ref Point origin,int key,ref Blend blend,uint flags);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr w,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point pt);
        [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,int flag);
        [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr h);
        [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc, IntPtr bitmap);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int cmd);
        static IntPtr bar;
        internal static string Geometry="";
        internal static bool Checking=false;
        internal static bool Light() {
            try { return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","SystemUsesLightTheme",0))==1; }
            catch(Exception){return false;}
        }
        static bool Fullscreen(IntPtr myWindow,Rectangle screen) {
            IntPtr fg=GetForegroundWindow();
            if (fg==IntPtr.Zero || fg==bar || fg==myWindow || IsIconic(fg) || !IsWindowVisible(fg)) return false;
            Rect a;
            if (!GetWindowRect(fg,out a) || a.l>screen.Left || a.t>screen.Top || a.r<screen.Right || a.b<screen.Bottom) return false;
            StringBuilder name=new StringBuilder(100);
            GetClassName(fg,name,name.Capacity);
            string c=name.ToString();
            return c!="WorkerW" && c!="Progman" && c!="Shell_TrayWnd" && c!="Windows.UI.Core.CoreWindow";
        }
        internal static string Layout(IntPtr handle,bool preferSmall,DisplayMode display,out Rectangle target,out bool small,out float scale) {
            target=Rectangle.Empty; small=preferSmall; scale=1;
            bar=FindWindow("Shell_TrayWnd",null);
            Rect r,tr;
            if(bar==IntPtr.Zero || !IsWindowVisible(bar) || !GetWindowRect(bar,out r))return "no taskbar";
            Rectangle screen=Screen.FromHandle(bar).Bounds;
            if(r.Width<=r.Height || r.b>screen.Bottom+3 || r.t<screen.Top-3 || r.Height<24)return "hidden taskbar";
            IntPtr tray=FindWindowEx(bar,IntPtr.Zero,"TrayNotifyWnd",null);
            if(tray==IntPtr.Zero || !GetWindowRect(tray,out tr) || tr.l<=r.l || tr.l>r.r || tr.Width<12) return "no tray";
            uint dpi;
            try {dpi=GetDpiForWindow(bar);}catch(EntryPointNotFoundException){dpi=96;}
            var strip=Rectangle.FromLTRB(r.l,r.t,r.r,r.b);
            var notification=Rectangle.FromLTRB(tr.l,tr.t,tr.r,tr.b);
            IntPtr rebar=FindWindowEx(bar,IntPtr.Zero,"ReBarWindow32",null);
            IntPtr buttons=FindWindowEx(rebar,IntPtr.Zero,"MSTaskSwWClass",null);
            int left=r.l;
            Rect b;
            if(rebar!=IntPtr.Zero && buttons!=IntPtr.Zero && GetWindowRect(buttons,out b) && b.Width>0)left=b.r;
            if(!Checking && Fullscreen(handle,screen))return "full screen";
            left=Buttons.Right(bar,strip,tr.l,dpi,left);
            if(Checking)Geometry="屏幕  "+screen+"\r\n任务栏  "+strip+"\r\n通知区域  "+notification+
                "\r\n按钮区右边缘  "+left+(Buttons.Measured?"（实测）":"（窗口边界估算）")+
                "\r\n缩放  "+Math.Round(dpi*100.0/96)+"%";
            string state=Placement.Calculate(screen,strip,notification,left,dpi,preferSmall,display,out target,out small,out scale);
            if(state!="visible")return state;
            if(Checking && Fullscreen(handle,screen))return "full screen";
            return "visible";
        }
        internal static bool Covered(Rectangle r) {
            IntPtr w=WindowFromPoint(new Point(r.Left+10,r.Top+r.Height/2));
            return GetAncestor(w,2)==bar;
        }
        internal static void Hide(IntPtr handle){ShowWindow(handle,0);}
        internal static void Top(IntPtr handle,Rectangle bounds) {
            SetWindowPos(handle,new IntPtr(-1),bounds.X,bounds.Y,bounds.Width,bounds.Height,0x10|0x40|0x200);
        }
        internal static void Draw(IntPtr h,Rectangle where,Bitmap bmp) {
            IntPtr desktop=GetDC(IntPtr.Zero),mem=CreateCompatibleDC(desktop);
            IntPtr frame=IntPtr.Zero,prev=IntPtr.Zero;
            try {
                frame=bmp.GetHbitmap(Color.FromArgb(0)); prev=SelectObject(mem,frame);
                Point p=where.Location,zero=Point.Empty;Size size=bmp.Size;
                Blend blend=new Blend{op=0,flags=0,alpha=255,format=1};
                if(!UpdateLayeredWindow(h,desktop,ref p,ref size,mem,ref zero,0,ref blend,2))
                    throw new InvalidOperationException("无法绘制任务栏温度条");
            } finally{
                if(prev!=IntPtr.Zero)SelectObject(mem,prev);
                if(frame!=IntPtr.Zero)DeleteObject(frame);
                DeleteDC(mem);ReleaseDC(IntPtr.Zero,desktop);
            }
        }
    }

    internal static class Meter {
        public const int Height=38;
        const int Padding=13;
        public static int Width(DisplayMode mode,bool compact) {
            int content=mode==DisplayMode.Frequency ? (compact?222:266) : (compact?180:224);
            return content+2*Padding;
        }

        static Bitmap face;
        static bool faceLight;
        static GraphicsPath Pill(float w,float inset){
            float d=Height-2*inset;
            var path=new GraphicsPath();
            path.AddArc(inset,inset,d,d,90,180);
            path.AddArc(w-inset-d,inset,d,d,270,180);
            path.CloseFigure();
            return path;
        }
        static Bitmap Glass(int w,float scale,bool light){
            int width=(int)Math.Round(w*scale),height=(int)Math.Round(Height*scale);
            if(face!=null && face.Width==width && face.Height==height && faceLight==light)
                return (Bitmap)face.Clone();
            var layer=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(layer))
            using(var outline=Pill(w,1.5f))
            using(var fill=new SolidBrush(light ? Color.FromArgb(32,255,255,255) : Color.FromArgb(30,0,12,20)))
            using(var rim=new Pen(light ? Color.FromArgb(68,22,48,62) : Color.FromArgb(86,255,255,255),1f)){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.ScaleTransform((float)width/w,(float)height/Height);
                g.FillPath(fill,outline);
                g.DrawPath(rim,outline);
            }
            if(face!=null)face.Dispose();
            face=layer;
            faceLight=light;
            return (Bitmap)layer.Clone();
        }
        static void Chip(Graphics g,Pen p,float x) {
            g.DrawRectangle(p,x+3.5f,10.5f,11,11);
            g.DrawRectangle(p,x+7f,14f,4,4);
            for(int i=0;i<3;i++){
                float n=5.8f+i*3.2f;
                g.DrawLine(p,x+n,8.5f,x+n,10.5f);g.DrawLine(p,x+n,21.5f,x+n,23.5f);
                g.DrawLine(p,x+1.4f,n+7,x+3.5f,n+7);g.DrawLine(p,x+14.5f,n+7,x+16.6f,n+7);
            }
        }
        static void Card(Graphics g,Pen p,float x) {
            g.DrawRectangle(p,x+0.5f,10.5f,17,10.5f);
            g.DrawEllipse(p,x+3.2f,12.9f,5.7f,5.7f);
            g.DrawLine(p,x+12,14,x+15,14);g.DrawLine(p,x+12,17,x+15,17);
            g.DrawLine(p,x+4,23,x+10,23);
        }
        // Draw at the final pixel size. Snapping the origin keeps small glyphs
        // on the pixel grid, including when Windows uses a fractional DPI scale.
        static Font Face(float size,float scale) {
            return new Font("Segoe UI",(float)Math.Round(size*scale,MidpointRounding.AwayFromZero),
                            FontStyle.Bold,GraphicsUnit.Pixel);
        }
        static void Text(Graphics g,string text,Font f,Color color,float x,float center) {
            using(var brush=new SolidBrush(color))
            using(var fmt=(StringFormat)StringFormat.GenericTypographic.Clone()) {
                fmt.FormatFlags|=StringFormatFlags.NoWrap;
                fmt.LineAlignment=StringAlignment.Center;
                g.DrawString(text,f,brush,new PointF((float)Math.Round(x),(float)Math.Round(center)),fmt);
            }
        }
        static void Unit(Graphics g,bool cpu,DisplayMode mode,int reading,float x,bool light,bool compact,
                         float scale,Font value,Font unit,float valueWidth){
            Color accent=cpu ? (light?Color.FromArgb(0,92,144):Color.FromArgb(125,216,255)) :
                 (light?Color.FromArgb(0,100,57):Color.FromArgb(118,238,189));
            Color ink=light?Color.FromArgb(23,36,49):Color.White;
            if(reading<0) ink=light?Color.DimGray:Color.LightGray;
            if(mode==DisplayMode.Temperature){
                if(reading>=(cpu?85:80))ink=light?Color.FromArgb(158,72,0):Color.FromArgb(255,205,118);
                if(reading>=(cpu?95:88))ink=light?Color.Firebrick:Color.FromArgb(255,147,136);
            }
            if(!compact) {
                var original=g.Save();
                g.ScaleTransform(scale,scale);
                using(Pen pen=new Pen(accent,1.35f)) {
                    pen.LineJoin=LineJoin.Round;pen.StartCap=pen.EndCap=LineCap.Round;
                    if(cpu)Chip(g,pen,x);else Card(g,pen,x);
                }
                g.Restore(original);
                x+=22;
            }
            float center=16*scale;
            Text(g,cpu?"CPU":"GPU",value,accent,x*scale,center);
            float start=(x+37)*scale;
            string formatted=Values.Format(mode,reading);
            int split=reading<0 ? -1 : formatted.IndexOf(mode==DisplayMode.Frequency?' ':(mode==DisplayMode.Usage?'%':'°'));
            string digits=split<0 ? formatted : formatted.Substring(0,split);
            string suffix=split<0 ? "" : formatted.Substring(split).TrimStart();
            float gap=(mode==DisplayMode.Frequency?3:1)*scale;
            float advance;
            using(var fmt=StringFormat.GenericTypographic){
                advance=g.MeasureString(digits,value,PointF.Empty,fmt).Width;
                // Center the whole reading in the space reserved for it, keeping the labels fixed.
                if(mode!=DisplayMode.Frequency){
                    float width=advance+(suffix.Length==0 ? 0 : gap+g.MeasureString(suffix,unit,PointF.Empty,fmt).Width);
                    start+=Math.Max(0,(valueWidth*scale-width)/2f);
                }
            }
            Text(g,digits,value,ink,start,center);
            if(suffix.Length>0)Text(g,suffix,unit,ink,start+advance+gap,center+scale);
        }
        internal static Bitmap Paint(Values v,float scale,bool compact,bool light,DisplayMode mode,int core,bool rotating=false) {
            // Keep the same frame and label anchors throughout a rotation.
            int w=Width(rotating ? DisplayMode.Frequency : mode,compact);
            var bmp=Glass(w,scale,light);
            using(Graphics g=Graphics.FromImage(bmp))
            using(Font value=Face(16,scale))
            using(Font unit=Face(14,scale)) {
                g.TranslateTransform(0,(float)Math.Round((bmp.Height-32*scale)/2));
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                // Keep the labels still as a percentage goes from 99 to 100.
                float inset=rotating || mode==DisplayMode.Frequency ? 0 : 2;
                float valueWidth=42+(w-Width(DisplayMode.Temperature,compact))/2f;
                Unit(g,true,mode,v.Reading(mode,true,core),Padding+2+inset,light,compact,scale,value,unit,valueWidth);
                Unit(g,false,mode,v.Reading(mode,false,core),w/2f+(compact?6:7)+2*inset,light,compact,scale,value,unit,valueWidth);
            }
            return bmp;
        }
    }
}
