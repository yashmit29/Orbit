using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Orbit {
    internal sealed class Hid {
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out int length,ref Guid type,string dev,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid type,string dev,[Out] char[] names,int size,uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFileW(string path,uint access,int share,IntPtr sec,int mode,int flags,IntPtr template);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle f,out IntPtr data);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data,[Out] ushort[] caps);
        [DllImport("hid.dll",SetLastError=true)] static extern bool HidD_SetFeature(SafeFileHandle f,byte[] data,int size);
        [DllImport("hid.dll",SetLastError=true)] static extern bool HidD_SetOutputReport(SafeFileHandle f,byte[] data,int size);
        public string Path;
        public bool Keyboard;
        public int Output, Feature, Page, Usage;
        public string Description { get{return (Keyboard?"Keyboard":"Chassis")+" • "+Page.ToString("X4")+"/"+Usage.ToString("X")+" • output "+Output+" • feature "+Feature;} }
        public static List<Hid> Devices() {
            var result=new List<Hid>();
            Guid guid; HidD_GetHidGuid(out guid);
            int size;
            if(CM_Get_Device_Interface_List_SizeW(out size,ref guid,null,0)!=0 || size<2)return result;
            var names=new char[size];
            if(CM_Get_Device_Interface_ListW(ref guid,null,names,size,0)!=0)return result;
            foreach(var path in new string(names).Split('\0')) {
                string lower=path.ToLowerInvariant();
                bool keyboard=lower.Contains("vid_0d62&pid_d2b1");
                if(!keyboard && !lower.Contains("vid_187c&pid_0551"))continue;
                using(var file=CreateFileW(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero)) {
                    IntPtr data;
                    if(file.IsInvalid || !HidD_GetPreparsedData(file,out data))continue;
                    try{
                        var caps=new ushort[64];
                        if(HidP_GetCaps(data,caps)==0x110000)result.Add(new Hid{Path=path,Keyboard=keyboard,
                            Usage=caps[0],Page=caps[1],Output=caps[3],Feature=caps[4]});
                    } finally { HidD_FreePreparsedData(data); }
                }
            }
            return result;
        }
        public bool Supported {get{return Page>=0xff00 && (Keyboard?Feature==64:Feature==34 || Output==34);}}
        public void Send(IEnumerable<byte[]> frames){
            Machine.Need(Machine.Target && Supported,"Unsupported lighting controller.");
            using(var file=CreateFileW(Path,0xc0000000,3,IntPtr.Zero,3,0,IntPtr.Zero)){
                if(file.IsInvalid)throw new Win32Exception(Marshal.GetLastWin32Error());
                foreach(var frame in frames){
                    bool ok=frame.Length==Feature ? HidD_SetFeature(file,frame,frame.Length):
                        frame.Length==Output && HidD_SetOutputReport(file,frame,frame.Length);
                    if(!ok)throw new Win32Exception(Marshal.GetLastWin32Error(),"Lighting transfer failed. Close other lighting tools and retry.");
                    Thread.Sleep(30);
                }
            }
        }
    }
    public sealed class Lighting {
        // m16 R2 AWCC "Static Default Blue", ARGB 0xFF00F0F0.
        public const int AwccCyan=0x00F0F0;
        public int Color=0x48dafa, Ring=0x48dafa, Logo=0xb396ff, Bright=85, Effect, Chassis;
        public int[] Keys=Enumerable.Repeat(0x48dafa,137).ToArray();
        public static readonly string[] Effects={"Per key","Solid","Breathe","Wave","Scanner","Spectrum"};
        public static readonly string[] BodyEffects={"Solid","Pulse","Breathe","Spectrum"};
        public static readonly string[][] Labels={
            "Esc F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 Home End Del".Split(' '),
            "\x60 1 2 3 4 5 6 7 8 9 0 - = Back Mic".Split(' '),
            "Tab Q W E R T Y U I O P [ ] \\ Mute".Split(' '),
            "Caps A S D F G H J K L ; ' Enter Vol+".Split(' '),
            "Shift Z X C V B N M , . / Shift ↑ Vol-".Split(' '),
            "Ctrl Fn Win Alt Space Win Alt Ctrl ← ↓ →".Split(' ')};
        public static readonly int[][] Ids={
            Enumerable.Range(1,16).ToArray(),
            new[]{21,22,23,24,25,26,27,28,29,30,31,32,33,36,20},
            new[]{41,43,44,45,46,47,48,49,50,51,52,53,54,56,17},
            new[]{62,63,64,65,66,67,68,69,70,71,72,73,75,19},
            new[]{82,84,85,86,87,88,89,90,91,92,93,95,115,18},
            new[]{101,102,104,105,108,110,112,113,134,135,136}};
        public static readonly int[] All=Ids.SelectMany(row=>row).ToArray();
        static byte[] Pack(int size,params byte[] values){var report=new byte[size];values.CopyTo(report,0);return report;}
        byte[] Rgb(int c){return new[]{(byte)(((c>>16)&255)*Bright/100),(byte)(((c>>8)&255)*Bright/100),(byte)((c&255)*Bright/100)};}
        public IEnumerable<byte[]> Board(){
            byte effect=new byte[]{1,1,2,3,10,14}[Effect];
            bool auto=effect==3 || effect==14;
            yield return Pack(64,204,148); yield return Pack(64,204,147);
            var d=Pack(64,204,128,effect,(byte)(effect==1?1:effect==3?5:effect==14?6:7),0,0,1,1,1,(byte)(auto?1:0));
            var rgb=Rgb(auto?0xff0000:Color);
            rgb.CopyTo(d,10);rgb.CopyTo(d,13);
            d[16]=(byte)(effect==1 || effect==14?1:effect==10?6:5);
            yield return d; yield return Pack(64,204,139,1,255); yield return Pack(64,204,131,56,156,254);
            if(Effect!=0)yield break;
            yield return Pack(64,204,148);yield return Pack(64,204,147);
            for(int i=0;i<All.Length;i+=15){
                byte[] p=Pack(64,204,140,2,0);
                for(int j=i;j<Math.Min(All.Length,i+15);j++){
                    int index=4+(j-i)*4, id=All[j];
                    p[index]=(byte)id;Rgb(Keys[id]).CopyTo(p,index+1);
                }
                yield return p;
            }
            yield return Pack(64,204,140,19);yield return Pack(64,204,139,1,255);
        }
        // The live zones can remain dimmed independently of their animation.
        // Address each one separately. Never include the power indicator (4).
        internal static IEnumerable<byte[]> EnableLiveZones(){
            yield return Pack(34,0,3,0x26,0,0,1,0);
            yield return Pack(34,0,3,0x26,0,0,1,2);
        }
        internal void ApplyBody(Hid device){
            Machine.Need(!device.Keyboard && device.Page==0xff00 && device.Usage==1 && device.Output==34,
                "Unrecognized chassis controller.");
            device.Send(EnableLiveZones());
            Thread.Sleep(300);
            device.Send(Body());
        }
        public IEnumerable<byte[]> Body(){
            yield return Pack(34,0,3,33,0,1,255,255);
            foreach(byte zone in new byte[]{0,2}){
                yield return Pack(34,0,3,35,1,0,1,zone);
                int c=zone==0?Ring:Logo;
                var colors=Chassis==3?new[]{0xff0000,0xff8000,0xffff00,0x00ff00,0x00ffff,0x0000ff,0x9900ff}:Chassis==2?new[]{c,0}:new[]{c};
                int ms=Chassis==3?642:Chassis==2?1500:2000;
                for(int i=0;i<colors.Length;i+=3){
                    var d=Pack(34,0,3,36);
                    for(int j=i;j<Math.Min(colors.Length,i+3);j++){
                        int p=3+8*(j-i);
                        d[p]=(byte)Math.Min(Chassis,2); d[p+1]=(byte)(ms>>8);d[p+2]=(byte)ms;
                        d[p+4]=(byte)(Chassis==3?15:100);Rgb(colors[j]).CopyTo(d,p+5);
                    }
                    yield return d;
                }
            }
            yield return Pack(34,0,3,33,0,3,255,255);
        }
        public string Send(bool board,bool body) {
            var devices=Hid.Devices().Where(x=>x.Supported).ToList();
            var statuses=new List<string>();
            foreach(bool kb in new[]{true,false}){
                if(kb?!board:!body)continue;
                var found=devices.FirstOrDefault(x=>x.Keyboard==kb);
                string name=kb?"Keyboard":"Chassis";
                if(found==null){statuses.Add(name+" unavailable");continue;}
                try{
                    if(kb)found.Send(Board());
                    else ApplyBody(found);
                    statuses.Add(name+" sent");
                }
                catch(Exception e){statuses.Add(name+" • "+e.Message);}
            }
            return string.Join("   /   ",statuses);
        }
    }
}
