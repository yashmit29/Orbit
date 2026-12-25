using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading;
using System.Diagnostics;
namespace Orbit{
    internal sealed class MockBoard:IThermal {
        public int Mode=163, A=0, B=0;
        public bool Ignore;
        public int Info(int op,int id){
            if(op==11)return Mode;
            if(op==5)return 1200;
            if(op==4)return id==1?65:50;
            if(op==12)return id==50?A:B;
            throw new Exception();
        }
        public void Control(int op,int id,int value){
            if(op==1)Mode=id;
            else if(!Ignore){if(id==50)A=value;else B=value;}
        }
    }
    internal sealed class TestGpu:IOffsets {
        public bool CanTune {get{return true;}}
        public int Temperature {get;set;}
        public bool Fail;
        public int Core=10, Vram=20;
        public void Sample(){}
        public Nvidia.Offset Read(int id){return new Nvidia.Offset{low=-100,high=100,now=id==0?Core:Vram};}
        public void Set(int id,int n){
            if(id==2 && Fail){Fail=false;throw new InvalidOperationException("Mock rejection");}
            if(id==0)Core=n;else Vram=n;
        }
    }
    internal static class Tests{
        static List<string> lines=new List<string>();
        static void Check(bool pass,string test){
            if(!pass)throw new Exception("Failed   "+test);
            lines.Add("OK   "+test);
        }
        static bool Rejects(Action fn){try{fn();return false;}catch(InvalidOperationException){return true;}}
        internal static void Run(){
            Check(Machine.EstimateMHz(1400,280)==3920 && Machine.EstimateMHz(900,320)==2880 &&
                Machine.EstimateMHz(700,275)==1925 && Machine.EstimateMHz(1400,50)==700,
                "Per-core nominal clocks and uncapped boost");
            Check(Machine.EstimateMHz(1400,Double.NaN)==0 && Machine.EstimateMHz(0,100)==0 &&
                Machine.EstimateMHz(1400,-1)==0,"Invalid CPU samples excluded");
            var card=new TestGpu{Temperature=55};
            var tune=new GpuSession(card);
            Check(Rejects(()=>tune.Apply(101,0)) && !tune.Active,"Driver limit validation");
            card.Fail=true;
            Check(Rejects(()=>tune.Apply(35,45)) && !tune.Active && card.Core==10 && card.Vram==20,"Partial GPU update rollback");
            tune.Apply(35,45);tune.Apply(55,75);tune.Restore();
            Check(card.Core==10 && card.Vram==20 && !tune.Active,"Multiple edits preserve original offsets");
            tune.Apply(35,45);card.Temperature=86;tune.Check(new Reading());
            Check(!tune.Active && card.Core==10 && card.Vram==20,"GPU temperature guard");
            Check(Rejects(()=>tune.Apply(35,45)),"Hot GPU rejects positive offsets");
            var p=new Profile();
            Check(Settings.Copy(p).Valid(),"Profile round trip");
            var frameTimes=new FrameTimes();
            frameTimes.Add("Application,SwapChainAddress,msBetweenPresents");
            frameTimes.Add("game.exe,0x1,4");
            frameTimes.Add("game.exe,0x2,33");
            frameTimes.Add("game.exe,0x1,6");
            frameTimes.Add("game.exe,0x1,NaN");
            Check(frameTimes.Take()==200 && frameTimes.Take()==-1,"FPS uses the busiest swap chain and leaves gaps without frames");
            var legacy=new System.Web.Script.Serialization.JavaScriptSerializer()
                .Deserialize<Settings>("{\"Games\":[{\"Name\":\"Game\",\"Mode\":-1,\"Scene\":-1}]}");
            Check(legacy.ShortcutMode==-1 && legacy.Games.Single().CpuBoost==-1,
                "Existing profiles keep the shortcut and game boost disabled");
            legacy.ShortcutMode=161;
            legacy.Games[0].CpuBoost=4;
            var configured=Settings.Copy(legacy);
            Check(configured.ShortcutMode==161 && configured.Games.Single().CpuBoost==4,
                "Shortcut and per-game CPU boost survive serialization");
            Check(Cooling.Demand(p.Cpu,0,20)==10 && Cooling.Demand(p.Cpu,0,70)==55 && Cooling.Demand(p.Cpu,0,120)==100,"Interpolation and boundaries");
            var board=new MockBoard();var control=new Cooling(board);
            var curve=p.Cpu.Concat(p.Gpu).ToArray();
            var r=new Reading();control.Read(r);control.Start(curve,r);
            Check(board.Mode==0 && board.A==45 && board.B==30,"Independent thermal channels");
            r.Cpu=96;control.Tick(r);
            Check(board.A==100 && board.B==100,"Emergency cooling");
            r.Cpu=-1;
            Check(Rejects(()=>control.Tick(r)),"Missing sensor rejected");
            control.Restore();
            Check(board.Mode==163 && !control.Owned,"Release restores prior preset");
            control.Read(r);board.Ignore=true;
            Check(Rejects(()=>control.Start(curve,r)),"Reject mismatched boost readback");
            control.Restore();
            Check(Rejects(()=>control.ApplyPreset(123)),"No arbitrary firmware mode");
            curve[2]=101;
            Check(Rejects(()=>control.Start(curve,r)),"Reject invalid boost");
            Check(Lighting.All.Distinct().Count()==85 && Lighting.All.Length==85,"85 unique keyboard addresses");
            var fx=p.Lights;fx.Bright=100;fx.Keys[44]=0xff0000;
            var data=fx.Board().ToArray();
            var quads=data.Where(b=>b[1]==140 && b[2]==2).SelectMany(b=>Enumerable.Range(0,15).Select(i=>b.Skip(4+4*i).Take(4).ToArray())).Where(b=>b[0]!=0).ToList();
            Check(data.All(b=>b[0]==204 && b.Length==64) && quads.Count==85 && quads.Single(b=>b[0]==44).SequenceEqual(new byte[]{44,255,0,0}),"Keyboard frame packing and WASD");
            var wake=Lighting.EnableLiveZones().ToArray();
            Check(wake.Length==2 && wake.All(d=>d.Length==34 &&
                d.Take(6).SequenceEqual(new byte[]{0,3,38,0,0,1}) && d.Skip(7).All(n=>n==0)) &&
                wake[0][6]==0 && wake[1][6]==2,"Independent ring and lid brightness enable");
            fx.Ring=0x00ff00;fx.Logo=0xff00ff;var body=fx.Body().ToArray();
            Check(body[2].Skip(8).Take(3).SequenceEqual(new byte[]{0,255,0}) &&
                body[4].Skip(8).Take(3).SequenceEqual(new byte[]{255,0,255}),"Separate ring and lid colors");
            Check(body.Length==6 && body.All(b=>b.Length==34 && b[0]==0 && b[1]==3 && b[2]!=34) && body[1][6]==0 && body[3][6]==2 && body[2][9]==255,"Chassis envelope excludes persistent power LED");
            fx.Chassis=3;Check(fx.Body().Count()==10,"Seven-stop spectrum batching");
            fx.Effect=1;fx.Chassis=0;fx.Color=fx.Ring=fx.Logo=Lighting.AwccCyan;
            byte[] cyan={0,240,240};
            Check(fx.Board().Single(d=>d[1]==128).Skip(10).Take(3).SequenceEqual(cyan) &&
                  fx.Body().Where(d=>d[2]==36).All(d=>d.Skip(8).Take(3).SequenceEqual(cyan)),
                  "AWCC Static Default Blue RGB on keyboard, ring and lid");
            var shell=new Shell(true);
            using(var current=Process.GetCurrentProcess())
            using(var found=shell.FindGameProcess(current.MainModule.FileName))
                Check(found!=null && found.Id==current.Id,"External game detection matches the executable path");
            using(var missing=shell.FindGameProcess(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"missing.exe")))
                Check(missing==null,"External game detection excludes other paths");
            shell.Snapshots();
            lines.Add("OK   All pages rendered with no hardware writes");
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test.txt"),lines);
        }
    }
    internal partial class Shell{
        internal void BeginSmoke(){
            ShowActivated=false;ShowInTaskbar=false;Opacity=0;IsEnabled=false;
            Loaded+=async(s,e)=>{
                try{
                    var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"smoke.txt");
                    Tick();await System.Threading.Tasks.Task.Delay(1500);Tick();
                    await System.Threading.Tasks.Task.Delay(500);
                    Machine.Need(frames>=2 && ram.Text.Contains("Orbit") && !status.Text.StartsWith("Controller disconnected"),"Dashboard timer failed • "+status.Text+" / "+ram.Text);
                    var first=await System.Threading.Tasks.Task.Run(()=>MemoryReport());
                    File.WriteAllText(file,ram.Text+"\n"+first+"\n");
                    for(int i=0;i<8;i++){
                        if(i==5)performance=1;
                        if(i==6)performance=2;
                        Navigate(i>=5?i==7?0:1:i);
                        await System.Threading.Tasks.Task.Delay(220);
                    }
                    await System.Threading.Tasks.Task.Run(()=>{
                        using(var c=new Bridge()){
                            c.Open(false);
                            var r=c.Send(new[]{Bridge.Poll});
                            Thread.Sleep(2300);
                            var again=c.Send(new[]{Bridge.Poll});
                            Machine.Need(again.HelperBytes>0,"Worker memory not reported.");
                            File.AppendAllText(file,"\nNormal-user helper poll • "+r.Issue+" / "+again.Issue+"\n"+MemoryReport());
                            c.Send(new[]{Bridge.Quit});
                        }
                    });
                }catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"smoke-error.txt"),ex.ToString());System.Windows.Application.Current.Shutdown(1);return;}
                Close();
            };
        }
        internal void Snapshots(){
            Machine.Sample();Thread.Sleep(200);Machine.Sample();
            frames=2;
            Record();
            for(int i=0;i<9;i++){
                if(i==8)performance=3;
                if(i==5)performance=1;
                if(i==6)performance=2;
                if(i==7){performance=0;Current.Fixed=true;}
                Navigate(i<5?i:1);
                root.Measure(new Size(1220,770));root.Arrange(new Rect(0,0,1220,770));root.UpdateLayout();
                var bmp=new RenderTargetBitmap(1220,770,96,96,PixelFormats.Pbgra32);bmp.Render(root);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
                using(var file=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"page-"+i+".png")))encoder.Save(file);
            }
            gpu.Dispose();
        }
    }
}
