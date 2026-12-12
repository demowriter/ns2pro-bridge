// Switch1RumbleStream motor decoder adapted from PRO2 手柄助手 (Apache-2.0).
// Modified 2026-12-12 for direct BLE/USB streaming, strength limits and hold/stop handling.
// See licenses/来源.txt and licenses/PRO2-NOTICE.md.
namespace NS2Pro;

sealed class Feedback(PadMode mode)
{
    readonly Switch1MotorPair decoder=new();
    byte[]? pending,held;
    long next,until;

    // Reader is serial. Decode every differential Pro 1 event before coalescing for output.
    public void Receive(byte[] bytes)
    {
        var b=mode==PadMode.Pro1?decoder.Convert(bytes):bytes;
        if(b!=null)Interlocked.Exchange(ref pending,b);
    }
    public byte[]? Next(long now,int seq,int gain)
    {
        var b=Interlocked.Exchange(ref pending,null);
        if(mode==PadMode.Native)return b==null?null:NativePad.Scale(b,gain);
        if(b!=null)
        {
            bool stop=mode==PadMode.Xbox?(b[0]|b[1])==0:!HasEffect(b);
            held=stop?null:b;
            until=now+(mode==PadMode.Xbox?5000:125);
        }
        else if(held==null || now<next)return null;
        else if(now>=until)
        {
            held=null;
            return Protocol.Vibration(seq,0,0,0);
        }
        else b=held;
        next=now+12;
        if(mode==PadMode.Xbox)return Protocol.Vibration(seq,b[0],b[1],gain);
        var result=NativePad.Scale(b,gain);
        foreach(int side in new[]{1,17})result[side]=(byte)(0x70|(seq&15));
        return result;
    }
    static bool HasEffect(byte[] data)
    {
        for(int i=1;i<32;i+=16)
            for(int sample=i;sample<i+15;sample+=5)
                if((data[sample+1]&0xfc)!=0 || (data[sample+2]&0xf)!=0 ||
                   (data[sample+3]&0xc0)!=0 || data[sample+4]!=0)return true;
        return false;
    }
}

sealed class Switch1MotorPair
{
    readonly Motor left=new(),right=new();
    public byte[]? Convert(ReadOnlySpan<byte> feedback)
    {
        if(feedback.Length<10 || (feedback[8]&1)==0)return null;
        var raw=new byte[32];
        raw[0]=raw[16]=0x70;
        int l=left.Decode(ReadUInt32LittleEndian(feedback),raw.AsSpan(1,15));
        int r=right.Decode(ReadUInt32LittleEndian(feedback[4..]),raw.AsSpan(17,15));
        if(l==0&&r==0)return null;
        if(l<3)left.Hold(raw.AsSpan(1+5*l),3-l);
        if(r<3)right.Hold(raw.AsSpan(17+5*r),3-r);
        return raw;
    }
    // Pitch and amplitude commands share a 1/32-octave unit. The 5-bit
    // opcodes form a 5x3 grid of amplitude/pitch deltas after the presets.
    private struct Band
    {
        public int Pitch;
        public int Level;
        public readonly double Amplitude => Level < -254 ? 0 : Math.Pow(2, Level / 32.0);

        public void AbsoluteLevel(int code)
        {
            Level = code switch { 0 => -256, < 16 => 8 * code - 248, < 32 => 2 * code - 158, _ => code - 127 };
        }

        public void Command(int code)
        {
            if (code == 0) { Pitch = 0; Level = -256; }
            else if (code < 12) Level = (1 - code) * 16;
            else if (code < 17) Pitch = (code - 14) * 6;
            else
            {
                int index = code - 17;
                int amplitudeDelta = (index / 3) switch { 0 => 4, 1 => 1, 2 => 0, 3 => -1, _ => -4 };
                Level = Math.Clamp(Level + amplitudeDelta, -256, 0);
                Pitch = Math.Clamp(Pitch + 1 - index % 3, -64, 64);
            }
        }
    }

    private sealed class Motor
    {
        private Band low = new() { Level = -256 };
        private Band high = new() { Level = -256 };

        public int Decode(uint word, Span<byte> frames)
        {
            int format = (int)(word >> 30);
            int Field(int shift, int mask) => (int)(word >> shift) & mask;
            if (format == 0) return 0;
            int commandOffset = 20;
            int count = format;
            int start = 0;
            if (format == 1 && (word & 0xfffff) != 0)
            {
                if ((word & 3) == 0)
                {
                    high.Pitch = Field(2, 127) - 64;
                    high.AbsoluteLevel(Field(9, 127));
                    low.Pitch = Field(16, 127) - 64;
                    low.AbsoluteLevel(Field(23, 127));
                }
                else
                {
                    ref Band band = ref ((word & 1) != 0 ? ref high : ref low);
                    int code = Field(23, 127);
                    if ((word & 4) != 0) band.Pitch = code - 64;
                    else band.AbsoluteLevel(code);
                    count = 3;
                    commandOffset = 13;
                }
                WriteSample(frames);
                start = 1;
            }
            else if (format == 2 && (word & 1023) != 0)
            {
                bool highAbsolute = (word & 1) != 0;
                ref Band absolute = ref (highAbsolute ? ref high : ref low);
                ref Band other = ref (highAbsolute ? ref low : ref high);
                absolute.Pitch = Field(1, 127) - 64;
                absolute.AbsoluteLevel(Field(23, 127));
                other.Command(Field(18, 31));
                WriteSample(frames);
                start = 1;
                commandOffset = 8;
            }
            for (int sample = start; sample < count; sample++, commandOffset -= 10)
            {
                high.Command(Field(commandOffset, 31));
                low.Command(Field(commandOffset + 5, 31));
                WriteSample(frames[(sample * 5)..]);
            }
            return count;
        }

        public int Hold(Span<byte> frames, int count)
        {
            for (int i = 0; i < count; i++) WriteSample(frames[(i * 5)..]);
            return count;
        }

        private void WriteSample(Span<byte> frame)
        {
            // Nintendo EP4674492A1, paras 60-73: 96 pitch steps per octave,
            // 333 at 110 Hz. 160 and 320 Hz round to 385 and 481. Every
            // first-generation pitch step is exactly three destination steps.
            // Console wire comparison: nxnative_patch commit 3c6f7e8721.
            double lowLevel = low.Amplitude, highLevel = high.Amplitude;
            double scale = 620.0 / Math.Max(1, lowLevel + highLevel);
            ulong lowGain = (ulong)Math.Ceiling(lowLevel * scale - 0.5);
            ulong highGain = (ulong)Math.Ceiling(highLevel * scale - 0.5);
            uint lowPitch = (uint)(385 + 3 * low.Pitch);
            uint highPitch = (uint)(481 + 3 * high.Pitch);
            ulong value = lowPitch | (lowGain << 10) | ((ulong)highPitch << 20) | (highGain << 30);
            WriteUInt32LittleEndian(frame, (uint)value);
            frame[4] = (byte)(value >> 32);
        }
    }
}
