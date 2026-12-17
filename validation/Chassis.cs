using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;
[assembly:DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace Orbit {
    internal class Chassis {
        static byte[] Report(params byte[] values){
            var data=new byte[34];data[1]=3;values.CopyTo(data,2);return data;
        }
        static IEnumerable<byte[]> Set(bool direct, bool wake,byte red,byte green,byte blue){
            if(wake) yield return Report(0x26,0,0,2,0,2);
            yield return Report(0x21,0,4,255,255);
            yield return Report(0x21,0,1,255,255);
            if(direct) yield return Report(0x27,red,green,blue,0,2,0,2);
            else {
                yield return Report(0x23,1,0,2,0,2);
                yield return Report(0x24,0,7,208,0,250,red,green,blue);
            }
            yield return Report(0x21,0,3,255,255);
        }
        static IEnumerable<byte[]> Independent(byte r,byte g,byte b,byte r2,byte g2,byte b2){
            yield return Report(0x21,0,4,255,255);
            yield return Report(0x21,0,1,255,255);
            yield return Report(0x27,r,g,b,0,1,0);
            yield return Report(0x27,r2,g2,b2,0,1,2);
            yield return Report(0x21,0,3,255,255);
        }
        static int Main(string[] args){
            if(args.Length!=1 || args[0]!="--hold" || !Machine.Target)return 1;
            var d=Hid.Devices().Single(x=>!x.Keyboard && x.Page==0xff00 && x.Usage==1 && x.Output==34);
            try{
                try{
                    var light=new Lighting{Ring=0x00ff00,Logo=0xff00ff,Bright=100};
                    light.ApplyBody(d);
                    Console.WriteLine("green ring, purple lid");Thread.Sleep(15000);
                    d.Send(Independent(255,100,0,0,255,255));
                    d.Send(Lighting.EnableLiveZones());
                    Console.WriteLine("orange ring, cyan lid");Thread.Sleep(15000);
                }finally{
                    d.Send(Set(true,false,0,0,0));Thread.Sleep(300);
                    d.Send(Set(false,false,0,0,0));Console.WriteLine("both off");
                }
            }catch(Exception e){Console.WriteLine(e.Message);return 1;}
            return 0;
        }
    }
}
