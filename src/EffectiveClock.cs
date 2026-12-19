using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace TaskbarTemps {
    // Utility is relative to nominal performance over wall time (including idle).
    // Use a single PDH query so all threads cover the same interval. Do not cap turbo at 100%.
    internal sealed class EffectiveClock : IDisposable {
        [StructLayout(LayoutKind.Sequential)]
        struct Reading { public uint Status; public double Value; }
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)]
        static extern uint PdhOpenQueryW(string source,IntPtr user,out IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)]
        static extern uint PdhAddEnglishCounterW(IntPtr query,string path,IntPtr user,out IntPtr handle);
        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterValue(IntPtr counter,uint format,IntPtr type,out Reading value);
        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        IntPtr query;
        readonly IntPtr[] pThreads,eThreads;
        readonly int nominal;
        bool primed;
        readonly SharedClocks shared=new SharedClocks();
        IntPtr Add(string instance){
            IntPtr h;
            string path=@"\Processor Information("+instance+@")\% Processor Utility";
            return PdhAddEnglishCounterW(query,path,IntPtr.Zero,out h)==0 ? h : IntPtr.Zero;
        }
        public EffectiveClock(){
            try {
                bool[] mask=ProcessorLoad.PerformanceMask();
                nominal=Convert.ToInt32(Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","~MHz",0));
                if(nominal<=0 || PdhOpenQueryW(null,IntPtr.Zero,out query)!=0)return;
                pThreads=AddGroup(mask,true);
                eThreads=AddGroup(mask,false);
            }catch(Exception){Dispose();}
        }
        IntPtr[] AddGroup(bool[] mask,bool performance){
            var list=new System.Collections.Generic.List<IntPtr>();
            for(int i=0;i<mask.Length;i++)if(mask[i]==performance){
                IntPtr h=Add("0,"+i);
                if(h==IntPtr.Zero)return null;
                list.Add(h);
            }
            return list.ToArray();
        }
        double MHz(IntPtr counter){
            Reading r;
            const uint DoubleNoCap=0x200|0x8000;
            if(PdhGetFormattedCounterValue(counter,DoubleNoCap,IntPtr.Zero,out r)!=0 || r.Status>1)return -1;
            double mhz=r.Value*nominal/100;
            return mhz>=0 && mhz<20000 ? mhz : -1;
        }
        public void Read(Values sample){
            ReadWindows(sample);
            shared.Read(sample);
        }
        void ReadWindows(Values sample){
            if(query==IntPtr.Zero)return;
            if(PdhCollectQueryData(query)!=0){primed=false;return;}
            if(!primed){primed=true;return;}
            sample.EfficiencyMHz=Mean(eThreads);
            sample.PerformanceMHz=Mean(pThreads);
        }
        int Mean(IntPtr[] threads){
            if(threads==null || threads.Length==0)return -1;
            double sum=0;
            foreach(IntPtr h in threads){
                double mhz=MHz(h);
                if(mhz<0)return -1;
                sum+=mhz;
            }
            return (int)Math.Round(sum/threads.Length);
        }
        public void Dispose(){
            if(query!=IntPtr.Zero){PdhCloseQuery(query);query=IntPtr.Zero;}
        }
    }

    // Optional HWiNFO shared sensors. Open read-only for each sample so a closed
    // producer never stays mapped. Match original English labels, not fixed indices.
    internal sealed class SharedClocks {
        const string Mapping=@"Global\HWiNFO_SENS_SM2";
        readonly byte[] buffer=new byte[128];
        int retry,offset,stride;
        int[] indices;
        string Label(MemoryMappedViewAccessor view,long entry){
            view.ReadArray(entry+12,buffer,0,buffer.Length);
            int size=Array.IndexOf(buffer,(byte)0);
            return Encoding.ASCII.GetString(buffer,0,size<0 ? buffer.Length : size);
        }
        static char Group(string name){
            if(!name.EndsWith(" Effective Clock",StringComparison.Ordinal))return '-';
            if(name.StartsWith("E-core ",StringComparison.Ordinal))return 'E';
            if(name.StartsWith("P-core ",StringComparison.Ordinal))return 'P';
            return '-';
        }
        int[] Find(MemoryMappedViewAccessor view,int count){
            var found=new System.Collections.Generic.List<int>();
            for(int i=0;i<count;i++){
                long entry=offset+(long)i*stride;
                if(view.ReadInt32(entry)==6 && Group(Label(view,entry))!='-')found.Add(i);
            }
            return found.Count==0 ? null : found.ToArray();
        }
        bool TryRead(Values sample){
            using(var map=MemoryMappedFile.OpenExisting(Mapping,MemoryMappedFileRights.Read))
            using(var view=map.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read)){
                if(view.Capacity<44 || view.ReadUInt32(0)!=0x53695748 || view.ReadInt32(4)!=2)return false;
                long stamp=view.ReadInt64(12);
                long age=DateTimeOffset.UtcNow.ToUnixTimeSeconds()-stamp;
                if(age< -1 || age>6)return false;
                int start=view.ReadInt32(32),size=view.ReadInt32(36),count=view.ReadInt32(40);
                if(start<44 || size<292 || count<1 || count>65536 || start+(long)size*count>view.Capacity)return false;
                if(indices==null || offset!=start || stride!=size || count!=lastCount){
                    offset=start;stride=size;lastCount=count;
                    indices=Find(view,count);
                }
                if(indices==null)return false;
                double eSum=0,pSum=0;
                int eCount=0,pCount=0;
                for(int i=0;i<indices.Length;i++){
                    long entry=offset+(long)indices[i]*stride;
                    char group=Group(Label(view,entry));
                    if(group=='-' || view.ReadInt32(entry)!=6)return false;
                    double value=view.ReadDouble(entry+284);
                    if(!(value>=0 && value<20000))return false;
                    if(group=='E'){eSum+=value;eCount++;}
                    else {pSum+=value;pCount++;}
                }
                if(view.ReadInt64(12)!=stamp)return false;
                if(eCount>0){
                    sample.EfficiencyMHz=(int)Math.Round(eSum/eCount);
                    sample.SharedEfficiency=true;
                }
                if(pCount>0){
                    sample.PerformanceMHz=(int)Math.Round(pSum/pCount);
                    sample.SharedPerformance=true;
                }
                return true;
            }
        }
        int lastCount;
        public void Read(Values sample){
            if(indices==null && unchecked((uint)(Environment.TickCount-retry))<10000 && retry!=0)return;
            try {if(TryRead(sample))return;}
            catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            indices=null;
            retry=Environment.TickCount;
        }
    }
}
