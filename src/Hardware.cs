using System;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Orbit {
    internal static class Machine {
        internal static readonly string Model = (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS","SystemProductName","") as string ?? "").Trim();
        internal static readonly string Bios = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS","BIOSVersion","Unknown") as string;
        internal static bool Target {get{return String.Equals(Model, "Alienware m16 R2", StringComparison.OrdinalIgnoreCase);}}
        internal static bool Running(string process) {
            var list = Process.GetProcessesByName(process);
            foreach(var p in list) p.Dispose();
            return list.Length != 0;
        }
        internal static void Need(bool valid,string message) {
            if(!valid) throw new InvalidOperationException(message);
        }
        internal static int Within(int n,int min,int max) { return Math.Min(max,Math.Max(n,min)); }
        [StructLayout(LayoutKind.Sequential)]
        struct Mem { public uint size,used; public ulong ram,free,page,pageFree,address,addressFree,extended; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Mem m);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
        [DllImport("kernel32.dll")] static extern bool K32GetProcessMemoryInfo(IntPtr h,[Out] ulong[] counters,int size);
        internal static long PrivateBytes(){
            var counters=new ulong[12];
            return K32GetProcessMemoryInfo(new IntPtr(-1),counters,96)?(long)counters[10]:0;
        }
        static long prevIdle, prevTotal;
        [DllImport("powrprof.dll")] static extern uint CallNtPowerInformation(int level,IntPtr input,int size,[Out] uint[] data,int length);
        // On the m16 R2 CurrentMhz stays at the nominal frequency, even in turbo.
        // Each logical CPU has its own reference (P, E and LP-E cores differ).
        [StructLayout(LayoutKind.Explicit,Size=16)]
        struct Value {
            [FieldOffset(0)] public uint status;
            [FieldOffset(8)] public double percent;
        }
        [DllImport("pdh.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int PdhOpenQueryW(string source,IntPtr data,out IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int PdhAddEnglishCounterW(IntPtr query,string path,IntPtr data,out IntPtr counter);
        [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterValue(IntPtr counter,uint format,IntPtr type,out Value value);
        [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr query);
        static readonly IntPtr[] counters=new IntPtr[Environment.ProcessorCount];
        static readonly uint[] speeds=new uint[counters.Length*6];
        static IntPtr query;
        static long lastSample,retryAt;
        internal static int EstimateMHz(uint nominal,double percentage){
            double mhz=nominal*percentage/100;
            return mhz>=1 && mhz<7000 ? (int)Math.Round(mhz) : 0;
        }
        internal static void CloseCounters(){
            if(query!=IntPtr.Zero)PdhCloseQuery(query);
            query=IntPtr.Zero;
            lastSample=0;
            Array.Clear(counters,0,counters.Length);
        }
        static int CurrentClock(){
            long now=Stopwatch.GetTimestamp();
            if(query==IntPtr.Zero){
                if(now<retryAt)return 0;
                retryAt=now+30*Stopwatch.Frequency;
                if(CallNtPowerInformation(11,IntPtr.Zero,0,speeds,speeds.Length*4)!=0 ||
                   PdhOpenQueryW(null,IntPtr.Zero,out query)!=0)return 0;
                int opened=0;
                for(int i=0;i<counters.Length;i++){
                    string path=@"\Processor Information(0,"+speeds[6*i]+@")\% Processor Performance";
                    if(PdhAddEnglishCounterW(query,path,IntPtr.Zero,out counters[i])==0)opened++;
                    else counters[i]=IntPtr.Zero;
                }
                if(opened==0){CloseCounters();return 0;}
            }
            if(PdhCollectQueryData(query)!=0){CloseCounters();return 0;}
            long previous=lastSample;lastSample=now;
            if(previous==0 || now-previous>6*Stopwatch.Frequency)return 0;
            const uint formatDoubleNoCap=0x200 | 0x8000;
            int fastest=0;
            for(int i=0;i<counters.Length;i++){
                Value result;
                if(counters[i]!=IntPtr.Zero && PdhGetFormattedCounterValue(counters[i],formatDoubleNoCap,IntPtr.Zero,out result)==0 && result.status<=1)
                    fastest=Math.Max(fastest,EstimateMHz(speeds[6*i+1],result.percent));
            }
            return fastest;
        }
        public static int Ram, RamGB, Load = -1, Clock, Package = -1;
        public static void Sample() {
            Mem m = new Mem {size=(uint)Marshal.SizeOf(typeof(Mem))};
            if(GlobalMemoryStatusEx(ref m)){ Ram=(int)m.used; RamGB=(int)Math.Round(m.ram/1073741824d); }
            long i,k,u;
            if(GetSystemTimes(out i,out k,out u)) {
                long delta=k+u-prevTotal;
                if(prevTotal>0 && delta>0) Load=Within((int)(100-100*(i-prevIdle)/delta),0,100);
                prevIdle=i; prevTotal=k+u;
            }
            Package=-1; Clock=CurrentClock();
            // Optional read-only MAHM feed. Never used to drive cooling.
            try {
                using(var map=MemoryMappedFile.OpenExisting("MAHMSharedMemory",MemoryMappedFileRights.Read))
                using(var v=map.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read)) {
                    int start=v.ReadInt32(8), count=v.ReadInt32(12), stride=v.ReadInt32(16);
                    if(v.ReadUInt32(0)!=0x4d41484d || start<32 || count<1 || count>4096 || stride<1324 ||
                        start+(long)count*stride>v.Capacity || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds()-v.ReadUInt32(20))>8)return;
                    for(int j=0;j<count;j++){
                        long pos=start+(long)stride*j;
                        float value=v.ReadSingle(pos+1300);
                        int id=v.ReadInt32(pos+1320);
                        if(id==0x80 && value>0 && value<120)Package=Math.Max(Package,(int)value);
                    }
                }
            } catch(Exception) { }
        }
    }

    // NVIDIA Management Library. Only use the Windows driver copy.
    internal interface IOffsets {
        bool CanTune { get; }
        int Temperature { get; }
        Nvidia.Offset Read(int domain);
        void Sample();
        void Set(int domain, int offset);
    }
    internal sealed class Nvidia : IDisposable, IOffsets {
        public bool CanTune {get{return Ready;}}
        public int Temperature {get{return Temp;}}
        const string Lib="nvml.dll";
        [StructLayout(LayoutKind.Sequential)]
        internal struct Offset {
            public int version,domain,state,now,low,high;
        }
        [StructLayout(LayoutKind.Sequential)] struct Util {public uint gpu,memory;}
        [DllImport(Lib)] static extern int nvmlInit_v2();
        [DllImport(Lib)] static extern int nvmlShutdown();
        [DllImport(Lib)] static extern IntPtr nvmlErrorString(int status);
        [DllImport(Lib)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr gpu);
        [DllImport(Lib)] static extern int nvmlDeviceGetName(IntPtr gpu,StringBuilder name,int count);
        [DllImport(Lib)] static extern int nvmlDeviceGetClockOffsets(IntPtr gpu,ref Offset data);
        [DllImport(Lib)] static extern int nvmlDeviceSetClockOffsets(IntPtr gpu,ref Offset data);
        [DllImport(Lib)] static extern int nvmlDeviceGetClockInfo(IntPtr gpu,int domain,out uint value);
        [DllImport(Lib)] static extern int nvmlDeviceGetTemperature(IntPtr gpu,int kind,out uint c);
        [DllImport(Lib)] static extern int nvmlDeviceGetPowerUsage(IntPtr gpu,out uint mw);
        [DllImport(Lib)] static extern int nvmlDeviceGetUtilizationRates(IntPtr gpu,out Util rate);
        IntPtr handle;
        bool started;
        public int Temp=-1, Load=-1, Watts=-1, Frequency=-1, Memory=-1;
        public string Name="NVIDIA unavailable", Error="";
        public Offset Core, Vram;
        public bool Ready;
        static void Check(int n) {
            if(n!=0) throw new InvalidOperationException("NVIDIA • "+Marshal.PtrToStringAnsi(nvmlErrorString(n)));
        }
        public Nvidia() {
            try {
                Check(nvmlInit_v2()); started=true;
                Check(nvmlDeviceGetHandleByIndex_v2(0,out handle));
                var name=new StringBuilder(128);
                Check(nvmlDeviceGetName(handle,name,128)); Name=name.ToString();
                Sample();
            } catch(Exception e){ Error=e.Message; }
        }
        public Offset Read(int domain) {
            var v=new Offset {version=(1<<24)|24,domain=domain,state=0};
            Check(nvmlDeviceGetClockOffsets(handle,ref v));
            Machine.Need(v.low<=v.now && v.high>=v.now,"Driver returned invalid limits.");
            return v;
        }
        public void Sample() {
            Ready=false;
            if(handle==IntPtr.Zero) return;
            try{
                Util rate; uint n;
                Load=nvmlDeviceGetUtilizationRates(handle,out rate)==0?(int)rate.gpu:-1;
                Temp=nvmlDeviceGetTemperature(handle,0,out n)==0?(int)n:-1;
                Watts=nvmlDeviceGetPowerUsage(handle,out n)==0?(int)(n/1000):-1;
                Frequency=nvmlDeviceGetClockInfo(handle,0,out n)==0?(int)n:-1;
                Memory=nvmlDeviceGetClockInfo(handle,2,out n)==0?(int)n:-1;
                Core=Read(0); Vram=Read(2);
                Ready=Machine.Target && Name=="NVIDIA GeForce RTX 4060 Laptop GPU";
                Error=Ready?"":"Unknown system or GPU";
            } catch(Exception e){ Error=e.Message; }
        }
        public void Set(int domain, int value) {
            Machine.Need(Ready,"GPU tuning unavailable.");
            var v=Read(domain);
            Machine.Need(value>=v.low && value<=v.high,"Outside the driver range.");
            if(v.now==value)return;
            v.now=value; Check(nvmlDeviceSetClockOffsets(handle,ref v));
            Machine.Need(Read(domain).now==value,"GPU readback did not match. Check other tuning apps.");
        }
        public void Dispose(){ if(started)nvmlShutdown(); started=false; }
    }

    // Read and update only the AC boost policy of the current Windows power scheme.
    internal static class Boost {
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root,out IntPtr p);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root,ref Guid scheme);
        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root,ref Guid scheme,ref Guid group,ref Guid key,out uint v);
        [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root,ref Guid scheme,ref Guid group,ref Guid key,uint v);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
        static Guid group=new Guid("54533251-82be-4824-96c1-47b60b740d00"),key=new Guid("be337238-0d82-4146-a960-4f3749d470c7");
        public static readonly string[] Labels={"Disabled","Enabled","Aggressive","Efficient enabled","Efficient aggressive","Aggressive at guaranteed","Efficient at guaranteed"};
        public static Guid Active(){
            IntPtr p; Machine.Need(PowerGetActiveScheme(IntPtr.Zero,out p)==0,"Cannot read active plan.");
            try{return (Guid)Marshal.PtrToStructure(p,typeof(Guid));} finally { LocalFree(p); }
        }
        public static int Read(Guid plan) {
            uint v; Machine.Need(PowerReadACValueIndex(IntPtr.Zero,ref plan,ref group,ref key,out v)==0 && v<Labels.Length,"CPU boost policy unavailable.");
            return (int)v;
        }
        public static void Set(Guid plan,int value) {
            Machine.Need(value>=0 && value<Labels.Length,"Invalid boost setting.");
            Machine.Need(PowerWriteACValueIndex(IntPtr.Zero,ref plan,ref group,ref key,(uint)value)==0,"Power setting denied.");
            if(Active()==plan) Machine.Need(PowerSetActiveScheme(IntPtr.Zero,ref plan)==0,"Could not refresh power plan.");
            Machine.Need(Read(plan)==value,"Windows did not keep the requested policy.");
        }
    }

    internal interface IThermal {
        int Info(int op,int id);
        void Control(int op,int id,int value);
    }
    internal sealed class Firmware:IThermal, IDisposable {
        readonly ManagementObject device;
        public Firmware(){
            Machine.Need(Machine.Target,"Only the m16 R2 is supported.");
            using(var query=new ManagementObjectSearcher(@"root\wmi","SELECT * FROM AWCCWmiMethodFunction"))
            using(var rows=query.Get()) {
                foreach(ManagementObject row in rows) { device=row; break; }
            }
            Machine.Need(device!=null,"Dell WMI provider unavailable.");
        }
        int Call(string name,int op,int id,int value) {
            using(var args=device.GetMethodParameters(name)){
                args["arg2"]=(uint)(op|(id<<8)|(value<<16));
                using(var output=device.InvokeMethod(name,args,new InvokeMethodOptions {Timeout=TimeSpan.FromSeconds(2)})) {
                    return unchecked((int)Convert.ToInt64(output["argr"]));
                }
            }
        }
        public int Info(int op,int id){return Call("Thermal_Information",op,id,0);}
        public void ReadTcc(Reading reading) {
            int baseTemperature=Call("TccControl",1,0,0);
            int maximumOffset=Call("TccControl",2,0,0);
            int offset=Call("TccControl",3,0,0);
            Machine.Need(baseTemperature>=85 && baseTemperature<=110 && maximumOffset>0 &&
                maximumOffset<=30 && offset>=0 && offset<=maximumOffset,"TCC offset is unavailable from this firmware.");
            reading.TccBase=baseTemperature;
            reading.TccMax=maximumOffset;
            reading.TccOffset=offset;
        }
        public void SetTcc(int offset,int expected,Reading reading) {
            ReadTcc(reading);
            Machine.Need(offset>=0 && offset<=reading.TccMax,"Offset is outside the firmware range.");
            Machine.Need(reading.TccOffset==expected,"TCC offset changed. Review the current value and try again.");
            if(offset==expected)return;
            try {
                int result=Call("TccControl",4,offset,0);
                Machine.Need(result==0,"Firmware rejected the TCC offset.");
                ReadTcc(reading);
                Machine.Need(reading.TccOffset==offset,"TCC offset readback did not match.");
            }catch{
                try{ReadTcc(reading);}catch{reading.TccOffset=-1;}
                throw;
            }
        }
        public void Control(int op,int id,int value) {
            Machine.Need((op==1 && (id==0 || Cooling.Preset(id)) && value==0) ||
                         (op==2 && (id==50 || id==51) && value>=0 && value<=100),"Invalid fan request.");
            int result=Call("Thermal_Control",op,id,value);
            Machine.Need(result>=0 && result!=255 && result!=65535,"Firmware rejected the fan request.");
        }
        public void Dispose(){if(device!=null)device.Dispose();}
    }
}
