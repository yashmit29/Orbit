using System;
using System.Text;
using System.Management;
using System.IO;
using System.Net.NetworkInformation;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace Orbit {
    public sealed class Game {
        public string Path,Name;
        public int Mode=-1, Scene=-1, CpuBoost=-1;
    }
    public sealed class Profile {
        public Lighting Lights=new Lighting();
        public int[] Cpu={10,25,45,65,80,100}, Gpu={10,30,50,75,95,100};
        public int Core, Memory;
        public bool Fixed;
        public int Left=40, Right=40;
        public bool Valid(){
            return Lights!=null && Lights.Keys!=null && Lights.Keys.Length==137 && Lights.Bright>=0 && Lights.Bright<=100 &&
              Lights.Effect>=0 && Lights.Effect<Lighting.Effects.Length && Lights.Chassis>=0 && Lights.Chassis<Lighting.BodyEffects.Length &&
              Cpu!=null && Gpu!=null && Cpu.Length==6 && Gpu.Length==6 && Cpu.Concat(Gpu).All(v=>v>=0 && v<=100)
              && Left>=0 && Left<=100 && Right>=0 && Right<=100;
        }
    }
    public sealed class Settings {
        public List<Game> Games=new List<Game>();
        public Profile[] Slots={new Profile(),new Profile(),new Profile(),new Profile()};
        public int Slot;
        public int ShortcutMode=-1;
        public string PresentMonPath;
        public static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OrbitM16");
        static readonly string FileName=Path.Combine(Folder,"profiles.json");
        public static Settings Read(){
            if(File.Exists(FileName)){
                var s=new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FileName));
                if(s==null || s.Slot<0 || s.Slot>3 || s.Slots==null || s.Slots.Length!=4 || !s.Slots.All(p=>p!=null && p.Valid()) ||
                    (s.ShortcutMode!=-1 && !Cooling.Preset(s.ShortcutMode)) ||
                    s.Games==null || !s.Games.All(g=>g!=null && g.Name!=null && g.Path!=null && g.Scene>=-1 && g.Scene<=3 && g.CpuBoost>=-1 && g.CpuBoost<=4 &&
                    (g.Mode==-1 || g.Mode==0 || Cooling.Preset(g.Mode))))throw new InvalidDataException("Unable to validate saved profiles.");
                return s;
            }
            return new Settings();
        }
        public static T Copy<T>(T data){
            var js=new JavaScriptSerializer();return js.Deserialize<T>(js.Serialize(data));
        }
        public void Save(){
            Directory.CreateDirectory(Folder);
            string temp=FileName+".tmp";
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(this));
            if(File.Exists(FileName))File.Replace(temp,FileName,null);
            else File.Move(temp,FileName);
        }
    }
    internal static class Health {
        static IEnumerable<string> Query(string ns,string sql,Func<ManagementObject,string> map) {
            using(var q=new ManagementObjectSearcher(@"root\"+ns,sql))
            using(var rows=q.Get()){
                foreach(ManagementObject row in rows)using(row)yield return map(row);
            }
        }
        static void Section(StringBuilder text,string title,Func<string> get){
            text.AppendLine().AppendLine(title.ToUpperInvariant());
            try{string value=get();text.AppendLine(String.IsNullOrWhiteSpace(value)?"No data returned":value);}
            catch(Exception e){text.AppendLine("Unavailable • "+e.Message.Trim());}
        }
        public static string Run(){
            var text=new StringBuilder();
            text.AppendLine("ORBIT   /   "+DateTime.Now.ToString("g"));
            text.AppendLine(Machine.Model+"   •   BIOS "+Machine.Bios+"   •   "+Machine.RamGB+" GB RAM");
            Section(text,"Battery capacity",delegate{
                string design=Query("wmi","SELECT DesignedCapacity FROM BatteryStaticData",r=>r["DesignedCapacity"].ToString()).First();
                string full=Query("wmi","SELECT FullChargedCapacity FROM BatteryFullChargedCapacity",r=>r["FullChargedCapacity"].ToString()).First();
                double d=Double.Parse(design), f=Double.Parse(full);
                Machine.Need(d>0 && f>0 && d<1000000 && f<1000000,"No usable capacity reading.");
                return (100*f/d).ToString("0.0")+"% of design   •   "+full+" / "+design+" mWh";
            });
            Section(text,"Drive health",()=>String.Join("\n",Query(@"Microsoft\Windows\Storage","SELECT FriendlyName,HealthStatus FROM MSFT_PhysicalDisk",r=>{
                int status=Convert.ToInt32(r["HealthStatus"]??5);
                return r["FriendlyName"]+"   •   "+(status==0?"Healthy":status==1?"Warning":status==2?"Unhealthy":"Unknown");
            })));
            Section(text,"Local storage",()=>String.Join("\n",DriveInfo.GetDrives().Where(x=>x.DriveType==DriveType.Fixed && x.IsReady).Select(
                x=>x.Name+"   "+(x.AvailableFreeSpace>>30)+" GB free of "+(x.TotalSize>>30)+" GB"+(x.AvailableFreeSpace<x.TotalSize/10?"   •   Low space":""))));
            Section(text,"Device Manager",delegate{
                var list=Query("cimv2","SELECT Name,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0 AND Present = TRUE",
                    r=>r["Name"]+"   •   Code "+r["ConfigManagerErrorCode"]).Take(30).ToArray();
                return list.Length==0?"No connected devices reported an error code.":String.Join("\n",list);
            });
            Section(text,"Graphics drivers",()=>String.Join("\n",Query("cimv2","SELECT Name,DriverVersion FROM Win32_VideoController",r=>r["Name"]+"   •   "+r["DriverVersion"])));
            Section(text,"Network interfaces",()=>String.Join("\n",NetworkInterface.GetAllNetworkInterfaces()
                .Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
                .Select(n=>n.Description+"   •   "+n.Speed/1000000+" Mbps link")));
            Section(text,"Windows security",()=>String.Join("\n",Query(@"Microsoft\Windows\Defender","SELECT RealTimeProtectionEnabled,AntivirusSignatureAge FROM MSFT_MpComputerStatus",
                r=>"Defender real-time protection   "+r["RealTimeProtectionEnabled"]+"   •   Signature age   "+r["AntivirusSignatureAge"]+" days")));
            Section(text,"AlienFX interfaces",()=>String.Join("\n",Hid.Devices().Where(d=>d.Supported).Select(d=>d.Description)));
            Section(text,"Other controllers",()=>String.Join("\n",new[]{"AWCC","OCControl.Service","MSIAfterburner","AlienFXSubAgent","SupportAssistAgent"}
                .Select(n=>n+(Machine.Running(n)?"   •   running":"   •   inactive"))));
            return text.ToString();
        }
        public static string Drivers(){return DriverSearch(true);}
        public static string DriverSearch(bool online){
            dynamic session=Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session",true));
            session.ClientApplicationID="Orbit";
            dynamic searcher=session.CreateUpdateSearcher();
            searcher.Online=online;
            dynamic result=searcher.Search("IsInstalled=0 and IsHidden=0 and Type='Driver'");
            Machine.Need((int)result.ResultCode==2,"Windows Update did not complete the scan.");
            int count=result.Updates.Count;
            var t=new StringBuilder("WINDOWS UPDATE   /   "+DateTime.Now.ToString("g")+"\n\n"+count+" driver updates offered.\n");
            for(int i=0;i<count;i++) t.AppendLine().AppendLine("•  "+result.Updates[i].Title);
            return t.AppendLine().Append("Review optional updates in Windows Settings. Dell may offer additional downloads for this model.").ToString();
        }
    }
}
