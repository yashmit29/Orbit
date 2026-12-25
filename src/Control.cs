using System;
using System.IO;
using System.IO.Pipes;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Management;

namespace Orbit {
    public class Reading {
        public int TccBase=-1,TccMax=-1,TccOffset=-1;
        public int Mode=-1, Cpu=-1, Gpu=-1, Left=-1, Right=-1, A=-1, B=-1;
        public bool Manual, Tuned;
        public long HelperBytes;
        public string Issue="", Error="", Notice="";
    }
    internal class Cooling {
        public static readonly string[] Titles={"Balanced","Performance","Cool","Quiet","Full speed"};
        public static readonly int[] Degrees={35,50,65,75,85,95};
        public static bool Preset(int id){return id>=160 && id<=164;}
        public static string Title(int mode){return Preset(mode)?Titles[mode-160]:mode==0?"Custom":"Unavailable";}
        readonly IThermal hw;
        int prior=-1;
        int[] curve;
        public bool Owned {get{return prior!=-1;}}
        public Cooling(IThermal device){hw=device;}
        public static int Demand(int[] values,int offset,int temp) {
            for(int i=1;i<Degrees.Length;i++) {
                if(temp>Degrees[i])continue;
                int a=values[offset+i-1], b=values[offset+i];
                return a+(int)Math.Round((b-a)*(double)Math.Max(0,temp-Degrees[i-1])/(Degrees[i]-Degrees[i-1]));
            }
            return values[offset+5];
        }
        static int Valid(int n,int low,int high){return n>=low && n<=high?n:-1;}
        public void Read(Reading r) {
            r.Mode=hw.Info(11,0);
            r.Left=Valid(hw.Info(5,50),0,9000); r.Right=Valid(hw.Info(5,51),0,9000);
            r.Cpu=Valid(hw.Info(4,1),1,115); r.Gpu=Valid(hw.Info(4,6),1,110);
            if(r.Mode==0){
                r.A=Valid(hw.Info(12,50),0,100); r.B=Valid(hw.Info(12,51),0,100);
            }
            Machine.Need(Preset(r.Mode)||r.Mode==0,"Unrecognized thermal mode. Switch to Balanced in firmware first.");
            Machine.Need(r.Left>=0 && r.Right>=0,"Fan telemetry unavailable.");
        }
        void Change(int mode) {
            hw.Control(1,mode,0);
            for(int i=0;i<5;i++){
                Thread.Sleep(100);
                if(hw.Info(11,0)==mode)return;
            }
            throw new InvalidOperationException("Thermal mode readback failed. Check AWCC conflicts.");
        }
        public void Restore() {
            if(!Owned)return;
            Change(prior); prior=-1; curve=null;
        }
        public void ApplyPreset(int mode){
            Machine.Need(Preset(mode),"Unknown cooling preset.");
            Change(mode); prior=-1; curve=null;
        }
        static void Sensors(Reading r) {
            Machine.Need(r.Cpu>0 && r.Gpu>0 && r.Left>=0 && r.Right>=0,"Missing temperature or RPM. Use a firmware preset.");
        }
        public void Start(int[] data,Reading r){
            Machine.Need(data.Length==12 && data.All(x=>x>=0 && x<=100),"Fan boost must be 0–100%.");
            Sensors(r);
            if(!Owned)prior=Preset(r.Mode)?r.Mode:160;
            curve=(int[])data.Clone();
            if(r.Mode!=0)Change(0);
            r.Mode=0; r.A=r.B=-1;
            Tick(r);
        }
        public void Tick(Reading r) {
            if(!Owned)return;
            if(r.Mode!=0) {
                prior=-1; curve=null;
                throw new InvalidOperationException("Another controller changed cooling. Custom control stopped.");
            }
            Sensors(r);
            int a=Demand(curve,0,r.Cpu), b=Demand(curve,6,r.Gpu);
            if(r.Cpu>=95 || r.Gpu>=85) { a=b=100; r.Notice="Thermal guard • both fans at maximum boost"; }
            if(a!=r.A || b!=r.B){
                if(a!=r.A)hw.Control(2,50,a);
                if(b!=r.B)hw.Control(2,51,b);
                Thread.Sleep(120);
                r.A=hw.Info(12,50); r.B=hw.Info(12,51);
                Machine.Need(r.A==a && r.B==b,"Fan boost readback failed. Another app may have control.");
            }
            r.Manual=true;
        }
    }

    internal sealed class GpuSession {
        readonly IOffsets card;
        int[] original, requested;
        public bool Active {get{return original!=null;}}
        public GpuSession(IOffsets n){card=n;}
        public void Restore(){
            if(!Active)return;
            card.Sample();
            string problem="";
            try {card.Set(0,original[0]);}catch(Exception e){problem=e.Message;}
            try {card.Set(2,original[1]);}catch(Exception e){problem+=" "+e.Message;}
            Machine.Need(problem=="","GPU restore failed. "+problem);
            original=null;
        }
        public void Apply(int core,int mem) {
            card.Sample();
            Machine.Need(card.CanTune,"GPU offset controls unavailable.");
            var a=card.Read(0);var b=card.Read(2);
            Machine.Need(core>=a.low && core<=a.high && mem>=b.low && mem<=b.high,"Outside NVIDIA limits.");
            Machine.Need((core<=0 && mem<=0) || (card.Temperature>0 && card.Temperature<85),"GPU temperature unavailable or too high.");
            if(!Active)original=new int[]{a.now,b.now};
            requested=new int[]{core,mem};
            try {card.Set(0,core);card.Set(2,mem);}
            catch {Restore();throw;}
        }
        public void Check(Reading r){
            if(!Active)return;
            card.Sample();
            if(!card.CanTune || card.Temperature<1 || card.Temperature>=86){
                Restore(); r.Error="GPU guard • session offsets restored because of temperature or missing telemetry.";
            } else if(card.Read(0).now!=requested[0] || card.Read(2).now!=requested[1]){
                r.Error="GPU offsets changed outside Orbit. Check other tuners or restore previous settings.";
                r.Tuned=true;
            } else r.Tuned=true;
        }
    }

    // The elevated process can only receive fixed-size numeric requests from this copy of Orbit.
    internal sealed class Bridge:IDisposable {
        public const int Poll=0, Mode=1, Manual=2, Gpu=3, Undo=4, Release=5, Quit=6, Tcc=7;
        [DllImport("kernel32.dll")] static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out int id);
        [DllImport("kernel32.dll")] static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out int id);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,int id);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,System.Text.StringBuilder path,ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        static bool SameImage(int id){
            var handle=OpenProcess(0x1000,false,id);
            if(handle==IntPtr.Zero)return false;
            try{
                int size=32768;
                var path=new System.Text.StringBuilder(size);
                return QueryFullProcessImageName(handle,0,path,ref size) &&
                    string.Equals(path.ToString(),Process.GetCurrentProcess().MainModule.FileName,StringComparison.OrdinalIgnoreCase);
            }finally{CloseHandle(handle);}
        }
        NamedPipeServerStream pipe;
        Process child;
        public bool Connected { get { return pipe!=null && pipe.IsConnected; } }
        public void Open(bool elevate=true){
            Machine.Need(Machine.Target,"Control is limited to the Alienware m16 R2.");
            Dispose();
            bool installed=elevate && Access.Here;
            string name=Guid.NewGuid().ToString("N");
            var acl=new PipeSecurity();
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),PipeAccessRights.FullControl,AccessControlType.Deny));
            acl.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
            pipe=new NamedPipeServerStream(installed?Access.PipeName:"Orbit-"+name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,0,0,acl);
            try {
                if(installed)Access.StartWorker();
                else {
                    var start=new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,
                        "--worker "+name+" "+Process.GetCurrentProcess().Id){UseShellExecute=elevate,Verb=elevate?"runas":"",CreateNoWindow=true};
                    child=Process.Start(start);
                }
                var wait=pipe.BeginWaitForConnection(null,null);
                if(!wait.AsyncWaitHandle.WaitOne(12000))throw new TimeoutException("Controller did not connect.");
                pipe.EndWaitForConnection(wait);
                int id;
                Machine.Need(GetNamedPipeClientProcessId(pipe.SafePipeHandle,out id) &&
                    (installed?SameImage(id):id==child.Id),"Controller identification failed.");
            }catch{ Dispose(); throw; }
        }
        public Reading Send(int[] request) {
            var w=new BinaryWriter(pipe);
            for(int i=0;i<13;i++)w.Write(i<request.Length?request[i]:0);
            w.Flush();
            return new JavaScriptSerializer().Deserialize<Reading>(new BinaryReader(pipe).ReadString());
        }
        public void Dispose(){
            if(pipe!=null)pipe.Dispose();pipe=null;
            if(child!=null)child.Dispose();child=null;
        }
        static int[] Receive(BinaryReader reader) {
            var command=new int[13];
            for(int i=0;i<13;i++)command[i]=reader.ReadInt32();
            return command;
        }
        public static void Work(string name,int owner) {
            bool installed=name==null;
            Guid token;
            if(!Machine.Target || (installed? !Access.Here || !Access.Admin : !Guid.TryParseExact(name,"N",out token)))return;
            using(var pipe=new NamedPipeClientStream(".",installed?Access.PipeName:"Orbit-"+name,PipeDirection.InOut,PipeOptions.None,TokenImpersonationLevel.Identification)){
                pipe.Connect(5000);
                int id;
                if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out id) || (!installed && id!=owner))return;
                using(var parent=Process.GetProcessById(id)){
                if(parent.SessionId!=Process.GetCurrentProcess().SessionId || !SameImage(id))return;
                var input=new BinaryReader(pipe); var output=new BinaryWriter(pipe);
                Firmware fw=null; Cooling fans=null;
                string reason="";
                try{fw=new Firmware();fans=new Cooling(fw);}catch(Exception e){reason=e.Message;}
                using(var nv=new Nvidia()){
                    var gpu=new GpuSession(nv);
                    var tcc=new Reading();
                    if(fw!=null)try{fw.ReadTcc(tcc);}catch(ManagementException){}catch(InvalidOperationException){}catch(COMException){}
                    try {
                        while(!parent.HasExited) {
                            var next=Task.Run(()=>Receive(input));
                            if(!next.Wait(8000))break;
                            int[] cmd=next.Result;
                            if(parent.HasExited || cmd[0]<Poll || cmd[0]>Tcc)break;
                            var r=new Reading{Issue=reason};
                            if(fans==null && (cmd[0]==Mode || cmd[0]==Manual))r.Error="No fan access • "+reason;
                            if(fans!=null)try{
                                if(cmd[0]==Release || cmd[0]==Quit)fans.Restore();
                                if(cmd[0]==Mode)fans.ApplyPreset(cmd[1]);
                                fans.Read(r);
                                if(cmd[0]==Manual)fans.Start(cmd.Skip(1).ToArray(),r);
                                else fans.Tick(r);
                            } catch(Exception e){
                                r.Issue=e.Message;
                                if(fans.Owned || cmd[0]==Manual || cmd[0]==Mode) r.Error=e.Message;
                                if(fans.Owned)try { fans.Restore(); r.Error+=" Automatic cooling restored."; }
                                catch(Exception ex){r.Error+=" Restore failed • "+ex.Message;}
                            }
                            try {
                                if(cmd[0]==Gpu)gpu.Apply(cmd[1],cmd[2]);
                                if(cmd[0]==Undo || cmd[0]==Quit)gpu.Restore();
                                gpu.Check(r);
                            }catch(Exception e){r.Error+=" "+e.Message;}
                            if(cmd[0]==Tcc)try{
                                Machine.Need(fw!=null && tcc.TccOffset>=0,"TCC offset control is unavailable.");
                                fw.SetTcc(cmd[1],cmd[2],tcc);
                            }catch(Exception e){r.Error+=" "+e.Message;}
                            r.TccBase=tcc.TccBase;
                            r.TccMax=tcc.TccMax;
                            r.TccOffset=tcc.TccOffset;
                            r.HelperBytes=Machine.PrivateBytes();
                            output.Write(new JavaScriptSerializer().Serialize(r)); output.Flush();
                            if(cmd[0]==Quit)break;
                        }
                    }finally{
                        for(int attempt=0;attempt<3;attempt++){
                            try{if(fans!=null)fans.Restore();}catch{}
                            try{gpu.Restore();}catch{}
                            if((fans==null || !fans.Owned) && !gpu.Active)break;
                            Thread.Sleep(250);
                        }
                        if(fw!=null)fw.Dispose();
                    }
                }
                }
            }
        }
    }
}
