using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TaskbarTemps {
    internal enum PowerMode { Off, Auto, Fast, Balanced }

    // Each reading covers the entire interval since the previous sample.
    // A missing sample or suspend/resume cannot count toward the idle delay.
    internal sealed class LoadPolicy {
        public bool Fast { get; private set; }
        public long LowMs { get; private set; }
        public string Reason { get; private set; }
        public void Update(long ms,double total,double peak,bool game) {
            if(game){ Fast=true;LowMs=0;Reason="指定游戏";return; }
            if(ms<1000 || ms>2500 || total<0 || peak<0){
                LowMs=0;Reason="等待采样";return;
            }
            if(total>25 || peak>85){
                Fast=true;LowMs=0;Reason=total>25?"整机高负载":"单核高负载";
            } else if(Fast && total<15) {
                LowMs+=ms;
                if(LowMs>=60000){Fast=false;LowMs=0;}
                Reason=Fast?"低负载 "+(LowMs/1000)+"/60 秒":"低负载";
            } else {
                LowMs=0;Reason=Fast?"保持高性能":"日常负载";
            }
        }
    }

    internal sealed class ProcessorLoad {
        [StructLayout(LayoutKind.Sequential)]
        struct Times {
            public long Idle,Kernel,User,Dpc,Interrupt;
            public uint InterruptCount,Padding;
        }
        [DllImport("ntdll.dll")]
        static extern int NtQuerySystemInformation(int type,[Out] Times[] data,int length,out int used);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetSystemCpuSetInformation([Out] byte[] data,int length,out int used,IntPtr process,uint flags);
        readonly bool[] performance;
        Times[] before,now;
        long last;
        bool haveSample;

        internal static bool[] PerformanceMask(){
            int length;
            GetSystemCpuSetInformation(null,0,out length,IntPtr.Zero,0);
            if(length<=0)throw new NotSupportedException("无法识别核心类型");
            var data=new byte[length];
            if(!GetSystemCpuSetInformation(data,length,out length,IntPtr.Zero,0))
                throw new Win32Exception();
            int[] classes=new int[Environment.ProcessorCount];
            int high=-1,low=256,count=0;
            for(int i=0;i+20<=length;){
                int size=BitConverter.ToInt32(data,i);
                if(size<20 || size>length-i)throw new InvalidDataException();
                if(BitConverter.ToInt32(data,i+4)==0){
                    int index=data[i+14],efficiency=data[i+18];
                    if(BitConverter.ToUInt16(data,i+12)!=0 || index>=classes.Length)
                        throw new NotSupportedException("不支持多处理器组");
                    classes[index]=efficiency;
                    high=Math.Max(high,efficiency);low=Math.Min(low,efficiency);count++;
                }
                i+=size;
            }
            if(count!=classes.Length || high==low)throw new NotSupportedException("未识别到性能核分组");
            return Array.ConvertAll(classes,c=>c==high);
        }
        internal ProcessorLoad(){
            performance=PerformanceMask();
            before=new Times[performance.Length];now=new Times[performance.Length];
        }
        internal int PerformanceThreads {get{return Array.FindAll(performance,x=>x).Length;}}
        internal long Read(out double total,out double peak) {
            int used;
            total=peak=-1;
            if(NtQuerySystemInformation(8,now,now.Length*48,out used)!=0 || used!=now.Length*48){
                haveSample=false;return 0;
            }
            long stamp=Stopwatch.GetTimestamp(),ms=(stamp-last)*1000/Stopwatch.Frequency;
            if(haveSample){
                long sum=0,busy=0;
                double max=0;
                for(int i=0;i<now.Length;i++){
                    long elapsed=now[i].Kernel-before[i].Kernel+now[i].User-before[i].User;
                    long work=elapsed-(now[i].Idle-before[i].Idle);
                    if(elapsed<=0 || work<0 || work>elapsed){sum=0;break;}
                    busy+=work;sum+=elapsed;
                    // Count either SMT thread, even when its sibling is idle.
                    if(performance[i])max=Math.Max(max,100.0*work/elapsed);
                }
                if(sum>0){total=100.0*busy/sum;peak=max;}
            } else ms=0;
            Times[] tmp=before;before=now;now=tmp;last=stamp;haveSample=true;
            return ms;
        }
    }

    internal sealed class Games {
        static readonly string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"game-processes.txt");
        readonly SortedSet<string> names=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        public Games(){
            try{
                foreach(string line in File.ReadAllLines(file)){
                    string s=line.Trim();
                    if(s.Length>4 && s.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)
                        && s.IndexOfAny(Path.GetInvalidFileNameChars())<0)names.Add(s);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void Change(string name,bool add){
            if(!(add?names.Add(name):names.Remove(name)))return;
            try{File.WriteAllLines(file,names);}
            catch(Exception ex){
                if(add)names.Remove(name);else names.Add(name);
                MessageBox.Show(ex.Message,"无法保存游戏列表",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
        internal void AddMenu(Menu.MenuItemCollection parent){
            var list=parent.Add("指定游戏（"+names.Count+"）").MenuItems;
            list.Add("添加游戏程序…",delegate{
                using(var pick=new OpenFileDialog{Filter="游戏主程序 (*.exe)|*.exe",Title="选择游戏主程序，可多选",Multiselect=true,RestoreDirectory=true}){
                    if(pick.ShowDialog()==DialogResult.OK)
                        foreach(string name in pick.SafeFileNames)Change(name,true);
                }
            });
            list.Add(new MenuItem("点击下列进程名可从列表移除"){Enabled=false});
            list.Add("-");
            foreach(string s in names){
                string name=s;
                list.Add(name.Replace("&","&&"),delegate{Change(name,false);});
            }
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Entry {
            public uint size,usage,pid;
            public UIntPtr heap;
            public uint module,threads,parent;
            public int priority;
            public uint flags;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string name;
        }
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags,uint pid);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool Process32First(IntPtr h,ref Entry e);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool Process32Next(IntPtr h,ref Entry e);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        internal bool Matches(string name){return names.Contains(name);}
        internal string Running(){
            if(names.Count==0)return null;
            IntPtr h=CreateToolhelp32Snapshot(2,0);
            if(h==new IntPtr(-1))return null;
            try{
                var entry=new Entry{size=(uint)Marshal.SizeOf(typeof(Entry))};
                if(Process32First(h,ref entry))do{
                    if(Matches(entry.name))return entry.name;
                }while(Process32Next(h,ref entry));
                return null;
            }finally{CloseHandle(h);}
        }
    }

    // Only the plugged-in Class 1 preference of the existing performance overlay.
    // Never switch the user's underlying plan, change DC settings or touch firmware.
    internal static class Epp {
        static Guid overlay=new Guid("ded574b5-45a0-4f42-8737-46345c09c238");
        static Guid processor=new Guid("54533251-82be-4824-96c1-47b60b740d00");
        static Guid preference=new Guid("36687f9e-e3a5-4dbf-b1dc-15eb381c6864");
        [DllImport("powrprof.dll")] static extern uint PowerGetEffectiveOverlayScheme(out Guid scheme);
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root,out IntPtr scheme);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root,ref Guid scheme);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root,ref Guid scheme,ref Guid group,ref Guid key,out uint value);
        [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root,ref Guid scheme,ref Guid group,ref Guid key,uint value);
        static void Check(uint code){if(code!=0)throw new Win32Exception((int)code);}
        internal static bool Available(){
            Guid g;
            Check(PowerGetEffectiveOverlayScheme(out g));
            return g==overlay && SystemInformation.PowerStatus.PowerLineStatus==PowerLineStatus.Online;
        }
        internal static int Read(){
            uint value;
            Check(PowerReadACValueIndex(IntPtr.Zero,ref overlay,ref processor,ref preference,out value));
            if(value>100)throw new InvalidDataException("EPP 值无效");
            return (int)value;
        }
        static Guid ActivePlan(){
            IntPtr p;
            Check(PowerGetActiveScheme(IntPtr.Zero,out p));
            try{return (Guid)Marshal.PtrToStructure(p,typeof(Guid));}
            finally{LocalFree(p);}
        }
        internal static void Write(int value){
            int old=Read();
            if(value==old)return;
            if(value<0 || value>100)throw new ArgumentOutOfRangeException("value");
            Check(PowerWriteACValueIndex(IntPtr.Zero,ref overlay,ref processor,ref preference,(uint)value));
            try{
                if(Available()){
                    Guid plan=ActivePlan();
                    Check(PowerSetActiveScheme(IntPtr.Zero,ref plan));
                }
                if(Read()!=value)throw new IOException("EPP 回读不一致");
            }catch{
                if(Read()==value)PowerWriteACValueIndex(IntPtr.Zero,ref overlay,ref processor,ref preference,(uint)old);
                throw;
            }
        }
    }

    internal sealed class SmartPower : IDisposable {
        static readonly string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"performance-mode.txt");
        static readonly string[] names={"关闭并恢复原设置","智能性能模式","始终最高性能（EPP 0）","始终平衡性能（EPP 33）"};
        readonly Timer timer=new Timer();
        readonly Games games=new Games();
        ProcessorLoad cpu;
        LoadPolicy policy=new LoadPolicy();
        PowerMode mode;
        int original=-1,applied=-1;
        int verify;
        bool paused;
        internal string Status {get;private set;}
        internal int Usage {get;private set;}
        internal int Current {get{return applied;}}
        internal PowerMode Mode {get{return mode;}}
        internal SmartPower(){
            Usage=-1;Status="未接管电源设置";
            timer.Interval=1005;
            timer.Tick+=delegate{Poll();};
            try{
                PowerMode saved;
                if(File.Exists(path) && Enum.TryParse(File.ReadAllText(path).Trim(),out saved)
                    && Enum.IsDefined(typeof(PowerMode),saved))Set(saved,false);
            }catch(Exception e){Status="无法读取模式 · "+e.Message;}
        }
        void Restore(){
            // Leave external changes alone when the user or another utility took over.
            if(original>=0 && applied>=0 && Epp.Read()==applied)Epp.Write(original);
            applied=original=-1;
        }
        void Poll(){
            if(mode==PowerMode.Off)return;
            try{
                bool check=applied<0 || paused || ++verify>=5;
                if(check){
                    verify=0;
                    if(!Epp.Available()){
                        Restore();paused=true;cpu=null;Usage=-1;
                        Status="已暂停 · 需接通电源并选择最佳性能";return;
                    }
                    if(applied>=0 && Epp.Read()!=applied){
                        applied=original=-1;
                        throw new InvalidOperationException("EPP 已被外部更改，请重新选择模式");
                    }
                }
                paused=false;
                bool fast=mode==PowerMode.Fast;
                string reason="手动";
                if(mode==PowerMode.Auto){
                    if(cpu==null){cpu=new ProcessorLoad();policy=new LoadPolicy();}
                    double total,peak;
                    long ms=cpu.Read(out total,out peak);
                    Usage=total>=0 && ms<=2500?(int)Math.Round(total):-1;
                    string game=games.Running();
                    policy.Update(ms,total,peak,game!=null);
                    fast=policy.Fast;
                    reason=game??policy.Reason;
                }
                int target=fast?0:33;
                if(applied!=target){
                    if(!Epp.Available()){verify=5;return;}
                    int value=Epp.Read();
                    if(applied>=0 && value!=applied)throw new InvalidOperationException("EPP 已被外部更改，请重新选择模式");
                    if(original<0)original=value;
                    Epp.Write(target);
                    applied=target;
                }
                Status=(fast?"高性能":"平衡")+" · EPP "+target+" · "+reason;
            }catch(Exception ex){
                timer.Stop();Usage=-1;cpu=null;
                Status="切换暂停 · "+ex.Message;
            }
        }
        internal void Set(PowerMode next,bool save){
            timer.Stop();cpu=null;Usage=-1;verify=5;
            if(next==PowerMode.Off){
                Restore();Status="未接管电源设置";mode=next;
            }else{
                mode=next;timer.Start();Poll();
            }
            if(save)File.WriteAllText(path,next.ToString());
        }
        internal void AddMenu(Menu.MenuItemCollection items){
            var menu=items.Add("CPU 性能模式");
            menu.MenuItems.Add(new MenuItem(Status){Enabled=false});
            menu.MenuItems.Add("-");
            foreach(PowerMode m in new[]{PowerMode.Auto,PowerMode.Fast,PowerMode.Balanced,PowerMode.Off}){
                PowerMode choice=m;
                var option=menu.MenuItems.Add(names[(int)m],delegate{
                    try{
                        Set(choice,true);
                        if(choice!=PowerMode.Off && !timer.Enabled)MessageBox.Show(Status,"CPU 性能模式");
                    }catch(Exception ex){MessageBox.Show(ex.Message,"CPU 性能模式",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                });
                option.RadioCheck=true;option.Checked=mode==choice;
            }
            menu.MenuItems.Add("-");
            games.AddMenu(menu.MenuItems);
            menu.MenuItems.Add(new MenuItem("智能模式 · 1 秒升档，60 秒降档"){Enabled=false});
        }
        public void Dispose(){
            timer.Dispose();
            try{Restore();}catch(Exception ex){Debug.WriteLine(ex.Message);}
        }
    }
}
