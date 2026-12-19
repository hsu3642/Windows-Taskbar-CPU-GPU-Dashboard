using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Globalization;

namespace TaskbarTemps {
    internal enum DisplayMode { Temperature, Usage, Frequency }

    internal sealed class Values {
        public int Cpu = -1, Gpu = -1, Cores = 0;
        public int CpuUsage = -1, GpuUsage = -1, GpuMHz = -1;
        public int[] CoreMHz = new int[0];
        public int HighestMHz = -1;
        public const int EfficiencyAverage=-2, PerformanceAverage=-3;
        public int EfficiencyMHz=-1, PerformanceMHz=-1;
        public bool SharedEfficiency,SharedPerformance;
        public bool Estimated(int core){
            return (core==EfficiencyAverage && !SharedEfficiency) || (core==PerformanceAverage && !SharedPerformance);
        }
        public string CpuName = "", GpuName = "";
        public int GetCpuMHz(int core) {
            if(core==EfficiencyAverage)return EfficiencyMHz;
            if(core==PerformanceAverage)return PerformanceMHz;
            if(core<0)return core==-1 ? HighestMHz : -1;
            return core<CoreMHz.Length ? CoreMHz[core] : -1;
        }
        public int Reading(DisplayMode mode,bool cpu,int core) {
            if(mode==DisplayMode.Usage)return cpu ? CpuUsage : GpuUsage;
            if(mode==DisplayMode.Frequency)return cpu ? GetCpuMHz(core) : GpuMHz;
            return cpu ? Cpu : Gpu;
        }
        public static string Format(DisplayMode mode,int reading) {
            if(reading<0)return "– –";
            if(mode==DisplayMode.Usage)return reading+"%";
            if(mode==DisplayMode.Frequency)
                return (reading/1000m).ToString("0.00",CultureInfo.InvariantCulture)+" GHz";
            return Show(reading);
        }
        public static int Degree(double v) {
            return v > 0 && v < 130 ? (int)Math.Round(v, MidpointRounding.AwayFromZero) : -1;
        }
        public static string Show(int n) { return n < 0 ? "– –" : n.ToString() + "°C"; }
        public override string ToString() {
            return "CPU " + Show(Cpu) + " (" + Cores + " cores)  " + CpuName +
                "   GPU " + Show(Gpu) + "  " + GpuName +
                "   Load "+Format(DisplayMode.Usage,CpuUsage)+"/"+Format(DisplayMode.Usage,GpuUsage)+
                "   MHz "+HighestMHz+"/"+GpuMHz;
        }
    }

    // GetSystemTimes includes idle time in kernel time. Take the difference
    // over one refresh interval across all logical CPUs, without polling WMI.
    internal sealed class CpuUsageReader {
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
        long previousIdle,previousTotal;
        public int Read() {
            long idle,kernel,user;
            if(!GetSystemTimes(out idle,out kernel,out user))return -1;
            long total=kernel+user, elapsed=total-previousTotal, free=idle-previousIdle;
            bool valid=previousTotal>0 && elapsed>0 && free>=0 && free<=elapsed;
            previousIdle=idle;previousTotal=total;
            return valid ? (int)Math.Round(100.0*(elapsed-free)/elapsed) : -1;
        }
    }

    internal static class CpuReader {
        // CoreTempSharedDataEx v2. fFSBSpeed is in MHz. Take a fresh
        // maximum each time, with physical core indices in Core Temp order.
        static void ReadClocks(MemoryMappedViewAccessor view,Values x) {
            const int multipliers=3716;
            if(view.Capacity<multipliers+4*x.Cores || view.ReadUInt32(2688)<2)return;
            double bus=view.ReadSingle(2576);
            if(!(bus>0 && bus<1000))return;
            x.CoreMHz=new int[x.Cores];
            for(int i=0;i<x.Cores;i++){
                double mhz=bus*view.ReadSingle(multipliers+4*i);
                x.CoreMHz[i]=(mhz>=1 && mhz<10000) ? (int)Math.Round(mhz) : -1;
                x.HighestMHz=Math.Max(x.HighestMHz,x.CoreMHz[i]);
            }
        }
        public static void Read(Values x) {
            foreach (string map in new [] {"CoreTempMappingObjectEx","CoreTempMappingObject"}) {
                try {
                    using (MemoryMappedFile mem = MemoryMappedFile.OpenExisting(map, MemoryMappedFileRights.Read))
                    using (MemoryMappedViewAccessor view = mem.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read)) {
                        if(view.Capacity < 2686) continue;
                        int cores = view.ReadInt32(1536), packages = view.ReadInt32(1540);
                        if(cores<1 || cores>256 || packages<1 || packages>128 || cores*packages>256) continue;
                        bool fahrenheit = view.ReadByte(2684)!=0, delta = view.ReadByte(2685)!=0;
                        int peak = -1;
                        for (int i=0; i<cores*packages; ++i) {
                            double t=view.ReadSingle(1544+4*i);
                            if(delta) t=(double)view.ReadUInt32(1024+4*(i/cores))-t;
                            if(fahrenheit) t=(t-32)*5.0/9.0;
                            peak=Math.Max(peak,Values.Degree(t));
                        }
                        if(peak<0) continue;
                        var data = new byte[100];
                        view.ReadArray(2584,data,0,data.Length);
                        x.CpuName=Encoding.ASCII.GetString(data).Split('\0')[0].Trim();
                        x.Cores=cores*packages;
                        x.Cpu=peak;
                        if(map=="CoreTempMappingObjectEx")ReadClocks(view,x);
                        return;
                    }
                } catch (FileNotFoundException) {} catch (UnauthorizedAccessException) {} catch(IOException) {} catch(ArgumentException) {}
            }
        }
    }

    // NVML is supplied by the NVIDIA driver. Only load the copy in Windows System32.
    internal sealed class NvidiaReader : IDisposable {
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlInit_v2();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetHandleByIndex_v2(uint n, out IntPtr device);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetTemperature(IntPtr device,uint type,out uint temp);
        [StructLayout(LayoutKind.Sequential)]
        struct Usage {public uint gpu,memory;}
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetUtilizationRates(IntPtr device,out Usage usage);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetClockInfo(IntPtr device,uint type,out uint mhz);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Ansi,ExactSpelling=true)] static extern int nvmlDeviceGetName(IntPtr device,StringBuilder name,uint length);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlShutdown();
        bool init;
        IntPtr gpu=IntPtr.Zero;
        string name="";
        DateTime retry;
        public void Read(Values value) {
            if(DateTime.UtcNow < retry) return;
            try {
                if(!init) {
                    init=nvmlInit_v2()==0;
                    if(!init || nvmlDeviceGetHandleByIndex_v2(0,out gpu)!=0) { Fail(); return; }
                    var buf=new StringBuilder(128);
                    if(nvmlDeviceGetName(gpu,buf,128)==0) name=buf.ToString();
                }
                uint t,mhz;
                Usage usage;
                value.GpuName=name;
                if(nvmlDeviceGetTemperature(gpu,0,out t)==0)value.Gpu=Values.Degree(t);
                try {
                    if(nvmlDeviceGetUtilizationRates(gpu,out usage)==0 && usage.gpu<=100)
                        value.GpuUsage=(int)usage.gpu;
                }catch(EntryPointNotFoundException){}
                try {
                    const uint GraphicsClock=0;
                    if(nvmlDeviceGetClockInfo(gpu,GraphicsClock,out mhz)==0 && mhz>0 && mhz<10000)
                        value.GpuMHz=(int)mhz;
                }catch(EntryPointNotFoundException){}
                if(value.Gpu<0 && value.GpuUsage<0 && value.GpuMHz<0)Fail();
            } catch (Exception) { Fail(); }
        }
        void Fail(){ Dispose(); retry=DateTime.UtcNow.AddSeconds(8); }
        public void Dispose() {
            if(init) { try{ nvmlShutdown(); }catch(Exception){} init=false; }
            gpu=IntPtr.Zero;
        }
    }

    // The only elevated operation is starting and supervising our verified copy of Core Temp.
    // A separate session of Core Temp opened by the user is never stopped.
    internal static class ReaderHost {
        const string Expected="51CC7C7B5A81B062824BE30EB5877601A7E1D9E7E8E7DB9851D8C7291797F187";
        internal static string SensorPath {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CoreTemp","Core Temp.exe");}}
        internal static bool IsVerified(){return Matches(SensorPath);}
        internal static bool Matches(string path) {
            try{
                using(var s=File.OpenRead(path))
                using(var hash=SHA256.Create()) {
                    return BitConverter.ToString(hash.ComputeHash(s)).Replace("-","")==Expected;
                }
            } catch(Exception) {return false;}
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr prev,string name,string title);
        [DllImport("user32.dll")]static extern int GetWindowThreadProcessId(IntPtr w,out int pid);
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr w,int msg,IntPtr wp,IntPtr lp);
        static void CloseOwn(Process p) {
            if (p.HasExited) return;
            for(int i=0;i<15 && !p.HasExited;i++) {
                IntPtr h=IntPtr.Zero;
                while((h=FindWindowEx(IntPtr.Zero,h,"CORETEMP",null))!=IntPtr.Zero){
                    int owner;
                    GetWindowThreadProcessId(h,out owner);
                    if(owner==p.Id) {
                        PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);
                        p.WaitForExit(4000);
                        return;
                    }
                }
                Thread.Sleep(120);
            }
        }

        public static int Run(int parentId) {
            try {
                using(var parent=Process.GetProcessById(parentId))
                using(var self=Process.GetCurrentProcess()) {
                    if(parent.Id==self.Id || parent.SessionId!=self.SessionId ||
                       !String.Equals(parent.MainModule.FileName,self.MainModule.FileName,StringComparison.OrdinalIgnoreCase)) return 2;
                    if(parent.HasExited || !IsVerified()) return 3;
                    if(Process.GetProcessesByName("Core Temp").Length!=0) return 4;
                    var si=new ProcessStartInfo(SensorPath) {
                        WorkingDirectory=Path.GetDirectoryName(SensorPath),
                        WindowStyle=ProcessWindowStyle.Hidden,
                        UseShellExecute=true
                    };
                    using(var p=Process.Start(si)){
                        if(p==null) return 5;
                        try {
                            while(!parent.WaitForExit(1000) && !p.HasExited) {}
                        } finally {CloseOwn(p);}
                    }
                }
                return 0;
            } catch(Exception) {return 6;}
        }
    }
}
