using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Linq;
using System.Windows;

namespace Orbit {
    internal partial class Shell {
        sealed class GameSession {
            public string Name, Path;
            public Process Process;
            public DateTime LookUntil;
            public Guid Plan;
            public int OriginalBoost=-1, AppliedBoost=-1, OriginalMode=-1, AppliedMode=-1;
            public Lighting OriginalKeyboard, OriginalChassis, AppliedLighting;
            public bool RestoreFailed;
        }

        GameSession gameSession;
        bool gameChanging;
        Lighting lastKeyboard, lastChassis;
        bool suppressGameDetection;
        string suppressedGamePath;

        void NoteLighting(Lighting lighting,string message) {
            if(message.Contains("Keyboard sent"))lastKeyboard=lighting;
            if(message.Contains("Chassis sent"))lastChassis=lighting;
        }

        async void LaunchGame(Game game,Process existing=null) {
            if(Demo || pending!=null || lit || starting || wantClose || gameSession!=null)return;
            if(!File.Exists(game.Path) || !String.Equals(Path.GetExtension(game.Path),".exe",StringComparison.OrdinalIgnoreCase) || new Uri(game.Path).IsUnc){
                Status("Game executable missing or invalid.",true);return;
            }
            if(game.Mode!=-1 && !connected){Status("Connect the hardware helper to apply game cooling.",true);return;}
            if(existing==null && !Ask("Launch this executable?\n\n"+game.Path))return;
            var session=new GameSession{Name=game.Name,Path=game.Path,OriginalKeyboard=lastKeyboard,OriginalChassis=lastChassis};
            // A sensor poll may be finishing when the launch dialog closes.
            while(busy && !wantClose)await Task.Delay(50);
            if(wantClose || gameSession!=null || lit || starting || pending!=null)return;
            gameSession=session;
            busy=gameChanging=true;
            string failure=null;
            try{
                if(game.Mode!=-1){
                    var before=await Task.Run(()=>controller.Send(new[]{Bridge.Poll}));
                    Machine.Need(Cooling.Preset(before.Mode),"Select a firmware cooling preset before launching with game cooling.");
                    session.OriginalMode=before.Mode;
                    session.AppliedMode=game.Mode;
                    if(game.Mode==0){
                        var profile=settings.Slots[settings.Slot];
                        int[] values=profile.Fixed
                            ?Enumerable.Repeat(profile.Left,6).Concat(Enumerable.Repeat(profile.Right,6)).ToArray()
                            :profile.Cpu.Concat(profile.Gpu).ToArray();
                        var result=await Task.Run(()=>controller.Send(new[]{Bridge.Manual}.Concat(values).ToArray()));
                        Machine.Need(String.IsNullOrEmpty(result.Error) && result.Mode==0,
                            String.IsNullOrEmpty(result.Error)?"Custom cooling readback failed.":result.Error);
                        read=result;
                    }else await SetGameCooling(game.Mode);
                }
                if(game.CpuBoost!=-1){
                    session.Plan=Boost.Active();
                    session.OriginalBoost=Boost.Read(session.Plan);
                    session.AppliedBoost=game.CpuBoost;
                    Boost.Set(session.Plan,game.CpuBoost);
                }
                if(game.Scene!=-1){
                    Machine.Need(session.OriginalKeyboard!=null && session.OriginalChassis!=null,
                        "Apply a baseline lighting scene in Orbit before automatic game lighting.");
                    var scene=session.AppliedLighting=Settings.Copy(settings.Slots[game.Scene].Lights);
                    var message=await Task.Run(()=>scene.Send(true,true));
                    NoteLighting(scene,message);
                    Machine.Need(lastKeyboard==scene && lastChassis==scene,message);
                }
                session.Process=existing ?? Process.Start(new ProcessStartInfo(session.Path){
                    WorkingDirectory=Path.GetDirectoryName(session.Path),UseShellExecute=false
                });
                // Steam can replace the first process with the game after a short gap.
                session.LookUntil=DateTime.UtcNow.AddSeconds(20);
                Status(session.Name+(existing==null?" launched.":" detected."));
            }catch(Exception e){failure=e.GetBaseException().Message;}
            finally{busy=gameChanging=false;}
            if(failure!=null){
                suppressGameDetection=true;suppressedGamePath=game.Path;
                if(existing!=null)existing.Dispose();
                RestoreGame("Game settings unavailable • "+failure);
                return;
            }
            RefreshGamePage();
            FinishRequest();
        }

        async Task SetGameCooling(int mode) {
            var reading=await Task.Run(()=>controller.Send(new[]{Bridge.Mode,mode}));
            Machine.Need(String.IsNullOrEmpty(reading.Error) && reading.Mode==mode,
                String.IsNullOrEmpty(reading.Error)?"Cooling mode readback failed.":reading.Error);
            read=reading;
        }

        void CheckGame() {
            var session=gameSession;
            if(Demo || session!=null && session.RestoreFailed || busy || lit || starting || pending!=null || closing || wantClose)return;
            if(session==null){
                if(suppressGameDetection){
                    using(var suppressed=FindGameProcess(suppressedGamePath)){
                        if(suppressed!=null)return;
                    }
                    suppressGameDetection=false;suppressedGamePath=null;
                }
                foreach(var game in settings.Games.Where(g=>g.Mode!=-1 || g.Scene!=-1 || g.CpuBoost!=-1)){
                    var process=FindGameProcess(game.Path);
                    if(process==null)continue;
                    LaunchGame(game,process);
                    return;
                }
                return;
            }
            if(session.Process!=null && !session.Process.HasExited)return;
            // Store launchers can hand off to another instance of the same game executable.
            using(var running=FindGameProcess(session.Path)){
                if(running!=null)return;
            }
            if(DateTime.UtcNow>=session.LookUntil)RestoreGame();
        }

        internal Process FindGameProcess(string path){
            int sessionId;
            using(var current=Process.GetCurrentProcess())sessionId=current.SessionId;
            foreach(var candidate in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path))){
                using(candidate){
                    try{
                        if(candidate.SessionId==sessionId &&
                            String.Equals(candidate.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))
                            return Process.GetProcessById(candidate.Id);
                    }catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
                }
            }
            return null;
        }

        async void RestoreGame(string reason=null) {
            if(gameSession==null || busy || lit || starting || pending!=null)return;
            var session=gameSession;
            busy=gameChanging=true;
            var errors=new List<string>();
            try{
                if(session.OriginalBoost!=-1)try{
                    if(Boost.Read(session.Plan)==session.AppliedBoost)Boost.Set(session.Plan,session.OriginalBoost);
                    session.OriginalBoost=-1;
                }catch(Exception e){errors.Add(e.Message);}
                if(session.OriginalMode!=-1)try{
                    Machine.Need(connected,"Reconnect the hardware helper to restore cooling.");
                    var current=await Task.Run(()=>controller.Send(new[]{Bridge.Poll}));
                    if(current.Mode==session.AppliedMode)await SetGameCooling(session.OriginalMode);
                    session.OriginalMode=-1;
                }catch(Exception e){errors.Add(e.GetBaseException().Message);}
                if(session.AppliedLighting!=null){
                    await RestoreLighting(session.OriginalKeyboard,lastKeyboard==session.AppliedLighting,true,errors);
                    await RestoreLighting(session.OriginalChassis,lastChassis==session.AppliedLighting,false,errors);
                }
            }finally{busy=gameChanging=false;}
            session.RestoreFailed=errors.Count!=0;
            if(!session.RestoreFailed){
                if(session.Process!=null)session.Process.Dispose();
                suppressGameDetection=true;suppressedGamePath=session.Path;
                gameSession=null;
            }
            string result=session.RestoreFailed?"Restore incomplete • "+String.Join(" / ",errors):"Game settings released.";
            Status((reason==null?"":reason+"   /   ")+result,session.RestoreFailed || reason!=null);
            RefreshGamePage();
            if(wantClose && session.RestoreFailed){
                wantClose=false;clock.Start();
                System.Windows.MessageBox.Show(result,"Orbit");
            }
            FinishRequest();
        }

        async Task RestoreLighting(Lighting original,bool changed,bool keyboard,List<string> errors) {
            if(!changed || original==null)return;
            try{
                var message=await Task.Run(()=>original.Send(keyboard,!keyboard));
                NoteLighting(original,message);
                if(!message.Contains(keyboard?"Keyboard sent":"Chassis sent"))errors.Add(message);
            }catch(Exception e){errors.Add(e.GetBaseException().Message);}
        }

        void RefreshGamePage(){if(section==3)Navigate(3);else refresh();}
    }
}
