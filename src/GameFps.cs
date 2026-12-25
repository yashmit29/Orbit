using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Orbit {
    internal sealed class FrameTimes {
        readonly Dictionary<string,List<double>> chains=new Dictionary<string,List<double>>();
        int swapChain=-1, interval=-1;

        internal void Add(string line){
            if(String.IsNullOrEmpty(line))return;
            var fields=line.Split(',');
            lock(chains){
                if(fields[0].TrimStart('\ufeff')=="Application"){
                    swapChain=Array.IndexOf(fields,"SwapChainAddress");
                    interval=Array.IndexOf(fields,"msBetweenPresents");
                    return;
                }
                double ms;
                if(swapChain<0 || interval<0 || fields.Length<=Math.Max(swapChain,interval) ||
                    !Double.TryParse(fields[interval],NumberStyles.Float,CultureInfo.InvariantCulture,out ms) ||
                    !(ms>0 && ms<=10000))return;
                List<double> samples;
                if(!chains.TryGetValue(fields[swapChain],out samples)){
                    if(chains.Count>=64)return;
                    chains.Add(fields[swapChain],samples=new List<double>());
                }
                if(samples.Count<10000)samples.Add(ms);
            }
        }

        internal int Take(){
            lock(chains){
                var samples=chains.Values.OrderByDescending(x=>x.Count).FirstOrDefault();
                chains.Clear();
                return samples==null?-1:Math.Max(1,(int)Math.Min(10000,Math.Round(1000/samples.Average())));
            }
        }
    }

    internal partial class Shell {
        sealed class FpsSample {
            public DateTime When;
            public int Fps;
        }

        readonly List<FpsSample> fpsHistory=new List<FpsSample>();
        Process fpsTarget, fpsCapture;
        FrameTimes frameTimes;
        string fpsGameName="", fpsGamePath="", fpsStatus="";
        volatile string captureError="";

        void ChoosePresentMon(){
            var picker=new OpenFileDialog{Title="Choose the PresentMon console executable",Filter="PresentMon console|PresentMon*.exe"};
            if(picker.ShowDialog()!=true)return;
            StopFpsCapture();
            settings.PresentMonPath=picker.FileName;
            Save();
            SampleGameFps();
            refresh();
        }

        void StopFpsCapture(){
            if(fpsCapture!=null){
                try{if(!fpsCapture.HasExited)fpsCapture.Kill();}
                catch(InvalidOperationException){}
                catch(System.ComponentModel.Win32Exception){}
                fpsCapture.Dispose();
                fpsCapture=null;
            }
            if(fpsTarget!=null){fpsTarget.Dispose();fpsTarget=null;}
            frameTimes=null;
        }

        void SampleGameFps(){
            if(Demo || wantClose || closing)return;
            var now=DateTime.UtcNow;
            fpsHistory.RemoveAll(s=>(now-s.When).TotalSeconds>120);
            if(fpsTarget==null || fpsTarget.HasExited || !settings.Games.Any(g=>g.Path==fpsGamePath)){
                StopFpsCapture();
                fpsStatus="Launch a game saved in Library.";
                foreach(var game in settings.Games){
                    if(String.IsNullOrWhiteSpace(game.Path))continue;
                    fpsTarget=FindGameProcess(game.Path);
                    if(fpsTarget==null)continue;
                    if(fpsGamePath!=game.Path)fpsHistory.Clear();
                    fpsGamePath=game.Path;
                    fpsGameName=game.Name;
                    StartFpsCapture();
                    break;
                }
            }
            if(fpsCapture!=null && fpsCapture.HasExited)
                fpsStatus=String.IsNullOrWhiteSpace(captureError)?"PresentMon stopped collecting frames.":captureError;
            int fps=fpsCapture!=null && !fpsCapture.HasExited?frameTimes.Take():-1;
            if(fps>=0)fpsStatus="";
            else if(fpsCapture!=null && !fpsCapture.HasExited)fpsStatus="Waiting for game frames…";
            if(fpsTarget!=null || fpsHistory.Count>0)fpsHistory.Add(new FpsSample{When=now,Fps=fps});
            if(!busy && section==1 && performance==3 && WindowState!=System.Windows.WindowState.Minimized)refresh();
        }

        void StartFpsCapture(){
            if(!File.Exists(settings.PresentMonPath)){
                fpsStatus="Select the PresentMon console executable to track FPS.";
                return;
            }
            frameTimes=new FrameTimes();
            var reader=frameTimes;
            captureError="";
            fpsStatus="Waiting for game frames…";
            var capture=new Process();
            capture.StartInfo=new ProcessStartInfo(settings.PresentMonPath,
                "--process_id "+fpsTarget.Id.ToString(CultureInfo.InvariantCulture)+
                " --v1_metrics --output_stdout --no_console_stats --no_track_input --no_track_display --no_track_gpu"+
                " --terminate_on_proc_exit --session_name Orbit-"+Guid.NewGuid().ToString("N")){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true
            };
            capture.OutputDataReceived+=(s,e)=>reader.Add(e.Data);
            capture.ErrorDataReceived+=(s,e)=>{
                if(ReferenceEquals(fpsCapture,capture) && !String.IsNullOrWhiteSpace(e.Data))
                    captureError=e.Data.Trim();
            };
            fpsCapture=capture;
            bool started=false;
            try{
                started=capture.Start();
                if(!started)throw new InvalidOperationException("PresentMon did not start.");
                capture.BeginOutputReadLine();
                capture.BeginErrorReadLine();
            }catch(Exception e){
                if(started && !capture.HasExited)capture.Kill();
                capture.Dispose();
                fpsCapture=null;
                fpsStatus=e.Message;
            }
        }
    }
}
