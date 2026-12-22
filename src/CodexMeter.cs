using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace NagiDesk
{
    // Only reads scalar peaks from verified application render sessions. No audio
    // client, loopback device, system-wide meter, or microphone is opened.
    internal sealed class CodexMeter : IDisposable
    {
        readonly object gate = new object();
        Thread worker;
        volatile bool closed, connected, speaking;
        volatile string status = "停止中";
        double level;
        public bool Connected { get { return !closed && connected; } }
        public bool Speaking { get { return !closed && speaking; } }
        public string Status { get { return closed ? "停止中" : status; } }
        public double Level { get { return closed ? 0 : Volatile.Read(ref level); } }
        internal volatile int Scans, Devices;

        public void Start()
        {
            lock(gate){
                if(closed)throw new ObjectDisposedException("CodexMeter");
                if(worker!=null)return;
                status="音声出力を確認中";
                worker=new Thread(Run){IsBackground=true,Name="Tama Codex meter"};
                worker.SetApartmentState(ApartmentState.MTA);
                worker.Start();
            }
        }
        public void Dispose()
        {
            lock(gate){
                closed=true;
                Monitor.PulseAll(gate);
            }
        }
        internal sealed class Envelope
        {
            long last = -1000;
            public double Level;
            public bool Speaking;
            public void Update(double peak,long ms)
            {
                if(!(peak>0)||Double.IsInfinity(peak))peak=0;
                if(peak>=(Speaking?.004:.012))last=ms;
                Speaking=ms-last<165;
                double target=Math.Min(1,Math.Sqrt(Math.Max(0,peak-.003)/.55));
                Level+=(target-Level)*(target>Level?.73:.34);
                if(!Speaking||Level<.005)Level=0;
            }
        }
        static void Release(object rcw)
        {
            // One release per acquired reference, not per interface cast.
            if(rcw!=null)try{ Marshal.ReleaseComObject(rcw); }catch(InvalidComObjectException){}
        }
        static void Clear(List<Session> list)
        {
            foreach(var s in list)s.Dispose();
            list.Clear();
        }
        void Run()
        {
            var sessions=new List<Session>();
            var clock=Stopwatch.StartNew();
            var envelope=new Envelope();
            long refresh=0;
            bool initialized=false;
            try{
                if(CoInitializeEx(IntPtr.Zero,0)<0){status="音声出力を確認できません";return;}
                initialized=true;
                while(!closed){
                    int delay=26;
                    try{
                        long now=clock.ElapsedMilliseconds;
                        if(now>=refresh){
                            Clear(sessions);
                            Devices=FindSessions(sessions);
                            refresh=now+(sessions.Count==0?650:1800);
                            Scans++;
                        }
                        double peak=0;
                        for(int i=sessions.Count-1;i>=0;i--){
                            float sample;
                            if(sessions[i].Read(out sample))peak=Math.Max(peak,sample);
                            else{
                                sessions[i].Dispose();sessions.RemoveAt(i);
                                refresh=0;
                            }
                        }
                        connected=sessions.Count!=0;
                        if(!connected)delay=325;
                        envelope.Update(peak,now);
                        speaking=connected&&envelope.Speaking;
                        Volatile.Write(ref level,connected?envelope.Level:0);
                        status=connected?"Codex と連動中":Devices==0?"音声出力がありません":"Codex の音声待ち";
                    }catch(Exception){
                        Clear(sessions);connected=speaking=false;Volatile.Write(ref level,0);
                        status="音声出力を再確認中";refresh=0;delay=1500;
                    }
                    lock(gate){if(!closed)Monitor.Wait(gate,delay);}
                }
            }finally{
                Clear(sessions);
                if(initialized)CoUninitialize();
            }
        }

        // Resolve package identity and path from the process, not a display name.
        const string Family="OpenAI.Codex_2p2nqsd0c76g0";
        internal static bool Matches(string family,string root,string path)
        {
            if(family!=Family||String.IsNullOrEmpty(root)||!Path.IsPathRooted(root))return false;
            string dir=Path.Combine(root,"app");
            return String.Equals(path,Path.Combine(dir,"ChatGPT.exe"),StringComparison.OrdinalIgnoreCase)
                || String.Equals(path,Path.Combine(dir,"Codex.exe"),StringComparison.OrdinalIgnoreCase);
        }
        internal static SafeProcessHandle Target(uint id)
        {
            if(id==0)return null;
            var handle=OpenProcess(0x101000,false,id); // SYNCHRONIZE + QUERY_LIMITED_INFORMATION
            bool accepted=false;
            try{
                if(handle.IsInvalid)return null;
                var family=new StringBuilder(256);uint size=256;
                if(GetPackageFamilyName(handle,ref size,family)!=0||family.ToString()!=Family)return null;
                var name=new StringBuilder(256);size=256;
                if(GetPackageFullName(handle,ref size,name)!=0)return null;
                var root=new StringBuilder(4096);size=4096;
                if(GetPackagePathByFullName(name.ToString(),ref size,root)!=0)return null;
                var path=new StringBuilder(4096);size=4096;
                accepted=QueryFullProcessImageName(handle,0,path,ref size)&&Matches(family.ToString(),root.ToString(),path.ToString());
                return accepted?handle:null;
            }finally{if(!accepted)handle.Dispose();}
        }

        sealed class Session : IDisposable
        {
            internal ISession Control;
            internal IPeak Meter;
            internal uint Owner;
            internal SafeProcessHandle Process;
            public bool Read(out float sample)
            {
                sample=0;
                int state;uint id;
                // Never read a grouped session (including AUDCLNT_S_NO_SINGLE_PROCESS).
                if(WaitForSingleObject(Process,0)!=258||Control.GetProcessId(out id)!=0||id!=Owner||
                    Control.GetState(out state)!=0||state==2)return false;
                return state==0||Meter.GetPeakValue(out sample)==0;
            }
            public void Dispose(){Release(Control);Process.Dispose();}
        }
        static void AddSession(ISessions list,int index,List<Session> found)
        {
            object raw=null;SafeProcessHandle process=null;
            try{
                if(list.GetSession(index,out raw)!=0)return;
                var control=raw as ISession;
                int state;uint id;
                if(control==null||control.GetState(out state)!=0||state==2||control.GetProcessId(out id)!=0)return;
                process=Target(id);
                if(process==null)return;
                var meter=raw as IPeak;
                if(meter==null)return;
                found.Add(new Session{Control=control,Meter=meter,Owner=id,Process=process});
                process=null;raw=null;
            }finally{
                if(process!=null)process.Dispose();
                Release(raw);
            }
        }
        int FindSessions(List<Session> found)
        {
            IDevices devices=null;ICollection endpoints=null;
            try{
                devices=(IDevices)new DeviceEnumerator();
                Marshal.ThrowExceptionForHR(devices.EnumAudioEndpoints(0,1,out endpoints)); // active render devices
                int count;
                Marshal.ThrowExceptionForHR(endpoints.GetCount(out count));
                int opened=0;
                for(int i=0;i<count&&!closed;i++){
                    IDevice device=null;object manager=null;ISessions list=null;
                    try{
                        Guid iid=typeof(IManager).GUID;
                        if(endpoints.Item(i,out device)!=0||device.Activate(ref iid,23,IntPtr.Zero,out manager)!=0)continue;
                        if(((IManager)manager).GetSessionEnumerator(out list)!=0)continue;
                        int n;if(list.GetCount(out n)!=0)continue;
                        opened++;
                        for(int j=0;j<n&&!closed;j++)AddSession(list,j,found);
                    }catch(COMException){} // An endpoint may disappear during enumeration.
                    finally{Release(list);Release(manager);Release(device);}
                }
                if(count>0&&opened==0)throw new COMException();
                return opened;
            }finally{Release(endpoints);Release(devices);}
        }

        [DllImport("ole32.dll")]static extern int CoInitializeEx(IntPtr reserved,uint model);
        [DllImport("ole32.dll")]static extern void CoUninitialize();
        [DllImport("kernel32.dll")]static extern SafeProcessHandle OpenProcess(uint access,bool inherit,uint id);
        [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(SafeProcessHandle h,uint ms);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageName(SafeProcessHandle h,uint flags,StringBuilder path,ref uint size);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int GetPackageFamilyName(SafeProcessHandle h,ref uint size,StringBuilder family);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int GetPackageFullName(SafeProcessHandle h,ref uint size,StringBuilder name);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int GetPackagePathByFullName(string name,ref uint size,StringBuilder path);

        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]class DeviceEnumerator{}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices{[PreserveSig]int EnumAudioEndpoints(int flow,uint state,out ICollection devices);}
        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICollection{[PreserveSig]int GetCount(out int n);[PreserveSig]int Item(int i,out IDevice device);}
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice{[PreserveSig]int Activate(ref Guid iid,uint context,IntPtr options,[MarshalAs(UnmanagedType.IUnknown)]out object manager);}
        [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IManager
        {
            void GetAudioSessionControl();void GetSimpleAudioVolume();
            [PreserveSig]int GetSessionEnumerator(out ISessions sessions);
        }
        [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISessions
        {
            [PreserveSig]int GetCount(out int n);
            [PreserveSig]int GetSession(int i,[MarshalAs(UnmanagedType.IUnknown)]out object control);
        }
        [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISession
        {
            [PreserveSig]int GetState(out int state);
            // Unused vtable slots of IAudioSessionControl and IAudioSessionControl2.
            void GetDisplayName();void SetDisplayName();void GetIconPath();void SetIconPath();
            void GetGroupingParam();void SetGroupingParam();void RegisterAudioSessionNotification();
            void UnregisterAudioSessionNotification();void GetSessionIdentifier();void GetSessionInstanceIdentifier();
            [PreserveSig]int GetProcessId(out uint id);
        }
        [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPeak{[PreserveSig]int GetPeakValue(out float peak);}
    }
}
