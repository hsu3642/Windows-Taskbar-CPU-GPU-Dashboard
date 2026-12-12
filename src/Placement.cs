using System;
using System.Drawing;

namespace TaskbarTemps {
    internal static class Placement {
        // All rectangles are in physical pixels, including on negative-origin displays.
        internal static string Calculate(Rectangle screen, Rectangle bar, Rectangle tray,
            int buttonsRight, uint dpi, bool preferSmall, DisplayMode frame,
            out Rectangle target, out bool compact, out float scale) {
            target=Rectangle.Empty; compact=preferSmall; scale=1;
            if(bar.Width<=bar.Height || bar.Top<screen.Top-3 || bar.Bottom>screen.Bottom+3 ||
               bar.Height<24 || !screen.IntersectsWith(bar))return "hidden taskbar";
            if(tray.Left<=bar.Left || tray.Left>=bar.Right || tray.Width<12 ||
               !tray.IntersectsWith(bar))return "no tray";
            scale=Math.Min((dpi==0 ? 96 : dpi)/96f,bar.Height/(float)Meter.Height);
            int right=Math.Min(screen.Right,tray.Left)-(int)Math.Round(8*scale);
            int left=Math.Max(Math.Max(screen.Left,bar.Left)+(int)Math.Round(96*scale),
                              buttonsRight+(int)Math.Round(6*scale));
            if(right-left < (int)Math.Round(Meter.Width(frame,false)*scale))compact=true;
            int width=(int)Math.Round(Meter.Width(frame,compact)*scale);
            int height=(int)Math.Round(Meter.Height*scale);
            if(width<=0 || height<=0 || right-width<left)return "no space";
            int y=Math.Max(screen.Top,Math.Min(screen.Bottom-height,bar.Top+(bar.Height-height)/2));
            target=new Rectangle(right-width,y,width,height);
            return "visible";
        }
    }
}
