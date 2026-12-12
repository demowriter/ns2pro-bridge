using System.IO.MemoryMappedFiles;

namespace NS2Pro;

// One controller, same Windows session. Slot 0..63 belongs to the app, 64..127 to the game.
// An odd version guards an in-progress write. The game reads the newest complete sample.
sealed class GameFeed
{
    const string Name=@"Local\NS2Pro.Silksong.2069.v1";
    readonly MemoryMappedFile? area;
    readonly MemoryMappedViewAccessor? p;
    int sequence;
    bool active;
    public GameFeed()
    {
        try
        {
            area=MemoryMappedFile.CreateOrOpen(Name,128);
            p=area.CreateViewAccessor(0,128);
            sequence=p.ReadInt32(0)&~1;
            p.Write(4,0);p.Write(64,0);p.Write(72,0L);
        }
        catch(Exception ex){Local.Log("丝之歌适配未就绪 "+ex.Message);}
    }
    public void Send(Frame frame, Options settings)
    {
        if(p==null)return;
        p.Write(0,unchecked(++sequence));
        Thread.MemoryBarrier();
        p.Write(4,0x2069057e);
        p.Write(8,Environment.TickCount64);
        p.Write(16,(int)frame.Remap(settings));
        p.Write(20,frame.Left.X);p.Write(24,frame.Left.Y);
        p.Write(28,frame.Right.X);p.Write(32,frame.Right.Y);
        Thread.MemoryBarrier();
        p.Write(0,unchecked(++sequence));
    }
    public void Stop(){p?.Write(4,0);p?.Write(64,0);p?.Write(72,0L);p?.Write(80,0L);active=false;}
    public bool GameIsOpen=> p!=null && Environment.TickCount64-p.ReadInt64(72) is >=0 and <1200 && p.ReadInt64(72)>0;
    public byte[]? Rumble(int seq,int gain)
    {
        if(p==null)return null;
        bool live=GameIsOpen && Environment.TickCount64-p.ReadInt64(80) is >=0 and <5000;
        int motors=live?p.ReadInt32(64):0;
        if(motors==0&&!active)return null;
        active=motors!=0;
        return Protocol.Vibration(seq,(byte)motors,(byte)(motors>>8),gain);
    }
}
