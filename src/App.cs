using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace TaskbarTemps {
    sealed class BarWindow:Form {
        readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer rotationTimer=new System.Windows.Forms.Timer();
        const int RotationSeconds=5;
        bool rotating;
        readonly NvidiaReader gpu=new NvidiaReader();
        readonly CpuUsageReader cpuUsage=new CpuUsageReader();
        readonly EffectiveClock clock=new EffectiveClock();
        readonly SmartPower power=new SmartPower();
        readonly EventWaitHandle quit;
        static readonly string[] displayNames={"温度","占用率","核心频率"};
        static readonly string cpuModel=ReadCpuModel();
        static readonly string preferenceFile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"display-mode.txt");
        DisplayMode display=DisplayMode.Temperature;
        int selectedCore=-1;
        bool leftDown;

        Values v=new Values();
        volatile bool waiting;
        volatile string cpuMessage="";
        Process hosting;
        bool userCompact,light,dirty=true,shown,menuOpen,stopping;
        int lastRead,themeCount,interval=1000;
        Rectangle bounds;
        string layout="",last="";
        bool lastCompact;
        NotifyIcon fallback;
        float lastScale;
        public BarWindow(EventWaitHandle stop, bool startCompact) {
            quit=stop;
            userCompact=startCompact;
            LoadDisplay();
            Text="任务栏温度";
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            Bounds=new Rectangle(-3000,-3000,10,10);
            AutoScaleMode=AutoScaleMode.None;
            ShowInTaskbar=false;
            MaximizeBox=false;MinimizeBox=false;
            light=Taskbar.Light();
            tick.Interval=350;
            tick.Tick+=delegate { RefreshMeter(); };
            rotationTimer.Interval=RotationSeconds*1000;
            rotationTimer.Tick+=delegate {
                if(stopping || !rotating || !shown || menuOpen || leftDown)return;
                // Automatic advances are transient. Only explicit choices write preferences.
                display=NextDisplay();
                RefreshMeter();
            };
            var handle=Handle;
            ReadSensors();
            if(!File.Exists(preferenceFile) && v.Cpu<0 && !File.Exists(ReaderHost.SensorPath))
                display=DisplayMode.Usage;
            RefreshMeter();
            tick.Start();
            if(v.Cpu<0 && File.Exists(ReaderHost.SensorPath))BeginCpu();
        }
        protected override bool ShowWithoutActivation { get {return true;} }
        protected override CreateParams CreateParams {
            get {var p=base.CreateParams;p.ExStyle|=0x80000|0x80|0x8000000;p.ExStyle&=~0x40000;return p;}
        }
        void LoadDisplay(){
            try{
                if(!File.Exists(preferenceFile))return;
                var fields=File.ReadAllLines(preferenceFile);
                int index,core;
                if(fields.Length>=2 && int.TryParse(fields[0],out index) && index>=0 && index<displayNames.Length
                    && int.TryParse(fields[1],out core) && core>=Values.PerformanceAverage && core<256){
                    display=(DisplayMode)index;selectedCore=core;
                    rotating=fields.Length>=3 && fields[2]=="1";
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        DisplayMode NextDisplay(){
            return (DisplayMode)(((int)display+1)%displayNames.Length);
        }
        void SelectDisplay(DisplayMode next,int core,bool pin=false){
            rotationTimer.Stop();
            if(pin)rotating=false;
            display=next;
            selectedCore=core;
            dirty=true;
            try{
                File.WriteAllLines(preferenceFile,new[]{((int)display).ToString(),selectedCore.ToString(),rotating?"1":"0"});
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void GetSensor(){
            if(waiting || stopping)return;
            string action=File.Exists(SensorSetup.LocalZip) ?
                "从本目录的 CoreTemp64.zip 解压" : "从 www.alcpu.com 下载并解压";
            if(MessageBox.Show(action+" Core Temp 1.21 x64 到本程序旁的 CoreTemp 文件夹？\r\n\r\n"+
                "校验通过后会请求管理员权限来读取 CPU 温度和频率。也可以取消并单独运行自己的 Core Temp。"+
                "\r\n官网及许可信息 https://www.alcpu.com/CoreTemp/",
                "启用 CPU 温度和频率",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            waiting=true;cpuMessage="正在准备 Core Temp…";
            ThreadPool.QueueUserWorkItem(delegate {
                string error=null;
                try {SensorSetup.Prepare();}catch(Exception e){error=e.Message;}
                try{BeginInvoke((Action)delegate{
                    waiting=false;
                    if(stopping)return;
                    if(error!=null){
                        cpuMessage="Core Temp 准备失败";
                        MessageBox.Show(error+"\r\n可单独运行 Core Temp，仪表会自动连接。","CPU 传感器",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                    }else{cpuMessage="";if(v.Cpu<0)BeginCpu();}
                });}catch(InvalidOperationException){}
            });
        }
        void BeginCpu() {
            if(waiting)return;
            if(hosting!=null && !hosting.HasExited)return;
            if(!ReaderHost.IsVerified()){cpuMessage="Core Temp 文件校验失败";return;}
            waiting=true;cpuMessage="正在连接 CPU 传感器";
            int id=Process.GetCurrentProcess().Id;
            ThreadPool.QueueUserWorkItem(delegate {
                try {
                    var info=new ProcessStartInfo(Application.ExecutablePath,"--sensor "+id){
                        WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory,
                        Verb="runas",UseShellExecute=true
                    };
                    hosting=Process.Start(info);
                    cpuMessage="尚未取得 CPU 核心温度";
                } catch(System.ComponentModel.Win32Exception e) {
                    cpuMessage=e.NativeErrorCode==1223?"未允许启动 CPU 传感器":"CPU 读取器启动失败";
                } catch(Exception) {cpuMessage="CPU 读取器启动失败";}
                finally {waiting=false;}
            });
        }
        void ReadSensors() {
            var sample=new Values();
            sample.CpuUsage=power.Usage>=0?power.Usage:cpuUsage.Read();
            clock.Read(sample);
            CpuReader.Read(sample);
            gpu.Read(sample);
            if(sample.Cores>0 && selectedCore>=sample.Cores)selectedCore=-1;
            v=sample;
            lastRead=Environment.TickCount;
        }
        void RefreshMeter(){
            if(stopping)return;
            if(quit.WaitOne(0)){Shutdown();return;}
            if(unchecked((uint)(Environment.TickCount-lastRead))>=(uint)interval)ReadSensors();
            if(++themeCount>=24){themeCount=0;light=Taskbar.Light();}
            // A popup is anchored to the last visible position. Keep updating
            // the readings there until native tracking ends, even on focus changes.
            Rectangle rect=bounds;float scale=lastScale;bool compact=lastCompact;
            DisplayMode frame=rotating ? DisplayMode.Frequency : display;
            string mode=menuOpen ? layout : Taskbar.Layout(Handle,userCompact,frame,out rect,out compact,out scale);
            bool draw=mode=="visible";
            bool changed=lastCompact!=compact || lastScale!=scale || bounds!=rect || layout!=mode;
            bool restore=draw && (!shown || !Taskbar.IsWindowVisible(Handle));
            string key=display+"/"+v.Reading(display,true,selectedCore)+"/"+v.Reading(display,false,selectedCore)+"/"+light+"/"+power.Current;
            if(changed || restore || key!=last || dirty){
                Text="任务栏温度 · "+v+" · "+displayNames[(int)display]+
                    (display==DisplayMode.Frequency ? FrequencyDetail() : "")+
                    (rotating?" · 轮播":"")+
                    " · "+mode+" "+rect.ToString()+(compact?" compact":"")+
                    (power.Current>=0?" · EPP "+power.Current:"");
                if(draw){
                    using(var bmp=Meter.Paint(v,scale,compact,light,display,selectedCore,rotating))Taskbar.Draw(Handle,rect,bmp);
                }
                dirty=false;last=key;lastScale=scale;lastCompact=compact;bounds=rect;layout=mode;
            }
            bool useTray=mode=="no space" || mode=="no tray" || mode=="hidden taskbar";
            if(useTray && fallback==null){
                fallback=new NotifyIcon{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)};
                fallback.MouseUp+=delegate(object sender,MouseEventArgs e){
                    if(e.Button==MouseButtons.Right)PopMenu(true);
                };
            }
            if(useTray){
                string tip="CPU "+Values.Format(display,v.Reading(display,true,selectedCore))+
                    "   GPU "+Values.Format(display,v.Reading(display,false,selectedCore))+"\n任务栏空间不足，右键打开菜单";
                if(fallback.Text!=tip)fallback.Text=tip;
            }
            if(fallback!=null && fallback.Visible!=useTray)fallback.Visible=useTray;
            if(!draw){rotationTimer.Stop();if(shown){Taskbar.Hide(Handle);shown=false;}return;}
            if(restore || changed || Taskbar.Covered(rect)){Taskbar.Top(Handle,rect);shown=true;}
            rotationTimer.Enabled=rotating && shown && !menuOpen && !leftDown;
        }
        void Shutdown(){
            if(stopping)return;
            stopping=true;
            tick.Stop();
            rotationTimer.Stop();
            if(menuOpen)EndMenu();
            Taskbar.Hide(Handle);
            Application.ExitThread();
        }
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll")] static extern bool EndMenu();
        [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr owner,IntPtr parameters);
        [DllImport("user32.dll")] static extern int GetMenuItemID(IntPtr menu,int index);

        static string SourceName(int core){
            if(core==Values.EfficiencyAverage)return "能效核平均有效频率";
            if(core==Values.PerformanceAverage)return "性能核平均有效频率";
            return core==-1 ? "当前最高" : "核心 "+core;
        }
        string FrequencyDetail(){
            int mhz=v.GetCpuMHz(selectedCore);
            return " · "+SourceName(selectedCore)+" "+(mhz<0 ? "– –" : (v.Estimated(selectedCore)?"≈":"")+mhz+" MHz");
        }
        void AddClockSource(MenuItem parent,int core){
            int mhz=v.GetCpuMHz(core);
            string label=SourceName(core)+"\t"+(mhz>=0 && v.Estimated(core)?"≈ ":"")+Values.Format(DisplayMode.Frequency,mhz);
            var item=parent.MenuItems.Add(label,delegate {SelectDisplay(DisplayMode.Frequency,core);});
            item.RadioCheck=true;
            item.Checked=selectedCore==core;
            item.Enabled=mhz>=0;
        }
        void AddDisplayMenu(Menu.MenuItemCollection items){
            var modes=items.Add("显示模式");
            for(int i=0;i<displayNames.Length;i++) {
                DisplayMode choice=(DisplayMode)i;
                var item=modes.MenuItems.Add(displayNames[i],delegate {SelectDisplay(choice,selectedCore,true);});
                item.RadioCheck=true;
                item.Checked=choice==display;
            }
            items.Add("轮播模式（每 "+RotationSeconds+" 秒）",delegate {
                rotating=!rotating;
                SelectDisplay(display,selectedCore);
            }).Checked=rotating;
            var cores=items.Add("CPU 核心");
            AddClockSource(cores,-1);
            AddClockSource(cores,Values.EfficiencyAverage);
            AddClockSource(cores,Values.PerformanceAverage);
            if(v.CoreMHz.Length>0)cores.MenuItems.Add("-");
            for(int i=0;i<v.CoreMHz.Length;i++)AddClockSource(cores,i);
        }
        static string ReadCpuModel(){
            // The model is available even before Core Temp starts.
            try{
                string name=Microsoft.Win32.Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                    "ProcessorNameString","") as string;
                name=Regex.Replace((name??"").Trim(),@"^\d+(st|nd|rd|th) Gen |\((R|TM)\)|\bCPU\b|@.*$","",RegexOptions.IgnoreCase);
                return Regex.Replace(name,@"\s+"," ").Trim();
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            return "";
        }
        void BuildMenu(ContextMenu menu){
            var items=menu.MenuItems;
            string model=cpuModel.Length>0 ? cpuModel : v.CpuName.Split('(')[0].Trim();
            items.Add(new MenuItem("CPU  "+(model.Length>0 ? model : "未知型号")){Enabled=false});
            items.Add(new MenuItem("GPU  "+Values.Format(display,v.Reading(display,false,selectedCore))+"    "+v.GpuName){Enabled=false});
            items.Add("-");
            if(v.Cpu<0 && cpuMessage.Length>0)items.Add(new MenuItem(cpuMessage){Enabled=false});
            if(v.Cpu<0 && !waiting){
                if(File.Exists(ReaderHost.SensorPath))items.Add("重试读取 CPU 温度",delegate {BeginCpu();});
                else items.Add("启用 CPU 温度和频率…",delegate {GetSensor();});
            }
            items.Add("简洁模式",delegate{userCompact=!userCompact;}).Checked=userCompact;
            items.Add(new LoginShortcut(Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                                        Application.ExecutablePath).CreateItem());
            power.AddMenu(items);
            var rate=items.Add("刷新间隔");
            foreach(int n in new [] {1,2,5}) {
                int sec=n;
                rate.MenuItems.Add(sec+" 秒",delegate {interval=sec*1000;}).Checked=interval==sec*1000;
            }
            AddDisplayMenu(items);
            items.Add("-");
            items.Add("退出温度条",delegate{Shutdown();});
        }
        static MenuItem FindCommand(Menu menu,int id){
            foreach(MenuItem item in menu.MenuItems){
                if(item.IsParent){
                    var sub=FindCommand(item,id);
                    if(sub!=null)return sub;
                }else if(item.Enabled && GetMenuItemID(menu.Handle,item.Index)==id)return item;
            }
            return null;
        }
        void PopMenu(bool fromTray=false){
            if(menuOpen || stopping || (!fromTray && (!shown || layout!="visible")))return;
            using(var popup=new ContextMenu()){
                BuildMenu(popup);
                // Use the Windows menu loop so outside clicks, Escape and
                // submenu cancellation are handled even over another process.
                const uint RightButton=2,RightAlign=8,BottomAlign=32,NoNotify=128,ReturnCommand=256;
                int command;
                menuOpen=true;
                try {
                    SetForegroundWindow(Handle);
                    RefreshMeter();
                    if(stopping)return;
                    Point point=fromTray ? Cursor.Position : new Point(bounds.Right,bounds.Top-5);
                    command=TrackPopupMenuEx(popup.Handle,RightButton|RightAlign|BottomAlign|NoNotify|ReturnCommand,
                        point.X,point.Y,Handle,IntPtr.Zero);
                } finally {
                    menuOpen=false;
                    PostMessage(Handle,0,IntPtr.Zero,IntPtr.Zero);
                }
                if(!stopping && command>0){
                    var selected=FindCommand(popup,command);
                    if(selected!=null)selected.PerformClick();
                }
            }
            if(!stopping){dirty=true;RefreshMeter();}
        }
        protected override void WndProc(ref Message m) {
            if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
            if(m.Msg==0x201 && shown && !menuOpen && !stopping){
                leftDown=true;Capture=true;m.Result=IntPtr.Zero;return;
            }
            if(m.Msg==0x202 && leftDown){
                leftDown=false;Capture=false;
                Point click=new Point(unchecked((int)m.LParam.ToInt64()));
                if(!menuOpen && shown && !stopping && new Rectangle(Point.Empty,bounds.Size).Contains(click)){
                    SelectDisplay(NextDisplay(),selectedCore);
                    RefreshMeter();
                }
                m.Result=IntPtr.Zero;return;
            }
            if(m.Msg==0x215 || m.Msg==0x1f)leftDown=false;
            if(m.Msg==0x205 || m.Msg==0x7b){PopMenu();m.Result=IntPtr.Zero;return;}
            if(m.Msg==0x10){Shutdown();return;}
            if(menuOpen && ((m.Msg==0x1c && m.WParam==IntPtr.Zero) || m.Msg==0x7e || m.Msg==0x2e0))EndMenu();
            if(m.Msg==0x1a || m.Msg==0x7e || m.Msg==0x2e0){dirty=true;themeCount=24;}
            base.WndProc(ref m);
        }
        protected override void Dispose(bool disposing){
            if(disposing){
                tick.Dispose();
                rotationTimer.Dispose();
                clock.Dispose();
                power.Dispose();
                gpu.Dispose();
                if(fallback!=null){var icon=fallback.Icon;fallback.Visible=false;fallback.Dispose();icon.Dispose();}
                if(hosting!=null)hosting.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    static class Program {
        const string key=@"Local\TaskbarTemps_Portable_819D55BA";
        [STAThread]
        static int Main(string[] args){
            int parent;
            if(args.Length==2 && args[0]=="--sensor" && int.TryParse(args[1],out parent))
                return ReaderHost.Run(parent);
            if(args.Length==1 && args[0]=="--exit"){
                try{using(var e=EventWaitHandle.OpenExisting(key+"_Stop")) e.Set();}catch(WaitHandleCannotBeOpenedException){}
                return 0;
            }
            if(args.Length==1 && args[0]=="--check"){
                Taskbar.Checking=true;
                Rectangle rect;bool compact;float scale;
                Taskbar.Layout(IntPtr.Zero,false,DisplayMode.Temperature,out rect,out compact,out scale);
                var v=new Values();
                var usage=new CpuUsageReader();
                usage.Read();
                Thread.Sleep(1000);
                v.CpuUsage=usage.Read();
                CpuReader.Read(v);
                using(var gpu=new NvidiaReader())gpu.Read(v);
                string work=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"自检结果");
                Directory.CreateDirectory(work);
                Buttons.WaitForMeasurement();
                var os=Environment.OSVersion.Version;
                string report="Windows "+(os.Build>=22000?"11":"10")+" x64   Build "+os.Build+"   "+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"\r\n";
                foreach(DisplayMode mode in Enum.GetValues(typeof(DisplayMode))){
                    string state=Taskbar.Layout(IntPtr.Zero,false,mode,out rect,out compact,out scale);
                    if(mode==DisplayMode.Temperature)report+=Taskbar.Geometry+"\r\n";
                    report+=mode+"  "+state+"  "+rect+(compact ? "  简洁" : "  普通")+"  渲染比例 "+scale+"\r\n";
                }
                report+="\r\n"+v+"\r\nvisible 表示可见，full screen 表示全屏时自动隐藏，no space 表示空位不足。"+
                    "\r\n自检不启动传感器，未连接的读数可能显示横线。";
                File.WriteAllText(Path.Combine(work,"检测报告.txt"),report,System.Text.Encoding.UTF8);
                if(scale<=0)scale=1;
                foreach(bool light in new[]{false,true})
                using(var demo=new Bitmap((int)Math.Ceiling(584*scale),(int)Math.Ceiling(150*scale)))using(var g=Graphics.FromImage(demo)){
                    g.Clear(light?Color.FromArgb(238,242,244):Color.FromArgb(16,95,103));
                    foreach(DisplayMode mode in Enum.GetValues(typeof(DisplayMode))){
                        int y=(int)Math.Round((6+(int)mode*50)*scale);
                        using(var m=Meter.Paint(v,scale,false,light,mode,-1))g.DrawImageUnscaled(m,(int)Math.Round(14*scale),y);
                        using(var m=Meter.Paint(v,scale,true,light,mode,-1))g.DrawImageUnscaled(m,(int)Math.Round(322*scale),y);
                    }
                    demo.Save(Path.Combine(work,light?"浅色预览.png":"深色预览.png"),System.Drawing.Imaging.ImageFormat.Png);
                }
                return 0;
            }
            bool created;
            using(var lockObject=new Mutex(true,key,out created)){
                if(!created)return 0;
                using(var quit=new EventWaitHandle(false,EventResetMode.AutoReset,key+"_Stop")){
                    Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                    using(var bar=new BarWindow(quit,args.Length==1 && args[0]=="--compact")){Application.Run();}
                }
            }
            return 0;
        }
    }
}
