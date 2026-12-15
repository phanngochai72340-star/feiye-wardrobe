using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text;

namespace Feiye;

internal sealed class SessionState
{
    public bool Locked {get;set;}
    public bool Suspended {get;set;}
    public bool Blocked=>Locked||Suspended;
}

// 只有持有音乐互斥锁的 UI 线程能写入，所有参与窗口持有映射，不写入个人目录。
internal sealed class MusicClock : IDisposable
{
    readonly MemoryMappedFile map;
    readonly MemoryMappedViewAccessor data;
    public MusicClock(string channel){
        map=MemoryMappedFile.CreateOrOpen(channel,64);
        data=map.CreateViewAccessor();
    }
    static long Key(string file)=>BitConverter.ToInt64(SHA256.HashData(Encoding.UTF8.GetBytes(file)));
    public void Record(string file,double seconds){
        if(!double.IsFinite(seconds)||seconds<0)return;
        data.Write(0,0L);
        data.Write(8,seconds);
        data.Write(0,Key(file));
    }
    public double Read(string file){
        var key=Key(file);
        if(data.ReadInt64(0)!=key)return 0;
        double pos=data.ReadDouble(8);
        return data.ReadInt64(0)==key&&double.IsFinite(pos)&&pos>=0?pos:0;
    }
    public void Dispose(){data.Dispose();map.Dispose();}
}
