using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using System.Text;

namespace Twincheck {
public enum MatchMode { NameAndContent, Exact, NameSize, Name, Size }
public static class ModeRules {
    public static bool ChecksContent(this MatchMode mode) {
        return mode==MatchMode.NameAndContent || mode==MatchMode.Exact;
    }
}
public sealed class Options {
    public string[] Roots;
    public MatchMode Mode;
    public long Minimum;
    public bool Recursive = true, Hidden = true;
}
public static class Format {
    static readonly string[] Unit = {"B","KB","MB","GB","TB","PB","EB"};
    public static string Size(long value) {
        double n=value; int i=0;
        while(n>=1024 && i<Unit.Length-1) {n/=1024; i++;}
        return n.ToString(i==0 ? "N0":"#,0.##")+" "+Unit[i];
    }
    public static string Count(long n){return n.ToString("N0");}
    public static string Child(string dir,string name){return dir.EndsWith("\\") ? dir+name:dir+"\\"+name;}
    public static string Long(string p){return p.StartsWith(@"\\?\") ? p : p.StartsWith(@"\\") ? @"\\?\UNC\" + p.Substring(2) : @"\\?\" + p;}
}
public sealed class Entry {
    public string Dir;
    public string Name {get;set;}
    public long Size, Time;
    public string Full {get{return Format.Child(Dir,Name);}}
    public string Date {get{return DateTime.FromFileTimeUtc(Time).ToLocalTime().ToString("g");}}
    public string DisplaySize {get{return Format.Size(Size);}}
    public string Bytes {get{return Format.Count(Size)+" bytes";}}
}
public sealed class Match {
    public List<Entry> Items;
    public string Hash {get;set;}
    public bool DifferentNames {get;private set;}
    public string Title {get;private set;}
    public int Count {get {return Items.Count;}}
    public string HowMany {get{return Format.Count(Count);}}
    public long Size {get;private set;}
    public long Extra {get{return Hash==null?0:Size*(Count-1);}}
    public string DisplayExtra {get{return Hash==null?"—":Format.Size(Extra);}}
    public string DisplaySize {get;private set;}
    public string Subtitle {get;private set;}
    public Match(List<Entry> items,string digest) {
        Items=items; Hash=digest;
        items.Sort((a,b)=>{int d=StringComparer.OrdinalIgnoreCase.Compare(a.Dir,b.Dir);return d!=0?d:StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name);});
        Title=items[0].Name; Size=items.Max(f=>f.Size);
        long min=items.Min(f=>f.Size);
        DisplaySize=(min==Size?Format.Size(Size):"Varies");
        DifferentNames=items.Any(x=>x.Name!=Title);
        Subtitle=DifferentNames ? (digest==null?"Different file names":"Same content, different names") : items[0].Dir;
    }
}
public sealed class Issue {
    public string Path {get;set;}
    public string Why {get;set;}
}
public sealed class Result {
    public MatchMode Mode;
    public long Files, Bytes, Filtered, Hashed, Extra;
    public List<Match> Groups=new List<Match>();
    public List<Issue> Issues=new List<Issue>();
}
public sealed class ProgressInfo {
    public long Files; public int Groups, Issues;
    public string Stage, Path;
    public double Value;
}
internal static class Native {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    internal struct FindData {
        public uint Attr,CrL,CrH,AcL,AcH,WrL,WrH,Hi,Lo,Tag,Reserved;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=14)] public string Short;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Info {
        public uint Attr,CrL,CrH,AcL,AcH,WrL,WrH,Vol,Hi,Lo,Links,IndexHi,IndexLo;
        public string Identity {get{return Vol+"-"+IndexHi+"-"+IndexLo;}}
    }
    internal static long Combine(uint hi,uint lo){return ((long)hi<<32)|lo;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    internal static extern IntPtr FindFirstFileW(string path,out FindData data);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    internal static extern bool FindNextFileW(IntPtr h,out FindData data);
    [DllImport("kernel32.dll")] internal static extern bool FindClose(IntPtr h);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    internal static extern uint GetFileAttributesW(string path);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    internal static extern SafeFileHandle CreateFileW(string name,uint access,uint sharing,IntPtr sec,uint mode,uint flags,IntPtr temp);
    [DllImport("kernel32.dll",SetLastError=true)]internal static extern bool GetFileInformationByHandle(SafeFileHandle h,out Info data);
    [DllImport("msvcrt.dll",CallingConvention=CallingConvention.Cdecl)]
    internal static extern int memcmp(byte[] a,byte[] b,UIntPtr len);
    internal static bool Cloud(uint attr) {return (attr & (0x1000u|0x40000u|0x400000u))!=0;}
    internal static string Error(){return new Win32Exception(Marshal.GetLastWin32Error()).Message;}
}
public sealed class Scanner {
    readonly Options opt;
    readonly CancellationToken token;
    readonly Action<ProgressInfo> update;
    readonly Result result=new Result();
    readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    readonly byte[] a=new byte[1024*1024], b=new byte[1024*1024];
    long last=-500;
    double total,done;
    const string Changed="File changed during scan. Scan again.";
    public Scanner(Options options,CancellationToken cancellation,Action<ProgressInfo> callback){
        opt=options;token=cancellation;update=callback;result.Mode=opt.Mode;
    }
    void Report(string stage,string path,bool force=false) {
        if(update==null || (!force && clock.ElapsedMilliseconds-last<140))return;
        last=clock.ElapsedMilliseconds;
        update(new ProgressInfo { Files=result.Files, Groups=result.Groups.Count, Issues=result.Issues.Count,
            Stage=stage,Path=path, Value=total<=0?-1:Math.Min(100,100*done/total) });
    }
    void Skip(string p,string why){result.Issues.Add(new Issue{Path=p,Why=why});}
    public Result Run(){
        if(opt.Roots==null||opt.Roots.Length==0)throw new ArgumentException("Choose a folder first.");
        var files=new List<Entry>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var todo=new Stack<string>();
        foreach(string raw in opt.Roots){
            string root=Path.GetFullPath(raw);
            if(root.Length>3)root=root.TrimEnd('\\');
            todo.Push(root);
        }
        while(todo.Count>0){
            token.ThrowIfCancellationRequested();
            string dir=todo.Pop();
            if(!seen.Add(dir))continue;
            Report("Listing folders",dir);
            uint attr=Native.GetFileAttributesW(Format.Long(dir));
            if(attr==uint.MaxValue){Skip(dir,Native.Error());continue;}
            if(Native.Cloud(attr)){Skip(dir,"Offline or cloud-only folder");continue;}
            if((attr&1024)!=0) {
                Native.FindData test;
                IntPtr h0=Native.FindFirstFileW(Format.Long(dir),out test);
                if(h0==new IntPtr(-1)){Skip(dir,Native.Error());continue;}
                Native.FindClose(h0);
                if(!CloudTag(test.Tag)){Skip(dir,"Folder link or reparse point");continue;}
            }
            Native.FindData fd;
            IntPtr search=Native.FindFirstFileW(Format.Long(Format.Child(dir,"*")),out fd);
            if(search==new IntPtr(-1)){
                int err=Marshal.GetLastWin32Error();if(err!=2) Skip(dir,new Win32Exception(err).Message);continue;
            }
            try {
                do {
                    token.ThrowIfCancellationRequested();
                    string name=fd.Name;
                    if(name=="."||name=="..")continue;
                    bool folder=(fd.Attr&16)!=0;
                    if(folder&&!opt.Recursive)continue;
                    if(!opt.Hidden && (fd.Attr&6)!=0){result.Filtered++;continue;}
                    if(Native.Cloud(fd.Attr)){Skip(Format.Child(dir,name),"Offline or cloud-only item");continue;}
                    if((fd.Attr&1024)!=0 && !CloudTag(fd.Tag)){Skip(Format.Child(dir,name),"Link or reparse point");continue;}
                    if(folder){todo.Push(Format.Child(dir,name));continue;}
                    long length=Native.Combine(fd.Hi,fd.Lo);
                    if(length<opt.Minimum){result.Filtered++;continue;}
                    files.Add(new Entry{Dir=dir,Name=name,Size=length,Time=Native.Combine(fd.WrH,fd.WrL)});
                    result.Files++;result.Bytes+=length;
                    if((result.Files&1023)==0)Report("Listing files",dir);
                }while(Native.FindNextFileW(search,out fd));
                int e=Marshal.GetLastWin32Error();if(e!=18)Skip(dir,new Win32Exception(e).Message);
            } finally {Native.FindClose(search);}
        }
        Report("Finding candidates","Grouping by name and size",true);
        if(opt.Mode==MatchMode.NameAndContent) {
            Group(files,f=>f.Name+"\0"+f.Size,StringComparer.Ordinal);
        } else if(opt.Mode==MatchMode.Name || opt.Mode==MatchMode.NameSize) {
            Group(files,f=>opt.Mode==MatchMode.Name?f.Name:f.Name+"\0"+f.Size,StringComparer.OrdinalIgnoreCase);
        } else Group(files,f=>f.Size,EqualityComparer<long>.Default);
        token.ThrowIfCancellationRequested();
        return result;
    }
    static bool CloudTag(uint tag){return (tag&0xFFFF0FFFu)==0x9000001Au;}
    void Group<T>(List<Entry> files,Func<Entry,T> getKey,IEqualityComparer<T> cmp){
        var map=new Dictionary<T,List<Entry>>(cmp);
        foreach(var f in files){
            token.ThrowIfCancellationRequested();
            var k=getKey(f);List<Entry> list;
            if(!map.TryGetValue(k,out list))map[k]=list=new List<Entry>(1);
            list.Add(f);
        }
        files.Clear();
        var candidates=map.Values.Where(g=>g.Count>1).ToList();
        map.Clear();
        bool exact=opt.Mode.ChecksContent();
        total=candidates.Sum(g=>exact ? ((double)g[0].Size+1)*g.Count : (double)g.Count);
        Report(exact?"Computing SHA-256":"Checking file identities","Only groups with two or more files",true);
        foreach(var group in candidates){
            token.ThrowIfCancellationRequested();
            var ids=new HashSet<string>(StringComparer.Ordinal);
            var byHash=new Dictionary<string,List<Entry>>(StringComparer.Ordinal);
            foreach(var f in group) {
                token.ThrowIfCancellationRequested();
                double next=done+(exact?(double)f.Size+1:1);
                string path=f.Full;
                Report(exact?"Computing SHA-256":"Comparing properties",path);
                try {
                    Native.Info info;
                    using(var handle=Open(f,exact,out info)){
                        string id=info.Identity;
                        if((info.IndexHi!=0||info.IndexLo!=0) && ids.Contains(id)){
                            Skip(path,"Another path to the same file (hard link or overlapping source)"); continue;
                        }
                        string hash="";
                        if(exact){
                            using(var input=new FileStream(handle,FileAccess.Read,65536,false))
                            using(var sha=new SHA256Cng()){
                                int n;long read=0;
                                while((n=input.Read(a,0,a.Length))!=0){
                                    token.ThrowIfCancellationRequested();sha.TransformBlock(a,0,n,null,0);
                                    read+=n;done+=n;Report("Computing SHA-256",path);
                                }
                                if(read!=f.Size)throw new IOException(Changed);
                                sha.TransformFinalBlock(a,0,0);
                                hash=BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
                                result.Hashed++;
                            }
                        }
                        ids.Add(id);
                        List<Entry> same;
                        if(!byHash.TryGetValue(hash,out same))byHash[hash]=same=new List<Entry>();
                        same.Add(f);
                    }
                }catch(OperationCanceledException){throw;}
                catch(IOException e){Skip(path,e.Message);}
                catch(UnauthorizedAccessException e){Skip(path,e.Message);}
                finally{done=next;}
            }
            foreach(var pair in byHash)if(pair.Value.Count>1){
                if(exact)Verify(pair.Value,pair.Key);
                else Add(pair.Value,null);
            }
        }
    }
    static SafeFileHandle Open(Entry file,bool read,out Native.Info info){
        var h=Native.CreateFileW(Format.Long(file.Full),read?0x80000000u:0x80u,read?1u:7u,IntPtr.Zero,3,0x08000000u|0x00100000u,IntPtr.Zero);
        if(h.IsInvalid){string err=Native.Error();h.Dispose();throw new IOException(err);}
        try {
            if(!Native.GetFileInformationByHandle(h,out info))throw new IOException(Native.Error());
            if(Native.Cloud(info.Attr) || (info.Attr&16)!=0 || Native.Combine(info.Hi,info.Lo)!=file.Size ||
                Native.Combine(info.WrH,info.WrL)!=file.Time)throw new IOException(Changed);
            return h;
        }catch{h.Dispose();throw;}
    }
    void Add(List<Entry> group,string hash){
        var match=new Match(group,hash);
        result.Groups.Add(match); result.Extra+=match.Extra;
    }
    static int Fill(Stream s,byte[] buf,int length){
        int n=0,i;
        while(n<length&&(i=s.Read(buf,n,length-n))>0)n+=i;
        return n;
    }
    void Verify(List<Entry> files,string digest){
        int first=0;
        while(first<files.Count-1){
            token.ThrowIfCancellationRequested();
            Entry root=files[first++];
            var same=new List<Entry>{root};
            try {
                Native.Info baseInfo;
                using(var handle=Open(root,true,out baseInfo))
                using(var left=new FileStream(handle,FileAccess.Read,65536,false)){
                    for(int i=first;i<files.Count;i++){
                        token.ThrowIfCancellationRequested();
                        Entry cur=files[i];string name=cur.Full;
                        try {
                            Native.Info info;
                            using(var rightHandle=Open(cur,true,out info))
                            using(var right=new FileStream(rightHandle,FileAccess.Read,65536,false)){
                                left.Position=0;
                                long remaining=root.Size;
                                while(remaining>0){
                                    token.ThrowIfCancellationRequested();
                                    int n=(int)Math.Min(a.Length,remaining);
                                    if(Fill(left,a,n)!=n||Fill(right,b,n)!=n||Native.memcmp(a,b,(UIntPtr)(uint)n)!=0)
                                        throw new IOException("Byte comparison failed. Scan again.");
                                    remaining-=n;Report("Verifying bytes",name);
                                }
                                same.Add(cur);
                            }
                        }catch(IOException e){Skip(name,e.Message);}
                        catch(UnauthorizedAccessException e){Skip(name,e.Message);}
                    }
                }
                if(same.Count>1)Add(same,digest);
                return;
            }catch(IOException e){Skip(root.Full,e.Message);}
            catch(UnauthorizedAccessException e){Skip(root.Full,e.Message);}
        }
    }
}
}
