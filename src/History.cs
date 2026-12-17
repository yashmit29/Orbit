using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace Orbit {
    internal partial class Shell {
        sealed class Sample {
            public DateTime When;
            public int Cpu,Gpu,Left,Right;
        }
        readonly List<Sample> history=new List<Sample>();
        void Record(){
            var now=DateTime.UtcNow;
            history.RemoveAll(s=>(now-s.When).TotalSeconds>120);
            history.Add(new Sample {When=now,Cpu=read.Cpu>0?read.Cpu:Machine.Package,Gpu=gpu.Temp>0?gpu.Temp:read.Gpu,Left=read.Left,Right=read.Right});
            if(history.Count>125)history.RemoveAt(0);
        }
        void MonitorPage(){
            Action temperature=Chart(36,"Temperature",110,"°C",s=>s.Cpu,s=>s.Gpu);
            Action rpm=Chart(621,"Fan speed",7200,"RPM",s=>s.Left,s=>s.Right);
            Text(page,"Last two minutes    /    Live readings only. Gaps mean the sensor was unavailable.",38,583,14,Dim);
            ButtonAt(page,"Clear history",1005,570,179,43,()=>{history.Clear();refresh();});
            refresh=()=>{temperature();rpm();};
        }
        Action Chart(int x,string title,int limit,string units,Func<Sample,int> a,Func<Sample,int> b){
            Box(page,x,166,563,379,Surface,9,Line);
            Text(page,title,x+24,184,19,White,true);
            Text(page,"●  CPU",x+395,189,14,Cyan,true);
            Text(page,"●  GPU",x+470,189,14,Violet,true);
            var plot=Put(page,new Canvas(),x+66,241,466,174);
            for(int i=0;i<=4;i++){
                Box(plot,0,i*43.5,466,1,Line,0);
                Text(plot,Math.Round(limit*(4-i)/4d).ToString(),-43,i*43.5-8,12,Dim);
                Center(plot,i==4?"Now":(120-i*30)+"s ago",116.5*i-36,184,72,12,Dim);
            }
            var canvas=Put(plot,new Canvas(),0,0,466,174);
            var labels=new[]{Text(page,"",x+25,465,14,Cyan,true),Text(page,"",x+25,496,14,Violet,true)};
            return ()=>{
                canvas.Children.Clear();
                var now=DateTime.UtcNow;
                for(int i=0;i<2;i++){
                    var get=i==0?a:b;
                    string tint=i==0?Cyan:Violet;
                    var values=history.Select(get).Where(n=>n>=0).ToArray();
                    labels[i].Text=(i==0?"CPU":"GPU")+"    /    "+(values.Length==0?"Waiting for sensor":
                        "Latest   "+values.Last()+" "+units+"      Average   "+Math.Round(values.Average())+"      Peak   "+values.Max());
                    Polyline line=null;DateTime prev=DateTime.MinValue;
                    foreach(var item in history){
                        int n=get(item);
                        if(n<0){line=null;continue;}
                        var point=new Point(Math.Max(0,466-(now-item.When).TotalSeconds*466/120),174-174*Math.Min(limit,n)/(double)limit);
                        if(line==null || (item.When-prev).TotalSeconds>5){
                            line=Put(canvas,new Polyline{Stroke=Ink(tint),StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round},0,0);
                            Box(canvas,point.X-2,point.Y-2,4,4,tint,2);
                        }
                        line.Points.Add(point);prev=item.When;
                    }
                }
            };
        }
    }
}
