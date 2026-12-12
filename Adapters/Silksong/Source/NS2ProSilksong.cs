// NS2 Pro adapter for the Windows InControl build of Hollow Knight Silksong.
// No game assembly or player setting is rewritten. Only the assistant's mapped input is consumed.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using BepInEx;
using InControl;
using UnityEngine;
using Ctrl=InControl.InputControlType;

namespace NS2ProSilksong
{
    internal struct Snapshot
    {
        internal uint Buttons;
        internal Vector2 Left,Right;
    }

    internal sealed class Link: IDisposable
    {
        [DllImport("kernel32",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern IntPtr OpenFileMappingW(uint access,bool inherit,string name);
        [DllImport("kernel32")] static extern IntPtr MapViewOfFile(IntPtr h,uint access,uint high,uint low,UIntPtr size);
        [DllImport("kernel32")] static extern bool UnmapViewOfFile(IntPtr address);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32")] internal static extern ulong GetTickCount64();
        IntPtr view;
        ulong retry;
        public bool Open()
        {
            if(view!=IntPtr.Zero)return true;
            ulong now=GetTickCount64();
            if(now<retry)return false;
            retry=now+500;
            var h=OpenFileMappingW(6,false,@"Local\NS2Pro.Silksong.2069.v1");
            if(h==IntPtr.Zero)return false;
            try{view=MapViewOfFile(h,6,0,0,(UIntPtr)128);}
            finally{CloseHandle(h);}
            return view!=IntPtr.Zero;
        }
        public bool Available()
        {
            return view!=IntPtr.Zero&&Marshal.ReadInt32(view,4)==0x2069057e&&
                unchecked(GetTickCount64()-(ulong)Marshal.ReadInt64(view,8))<2400;
        }
        [StructLayout(LayoutKind.Explicit)]
        struct Real { [FieldOffset(0)]public int I;[FieldOffset(0)]public float F; }
        float Axis(int offset)
        {
            float f=new Real{I=Marshal.ReadInt32(view,offset)}.F;
            return f>=-1f && f<=1f ? f:0;
        }
        public bool Read(ref Snapshot result)
        {
            if(view==IntPtr.Zero)return false;
            for(int i=0;i<4;i++)
            {
                int seq=Marshal.ReadInt32(view);
                if((seq&1)!=0)continue;
                Thread.MemoryBarrier();
                var at=(ulong)Marshal.ReadInt64(view,8);
                Snapshot s=new Snapshot{
                    Buttons=unchecked((uint)Marshal.ReadInt32(view,16)),
                    Left=new Vector2(Axis(20),Axis(24)),Right=new Vector2(Axis(28),Axis(32))};
                Thread.MemoryBarrier();
                if(seq!=Marshal.ReadInt32(view))continue;
                result=unchecked(GetTickCount64()-at)<350 && Marshal.ReadInt32(view,4)==0x2069057e ? s:default;
                return true;
            }
            return false;
        }
        public void Pulse(){if(view!=IntPtr.Zero) Marshal.WriteInt64(view,72,(long)GetTickCount64());}
        public void Vibrate(float l,float r)
        {
            if(view==IntPtr.Zero)return;
            int motors=Mathf.RoundToInt(Mathf.Clamp01(l)*255) | (Mathf.RoundToInt(Mathf.Clamp01(r)*255)<<8);
            Marshal.WriteInt32(view,64,motors);
            Marshal.WriteInt64(view,80,(long)GetTickCount64());
        }
        public void Dispose(){
            if(view==IntPtr.Zero)return;
            Vibrate(0,0);Marshal.WriteInt64(view,72,0);
            UnmapViewOfFile(view);view=IntPtr.Zero;
        }
    }

    internal sealed class ProPad:InputDevice
    {
        readonly Link source;
        Snapshot current;
        // InControl Action1/2/3/4 refer to south, east, west and north.
        static readonly Ctrl[] keys={
            Ctrl.Action3,Ctrl.Action4,Ctrl.Action1,Ctrl.Action2,Ctrl.None,Ctrl.None,Ctrl.RightBumper,Ctrl.RightTrigger,
            Ctrl.Minus,Ctrl.Plus,Ctrl.RightStickButton,Ctrl.LeftStickButton,Ctrl.Home,Ctrl.Capture,Ctrl.Action5,Ctrl.None,
            Ctrl.DPadDown,Ctrl.DPadUp,Ctrl.DPadRight,Ctrl.DPadLeft,Ctrl.None,Ctrl.None,Ctrl.LeftBumper,Ctrl.LeftTrigger,
            Ctrl.Paddle1,Ctrl.Paddle2
        };
        static readonly string[] names={"Y","X","B","A","","","R","ZR","-","+","RS","LS","Home","Capture","C","",
            "Down","Up","Right","Left","","","L","ZL","GR","GL"};
        public ProPad(Link link):base("Nintendo Switch 2 Pro Controller",true)
        {
            source=link;
            DeviceClass=InputDeviceClass.Controller;
            DeviceStyle=InputDeviceStyle.NintendoSwitch;
            Meta="NS2 Pro | 057E:2069";
            for(int i=0;i<keys.Length;i++) if(keys[i]!=Ctrl.None)AddControl(keys[i],names[i]);
            foreach(Ctrl k in new[]{Ctrl.LeftStickLeft,Ctrl.LeftStickRight,Ctrl.LeftStickUp,Ctrl.LeftStickDown,
                Ctrl.RightStickLeft,Ctrl.RightStickRight,Ctrl.RightStickUp,Ctrl.RightStickDown})
                AddControl(k,k.ToString(),0f,1f);
        }
        public override void Update(ulong tick,float dt)
        {
            source.Read(ref current);
            if(!Application.isFocused)current=default;
            for(int i=0;i<keys.Length;i++)
                if(keys[i]!=Ctrl.None) UpdateWithState(keys[i],(current.Buttons&(1u<<i))!=0,tick,dt);
            UpdateLeftStickWithRawValue(current.Left,tick,dt);
            UpdateRightStickWithRawValue(current.Right,tick,dt);
        }
        public override void Vibrate(float left,float right){source.Vibrate(left,right);}
    }

    [BepInPlugin("local.ns2pro.silksong","NS2 Pro for Silksong","1.0.0")]
    [BepInProcess("Hollow Knight Silksong.exe")]
    public sealed class Adapter:BaseUnityPlugin
    {
        readonly Link link=new Link();
        ProPad pad;
        bool activated;
        void Awake(){Logger.LogInfo("NS2 Pro adapter ready. Waiting for the local assistant.");}
        void Update()
        {
            if(!InputManager.IsSetup)return;
            if(!link.Open()||!link.Available()){Release();return;}
            if(pad==null||!pad.IsAttached){
                pad=new ProPad(link);
                InputManager.AttachDevice(pad);
                activated=false;
                Logger.LogInfo("NS2 Pro attached to InControl, NintendoSwitch style.");
            }
            if(!activated&&InputManager.ActiveDevice==pad){
                activated=true;Logger.LogInfo("NS2 Pro is the active game controller.");
            }
            link.Pulse();
        }
        void Release()
        {
            if(pad==null)return;
            link.Vibrate(0f,0f);
            if(InputManager.IsSetup&&pad.IsAttached)InputManager.DetachDevice(pad);
            pad=null;
            Logger.LogInfo("NS2 Pro disconnected.");
        }
        void OnApplicationFocus(bool focused){if(!focused)link.Vibrate(0f,0f);}
        void OnDestroy(){Release();link.Dispose();}
    }
}
