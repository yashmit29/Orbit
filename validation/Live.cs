using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace Orbit {
    // This is a separate bench tool, never run by the app or its unit tests.
    internal static class Live {
        static string file;
        static void Log(string line) {
            File.AppendAllText(file,DateTime.Now.ToString("HH:mm:ss.fff")+"   "+line+Environment.NewLine);
        }
        static bool Ac {get{return SystemInformation.PowerStatus.PowerLineStatus==PowerLineStatus.Online;}}
        static Reading Sample(Bridge link,Nvidia card,params int[] message){
            Reading r=link.Send(message);
            card.Sample();
            Log(String.Format("{0} | CPU/GPU {1}/{2} C | {3}/{4} RPM | boost {5}/{6} | driver {7}/{8} MHz | GPU {9} C, load {10}% | {11}{12}{13}",
                Cooling.Title(r.Mode),r.Cpu,r.Gpu,r.Left,r.Right,r.A,r.B,card.Core.now,card.Vram.now,card.Temp,card.Load,r.Issue,r.Error,r.Notice));
            Machine.Need(r.Error=="" && r.Issue=="",r.Error+" "+r.Issue);
            return r;
        }
        static bool Conditions(Reading r,Nvidia n) {
            return Ac && n.Ready && n.Load>=0 && n.Load<35 && n.Temp>0 && n.Temp<75 && r.Gpu>0 && r.Gpu<75 && r.Cpu>0 && r.Cpu<95;
        }
        static void Clocks(Bridge link,Nvidia n,Reading r){
            Machine.Need(n.Ready && n.Core.now==0 && n.Vram.now==0,"GPU offsets not at stock. Skipping.");
            Machine.Need(Conditions(r,n),"Power, temperature or load not suitable for a clock test.");
            try{
                Log("Request +15 MHz core and +30 MHz memory, no stress load");
                for(int i=0;i<4;i++){
                    if(i!=0)Thread.Sleep(1000);
                    var s=Sample(link,n,i==0?new[]{Bridge.Gpu,15,30}:new[]{Bridge.Poll});
                    Machine.Need(s.Tuned && n.Ready && n.Core.now==15 && n.Vram.now==30,"Unexpected GPU readback.");
                    Machine.Need(Conditions(s,n),"Load or temperature guard.");
                }
                Log("PASS GPU offset readback");
            }finally{
                Log("Restore prior GPU offsets");
                Sample(link,n,Bridge.Undo);
                Thread.Sleep(1200);
                Sample(link,n,Bridge.Poll);
                Machine.Need(n.Ready && n.Core.now==0 && n.Vram.now==0,"GPU restore not verified.");
                Log("PASS GPU restore");
            }
        }
        static void CheckManual(Reading s){
            Machine.Need(s.Mode==0 && s.Manual && s.Left>0 && s.Right>0 && s.Cpu>0 && s.Gpu>0 && Ac,"Fan mode, RPM, sensor or power changed.");
        }
        static void Thermal(Bridge link,Nvidia n,bool onlyGpu){
            var start=Sample(link,n,Bridge.Poll);
            int mode=start.Mode;
            Machine.Need(Cooling.Preset(mode) && Ac,"No automatic starting preset or no AC.");
            Thread.Sleep(1100);
            var r=Sample(link,n,Bridge.Poll);
            Machine.Need(mode==r.Mode && r.Cpu>0 && r.Gpu>0,"Unstable baseline.");
            if(!onlyGpu){
                try{
                    Log("Manual boost 90% CPU and 80% GPU. Automatic high-temperature guard active.");
                    var request=new[]{Bridge.Manual,90,90,90,90,90,90,80,80,80,80,80,80};
                    r=Sample(link,n,request);
                    CheckManual(r);
                    for(int i=0;i<7;i++){
                        Thread.Sleep(1000);
                        r=Sample(link,n,Bridge.Poll);CheckManual(r);
                    }
                    Log("Curve test, rising to 100% boost");
                    r=Sample(link,n,Bridge.Manual,81,85,90,95,100,100,82,87,95,99,100,100);
                    CheckManual(r);
                    for(int i=0;i<6;i++){
                        Thread.Sleep(1000);
                        r=Sample(link,n,Bridge.Poll);CheckManual(r);
                    }
                    Log("PASS manual and curve boost readback");
                }catch(Exception e){Log("Fan issue: "+e.Message);}
                finally{
                    Log("Release cooling");
                    r=Sample(link,n,Bridge.Release);
                    Machine.Need(r.Mode==mode && !r.Manual,"Original cooling mode not confirmed.");
                }
                int preset=mode==160?162:160;
                try{
                    Log("Preset check: "+Cooling.Title(preset));
                    r=Sample(link,n,Bridge.Mode,preset);
                    Thread.Sleep(1800);
                    r=Sample(link,n,Bridge.Poll);
                    Machine.Need(r.Mode==preset,"Preset readback mismatch.");
                    Log("PASS preset");
                }finally{
                    Log("Restore "+Cooling.Title(mode));
                    r=Sample(link,n,Bridge.Mode,mode);
                    Thread.Sleep(1200);
                    r=Sample(link,n,Bridge.Poll);
                    Machine.Need(r.Mode==mode,"Preset restore mismatch.");
                    Log("PASS preset restore");
                }
            }
            try{Clocks(link,n,r);}catch(Exception e){Log("GPU issue: "+e.Message);}
            Thread.Sleep(1300);
            r=Sample(link,n,Bridge.Poll);
            Machine.Need(r.Mode==mode && !r.Tuned && !r.Manual,"Check session restoration.");
        }
        static void Lights(){
            var kb=new Lighting{Color=0xff00a0,Bright=75,Effect=1,Ring=0x00ff00,Logo=0x0060ff};
            try{
                Log("Pink keys, green ring and blue lid: "+kb.Send(true,true));
                Thread.Sleep(9000);
                kb.Effect=0;kb.Color=0x0040ff;
                foreach(var id in Lighting.All)kb.Keys[id]=kb.Color;
                foreach(var id in new[]{44,63,64,65})kb.Keys[id]=0xff4000;
                Log("Blue keys and orange WASD: "+kb.Send(true,false));
                Thread.Sleep(10000);
            }finally{
                kb.Effect=1;kb.Color=0x00ffff;kb.Bright=100;kb.Ring=kb.Logo=0;
                Log("Return to solid cyan keyboard, chassis off: "+kb.Send(true,true));
            }
        }
        public static int Main(string[] args){
            if(args.Length==3 && args[0]=="--worker")return Program.Main(args);
            if(!Machine.Target || args.Length!=1 || !new[]{"thermal","gpu","lights-cyan"}.Contains(args[0]))return 2;
            file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"live-"+args[0]+".txt");
            try{
                Log("BEGIN "+args[0]+" "+DateTime.Today.ToString("yyyy-MM-dd"));
                Machine.Need(Process.GetProcessesByName("Orbit").Length<=1,"Disconnect the Orbit helper first.");
                if(args[0]=="lights-cyan"){Lights();return 0;}
                using(var n=new Nvidia())using(var link=new Bridge()){
                    link.Open();
                    try{Thermal(link,n,args[0]=="gpu");}
                    finally{
                        Reading last=link.Send(new[]{Bridge.Quit});
                        Log("Closing worker. Mode "+last.Mode+" "+last.Error);
                        Thread.Sleep(1000);n.Sample();
                        Log("Final NVML: "+n.Ready+" "+n.Core.now+"/"+n.Vram.now);
                    }
                }
                return 0;
            }catch(Exception e){Log("STOP "+e.Message);return 1;}
        }
    }
}
