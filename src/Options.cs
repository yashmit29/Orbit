using System;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Orbit {
    internal partial class Shell {
        const int CoolingHotkey=1;
        const int HotkeyMessage=0x0312;
        const uint ControlAltNoRepeat=0x4003, VirtualF1=0x70;
        HwndSource shortcutSource;
        bool shortcutRegistered, checkingUpdate;
        const string Releases="https://github.com/yashmit29/Orbit/releases";

        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr window,int id);

        void InitShortcut(){
            shortcutSource=(HwndSource)PresentationSource.FromVisual(this);
            shortcutSource.AddHook(ShortcutMessage);
            UpdateShortcut();
            Closed+=(s,e)=>{
                if(shortcutRegistered)UnregisterHotKey(shortcutSource.Handle,CoolingHotkey);
            };
        }

        void UpdateShortcut(){
            if(shortcutSource==null)return;
            if(shortcutRegistered)UnregisterHotKey(shortcutSource.Handle,CoolingHotkey);
            shortcutRegistered=settings.ShortcutMode!=-1 &&
                RegisterHotKey(shortcutSource.Handle,CoolingHotkey,ControlAltNoRepeat,VirtualF1);
            if(settings.ShortcutMode!=-1 && !shortcutRegistered)Status("Ctrl+Alt+F1 is already in use.",true);
        }

        IntPtr ShortcutMessage(IntPtr window,int message,IntPtr id,IntPtr data,ref bool handled){
            if(message==HotkeyMessage && id.ToInt32()==CoolingHotkey && shortcutRegistered){
                handled=true;
                if(!closing && !wantClose)Preset(settings.ShortcutMode-160);
            }
            return IntPtr.Zero;
        }

        void ShortcutOptions(){
            Text(page,"Ctrl+Alt+F1 cooling shortcut",801,491,14,White,true);
            var modes=new ComboBox{ItemsSource=new[]{"Off","Balanced","Performance","Cool","Quiet","Full speed"},
                SelectedIndex=settings.ShortcutMode==-1?0:settings.ShortcutMode-159};
            Put(page,modes,801,517,359,33);
            modes.SelectionChanged+=(s,e)=>{
                if(modes.SelectedIndex<0)return;
                settings.ShortcutMode=modes.SelectedIndex==0?-1:modes.SelectedIndex+159;
                Save();
                UpdateShortcut();
                if(shortcutRegistered)Status("Ctrl+Alt+F1 selects "+Cooling.Title(settings.ShortcutMode)+" while Orbit is open.");
                else if(settings.ShortcutMode==-1)Status("Cooling shortcut disabled.");
            };
        }

        sealed class ReleaseInfo {
            public string tag_name {get;set;}
        }

        static Version LatestRelease(){
            var request=(HttpWebRequest)WebRequest.Create("https://api.github.com/repos/yashmit29/Orbit/releases/latest");
            request.UserAgent="Orbit";
            request.Accept="application/vnd.github+json";
            request.Timeout=8000;
            request.ReadWriteTimeout=8000;
            using(var response=request.GetResponse())
            using(var stream=response.GetResponseStream())
            using(var reader=new System.IO.StreamReader(stream)){
                var json=new JavaScriptSerializer{MaxJsonLength=1048576};
                var release=json.Deserialize<ReleaseInfo>(reader.ReadToEnd());
                Version version=null;
                Machine.Need(release!=null && release.tag_name!=null &&
                    Version.TryParse(release.tag_name.TrimStart('v'),out version),"GitHub returned an invalid release version.");
                return version;
            }
        }

        async void CheckUpdate(){
            if(Demo || checkingUpdate)return;
            checkingUpdate=true;
            Status("Checking GitHub for an Orbit update…");
            try{
                var latest=await Task.Run(()=>LatestRelease());
                var current=Assembly.GetExecutingAssembly().GetName().Version;
                var version=new Version(current.Major,current.Minor,current.Build);
                if(latest<=version){Status("Orbit "+version+" is up to date.");return;}
                if(System.Windows.MessageBox.Show(this,"Orbit "+latest+" is available. Open GitHub to read the release notes and download it?",
                    "Orbit update",MessageBoxButton.YesNo,MessageBoxImage.Information)==MessageBoxResult.Yes)
                    OpenLink(Releases+"/latest");
                Status("Orbit "+latest+" is available.");
            }catch(Exception e){Status("Update check failed • "+e.GetBaseException().Message,true);}
            finally{checkingUpdate=false;}
        }
    }
}
