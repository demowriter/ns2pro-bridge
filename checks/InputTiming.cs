using NS2Pro;

namespace NS2Pro;
static partial class UsbCheck
{
    internal record struct Reading(long At,uint Time,uint Tick,byte Id,ulong Motion);
    static async Task<List<Reading>> Capture(string path,CancellationToken stop)
    {
        using var fd=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,1,true);
        var data=new byte[64];
        var list=new List<Reading>(6000);
        try{
            while(!stop.IsCancellationRequested)
            {
                int n=await fd.ReadAsync(data.AsMemory(),stop);
                var at=Stopwatch.GetTimestamp();
                if(n<61)continue;
                list.Add(new(at,ReadUInt32LittleEndian(data.AsSpan(1)),ReadUInt32LittleEndian(data.AsSpan(43)),data[0],ReadUInt64LittleEndian(data.AsSpan(49))));
            }
        }
        catch(OperationCanceledException){}
        return list;
    }
    static string Percentiles(IEnumerable<double> source)
    {
        double[] a=source.Order().ToArray();
        if(a.Length==0)return "none";
        return $"n={a.Length} mean={a.Average():F3} p50={a[a.Length/2]:F3} p95={a[(int)(a.Length*.95)]:F3} p99={a[(int)(a.Length*.99)]:F3} max={a.Last():F3}";
    }
    static void Describe(string name,List<Reading> a)
    {
        if(a.Count<2){Console.WriteLine($"{name} {a.Count}");return;}
        long start=a[0].At;
        a.RemoveAll(x=>Stopwatch.GetElapsedTime(start,x.At).TotalMilliseconds<250);
        if(a.Count<2)return;
        double hz=(a.Count-1)/Stopwatch.GetElapsedTime(a[0].At,a[^1].At).TotalSeconds;
        Console.WriteLine($"{name} {hz:F2} Hz | "+string.Join(' ',a.GroupBy(x=>x.Id).Select(g=>$"ID{g.Key:X2}={g.Count()}"))+
           $" unique clock {a.Select(x=>x.Time).Distinct().Count()} IMU clock {a.Select(x=>x.Tick).Distinct().Count()} motion {a.Select(x=>x.Motion).Distinct().Count()}");
        Console.WriteLine("arrival ms "+Percentiles(a.Zip(a.Skip(1),(x,y)=>Stopwatch.GetElapsedTime(x.At,y.At).TotalMilliseconds)));
        Console.WriteLine("frame Δ "+string.Join(" ",a.Zip(a.Skip(1),(x,y)=>unchecked(y.Time-x.Time)).GroupBy(x=>x).OrderByDescending(x=>x.Count()).Take(6).Select(x=>$"{x.Key}x{x.Count()}")));
        Console.WriteLine("IMU Δ "+string.Join(" ",a.Zip(a.Skip(1),(x,y)=>unchecked(y.Tick-x.Tick)).GroupBy(x=>x).OrderByDescending(x=>x.Count()).Take(6).Select(x=>$"{x.Key}x{x.Count()}")));
    }
    public static async Task Watch()
    {
        var real=Physical();
        var virt=Interfaces(false).FirstOrDefault(p=>Root(p)?.EndsWith(@"\B2")==true);
        if(virt!=null)WakeVirtual();
        using var done=new CancellationTokenSource(6500);
        var a=real==null?Task.FromResult(new List<Reading>()):Capture(real,done.Token);
        var b=virt==null?Task.FromResult(new List<Reading>()):Capture(virt,done.Token);
        await Task.WhenAll(a,b);
        Describe("USB",a.Result);Describe("VIRTUAL",b.Result);
        // In the native source-paced profile the common report's IMU timestamp
        // contains the physical callback's QPC time modulo 2^32 microseconds.
        var relay=b.Result.Where(x=>x.Id==5&&x.Tick!=0).Select(x=>{
            uint readUs=unchecked((uint)(long)(x.At*(1000000.0/Stopwatch.Frequency)));
            return unchecked(readUs-x.Tick)/1000.0;
        }).ToArray();
        if(relay.Length>0)Console.WriteLine("callback -> virtual HID reader ms "+Percentiles(relay));
        if(a.Result.Count>0&&b.Result.Count>0){
            var known=a.Result.Where(x=>x.Id==5).GroupBy(x=>x.Motion&0xFFFFFFFFFFFFUL).Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.First().At);
            var differences=b.Result.Where(x=>x.Id==5).DistinctBy(x=>x.Motion&0xFFFFFFFFFFFFUL).Select(x=>known.TryGetValue(x.Motion&0xFFFFFFFFFFFFUL,out long ts)?Stopwatch.GetElapsedTime(ts,x.At).TotalMilliseconds:double.NaN).Where(x=>x is >=-2 and <25);
            Console.WriteLine("USB -> virtual, matched unique accelerometer triples ms "+Percentiles(differences));
        }
    }
}
