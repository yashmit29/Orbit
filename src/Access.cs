using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows;

namespace Orbit {
    // Only the fixed, installed worker runs with the task's privileges.
    // No task arguments or executable paths are supplied by the caller.
    internal static class Access {
        static readonly string Sid=WindowsIdentity.GetCurrent().User.Value;
        static readonly string TaskName="Orbit M16 Hardware "+Sid;
        static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"OrbitM16-"+Sid);
        static readonly string Installed=Path.Combine(Folder,"Orbit.exe");
        static readonly string Current=Process.GetCurrentProcess().MainModule.FileName;
        const string WorkerArgs="--installed-worker";
        internal static bool Here {get{return String.Equals(Current,Installed,StringComparison.OrdinalIgnoreCase);}}
        internal static bool Admin {get{return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);}}
        internal static string PipeName {get{return "Orbit-M16-"+Sid+"-"+Process.GetCurrentProcess().SessionId;}}

        static dynamic Scheduler(){
            dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            service.Connect();
            return service;
        }
        static bool Matches(dynamic task){
            dynamic actions=task.Definition.Actions;
            if((int)actions.Count!=1)return false;
            dynamic action=actions.Item(1);
            return (int)action.Type==0 && String.Equals((string)action.Path,Installed,StringComparison.OrdinalIgnoreCase) &&
                (string)action.Arguments==WorkerArgs;
        }
        internal static void StartWorker(){
            Machine.Need(Here,"Launch the installed copy of Orbit.");
            dynamic folder=Scheduler().GetFolder(@"\");
            dynamic task=folder.GetTask(TaskName);
            Machine.Need(Matches(task),"Orbit task configuration changed. Run setup again.");
            task.Run(null);
        }
        internal static bool Ready(){
            if(!File.Exists(Installed))return false;
            try{
                if(!Here)using(var hash=SHA256.Create())
                using(var x=File.OpenRead(Current))
                using(var y=File.OpenRead(Installed))
                    if(!hash.ComputeHash(x).SequenceEqual(hash.ComputeHash(y)))return false;
                return Matches(Scheduler().GetFolder(@"\").GetTask(TaskName));
            }catch{return false;}
        }
        static void Configure(bool remove,string expectedSid){
            Machine.Need(Admin && Sid==expectedSid && Machine.Target && !Here,
                "Use the downloaded copy and approve with your own administrator account on the m16 R2.");
            dynamic scheduler=Scheduler();
            dynamic folder=scheduler.GetFolder(@"\");
            dynamic old=null;
            try{old=folder.GetTask(TaskName);}
            catch(System.Runtime.InteropServices.COMException ex){if(ex.HResult!=unchecked((int)0x80070002))throw;}
            catch(FileNotFoundException){}
            if(old!=null)Machine.Need(Matches(old),"A different task uses the Orbit name.");
            // Set the owner as well as the DACL. An owner can change permissions.
            var security=new DirectorySecurity();
            security.SetSecurityDescriptorSddlForm("O:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FRFX;;;"+Sid+")");
            if(!remove)Directory.CreateDirectory(Folder,security);
            if(Directory.Exists(Folder)){
                var sections=AccessControlSections.Access|AccessControlSections.Owner;
                Machine.Need((File.GetAttributes(Folder)&FileAttributes.ReparsePoint)==0 &&
                    Directory.GetAccessControl(Folder,sections).GetSecurityDescriptorSddlForm(sections)==security.GetSecurityDescriptorSddlForm(sections),
                    "Unexpected Orbit installation folder permissions.");
                Machine.Need(Directory.EnumerateFileSystemEntries(Folder).All(p=>String.Equals(p,Installed,StringComparison.OrdinalIgnoreCase) &&
                    (File.GetAttributes(p)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0),"Unexpected files in the Orbit installation folder.");
            }
            if(remove){
                if(old!=null)folder.DeleteTask(TaskName,0);
                if(File.Exists(Installed))File.Delete(Installed);
                if(Directory.Exists(Folder) && !Directory.EnumerateFileSystemEntries(Folder).Any())Directory.Delete(Folder);
                return;
            }
            var temp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".tmp");
            try{
                File.Copy(Current,temp,false);
                var fileSecurity=new FileSecurity();
                fileSecurity.SetSecurityDescriptorSddlForm("O:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FRFX;;;"+Sid+")");
                File.SetAccessControl(temp,fileSecurity);
                if(File.Exists(Installed))File.Replace(temp,Installed,null);
                else File.Move(temp,Installed);
            }finally{if(File.Exists(temp))File.Delete(temp);}
            dynamic def=scheduler.NewTask(0);
            def.RegistrationInfo.Description="Read Alienware sensors and apply explicit Orbit hardware requests while Orbit is open.";
            def.Principal.UserId=Sid;
            def.Principal.LogonType=3; // interactive token, no saved password
            def.Principal.RunLevel=1;
            def.Settings.AllowDemandStart=true;
            def.Settings.DisallowStartIfOnBatteries=false;
            def.Settings.StopIfGoingOnBatteries=false;
            def.Settings.ExecutionTimeLimit="PT0S";
            def.Settings.MultipleInstances=2;
            dynamic action=def.Actions.Create(0);
            action.Path=Installed;
            action.WorkingDirectory=Folder;
            action.Arguments=WorkerArgs;
            // Owner and writers are administrators. The signed-in user can read/run.
            string acl="O:BAG:BAD:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGX;;;"+Sid+")";
            folder.RegisterTaskDefinition(TaskName,def,6|16,Sid,null,3,acl);
        }
        internal static int AdminCommand(string[] args){
            try{
                if(args[0]==WorkerArgs){
                    if(!Here || !Admin || args.Length!=1)return 2;
                    Bridge.Work(null,0);
                }else{
                    if(args.Length!=2)return 2;
                    Configure(args[0]=="--remove-approved",args[1]);
                }
                return 0;
            }catch(Exception ex){
                if(args[0]!=WorkerArgs)MessageBox.Show(ex.Message,"Orbit setup");
                return 1;
            }
        }
        internal static bool Setup(bool remove){
            try{
                Machine.Need(!Here,"Close Orbit and run setup from your original download.");
                string args=(remove?"--remove-approved ":"--install-approved ")+Sid;
                using(var installer=Process.Start(new ProcessStartInfo(Current,args){UseShellExecute=true,Verb="runas"})){
                    installer.WaitForExit();return installer.ExitCode==0;
                }
            }catch(Win32Exception e){if(e.NativeErrorCode==1223)return false;throw;}
        }
        internal static bool LaunchInstalled(){
            if(Here || !Ready())return false;
            Process.Start(new ProcessStartInfo(Installed){UseShellExecute=false,WorkingDirectory=Folder});
            return true;
        }
        internal static MessageBoxResult AskSetup(){
            return MessageBox.Show("Set up automatic hardware access for this Windows account?\n\n"+
                "Yes   •   Approve once to install Orbit in Program Files and register an on-demand hardware task. It exits with Orbit.\n\n"+
                "No   •   Request admin access for this session only.\n\nCancel   •   Monitor without admin access.",
                "Orbit   •   Hardware access",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Yes);
        }
    }
}
