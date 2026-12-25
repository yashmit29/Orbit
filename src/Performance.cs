using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Orbit {
    internal partial class Shell {
        void Performance(){
            Head("Performance","Profile edits stay local until you apply them.");Profiles();
            string[] labels={"Fan control","GPU tuning","CPU power","Monitor"};
            for(int i=0;i<labels.Length;i++){
                int k=i;ButtonAt(page,labels[i],36+154*i,106,146,37,()=>{performance=k;Navigate(1);},false,i==performance);
            }
            if(performance==0)Fans();else if(performance==1)Overclock();else if(performance==2)Processor();else MonitorPage();
        }
        void Fans(){
            var p=Current;
            for(int i=0;i<2;i++){
                bool manual=i==1;ButtonAt(page,manual?"Fixed boost":"Fan curves",895+148*i,106,141,37,
                    ()=>{p.Fixed=manual;Navigate(1);},false,p.Fixed==manual);
            }
            var a=FanPanel(36,true);var b=FanPanel(620,false);
            var info=Text(page,"",38,531,14,Dim,false,1130);
            refresh=()=>{
                a();b();info.Text=(read.Manual?"Custom control active":"Firmware  /  "+Cooling.Title(read.Mode))+
                    "      •      Boost adds cooling above the firmware baseline. At 95°C CPU or 85°C GPU both request 100%.";
            };
            ButtonAt(page,"Copy CPU to GPU",36,576,166,43,()=>{p.Gpu=(int[])p.Cpu.Clone();p.Right=p.Left;Navigate(1);});
            ButtonAt(page,"Reset editor",214,576,143,43,()=>{var def=new Profile();p.Cpu=def.Cpu;p.Gpu=def.Gpu;p.Left=p.Right=40;Navigate(1);});
            ButtonAt(page,"Automatic cooling",754,576,200,43,()=>Queue(new[]{Bridge.Mode,160},"Balanced cooling confirmed."));
            ButtonAt(page,"Apply fan settings",967,576,217,43,()=>{
                if(!connected){Status("Select Enable controls before applying fan settings.",true);return;}
                if(!Ask("Apply custom fan boost for this session? Firmware still controls the minimum speed. Avoid using another fan controller at the same time."))return;
                int[] data=p.Fixed?Enumerable.Repeat(p.Left,6).Concat(Enumerable.Repeat(p.Right,6)).ToArray():p.Cpu.Concat(p.Gpu).ToArray();
                Queue(new[]{Bridge.Manual}.Concat(data).ToArray(),"Custom fan control active   /   Closing Orbit releases custom cooling.");
            },true);
        }
        Action FanPanel(int x,bool cpu){
            var p=Current;string tint=cpu?Cyan:Violet;
            Box(page,x,168,564,342,Surface,9,Line);
            Text(page,cpu?"CPU fan":"GPU fan",x+25,187,19,tint,true);
            var reading=Text(page,"",x+166,191,14,White,true,367);reading.TextAlignment=TextAlignment.Right;
            if(p.Fixed){
                var value=Center(page,(cpu?p.Left:p.Right)+"%",x+40,267,484,52,tint,true);
                Center(page,"ADDITIONAL BOOST",x+40,340,484,12,Dim,true);
                Rail(page,x+45,397,474,0,100,cpu?p.Left:p.Right,n=>{if(cpu)p.Left=n;else p.Right=n;value.Text=n+"%";});
                Text(page,"0%",x+44,430,13,Dim);Text(page,"100%",x+485,430,13,Dim);
            }else{
                int[] data=cpu?p.Cpu:p.Gpu;
                var chart=Put(page,new Canvas{Background=Brushes.Transparent},x+69,256,455,183);
                for(int j=0;j<5;j++){
                    Box(chart,0,45.75*j,455,1,Line,0);
                    Text(chart,(100-j*25)+"%",-46,45.75*j-9,12,Dim);
                }
                var area=Put(chart,new Polygon{Fill=Ink(tint),Opacity=.08},0,0);
                var line=Put(chart,new Polyline{Stroke=Ink(tint),StrokeThickness=2.4},0,0);
                var nodes=new Ellipse[6];var labels=new TextBlock[6];
                Action draw=()=>{
                    var points=new PointCollection();
                    for(int j=0;j<6;j++){
                        double left=(Cooling.Degrees[j]-35)*455.0/60,top=183-data[j]*1.83;
                        points.Add(new Point(left,top));
                        Canvas.SetLeft(nodes[j],left-8);Canvas.SetTop(nodes[j],top-8);
                        Canvas.SetTop(labels[j],top-30);labels[j].Text=data[j]+"%";
                    }
                    line.Points=points;
                    var fill=points.Clone();fill.Add(new Point(455,183));fill.Add(new Point(0,183));area.Points=fill;
                };
                for(int j=0;j<6;j++){
                    int index=j;
                    double left=(Cooling.Degrees[j]-35)*455.0/60;
                    Center(chart,Cooling.Degrees[j]+"°",left-25,196,50,13,Dim);
                    var dot=nodes[j]=Put(chart,new Ellipse{Stroke=Ink(tint),StrokeThickness=3,Fill=Ink(Surface),Cursor=Cursors.SizeNS,Focusable=true},0,0,16,16);
                    labels[j]=Center(chart,"",left-26,0,52,12,tint,true);
                    dot.MouseLeftButtonDown+=(s,e)=>{dot.Focus();dot.CaptureMouse();};
                    dot.MouseMove+=(s,e)=>{
                        if(dot.IsMouseCaptured){data[index]=Machine.Within((int)Math.Round(100-e.GetPosition(chart).Y/1.83),0,100);draw();}
                    };
                    dot.MouseLeftButtonUp+=(s,e)=>dot.ReleaseMouseCapture();
                    dot.KeyDown+=(s,e)=>{
                        if(e.Key!=Key.Up && e.Key!=Key.Down)return;
                        data[index]=Machine.Within(data[index]+(e.Key==Key.Up?1:-1),0,100);draw();e.Handled=true;
                    };
                }
                draw();
            }
            return ()=>reading.Text=ShowValue(cpu?read.Cpu:read.Gpu," °C")+"      /      "+ShowValue(cpu?read.Left:read.Right," RPM")+"      /      "+ShowValue(cpu?read.A:read.B,"% boost");
        }
        void Overclock(){
            var p=Current;
            Box(page,36,166,730,375,Surface,10,Line);Box(page,785,166,399,375,Surface,10,Line);
            Text(page,gpu.Name,62,190,21,White,true);
            Text(page,"P0 clock offsets    /    MHz",62,225,14,Dim);
            var sliders=new Slider[2];
            for(int i=0;i<2;i++){
                bool core=i==0;int y=270+i*128;
                var driver=core?gpu.Core:gpu.Vram;
                int min=driver.low,max=driver.high;
                int n=Machine.Within(core?p.Core:p.Memory,min,max);
                if(core)p.Core=n;else p.Memory=n;
                Text(page,core?"Graphics core":"Video memory",62,y,16,White,true);
                var value=Center(page,Signed(n)+" MHz",543,y-2,145,18,core?Cyan:Violet,true);
                var control=Rail(page,62,y+38,674,min,max,n,v=>{if(core)p.Core=v;else p.Memory=v;value.Text=Signed(v)+" MHz";});
                control.IsEnabled=gpu.Ready;
                ButtonAt(page,"−",502,y-5,36,32,()=>control.Value-=1);
                ButtonAt(page,"+",696,y-5,36,32,()=>control.Value+=1);
                Text(page,Signed(min),62,y+68,12,Dim);
                Center(page,"Driver limits",310,y+68,180,12,Dim);
                var hi=Text(page,Signed(max),640,y+68,12,Dim,false,95);hi.TextAlignment=TextAlignment.Right;
                sliders[i]=control;
            }
            Text(page,"Live readback",811,193,19,White,true);
            var info=Text(page,"",811,239,16,Cyan,true,345);
            Text(page,"The driver range includes unstable settings. Large offsets may crash Windows or cause data loss. Close other tuning tools before applying.",811,354,14,Gold,false,340);
            Text(page,"Orbit checks both offsets and attempts to restore your previous values on exit.",811,451,14,Dim,false,340);
            refresh=()=>info.Text=gpu.Ready?"Core     "+Signed(gpu.Core.now)+" MHz   /   "+ShowValue(gpu.Frequency," MHz")+
                "\n\nVRAM   "+Signed(gpu.Vram.now)+" MHz   /   "+ShowValue(gpu.Memory," MHz")+"\n\n"+ShowValue(gpu.Temp," °C")+"     •     "+ShowValue(gpu.Watts," W"):gpu.Error;
            ButtonAt(page,"Zero sliders",36,576,148,43,()=>{foreach(var s in sliders)s.Value=0;});
            ButtonAt(page,"Load current",197,576,152,43,()=>{sliders[0].Value=gpu.Core.now;sliders[1].Value=gpu.Vram.now;});
            ButtonAt(page,"Restore previous",754,576,200,43,()=>{if(read.Tuned)Queue(new[]{Bridge.Undo},"GPU offsets restored.");else Status("No Orbit GPU changes to restore.");});
            ButtonAt(page,"Apply offsets",967,576,217,43,()=>{
                if(!connected){Status("Select Enable controls before applying GPU offsets.",true);return;}
                string extra=Machine.Running("MSIAfterburner") || Machine.Running("OCControl.Service")?"\n\nMSI Afterburner or Dell OC Controls is running and can overwrite these settings.":"";
                if(Ask("Apply "+Signed(p.Core)+" MHz graphics and "+Signed(p.Memory)+" MHz memory?\n\nThese are driver limits, not tested stable values. Save your work first. A crash can prevent automatic restoration."+extra))
                    Queue(new[]{Bridge.Gpu,p.Core,p.Memory},"NVIDIA confirmed both clock offsets.");
            },true).IsEnabled=gpu.Ready;
        }
        readonly Dictionary<Guid,int> previous=new Dictionary<Guid,int>();
        void Processor(){
            Box(page,36,166,710,377,Surface,10,Line);Box(page,765,166,419,377,Surface,10,Line);
            Text(page,"Intel Core Ultra 7 155H",64,194,22,White,true);
            Text(page,"Windows processor boost   /   Plugged in",64,237,16,Dim);
            Text(page,"Voltage and multiplier",791,194,20,White,true);
            Text(page,"Locked",791,237,26,Gold,true);
            Text(page,"CPU undervolting and multiplier tuning are unavailable on this processor.",791,282,14,Dim,false,355);
            Text(page,"CPU TCC offset",791,350,19,White,true);
            Text(page,"A larger offset makes the CPU throttle at a lower temperature.",791,380,14,Dim,false,355);
            var tccStatus=Text(page,"",791,431,14,Cyan,false,355);
            var offsets=Put(page,new ComboBox(),791,475,130,37);
            int displayedOffset=-1;
            var apply=ButtonAt(page,"Apply TCC offset",936,475,221,37,()=>{
                if(!(offsets.SelectedItem is int) || !connected)return;
                int offset=(int)offsets.SelectedItem;
                int currentOffset=read.TccOffset;
                if(offset==currentOffset)return;
                if(Ask("Apply a TCC offset of "+offset+" °C (activation at "+(read.TccBase-offset)+
                    " °C)? This firmware setting may persist after you close Orbit."))
                    Queue(new[]{Bridge.Tcc,offset,currentOffset},"Firmware confirmed the TCC offset.");
            },true);
            refresh=()=>{
                bool available=connected && read.TccOffset>=0;
                tccStatus.Text=available?"Current  "+read.TccOffset+" °C   /   Activation  "+(read.TccBase-read.TccOffset)+" °C":
                    connected?"Unavailable in firmware   /   See BIOS setup":"Connect the hardware helper to read TCC.";
                if(available){
                    if(offsets.Items.Count!=read.TccMax+1)offsets.ItemsSource=Enumerable.Range(0,read.TccMax+1).ToArray();
                    if(displayedOffset!=read.TccOffset)offsets.SelectedItem=read.TccOffset;
                    displayedOffset=read.TccOffset;
                }else displayedOffset=-1;
                offsets.IsEnabled=apply.IsEnabled=available;
            };
            try{
                var plan=Boost.Active();int mode=Boost.Read(plan);
                Text(page,"Current setting    •    "+Boost.Labels[mode],64,276,17,Cyan,true);
                int[] choices={0,1,2,3,4};
                for(int i=0;i<choices.Length;i++){
                    int k=choices[i];
                    ButtonAt(page,Boost.Labels[k],64+215*(i%3),342+61*(i/3),205,45,()=>{
                        if(gameChanging)return;
                        if(!Ask("Change the active Windows power plan's AC boost setting to "+Boost.Labels[k]+"? This setting persists after exit."))return;
                        Machine.Need(plan==Boost.Active(),"Power plan changed. Reopen this page.");
                        if(!previous.ContainsKey(plan))previous[plan]=mode;
                        Boost.Set(plan,k);Navigate(1);Status("Windows confirmed the new AC boost policy.");
                    },false,mode==k);
                }
                Text(page,"This changes the active Windows plan. Battery settings stay unchanged.",64,484,14,Dim);
                ButtonAt(page,"Restore session start",36,576,228,43,()=>{
                    if(gameChanging)return;
                    Boost.Set(plan,previous[plan]);previous.Remove(plan);Navigate(1);Status("Original boost policy restored.");
                }).IsEnabled=previous.ContainsKey(plan);
            }catch(Exception e){Text(page,e.Message,64,290,16,Gold,false,630);}
        }
    }
}
