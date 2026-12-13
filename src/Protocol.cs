namespace NS2Pro;

[Flags]
enum Key : uint
{
    Y = 1, X = 2, B = 4, A = 8, R = 0x40, ZR = 0x80, Minus = 0x100, Plus = 0x200,
    RS = 0x400, LS = 0x800, Home = 0x1000, Shot = 0x2000, Chat = 0x4000,
    Down = 0x10000, Up = 0x20000, Right = 0x40000, Left = 0x80000, L = 0x400000, ZL = 0x800000,
    GR = 0x1000000, GL = 0x2000000
}
enum ChargeMode { Discharging, Charging, Full }

record Frame(Key Raw, Vector2 Left, Vector2 Right, Vector3 Accel, Vector3 Rate, int Millivolts, long At, byte ChargeState = 0, int PowerInfo = -1)
{
    public static readonly Frame Neutral = new(0, default, default, default, default, 0, 0);
    public bool Down(Key k) => (Raw & k) != 0;
    public Key Remap(Options o)
    {
        var k = Raw;
        var left = o.Left == Map.Native && o.Mode != PadMode.Native ? Map.LS : o.Left;
        var right = o.Right == Map.Native && o.Mode != PadMode.Native ? Map.RS : o.Right;
        if (Down(Key.GL) && left != Map.Native) k = (k & ~Key.GL) | Protocol.KeyOf(left);
        if (Down(Key.GR) && right != Map.Native) k = (k & ~Key.GR) | Protocol.KeyOf(right);
        return k;
    }
}

readonly record struct Stick(Vector2 Center, Vector2 Negative, Vector2 Positive)
{
    public static Stick Default => new(new(2048), new(1500), new(1500));
    internal static Vector2 Pair(ReadOnlySpan<byte> b) => new(b[0] | (b[1] & 15) << 8, b[1] >> 4 | b[2] << 4);
    public static Stick? Decode(ReadOnlySpan<byte> b)
    {
        if (b.Length < 9) return null;
        var c = Pair(b); var n = Pair(b[3..]); var p = Pair(b[6..]);
        static bool Plausible(float c, float n, float p) =>
            c is >= 1300 and <= 2800 && n >= 400 && p >= 400 && n <= c + 32 && p <= 4128 - c;
        return Plausible(c.X,n.X,p.X) && Plausible(c.Y,n.Y,p.Y) ? new Stick(c,n,p) : null;
    }
    public Vector2 Position(ReadOnlySpan<byte> b, float dead)
    {
        Vector2 d = Pair(b) - Center;
        d.X /= d.X < 0 ? Negative.X : Positive.X;
        d.Y /= d.Y < 0 ? Negative.Y : Positive.Y;
        var length = d.Length();
        if (length <= dead) return default;
        return d / length * Math.Min(1, (length - dead) / (1 - dead));
    }
}

// Wire formats are little-endian. Commands in this app are transient setup or calibration reads.
// No bond, LTK, write-flash, factory reset or firmware update commands are used.
static class Protocol
{
    public static readonly Guid Service = new("ab7de9be-89fe-49ad-828f-118f09df7fd0");
    public static readonly Guid Input = new("ab7de9be-89fe-49ad-828f-118f09df7fd2");
    public static readonly Guid ProInput = new("7492866c-ec3e-4619-8258-32755ffcc0f8");
    public static readonly Guid Command = new("649d4ac9-8eb7-4e6c-af44-1ea54fe5f005");
    public static readonly Guid Reply = new("c765a961-d9d8-4d36-a20a-5315b111836a");
    public static readonly Guid Motor = new("cc483f51-9258-427d-a939-630c31f72b05");
    public static bool IsPro(ushort company, ReadOnlySpan<byte> m) =>
        company == 0x0553 && m.Length >= 7 && ReadUInt16LittleEndian(m[3..]) == 0x057e && ReadUInt16LittleEndian(m[5..]) == 0x2069;
    static readonly Key[] Mapping = [0,0,Key.B,Key.A,Key.Y,Key.X,Key.L,Key.R,Key.ZL,Key.ZR,Key.LS,Key.RS,Key.Plus,Key.Minus,Key.Up,Key.Down,Key.Left,Key.Right,Key.Home];
    public static Key KeyOf(Map m) => Mapping[(int)m];
    public static byte[] Request(byte id, byte sub, params byte[] data) =>
        [id, 0x91, 1, sub, 0, checked((byte)data.Length), 0, 0, ..data];
    public static IEnumerable<byte[]> Setup()
    {
        yield return Request(3, 0x0d, 1,0,255,255,255,255,255,255);
        yield return Request(7,1);
        yield return Request(0x16,1);
        yield return Request(0x0c,2,0x94,0,0,0);
        yield return Request(0x11,3);
        yield return Request(0x0a,8,1,255,255,255,255,255,255,255,255,0x35,0,0x46,0,0,0,0,0,0,0,0);
        yield return Request(0x0c,4,0x94,0,0,0);
        yield return Request(3,0x0a,9,0,0,0);
        yield return Request(0x10,1);
        yield return Request(1,0x0c);
        yield return Request(9,7,1,0,0,0,0,0,0,0);
    }
    public static byte[] Calibration(uint address)
    {
        var r = Request(2,4,9,0x7e,0,0,0,0,0,0);
        WriteUInt32LittleEndian(r.AsSpan(12),address);
        return r;
    }
    public static bool Matches(byte[] query, ReadOnlySpan<byte> data) =>
        data.Length >= 8 && data[0] == query[0] && data[3] == query[3] &&
        (query[0] != 2 || data.Length >= 16 && data.Slice(12,4).SequenceEqual(query.AsSpan(12,4)));

    // Hardware-calibrated Report 0x05 voltage curve for Switch 2 Pro (report 0x05 offset 0x1F):
    // Measured directly against official Report 0x09 PowerInfo on real hardware:
    // ~3707 mV = level 8/9 (~89%), ~3800 mV + 0x20 = level 9/9 (100% full), ~3487 mV ≈ 48%, ~3200 mV = 0%.
    static readonly (int Mv, int Pct)[] BatteryCurve =
    [
        (3200, 0), (3300, 10), (3380, 25), (3460, 42), (3540, 60),
        (3620, 75), (3707, 89), (3760, 95), (3800, 100)
    ];

    public static (int Percent, ChargeMode Mode) EstimateBattery(int mv, byte chargeState, int powerInfo = -1)
    {
        if (chargeState == 0x20) return (100, ChargeMode.Full);
        int pctFromMv = mv > 0 ? CurvePercent(mv) : -1;
        if (powerInfo >= 0)
        {
            bool ext = (powerInfo & 0x01) != 0;
            bool chg = (powerInfo & 0x02) != 0;
            int level = Math.Clamp((powerInfo >> 2) & 0x0F, 0, 9);
            if (ext && !chg && level >= 9) return (100, ChargeMode.Full);
            var pMode = chg || (ext && chargeState != 0) ? ChargeMode.Charging : ChargeMode.Discharging;
            int pct = (int)Math.Round(level * 100.0 / 9.0);
            if (pMode == ChargeMode.Charging && pctFromMv > pct) pct = pctFromMv;
            if (pMode == ChargeMode.Charging) pct = Math.Min(pct, 99);
            return (Math.Clamp(pct, 0, 100), pMode);
        }
        var mode = chargeState != 0 ? ChargeMode.Charging : ChargeMode.Discharging;
        int fallback = Math.Max(0, pctFromMv);
        if (mode == ChargeMode.Charging) fallback = Math.Min(fallback, 99);
        return (Math.Clamp(fallback, 0, 100), mode);
    }

    static int CurvePercent(int mv)
    {
        if (mv <= BatteryCurve[0].Mv) return 0;
        if (mv >= BatteryCurve[^1].Mv) return 100;
        for (int i = 1; i < BatteryCurve.Length; i++)
        {
            if (mv <= BatteryCurve[i].Mv)
            {
                var (v0, p0) = BatteryCurve[i - 1];
                var (v1, p1) = BatteryCurve[i];
                return (int)Math.Round(p0 + (double)(mv - v0) * (p1 - p0) / (v1 - v0));
            }
        }
        return 100;
    }

    static Vector3 Triple(ReadOnlySpan<byte> src) =>
        new(ReadInt16LittleEndian(src), ReadInt16LittleEndian(src[2..]), ReadInt16LittleEndian(src[4..]));
    public static Frame? Decode(ReadOnlySpan<byte> b, Stick left, Stick right, Options o, long at, int powerInfo = -1)
    {
        if (b.Length < 60 || b.Slice(10,6).IndexOfAnyExcept((byte)0) < 0 ||
            b.Slice(10,6).IndexOfAnyExcept((byte)255) < 0) return null;
        var key = (Key)(ReadUInt32LittleEndian(b[4..]) & 0x03CF7FCF);
        var g = Triple(b[54..]) * 0.07f;
        return new(key, left.Position(b[10..],o.LeftDead/100f), right.Position(b[13..],o.RightDead/100f),
            Triple(b[48..])/4096, g, ReadUInt16LittleEndian(b[31..]), at, b.Length > 33 ? b[33] : (byte)0, powerInfo);
    }
    public static byte[] Vibration(int seq, byte heavy, byte light, int gain)
    {
        // Two motor blocks, three 40-bit samples per block. Bound each band and the combined drive.
        int lo = (int)Math.Round(heavy * Math.Clamp(gain,0,100) * (450.0 / 25500));
        int hi = (int)Math.Round(light * Math.Clamp(gain,0,100) * (360.0 / 25500));
        if (lo + hi > 620) { lo = lo * 620 / (lo + hi); hi = 620 - lo; }
        ulong wave = 0x187UL | ((ulong)(uint)hi << 10) | (0x112UL << 20) | ((ulong)(uint)lo << 30);
        byte[] data = new byte[33];
        foreach (int i in new[] { 1, 17 })
        {
            data[i] = (byte)(0x70 | (seq & 15));
            for (int j = 0; j < 15; ++j) data[i+1+j] = (byte)(wave >> (8*(j%5)));
        }
        return data;
    }
}
