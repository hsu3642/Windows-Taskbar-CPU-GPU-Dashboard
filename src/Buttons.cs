using System;
using System.Drawing;
using System.Threading;
using System.Windows.Automation;

namespace TaskbarTemps {
    // Explorer's task-list window can fill unused space on Windows 10, or
    // stop short of the actual icons on Windows 11. Measure buttons instead.
    internal static class Buttons {
        static readonly object gate=new object();
        static IntPtr owner;
        static Rectangle lastBar;
        static int lastTray, lastDpi, measured, checkedAt;
        static bool busy, valid;
        internal static bool Measured {get {lock(gate)return valid;}}
        internal static void WaitForMeasurement(){
            lock(gate){if(busy)Monitor.Wait(gate,5000);}
        }
        internal static int Right(IntPtr handle,Rectangle bar,int tray,uint dpi,int fallback) {
            lock(gate) {
                bool changed=handle!=owner || lastBar!=bar || lastTray!=tray || lastDpi!=(int)dpi;
                if(changed) {
                    owner=handle; lastBar=bar; lastTray=tray; lastDpi=(int)dpi; valid=false;
                }
                if(!busy && (changed || unchecked((uint)(Environment.TickCount-checkedAt))>=4000)){
                    busy=true;
                    ThreadPool.QueueUserWorkItem(delegate {
                        int found=bar.Left;
                        try {found=Measure(handle,bar,tray);}
                        catch(Exception){} // Explorer may have restarted while querying it.
                        lock(gate) {
                            bool current=owner==handle && lastBar==bar && lastTray==tray && lastDpi==(int)dpi;
                            if(current){
                                valid=found>bar.Left;
                                measured=found;
                            }
                            checkedAt=unchecked(Environment.TickCount-(current?0:4000));
                            busy=false;
                            Monitor.PulseAll(gate);
                        }
                    });
                }
                return valid ? measured : fallback;
            }
        }
        static int Measure(IntPtr handle,Rectangle bar,int tray) {
            var root=AutomationElement.FromHandle(handle);
            var filter=new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.CheckBox),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit));
            var request=new CacheRequest();
            request.AutomationElementMode=AutomationElementMode.None;
            request.Add(AutomationElement.BoundingRectangleProperty);
            int edge=bar.Left;
            using(request.Activate()){
                foreach(AutomationElement child in root.FindAll(TreeScope.Descendants,filter)){
                    var box=child.Cached.BoundingRectangle;
                    if(box.IsEmpty || box.Width<2 || box.Height<2 || box.Right<=bar.Left ||
                       box.Left>=tray || box.Top>=bar.Bottom || box.Bottom<=bar.Top)continue;
                    edge=Math.Max(edge,Math.Min(tray,(int)Math.Ceiling(box.Right)));
                }
            }
            return edge;
        }
    }
}
