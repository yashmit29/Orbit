using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Windows.Forms;
using Button=System.Windows.Controls.Button;
using Panel=System.Windows.Controls.Panel;
using PathShape=System.Windows.Shapes.Path;
using TextBox=System.Windows.Controls.TextBox;
using MessageBox=System.Windows.MessageBox;
using Cursors=System.Windows.Input.Cursors;

namespace Orbit {
    internal partial class Shell {
        readonly Canvas root=new Canvas {Width=1220,Height=770,Background=Ink(Bg)};
        readonly Canvas page=new Canvas {Width=1220,Height=644,ClipToBounds=true};
        readonly Button[] tabs=new Button[5];
        readonly DispatcherTimer clock=new DispatcherTimer();
        readonly Bridge controller=new Bridge();
        readonly Nvidia gpu=new Nvidia();
        Settings settings;
        Profile Current {get{return settings.Slots[settings.Slot];}}
        Reading read=new Reading();
        Button connect;
        TextBlock status,ram;
        int section, performance, frames;
        bool wantClose, invalidFile;
        void FinishRequest(){
            if(wantClose && !busy && !lit && !starting)Dispatcher.BeginInvoke(new Action(Close));
        }
        Action refresh=()=>{};
        bool busy,starting,closing,lit,connected;
        bool Demo;
        int[] pending;
        string notice="";
        static string ShowValue(int n,string unit){return n<0?"—":n+unit;}
        static string Signed(int n){return n.ToString("+0;-0;0");}
        static bool Ask(string question){return MessageBox.Show(question,"Orbit",MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)==MessageBoxResult.OK;}
        void Status(string note,bool warning=false){
            status.Text=note.Replace("\r"," ").Replace("\n"," ");status.ToolTip=note;
            status.Foreground=Ink(warning?Gold:Dim);
        }
        void Save(){try{if(invalidFile)throw new InvalidDataException("Saved file damaged. Rename profiles.json before saving new settings.");
            if(!Demo)settings.Save();}catch(Exception e){Status(e.Message,true);}}
        public Shell(bool testing=false,bool autoConnect=false){
            Demo=testing;
            Title="Orbit   •   Alienware m16 R2";Background=Ink(Bg);
            FontFamily=new FontFamily("Segoe UI");
            Width=Math.Min(1220,SystemParameters.WorkArea.Width*.96);
            Height=Math.Min(Width*770/1220,SystemParameters.WorkArea.Height*.94);
            Width=Height*1220/770;
            MinWidth=830;MinHeight=520;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            WindowStyle=WindowStyle.None;
            WindowChrome.SetWindowChrome(this,new WindowChrome {CaptionHeight=0,GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(5),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
            Content=new Viewbox{Child=root,Stretch=Stretch.Uniform};
            string err="";
            try{settings=testing?new Settings():Settings.Read();}
            catch(Exception e){settings=new Settings();err=e.Message;invalidFile=true;}
            var bar=Box(root,0,0,1220,74,"#10141B",0);
            bar.MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)Maximize();else DragMove();};
            Shape(root,"M31,44 L45,22 59,31 45,53 Z",null,Cyan,3);
            Shape(root,"M25,42 L40,37 53,37 66,30",null,White,2);
            Text(root,"O R B I T",79,23,19,White,true);
            string[] names={"Dashboard","Performance","AlienFX","Library","Support"};
            for(int i=0;i<tabs.Length;i++){
                int index=i;
                tabs[i]=ButtonAt(root,names[i],214+130*i,13,127,48,()=>Navigate(index));
                tabs[i].Background=Ink("Transparent");
            }
            connect=ButtonAt(root,"Enable controls",891,19,151,36,Connect,false,true,13);
            connect.ToolTip="Allow fan RPM, CPU temperature and tuning for this session. Connecting alone changes no settings.";
            int pos=0;
            foreach(string symbol in new[]{"\uE921","\uE922","\uE8BB"}){
                int k=pos++;
                var b=ButtonAt(root,symbol,1068+k*46,16,44,40,()=>{if(k==0)WindowState=WindowState.Minimized;else if(k==1)Maximize();else Close();});
                b.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");b.Background=Ink("Transparent");
            }
            Box(root,0,73,1220,1,Line,0);
            Put(root,page,0,74);
            Box(root,0,718,1220,1,Line,0);
            Box(root,34,741,7,7,Green,4);
            status=Text(root,"",53,734,13,Dim,false,895);
            status.TextWrapping=TextWrapping.NoWrap;status.TextTrimming=TextTrimming.CharacterEllipsis;
            ram=Text(root,"",969,734,13,Dim,false,214);ram.TextAlignment=TextAlignment.Right;
            Status(err!=""?err:"Select Show RPM or Enable controls to read fan speeds and CPU temperature with administrator access.",err!="");
            Navigate(0);
            clock.Tick+=(s,e)=>{CheckGame();SampleGameFps();Tick();};clock.Interval=TimeSpan.FromSeconds(2);
            if(!Demo)SourceInitialized+=(s,e)=>InitShortcut();
            if(!Demo)ContentRendered+=(s,e)=>{
                if(clock.IsEnabled || closing || wantClose)return;
                clock.Start();
                if(autoConnect && !connected && !starting)Connect();
                else Tick();
            };
            Closing+=(s,e)=>{
                if(closing)return;
                if(lit || busy || starting){e.Cancel=true;wantClose=true;clock.Stop();Status("Finishing the current request before closing…");return;}
                if(gameSession!=null){
                    if(!gameSession.RestoreFailed){
                        e.Cancel=true;wantClose=true;clock.Stop();pending=null;RestoreGame();return;
                    }
                    if(!Ask("Some game settings could not be restored. Close Orbit anyway?")){e.Cancel=true;return;}
                }
                closing=true;clock.Stop();
                StopFpsCapture();
                if(gameSession!=null && gameSession.Process!=null)gameSession.Process.Dispose();
                Save();
                if(connected && controller.Connected){
                    try{var result=controller.Send(new[]{Bridge.Quit});if(result.Error!="")MessageBox.Show(result.Error,"Orbit • restore");}catch{}
                }
                controller.Dispose(); gpu.Dispose(); Machine.CloseCounters();
            };
        }
        void Maximize(){WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
        async void Connect(){
            if(Demo || starting)return;
            if(connected){
                Queue(new[]{Bridge.Quit},"Controls disconnected. Session settings released.");
                return;
            }
            starting=true;connect.Content="Connecting…";refresh();
            Status(Access.Here?"Connecting to the installed hardware helper…":"Approve the Windows prompt to enable the hardware helper.");
            try{
                await Task.Run(()=>controller.Open());
                connected=true;Status("Controller connected. Reading firmware…");
            }catch(System.ComponentModel.Win32Exception ex) {
                Status(ex.NativeErrorCode==1223?"Monitoring only. Select Enable controls to reconnect.":ex.Message,true);
            }catch(Exception ex){Status(ex.Message,true);}
            starting=false;connect.Content=connected?"Disconnect":"Enable controls";
            refresh();
            if(wantClose){FinishRequest();return;}
            Tick();
        }
        void Queue(int[] data,string success){
            if(gameChanging){Status("Wait for the game settings operation to finish.");return;}
            if(!connected){Status("Select Enable controls first, then apply your settings.",true);return;}
            if(pending!=null){Status("Another command is pending.");return;}
            pending=data;notice=success;Status("Waiting for hardware readback…");Tick();
        }
        async void Tick(){
            if(busy || starting || closing || wantClose)return;
            bool visible=WindowState!=WindowState.Minimized;
            if(!visible && !connected && pending==null)return;
            busy=true;
            var cmd=pending;pending=null;string success=notice;
            try{
                var snap=await Task.Run(()=>{
                    var r=connected?controller.Send(cmd??new[]{Bridge.Poll}):new Reading();
                    Machine.Sample();
                    if(visible || cmd!=null || connected)gpu.Sample();
                    return r;
                });
                read=snap;
                if(cmd!=null && cmd[0]==Bridge.Quit){
                    controller.Dispose();connected=false;read=new Reading();connect.Content="Enable controls";
                }
                if(snap.Error!="")Status(snap.Error,true);
                else if(cmd!=null)Status(success);
                else if(snap.Notice!="")Status(snap.Notice,true);
                else if(connected && snap.Issue!="")Status(snap.Issue,true);
                else if(connected && status.Text.StartsWith("Controller connected"))Status("Firmware connected   /   Changes require Apply.");
                frames++;Record();
                if(WindowState!=WindowState.Minimized)refresh();
                long bytes=Machine.PrivateBytes()+read.HelperBytes;
                ram.Text=(bytes>0?"Orbit   "+(bytes/1048576d).ToString("0.0")+" MB    /    ":"")+"RAM   "+Machine.Ram+"%";
            }catch(Exception ex){
                controller.Dispose();connected=false;read=new Reading();connect.Content="Enable controls";
                refresh();
                Status("Controller disconnected • "+ex.GetBaseException().Message,true);
            }finally{busy=false;FinishRequest();}
            if(pending!=null)Tick();
        }
        async void SendLights(bool board,bool body,Lighting source){
            if(lit || Demo || gameChanging)return;
            lit=true;Status("Sending lighting to the laptop…");
            try{
                var copy=Settings.Copy(source);
                var message=await Task.Run(()=>copy.Send(board,body));
                NoteLighting(copy,message);
                Status(message,(board && !message.Contains("Keyboard sent")) || (body && !message.Contains("Chassis sent")));
            }catch(Exception e){Status(e.Message,true);}finally{lit=false;FinishRequest();}
        }
        void Navigate(int index){
            section=index;page.Children.Clear();refresh=()=>{};
            for(int i=0;i<tabs.Length;i++){
                tabs[i].Foreground=Ink(index==i?Cyan:Dim);
                tabs[i].Background=Ink(index==i?"#192833":"Transparent");
            }
            if(index==0)Dashboard();else if(index==1)Performance();else if(index==2)Fx();else if(index==3)Library();else Support();
            refresh();
        }
        void Head(string title,string subtitle){
            Text(page,title,36,22,29,White,true);
            Text(page,subtitle,37,66,14,Dim);
        }
        void Profiles(){
            Text(page,"PROFILE",854,46,12,Dim,true);
            for(int i=0;i<4;i++){
                int slot=i;ButtonAt(page,"0"+(i+1),922+i*51,35,44,35,()=>{settings.Slot=slot;Save();Navigate(section);Status("Profile 0"+(slot+1)+" loaded for editing. Apply to send changes.");},false,i==settings.Slot);
            }
            var save=ButtonAt(page,"\uE74E",1130,35,51,35,()=>{Status("Profiles saved on this PC.");Save();});
            save.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");save.ToolTip="Save all four profiles locally";
        }
        void Preset(int i){
            if(i==5){performance=0;Navigate(1);return;}
            if(!connected){Status("Use Enable controls, then choose a thermal preset.",true);return;}
            Queue(new[]{Bridge.Mode,160+i},"Confirmed   /   "+Cooling.Titles[i]+" cooling");
        }
        void Dashboard(){
            Head(Machine.Model,"System overview    /    BIOS "+Machine.Bios);
            var power=Text(page,"",948,38,14,Dim,true,234);power.TextAlignment=TextAlignment.Right;
            Box(page,36,110,336,360,Surface,10,Line);
            Box(page,848,110,336,360,Surface,10,Line);
            Laptop(page,Current.Lights.Color);
            Center(page,"THERMAL MODE",458,112,304,11,Dim,true);
            var mode=Center(page,"",458,129,304,24,White,true);
            var edit=ButtonAt(page,"Edit lighting    \u2192",538,490,144,35,()=>Navigate(2),false,false,13);
            edit.Background=Ink("#1A232F");edit.Foreground=Ink(Cyan);
            var values=new TextBlock[2,4];
            var access=new Button[2];
            var arcs=new PathShape[2];
            for(int k=0;k<2;k++){
                bool cpu=k==0; int x=cpu?36:848;string tint=cpu?Cyan:Violet;
                Icon(page,cpu?"\uE950":"\uE7F4",x+22,132,18,tint);
                Text(page,cpu?"CPU":"GPU",x+49,129,16,tint,true);
                Text(page,cpu?"Core Ultra 7  155H":"GeForce RTX 4060",x+113,130,15,White,true);
                values[k,0]=Gauge(page,x+168,273,tint,out arcs[k]);
                values[k,1]=Center(page,"—",x+68,328,200,22,tint,true);
                Box(page,x+22,378,292,1,Line,0);
                var clockLabel=Text(page,cpu?"Live CPU clock":"Core clock",x+25,396,13,Dim);
                Text(page,"Fan speed",x+189,396,13,Dim);
                values[k,2]=Text(page,"",x+24,415,18,White,true);
                values[k,3]=Text(page,"",x+188,415,18,White,true);
                if(cpu)clockLabel.ToolTip=values[k,2].ToolTip="Estimated clock of the fastest core over the latest sample, refreshed every two seconds.";
                access[k]=ButtonAt(page,"Show RPM  →",x+181,418,111,32,()=>{if(!connected)Connect();},false,true,13);
                access[k].ToolTip=connect.ToolTip;
            }
            Text(page,"Cooling presets",36,497,18,White,true);
            var modes=new Button[6];
            string[] symbols={"\uE9D9","\uE945","\uE9CA","\uE74F","\uEC4A","\uE9E9"};
            for(int i=0;i<6;i++){
                int j=i;
                var b=modes[i]=ButtonAt(page,"",36+i*193,545,182,71,()=>Preset(j));
                var content=new StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal};
                content.Children.Add(new TextBlock{Text=symbols[i],FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),FontSize=19,Margin=new Thickness(0,1,12,0)});
                content.Children.Add(new TextBlock{Text=i==5?"Custom":Cooling.Titles[i],FontSize=15});
                b.Content=content;
            }
            refresh=()=>{
                var bat=SystemInformation.PowerStatus;
                power.Text=(bat.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Online?"Plugged in":"On battery")+"    /    "+(int)(100*bat.BatteryLifePercent)+"%";
                mode.Text=connected?Cooling.Title(read.Mode):"Monitoring";
                for(int i=0;i<2;i++){
                    bool cpu=i==0;
                    int use=cpu?Machine.Load:gpu.Load;
                    values[i,0].Text=ShowValue(use,"%");arcs[i].Data=Arc(use);
                    int temp=cpu?(read.Cpu>0?read.Cpu:Machine.Package):gpu.Temp;
                    bool locked=cpu && temp<=0 && !connected;
                    values[i,1].Text=locked?"Temp locked":ShowValue(temp," °C");
                    values[i,1].FontSize=locked?14:22;
                    values[i,1].ToolTip=locked?connect.ToolTip:null;
                    values[i,2].Text=cpu && Machine.Clock==0?(frames<2?"Sampling…":"Unavailable"):ShowValue(cpu?Machine.Clock:gpu.Frequency," MHz");
                    access[i].Visibility=connected?Visibility.Collapsed:Visibility.Visible;
                    access[i].IsEnabled=!starting;
                    int rpm=cpu?read.Left:read.Right;
                    values[i,3].Text=!connected?"":rpm<0?"Unavailable":ShowValue(rpm," RPM");
                }
                for(int i=0;i<6;i++){
                    bool active=read.Mode==(i==5?0:160+i);
                    modes[i].BorderBrush=Ink(active?Cyan:Line);modes[i].Foreground=Ink(active?Cyan:White);
                    modes[i].Background=Ink(active?"#143344":Surface);
                }
            };
        }
    }
}
