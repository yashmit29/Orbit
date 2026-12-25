using System;
using System.Diagnostics;
using System.Windows;
using System.IO;
using System.Threading;
using System.Linq;
using System.Runtime.InteropServices;
using System.Reflection;
[assembly:AssemblyTitle("Orbit")]
[assembly:AssemblyDescription("Orbit • m16 R2 control center")]
[assembly:AssemblyVersion("0.1.5.0")]
[assembly:DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace Orbit {
    internal static class Program {
        [STAThread] public static int Main(string[] args){
            try {
                if(args.Length>0 && (args[0]=="--installed-worker" || args[0]=="--install-approved" || args[0]=="--remove-approved"))
                    return Access.AdminCommand(args);
                if(args.Length==3 && args[0]=="--worker"){
                    Bridge.Work(args[1],int.Parse(args[2])); return 0;
                }
                if(args.Length==1 && args[0]=="--probe"){
                    using(var n=new Nvidia()){
                        var s=Machine.Model+" • BIOS "+Machine.Bios+Environment.NewLine+
                            n.Name+" • "+n.Ready+" • "+n.Error+" • "+n.Core.low+" to "+n.Core.high+" / "+n.Vram.low+" to "+n.Vram.high+Environment.NewLine+
                            string.Join(Environment.NewLine,Hid.Devices().Select(d=>d.Description+" • "+d.Supported))+Environment.NewLine;
                        Machine.Sample();s+="CPU "+Machine.Package+" • RAM "+Machine.RamGB+" • "+Boost.Labels[Boost.Read(Boost.Active())];
                        try{
                            using(var f=new Firmware()){
                                var r=new Reading();
                                try{new Cooling(f).Read(r);}
                                finally{s+="\nWMI mode "+r.Mode+" • CPU/GPU temperatures "+r.Cpu+"/"+r.Gpu+" • Fan RPM "+r.Left+"/"+r.Right;}
                                s+="\nMax fan RPM "+f.Info(9,50)+"/"+f.Info(9,51);
                                try{
                                    f.ReadTcc(r);
                                    s+="\nTCC offset "+r.TccOffset+" °C / maximum "+r.TccMax+" °C / base "+r.TccBase+" °C";
                                }catch(Exception e){s+="\nTCC unavailable • "+e.Message;}
                            }
                        }
                        catch(Exception e){s+=" • WMI "+e.Message;}
                        File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"probe.txt"),s);
                    }
                    return 0;
                }
                return Run(args);
            }catch(Exception e){
                if(args.Length==0 || args[0]=="--setup" || args[0]=="--remove" || args[0]=="--monitor")MessageBox.Show(e.Message,"Orbit");
                else if(args[0]!="--worker")File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test.txt"),e.ToString());
                return 1;
            }
        }
        static int Run(string[] args){
            var app=new Application();
            if(args.Length==1 && args[0]=="--test"){Tests.Run();return 0;}
            if(args.Length==1 && args[0]=="--clock-test"){
                string log=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"clock.txt");
                File.WriteAllText(log,"Orbit live clock (MHz)"+Environment.NewLine);
                Machine.Sample();
                for(int i=0;i<5;i++){
                    Thread.Sleep(2000);
                    Machine.Sample();
                    File.AppendAllText(log,DateTime.Now.ToString("HH:mm:ss.fff")+"   "+Machine.Clock+Environment.NewLine);
                }
                Machine.CloseCounters();return 0;
            }
            if(args.Length==1 && args[0]=="--smoke"){
                var test=new Shell(true);
                test.BeginSmoke();
                return app.Run(test);
            }
            if(args.Length==1 && args[0]=="--cached-drivers"){
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"drivers.txt"),Health.DriverSearch(false));return 0;
            }
            if(args.Length==1 && args[0]=="--health"){
                Machine.Sample();
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"health.txt"),Health.Run()+"\n"+Shell.MemoryReport());return 0;
            }
            if(args.Length==1 && (args[0]=="--setup" || args[0]=="--remove")){
                if(!Machine.Target)return 2;
                return Access.Setup(args[0]=="--remove")?0:1;
            }
            bool monitor=args.Length==1 && args[0]=="--monitor";
            if(args.Length!=0 && !monitor)return 2;
            if(Access.Admin){
                MessageBox.Show("Open Orbit normally so the dashboard and games run with your standard permissions.","Orbit");
                return 2;
            }
            bool autoConnect=!monitor && Machine.Target;
            if(autoConnect && !Access.Here){
                if(Access.LaunchInstalled())return 0;
                var choice=Access.AskSetup();
                if(choice==MessageBoxResult.Yes){
                    if(Access.Setup(false) && Access.LaunchInstalled())return 0;
                    autoConnect=false;
                }else if(choice==MessageBoxResult.Cancel)autoConnect=false;
            }
            bool first;
            using(var one=new Mutex(true,@"Local\OrbitM16Shell",out first)){
                if(!first){MessageBox.Show("Orbit is already open.","Orbit");return 0;}
                return app.Run(new Shell(false,autoConnect));
            }
        }
    }
}
