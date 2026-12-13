global using System;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.IO;
global using System.Linq;
global using System.Numerics;
global using System.Runtime.InteropServices;
global using System.Threading;
global using System.Threading.Tasks;
global using static System.Buffers.Binary.BinaryPrimitives;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NS2Pro;

enum PadMode { Native, Xbox, Pro1 }

static class Modes
{
    public static string Id(this PadMode m)=>m switch{PadMode.Xbox=>"xbox360",PadMode.Pro1=>"nspro",_=>"ns2pro"};
    public static string Label(this PadMode m)=>m switch{PadMode.Xbox=>"Xbox 360",PadMode.Pro1=>"NS Pro 一代",_=>"原生 NS2 Pro"};
    public static string UsbId(this PadMode m)=>m switch{PadMode.Xbox=>"045E:028E",PadMode.Pro1=>"057E:2009",_=>"057E:2069"};
    public static string Serial(this PadMode m)=>m switch{PadMode.Xbox=>"NS2PRO-X3",PadMode.Pro1=>"NS2PRO-S1",_=>"B2"};
    public static string Hint(this PadMode m)=>m switch{
        PadMode.Xbox=>"Xbox 360 · XInput 手柄输入，支持双马达震动。\n按位置对应，实体 B / A / Y / X 对应游戏 A / B / X / Y。",
        PadMode.Pro1=>"NS Pro 一代 · 保留任天堂按键布局。\n支持初代 Pro 的游戏可读取体感和震动。",
        _=>"原生 NS2 Pro · 支持体感、HD 震动和独立背键。\n若游戏未识别，可切换兼容模式后重启游戏。"};
}
enum Map { Native, Off, B, A, Y, X, L, R, ZL, ZR, LS, RS, Plus, Minus, Up, Down, Left, Right, Home }

record Options(int Dead = 5, int Gain = 100, Map Left = Map.Native, Map Right = Map.Native, float BiasX = 0, float BiasY = 0, float BiasZ = 0, PadMode Mode = PadMode.Native,
    string? SilksongFolder = null, bool IncludeAssist = true, string[]? ExtraGames = null, bool LightTheme = false, int? DeadLeft = null, int? DeadRight = null)
{
    [JsonIgnore] public int LeftDead => Math.Clamp(DeadLeft ?? Dead, 0, 30);
    [JsonIgnore] public int RightDead => Math.Clamp(DeadRight ?? Dead, 0, 30);
    public Options Normalize()
    {
        int dl = LeftDead, dr = RightDead;
        return this with {
            Mode = Enum.IsDefined(Mode) ? Mode : PadMode.Native,
            Left = Enum.IsDefined(Left) ? Left : Map.Native, Right = Enum.IsDefined(Right) ? Right : Map.Native,
            Dead = dl, DeadLeft = dl, DeadRight = dr, Gain = Math.Clamp(Gain, 0, 100),
            BiasX = Math.Clamp(BiasX, -10, 10), BiasY = Math.Clamp(BiasY, -10, 10), BiasZ = Math.Clamp(BiasZ, -10, 10)
        };
    }
}
static class Local
{
    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "data");
    public static readonly string LogFile = Path.Combine(Folder, "NS2Pro.log");
    static readonly string Settings = Path.Combine(Folder, "settings.json");
    static readonly object gate = new();
    public static Options Load()
    {
        try { if (File.Exists(Settings)) return JsonSerializer.Deserialize<Options>(File.ReadAllText(Settings))?.Normalize() ?? new(); }
        catch (Exception ex) { Log("设置文件读取失败 " + ex.Message); }
        return new();
    }
    public static bool Save(Options config)
    {
        lock (gate)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(Settings + ".tmp", JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(Settings + ".tmp", Settings, true);
                return true;
            }
            catch (Exception e) { Log(e.Message); return false; }
        }
    }
    public static void Log(string s)
    {
        lock (gate)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 512000) File.Move(LogFile, LogFile + ".old", true);
                File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {s}\r\n");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
