using NS2Pro;
if(args.Contains("--watch-input")){await UsbCheck.Watch();return 0;}
if(args.Contains("--sdl-reader"))return SdlProbe.Read();
int checks=0;
void Verify(bool ok,string id)
{
    checks++;
    if(!ok)throw new InvalidDataException(id);
}
byte[] Bytes(string hex)=>Convert.FromHexString(hex);
Verify(Protocol.IsPro(0x0553,Bytes("0100037E056920")),"NS2 Pro advertisement");
Verify(!Protocol.IsPro(0x0553,Bytes("0100037E056620")),"exclude Joy-Con");
Verify(!Protocol.IsPro(0x0553,Bytes("0100037E05")),"exclude short ad");
Verify(!Protocol.IsPro(0x1234,Bytes("0100037E056920")),"vendor filter");
var raw=Bytes("05EBD00200000000000000E8078945D8830000000000000000000000000000009F0D34000000000000000115E80C00C3FC1F00E00BD50A0100FEFFFDFF000000");
Stick l=Stick.Decode(Bytes("D5E7867B166036A664"))!.Value;
Stick r=Stick.Decode(Bytes("234884F705613D1666"))!.Value;
Verify(l.Center==new Vector2(2005,2158)&&r.Center==new Vector2(2083,2116),"factory centers");
var o=new Options();
var original=Protocol.Decode(raw.AsSpan(1),l,r,o,1234)!;
Verify(original.Left==default&&original.Right==default,"neutral");
Verify(original.Millivolts==3487&&Math.Abs(original.Accel.Length()-1)<.08,"volts and IMU");
Verify(Protocol.Decode(raw.AsSpan(1,20),l,r,o,0)==null,"short input");
Key[] keys=[Key.B,Key.A,Key.Y,Key.X,Key.R,Key.ZR,Key.Plus,Key.RS,Key.Down,Key.Right,Key.Left,Key.Up,Key.L,Key.ZL,Key.Minus,Key.LS,Key.Home,Key.Shot,Key.GR,Key.GL,Key.Chat];
for(int i=0;i<keys.Length;i++){
    WriteUInt32LittleEndian(raw.AsSpan(5),(uint)keys[i]);
    var f=Protocol.Decode(raw.AsSpan(1),l,r,o,0)!;
    var packet=NativePad.Encode(f,o);
    Verify(f.Raw==keys[i]&&ReadUInt32LittleEndian(packet)==(1u<<i),"key "+keys[i]);
    Verify(packet[12..24].SequenceEqual(raw[49..61]),"IMU round-trip");
}
var both=original with{Raw=Key.GL|Key.GR|Key.A};
Verify(both.Remap(o)==both.Raw,"native");
Verify(both.Remap(o with{Left=Map.B,Right=Map.Off})==(Key.A|Key.B),"custom");
Verify(both.Remap(o with{Left=Map.ZR,Right=Map.ZR})==(Key.A|Key.ZR),"merge");
byte[] feedback=Bytes("51870523512900000000000000000000518705235129000000000000000000000100");
Verify(NativePad.Scale(feedback,100)[1..].SequenceEqual(feedback[..32]),"unity gain");
Verify(NativePad.Scale(feedback,50)[2]!=feedback[1] || NativePad.Scale(feedback,50)[6]!=feedback[5],"attenuation");
Verify(Protocol.Setup().All(x=>x.Length==8+x[5]&&x[0]!=0x15),"setup is bondless");
Verify(Protocol.Matches(Protocol.Calibration(0x130a8),Bytes("0201000400F8000009000000A8300100D5E7867B166036A664")),"calibration reply");
Verify(!Protocol.Matches(Protocol.Calibration(0x130e8),Bytes("0201000400F8000009000000A8300100D5E7867B166036A664")),"reject wrong reply");
Verify(System.Text.Json.JsonSerializer.Deserialize<Options>("""{"Left":3,"Gain":71}""") is {Left:Map.A,Gain:71,Mode:PadMode.Native},"old config");
Verify(System.Text.Json.JsonSerializer.Deserialize<Options>("""{"Dead":12}""")?.Normalize() is {LeftDead:12,RightDead:12},"legacy deadzone migration");
Verify(System.Text.Json.JsonSerializer.Deserialize<Options>("""{"DeadLeft":2,"DeadRight":18}""")?.Normalize() is {LeftDead:2,RightDead:18},"split deadzone config");
Verify(Protocol.EstimateBattery(3200,0)==(0,ChargeMode.Discharging),"battery empty");
Verify(Protocol.EstimateBattery(3707,0)==(89,ChargeMode.Discharging),"battery calibrated 3707mV");
Verify(Protocol.EstimateBattery(3800,0)==(100,ChargeMode.Discharging),"battery full resting 3800mV");
Verify(Protocol.EstimateBattery(3707,0x34,0x23)==(89,ChargeMode.Charging),"battery official PowerInfo 0x23 (8/9 charging)");
Verify(Protocol.EstimateBattery(3800,0x00,0x25)==(100,ChargeMode.Full),"battery official PowerInfo 0x25 (9/9 full)");
Verify(Protocol.EstimateBattery(3750,0x20,0x23)==(100,ChargeMode.Full),"battery charge-complete flag 0x20");
{
    var splitRaw=(byte[])raw.Clone();
    // Deflect both sticks by +200 raw counts (~13%) on X
    int lx=(int)l.Center.X+200, ly=(int)l.Center.Y;
    int rx=(int)r.Center.X+200, ry=(int)r.Center.Y;
    splitRaw[11]=(byte)(lx&0xFF); splitRaw[12]=(byte)(((lx>>8)&0xF)|((ly&0xF)<<4)); splitRaw[13]=(byte)(ly>>4);
    splitRaw[14]=(byte)(rx&0xFF); splitRaw[15]=(byte)(((rx>>8)&0xF)|((ry&0xF)<<4)); splitRaw[16]=(byte)(ry>>4);
    var splitOpt=new Options(DeadLeft:2,DeadRight:20).Normalize();
    var splitFrame=Protocol.Decode(splitRaw.AsSpan(1),l,r,splitOpt,0)!;
    Verify(splitFrame.Left.Length()>0.05f && splitFrame.Right==default,"independent left/right deadzone decode");
}
Verify((o with{Mode=(PadMode)57}).Normalize().Mode==PadMode.Native,"invalid mode");
foreach(var mode in new[]{PadMode.Xbox,PadMode.Pro1})
{
    var alt=o with{Mode=mode};
    Verify(both.Remap(alt)==(Key.LS|Key.RS|Key.A),mode+" default paddles");
    Verify(both.Remap(alt with{Left=Map.Off,Right=Map.ZR})==(Key.ZR|Key.A),mode+" manual paddles");
    Verify((both with{Raw=Key.GL|Key.LS}).Remap(alt)==Key.LS,"merged L3");
    Verify(System.Text.Json.JsonSerializer.Deserialize<Options>(System.Text.Json.JsonSerializer.Serialize(alt))==alt,mode+" config roundtrip");
    var angle=NativePad.Encode(original with{Rate=new(70,0,0)},alt);
    Verify(ReadInt16LittleEndian(angle.AsSpan(18))==(mode==PadMode.Pro1?1147:1000),mode+" IMU units");
}
var fb=new Feedback(PadMode.Native);
fb.Receive(feedback);
Verify(fb.Next(0,0,100)!.SequenceEqual(NativePad.Scale(feedback,100))&&fb.Next(12,1,100)==null,"native feedback");
fb=new Feedback(PadMode.Xbox);
fb.Receive([175,83]);
Verify(fb.Next(0,0,80)!.SequenceEqual(Protocol.Vibration(0,175,83,80)),"XInput rumble");
Verify(fb.Next(8,1,100)==null && fb.Next(12,1,100)!.SequenceEqual(Protocol.Vibration(1,175,83,100)),"XInput hold");
fb.Receive([0,0]);
Verify(fb.Next(15,2,100)!.SequenceEqual(Protocol.Vibration(2,0,0,0)) && fb.Next(40,3,100)==null,"XInput stop");
fb.Receive([125,250]);
_ = fb.Next(100,3,100);
Verify(fb.Next(5101,4,100)!.SequenceEqual(Protocol.Vibration(4,0,0,0)) && fb.Next(5200,5,100)==null,"XInput timeout");
fb=new Feedback(PadMode.Pro1);
fb.Receive(Bytes("74a83d6c74a83d6c0100"));
byte[] hd=fb.Next(0,9,85)!;
static int Level(byte[] b,int i)=>((b[i+2]>>2)|((b[i+3]&15)<<6))+(b[i+4]>>6)+(b[i+5]<<2);
Verify(hd.Length==33&&hd[1]==0x79&&hd[17]==0x79&&Level(hd,1)>0&&Level(hd,17)>0,"SDL Pro HD rumble");
Verify(hd[1..17].SequenceEqual(hd[17..])&&hd[2..7].SequenceEqual(hd[7..12]),"HD motor sample expansion");
Verify(fb.Next(16,10,100)!=null&&fb.Next(130,11,100)!.SequenceEqual(Protocol.Vibration(11,0,0,0)),"Pro1 feedback timeout");
fb.Receive(Bytes("74a83d6c74a83d6c0200"));
Verify(fb.Next(145,12,100)==null,"ignore LEDs");
fb.Receive(Bytes("00014040000140400100"));
hd=fb.Next(155,13,90)!;
Verify(Level(hd,1)==0&&Level(hd,17)==0&&fb.Next(181,14,100)==null,"SDL Pro stop");
var q=new PadOutbox();
q.Post(original, o);
q.Post(original with{At=2},o);
q.Post(original with{Raw=Key.B,At=3},o);
q.Post(original with{At=4},o);
Verify(q.Take(out var pose)&&pose.Frame.At==2,"use latest pose");
Verify(q.Take(out var down)&&down.Buttons==Key.B,"retain press");
Verify(q.Take(out var up)&&up.Buttons==0,"retain release");
q.Close();
Verify(!q.Take(out _),"stop dispatcher");
var wake=UsbCheck.WakeCommands().ToArray();
Verify(wake.Length==11&&wake.All(x=>x[2]==0)&&wake[3][8]==0x64&&wake[7][8]==5&&wake[9][3]==1,"virtual pre-wake");
if(args.Contains("--packages")) PackageChecks.Run(Verify);
if(args.Contains("--sdl-probe"))Verify(SdlProbe.Start(),"SDL USB input via game profile");
Console.WriteLine($"{checks} checks passed");
if(args.Contains("--wired-cycle"))await WiredCycle.Run(args.Contains("--extended")?7000:1350);
return 0;
