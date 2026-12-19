using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;
using System.Reflection;
using System.Windows.Forms;
using System.IO;
static class MenuTests {
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateDesktop(string name,IntPtr dev,IntPtr mode,uint flags,uint rights,IntPtr sa);
    [DllImport("user32.dll",SetLastError=true)]static extern bool SetThreadDesktop(IntPtr h);
    delegate IntPtr Proc(IntPtr h,int m,IntPtr w,IntPtr l);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct WC {
        public int style; public Proc proc; public int extra,more;
        public IntPtr instance,icon,cursor,brush; public string menu,name;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int RegisterClass(ref WC c);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr DefWindowProc(IntPtr h,int m,IntPtr w,IntPtr l);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowEx(int ex,string cls,string text,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr app,IntPtr arg);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string text);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool PostMessage(IntPtr h,int m,IntPtr w,IntPtr l);
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int m,IntPtr w,IntPtr l);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int op);
    [DllImport("user32.dll")]static extern int GetMenuItemCount(IntPtr h);
    [DllImport("user32.dll")]static extern IntPtr GetSubMenu(IntPtr h,int index);
    [DllImport("user32.dll")]static extern int GetMenuItemID(IntPtr h,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetMenuString(IntPtr h,int index,StringBuilder text,int len,int flags);
    [DllImport("user32.dll")]static extern int GetSystemMetrics(int i);
    static IntPtr zero=IntPtr.Zero,desk,barHandle,shell;
    static Proc callback=DefWindowProc;
    static Form bar;
    static int rc=1;
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg+" (last error "+Marshal.GetLastWin32Error()+")");Console.WriteLine("PASS "+msg);}
    static IntPtr Window(string name,uint style,int x,int y,int w,int h,IntPtr parent){
        WC c=new WC{proc=callback,name=name};
        RegisterClass(ref c);
        return CreateWindowEx(0,name,"",style,x,y,w,h,parent,zero,zero,zero);
    }
    static void Post(int m,int w,int l){PostMessage(barHandle,m,(IntPtr)w,(IntPtr)l);}
    [DllImport("user32.dll")]static extern uint GetMenuState(IntPtr h,int i,uint f);
    static void Key(int w){Post(0x100,w,1);Post(0x101,w,unchecked((int)0xc0000001));Thread.Sleep(76);
        if(Popup()!=zero){
            IntPtr m=SendMessage(Popup(),0x1e1,zero,zero);
            for(int i=0;i<GetMenuItemCount(m);i++){
                if((GetMenuState(m,i,0x400)&0x80)!=0)Console.WriteLine("Key "+w+" selects "+i+" in "+GetMenuItemCount(m));
            }
        }
    }
    static IntPtr Popup(){return FindWindow("#32768",null);}
    static IntPtr Open(){
        Post(0x205,0,0x100010);
        for(int i=0;i<35 && Popup()==zero;i++)Thread.Sleep(35);
        Thread.Sleep(90);
        var m=Popup();
        Check(m!=zero && IsWindowVisible(m),"native popup visible");
        return SendMessage(m,0x1e1,zero,zero);
    }
    static void Closed(string msg){
        Thread.Sleep(260);
        Check((Popup()==zero || !IsWindowVisible(Popup())) && IsWindowVisible(barHandle),msg);
    }
    static object Field(string name){return bar.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(bar);}
    static string Mode(){return Field("display").ToString();}
    static void ClickMeter(string expected) {
        Post(0x201,1,0x00100010);Post(0x202,0,0x00100010);
        Thread.Sleep(200);
        Check(Mode()==expected && IsWindowVisible(barHandle),"left click -> "+expected);
    }
    [DllImport("user32.dll")]static extern bool MoveWindow(IntPtr hwnd,int x,int y,int w,int h,bool redraw);
    static IntPtr tray;
    static Menu.MenuItemCollection FindClocks(ContextMenu root){
        foreach(MenuItem item in root.MenuItems)if(item.Text=="CPU 核心")return item.MenuItems;
        throw new Exception("Missing CPU clock menu");
    }
    static void Inspect(){
        try{
            Check(SetThreadDesktop(desk),"observer on test desktop");
            Thread.Sleep(750);
            string cfg=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"display-mode.txt");
            Check(!File.Exists(cfg) && !(bool)Field("rotating") && (int)Field("selectedCore")==-1,"fresh settings");
            Check(IsWindowVisible(barHandle),"visible");
            string first=Mode();
            var menu=Open();
            var label=new StringBuilder(120);
            GetMenuString(menu,0,label,label.Capacity,0x400);
            Check(label.ToString().StartsWith("CPU  ") && !label.ToString().Contains("GHz"),"model header");
            Check(((System.Windows.Forms.Timer)Field("rotationTimer")).Interval==5000,"5s interval");
            Key(27);Closed("dismissed");
            ClickMeter(first=="Temperature" ? "Usage" : "Frequency");
            Check(File.Exists(cfg) && File.ReadAllLines(cfg).Length==3,"local settings written");
            var old=Field("v");
            bar.Invoke((Action)delegate{
                var owner=bar.GetType();
                var blank=Activator.CreateInstance(old.GetType());
                var prop=owner.GetField("v",BindingFlags.NonPublic|BindingFlags.Instance);
                prop.SetValue(bar,blank);
                using(var root=new ContextMenu()){
                    owner.GetMethod("BuildMenu",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(bar,new object[]{root});
                    bool found=false;
                    foreach(MenuItem item in root.MenuItems)if(item.Text.StartsWith("启用 CPU 温度"))found=true;
                    Check(found && root.MenuItems[1].Text.Contains("– –"),"missing sensors and setup menu");
                    bool smart=false,disabled=false,games=false;
                    foreach(MenuItem item in root.MenuItems){
                        if(item.Text!="CPU 性能模式")continue;
                        foreach(MenuItem option in item.MenuItems){
                            if(option.Text=="智能性能模式")smart=!option.Checked;
                            if(option.Text=="关闭并恢复原设置")disabled=option.Checked;
                            if(option.Text=="指定游戏（0）")games=option.IsParent;
                        }
                    }
                    Check(smart && disabled && games,"opt-in power controls and empty game list");
                    Check(!File.Exists("performance-mode.txt") && !File.Exists("game-processes.txt"),"no power settings written on first launch");
                }
                // Use a synthetic sample so these checks work on single-class CPUs too.
                var flags=BindingFlags.NonPublic|BindingFlags.Instance;
                var build=owner.GetMethod("BuildMenu",flags);
                using(var root=new ContextMenu()){
                    build.Invoke(bar,new object[]{root});
                    var clocks=FindClocks(root);
                    Check(!clocks[1].Enabled && !clocks[2].Enabled,"missing clock sources disabled");
                }
                blank.GetType().GetField("EfficiencyMHz").SetValue(blank,1250);
                blank.GetType().GetField("PerformanceMHz").SetValue(blank,3500);
                blank.GetType().GetField("SharedPerformance").SetValue(blank,true);
                using(var root=new ContextMenu()){
                    build.Invoke(bar,new object[]{root});
                    var clocks=FindClocks(root);
                    Check(clocks[1].Text.Contains("能效核平均有效频率") && clocks[1].Text.Contains("≈ 1.25 GHz"),"estimated E-core clock");
                    Check(clocks[2].Text.Contains("性能核平均有效频率") && clocks[2].Text.Contains("3.50 GHz") && !clocks[2].Text.Contains("≈"),"shared P-core clock");
                    foreach(int index in new[]{1,2}){
                        clocks[index].PerformClick();
                        int expected=-1-index;
                        Check(Mode()=="Frequency" && File.ReadAllLines(cfg)[1]==expected.ToString(),"select and save clock "+expected);
                        owner.GetField("selectedCore",flags).SetValue(bar,-1);
                        owner.GetMethod("LoadDisplay",flags).Invoke(bar,null);
                        Check((int)Field("selectedCore")==expected,"reload clock "+expected);
                    }
                }
                prop.SetValue(bar,old);
            });
            int w=GetSystemMetrics(0);
            Check(MoveWindow(tray,160,0,w-160,48,true),"simulate crowded tray");
            Thread.Sleep(1200);
            var icon=Field("fallback") as NotifyIcon;
            Check(!IsWindowVisible(barHandle) && icon!=null && icon.Visible && icon.Text.Contains("CPU"),"tray fallback with readings");
            bar.BeginInvoke((Action)delegate{
                bar.GetType().GetMethod("PopMenu",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(bar,new object[]{true});
            });
            Thread.Sleep(350);
            Check(Popup()!=zero && IsWindowVisible(Popup()),"tray menu opens");
            Key(27);Thread.Sleep(180);
            Check(MoveWindow(tray,w-320,0,320,48,true),"restore free space");
            Thread.Sleep(1000);
            Check(IsWindowVisible(barHandle) && !icon.Visible,"automatically returns from tray");
            rc=0;
        }catch(Exception e){Console.WriteLine(e.ToString());}
        finally{Post(0x1f,0,0);Thread.Sleep(100);Post(0x10,0,0);}
    }
    [MTAThread]static int Main(){
        try {
            Console.WriteLine("Starting");
            return Run();
        } catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.Message);return 8;}
    }
    static int Run(){
        desk=CreateDesktop("TempMenuTest-"+Guid.NewGuid().ToString("N"),zero,zero,0,0x1ff,zero);
        Check(desk!=zero&&SetThreadDesktop(desk),"isolated test desktop");
        Check(FindWindow("Shell_TrayWnd",null)==zero,"no other taskbar on test desktop");
        int w=GetSystemMetrics(0),h=GetSystemMetrics(1);
        shell=Window("Shell_TrayWnd",0x90000000,0,h-48,w,48,zero);
        tray=Window("TrayNotifyWnd",0x50000000,w-320,0,320,48,shell);
        Check(shell!=zero&&tray!=zero,"test tray");
        var watchdog=new Thread(delegate(){Thread.Sleep(70000);Environment.Exit(9);});
        watchdog.IsBackground=true;watchdog.Start();
        Application.EnableVisualStyles();
        var app=Assembly.LoadFrom(Path.GetFullPath(@"TaskbarTemps.exe"));

        var type=app.GetType("TaskbarTemps.BarWindow",true);
        using(var ev=new EventWaitHandle(false,EventResetMode.AutoReset))
        using(bar=(Form)Activator.CreateInstance(type,new object[]{ev,false})){
            barHandle=bar.Handle;
            new Thread(Inspect).Start();
            Application.Run();
        }
        return rc;
    }
}
