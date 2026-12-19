using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Orbit {
    internal partial class Shell {
        int target;
        void Fx(){
            Head("AlienFX","Choose a color, then paint individual keys or fill a group."); Profiles();
            var light=Current.Lights;
            Box(page,36,109,805,403,Surface,9,Line);
            Box(page,857,109,327,403,Surface,9,Line);
            Text(page,"Keyboard",59,129,18,White,true);
            int left=193;
            for(int i=0;i<Lighting.Effects.Length;i++){
                int k=i;ButtonAt(page,Lighting.Effects[i],left+i*105,125,98,35,()=>{light.Effect=k;target=0;Navigate(2);},false,i==light.Effect,13);
            }
            Action<int[]> fill=ids=>{
                light.Effect=0;target=0;
                foreach(int id in ids)light.Keys[id]=light.Color;
                Navigate(2);
            };
            for(int row=0;row<6;row++){
                var ids=Lighting.Ids[row];
                int[] widths=ids.Select(z=>z==108?50:z==36 || z==75 || z==82 || z==95?20:z==62 || z==41?16:10).ToArray();
                double step=758d/widths.Sum(), x=60;
                for(int j=0;j<ids.Length;j++){
                    int key=ids[j];double w=widths[j]*step;
                    int color=light.Effect==0?light.Keys[key]:light.Effect==3 || light.Effect==5?
                        new[]{0xF47898,0xffb56a,0xfadb70,0x4af8b2,0x69cbfa,0x8b9aff,0xbc9cff}[(j*7/ids.Length+row)%7]:light.Color;
                    var k=ButtonAt(page,Lighting.Labels[row][j],x,188+row*41,w-4,36,()=>fill(new[]{key}),false,false,12);
                    k.Background=Ink("#0C111A");k.Foreground=Ink(color==0?Soft:Hex(color));k.BorderBrush=Ink(color==0?Line:Hex(color));
                    x+=w;
                }
            }
            Text(page,"Fill",61,460,14,Dim,true);
            ButtonAt(page,"All keys",97,451,120,37,()=>fill(Lighting.All));
            ButtonAt(page,"WASD",228,451,112,37,()=>fill(new[]{44,63,64,65}));
            ButtonAt(page,"Arrows",351,451,110,37,()=>fill(new[]{115,134,135,136}));
            ButtonAt(page,"Numbers",472,451,134,37,()=>fill(Enumerable.Range(22,10).ToArray()));
            ButtonAt(page,"Function row",617,451,197,37,()=>fill(Lighting.Ids[0]));
            Text(page,"Color & brightness",878,130,18,White,true);
            string[] zones={"Keys","Ring","Lid"};
            int[] picks={light.Color,light.Ring,light.Logo};
            for(int z=0;z<3;z++){
                int t=z;var b=ButtonAt(page,zones[z],879+z*96,174,89,36,()=>{target=t;Navigate(2);},false,z==target);
                Box(page,889+z*96,215,68,3,Hex(picks[z]),2);
            }
            Action<int> pick=c=>{if(target==0)light.Color=c;else if(target==1)light.Ring=c;else light.Logo=c;Navigate(2);};
            int[] palette={0x60E7FF,0x467DFF,0xA680FF,0xFF5698,0xFF554D,0xFFAD49,0xFFEA71,0x54F5A5,0xFFFFFF,0};
            for(int i=0;i<palette.Length;i++){
                int c=palette[i];var b=ButtonAt(page,"",879+i%5*57,239+i/5*39,50,32,()=>pick(c));b.Background=Ink(Hex(c));
                if(c==0)b.Content="Off";
            }
            var cyan=ButtonAt(page,"AWCC cyan",879,326,111,36,()=>{
                pick(Lighting.AwccCyan);
                Status(target==0 && light.Effect==0
                    ? "AWCC cyan selected. Paint keys or choose All keys, then Apply keyboard. Use 100% brightness for #00F0F0."
                    : "AWCC cyan selected. Use Solid and 100% brightness for #00F0F0, then apply.");
            },true,false,13);
            cyan.Background=Ink(Hex(Lighting.AwccCyan));
            cyan.ToolTip="Static Default Blue   •   #00F0F0 at 100% brightness";
            ButtonAt(page,"Custom   "+Hex(picks[target]),998,326,159,36,()=>{
                using(var dlg=new System.Windows.Forms.ColorDialog {FullOpen=true, Color=System.Drawing.Color.FromArgb(picks[target]|unchecked((int)0xff000000))}){
                    if(dlg.ShowDialog()==System.Windows.Forms.DialogResult.OK)pick(dlg.Color.ToArgb()&0xffffff);
                }
            },false,false,13);
            var strength=Text(page,"Brightness     "+light.Bright+"%",879,379,14,Dim,true);
            Rail(page,879,405,278,0,100,light.Bright,n=>{light.Bright=n;strength.Text="Brightness     "+n+"%";});
            Text(page,"Wave and spectrum use firmware colors. The power indicator stays under BIOS control.",879,442,13,Dim,false,278);
            Text(page,"Touchpad ring & lid",36,535,16,White,true);
            for(int i=0;i<4;i++){
                int k=i;ButtonAt(page,Lighting.BodyEffects[i],36+i*116,573,108,41,()=>{light.Chassis=k;Navigate(2);},false,light.Chassis==i);
            }
            ButtonAt(page,"Apply keyboard",612,573,177,41,()=>SendLights(true,false,light));
            ButtonAt(page,"Apply ring & lid",802,573,178,41,()=>SendLights(false,true,light));
            ButtonAt(page,"Apply all",993,573,191,41,()=>SendLights(true,true,light),true);
        }

        static void OpenLink(string target){Process.Start(new ProcessStartInfo(target){UseShellExecute=true});}
        int firstGame;
        void Library(){
            Head("Game library","Saved profiles activate when a listed game opens, including from Steam.");
            ButtonAt(page,"+   Add game",1009,32,175,43,()=>{
                var dialog=new OpenFileDialog{Title="Choose a game",Filter="Applications (*.exe)|*.exe"};
                if(dialog.ShowDialog()!=true)return;
                Machine.Need(!new Uri(dialog.FileName).IsUnc,"Choose a local executable.");
                settings.Games.Insert(0,new Game{Path=dialog.FileName,Name=Path.GetFileNameWithoutExtension(dialog.FileName)});
                firstGame=0;Save();Navigate(3);
            },true);
            if(settings.Games.Count==0){
                Box(page,36,116,1148,441,Surface,10,Line);
                Center(page,"Add your first game",180,268,860,26,White,true);
                Center(page,"Choose an .exe, then select its thermal preset and lighting profile.",180,319,860,16,Dim);
                return;
            }
            Text(page,"APPLICATION",56,113,12,Dim,true);
            Text(page,"COOLING",358,113,12,Dim,true);
            Text(page,"LIGHTING",513,113,12,Dim,true);
            Text(page,"CPU BOOST",668,113,12,Dim,true);
            for(int i=0;i<5 && firstGame+i<settings.Games.Count;i++){
                var g=settings.Games[firstGame+i];int y=141+85*i;
                Box(page,36,y,1148,75,Surface,8,Line);
                var title=Text(page,g.Name,56,y+13,16,White,true,285);title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
                var path=Text(page,g.Path,56,y+39,12,Dim,false,285);path.TextWrapping=TextWrapping.NoWrap;path.TextTrimming=TextTrimming.CharacterEllipsis;path.ToolTip=g.Path;
                ButtonAt(page,g.Mode==-1?"Unchanged":Cooling.Title(g.Mode),358,y+17,144,41,()=>{g.Mode=g.Mode==164?0:g.Mode==0?-1:g.Mode==-1?160:g.Mode+1;Save();Navigate(3);});
                ButtonAt(page,g.Scene==-1?"Unchanged":"Profile 0"+(g.Scene+1),513,y+17,144,41,()=>{g.Scene=g.Scene==3?-1:g.Scene+1;Save();Navigate(3);});
                ButtonAt(page,g.CpuBoost==-1?"Unchanged":Boost.Labels[g.CpuBoost],668,y+17,165,41,()=>{g.CpuBoost=g.CpuBoost==4?-1:g.CpuBoost+1;Save();Navigate(3);});
                ButtonAt(page,"Launch",846,y+17,150,41,()=>LaunchGame(g),true).IsEnabled=gameSession==null;
                ButtonAt(page,"Remove",1008,y+17,152,41,()=>{settings.Games.Remove(g);if(firstGame>=settings.Games.Count)firstGame=Math.Max(0,firstGame-5);Save();Navigate(3);}).IsEnabled=gameSession==null;
            }
            ButtonAt(page,"Previous",36,580,125,37,()=>{firstGame-=5;Navigate(3);}).IsEnabled=firstGame>0;
            ButtonAt(page,"Next",175,580,125,37,()=>{firstGame+=5;Navigate(3);}).IsEnabled=firstGame+5<settings.Games.Count;
            if(gameSession!=null){
                var session=gameSession;
                string cooling=session.AppliedMode==-1?"": "  /  "+Cooling.Title(session.AppliedMode);
                string boost=session.AppliedBoost==-1?"":"  /  "+Boost.Labels[session.AppliedBoost];
                string lighting=session.AppliedLighting==null?"":"  /  RGB scene applied";
                var active=Text(page,session.Name+cooling+boost+lighting,317,590,14,Cyan,false,630);
                active.TextWrapping=TextWrapping.NoWrap;active.TextTrimming=TextTrimming.CharacterEllipsis;
                ButtonAt(page,session.RestoreFailed?"Retry restore":"Restore settings",967,580,193,37,()=>RestoreGame());
            }else Text(page,"Custom cooling uses the active profile. Apply an AlienFX scene first to enable RGB restoration.",326,588,14,Dim,false,835);
        }
        string report="Choose a check to begin.\n\nHealth checks read battery capacity, drive status, devices, graphics drivers, network links and Defender status.\n\nDriver scans contact Windows Update. Orbit never installs updates in the background.\n\nMemory shows the current private working set of Orbit and detected Dell or Alienware processes. Shared pages are excluded.";
        bool scanning;
        TextBox results;
        async void Scan(Func<string> fn){
            if(scanning || Demo)return;
            scanning=true;report="Checking this PC…";results.Text=report;
            try{report=await Task.Run(fn);}
            catch(Exception e){report="Scan unavailable   /   "+e.GetBaseException().Message;}
            results.Text=report;results.ScrollToHome();scanning=false;
        }
        internal static string MemoryReport(){
            string[] groups={"Orbit","Alienware performance & lighting","Dell diagnostics & data","Updates & service delivery","SupportAssist & recovery","Shared Dell components"};
            string[] jobs={"Dashboard and optional controller","AWCC, AlienFX, display plug-ins and OC Controls","Instrumentation, analytics and hardware inventory",
                "Driver notifications and service delivery","Support cases, system repair and recovery","Shared tools used by multiple Dell apps"};
            var lines=groups.Select(g=>new List<string>()).ToArray();
            var totals=new double[groups.Length];
            double orbit=0,dell=0;
            using(var q=new System.Management.ManagementObjectSearcher("SELECT Name,WorkingSetPrivate FROM Win32_PerfFormattedData_PerfProc_Process"))
            using(var items=q.Get())foreach(System.Management.ManagementObject r in items)using(r){
                string n=(string)r["Name"];
                bool mine=n.Split('#')[0].Equals("Orbit",StringComparison.OrdinalIgnoreCase);
                if(!mine && !new[]{"Dell","Alien","AWPerformance","AWCC","SupportAssist","OCControl","GameEyeApp","MyDell"}.Any(a=>n.StartsWith(a,StringComparison.OrdinalIgnoreCase)))continue;
                double mb=Convert.ToDouble(r["WorkingSetPrivate"])/1048576;
                if(mine)orbit+=mb;else dell+=mb;
                string key=n.ToLowerInvariant();
                int group=mine?0:key.StartsWith("aw") || key.StartsWith("alien") || key.StartsWith("gameeye") || key.StartsWith("occontrol")?1:
                    key.Contains("supportassist") || key.Contains("remediat")?4:key.Contains("techhub.")?2:
                    key.Contains("update") || key.Contains("delivery") || key.Contains(".uca.")?3:5;
                totals[group]+=mb;
                lines[group].Add(n+"     •     "+mb.ToString("0.0")+" MB");
            }
            Machine.Need(orbit>0,"Private memory counters unavailable.");
            return "PRIVATE WORKING SET     /     "+DateTime.Now.ToString("t")+"\n\nOrbit including helper     "+orbit.ToString("0.0")+" MB\nDell and Alienware estimate     "+dell.ToString("0.0")+" MB\n\n"+
                String.Join("\n\n",Enumerable.Range(0,groups.Length).Where(i=>lines[i].Count>0).Select(i=>
                    groups[i].ToUpperInvariant()+"    /    "+totals[i].ToString("0.0")+" MB\n"+jobs[i]+"\n"+String.Join("\n",lines[i].OrderBy(n=>n))))+"\n\nGrouped by process name. Shared services can support more than one app.";
        }
        void Support(){
            Head("Support","Run a check when you need it. Reports stay on this PC.");
            ButtonAt(page,"Health check",36,113,176,42,()=>Scan(Health.Run),true);
            ButtonAt(page,"Driver scan",225,113,161,42,()=>Scan(Health.Drivers));
            ButtonAt(page,"Memory",399,113,149,42,()=>Scan(MemoryReport));
            ButtonAt(page,"Check for updates",801,566,359,38,CheckUpdate);
            ButtonAt(page,"Export report",585,113,172,42,()=>{
                var dialog=new SaveFileDialog{Filter="Text file|*.txt",FileName="Orbit-report-"+DateTime.Now.ToString("yyyyMMdd")+".txt"};
                if(dialog.ShowDialog()==true)File.WriteAllText(dialog.FileName,report);
            });
            Box(page,36,171,721,441,Surface,9,Line);
            results=Put(page,new TextBox{Text=report,Foreground=Ink(White),IsReadOnly=true,Background=Ink(Surface),BorderThickness=new Thickness(0),
                TextWrapping=TextWrapping.Wrap,FontSize=15,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},58,194,674,395);
            Box(page,777,112,407,500,Surface,9,Line);
            Text(page,"Maintenance",801,134,20,White,true);
            string[] names={"Windows optional updates","Dell drivers & BIOS  /  m16 R2","Storage cleanup","Windows Security","Recovery settings"};
            string[] links={"ms-settings:windowsupdate-optionalupdates","https://www.dell.com/support/product-details/en-us/product/alienware-m16-R2-laptop/drivers",
             "ms-settings:storagesense","windowsdefender:","ms-settings:recovery"};
            for(int i=0;i<links.Length;i++){
                int k=i;ButtonAt(page,names[i]+"    ↗",801,188+i*57,359,44,()=>OpenLink(links[k]));
            }
            ShortcutOptions();
        }
    }
}
