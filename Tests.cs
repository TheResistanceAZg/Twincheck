using System;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Twincheck;
class Tests {
[DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool CreateHardLink(string link,string file,IntPtr sec);
[DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool SetFileAttributes(string file,uint attr);
static void Check(bool ok,string title){Console.WriteLine((ok?"PASS ":"FAIL ")+title);if(!ok)throw new Exception(title);}
static Result Run(Options opt){
    Result r=new Scanner(opt,CancellationToken.None,null).Run();
    foreach(var g in r.Groups)Console.WriteLine(g.Title+" "+g.Count+" "+g.DisplaySize+" "+g.Hash);
    foreach(var x in r.Issues)Console.WriteLine(x.Path+" "+x.Why);
    return r;
}
static void Main(){
    var root=Directory.CreateDirectory("samples-"+Guid.NewGuid().ToString("N").Substring(0,32)).FullName;
    try{
        string sub=Directory.CreateDirectory(root+"\\nested").FullName;
        File.WriteAllText(root+"\\same.txt","abcd");
        File.WriteAllText(sub+"\\SAME.txt","abcd");
        File.WriteAllText(root+"\\renamed.txt","abcd");
        File.WriteAllText(root+"\\other.txt","abce");
        File.WriteAllText(sub+"\\other.txt","12345");
        File.WriteAllText(root+"\\blank","");
        File.WriteAllText(sub+"\\empty","");
        var o=new Options{Roots=new[]{root,sub},Mode=MatchMode.Exact};
        var r=Run(o);
        Check(r.Groups.Count==2 && r.Extra==8 && r.Files==7 && r.Hashed==6 && r.Groups.Any(g=>g.Count==3 && g.Hash=="88d4266fd4e6338d13b845fcf289579d209c897823b9217da3e161936f031589"),"Exact, renamed, overlapping, empty, differing bytes & SHA-256");
        o.Mode=MatchMode.Name;Check(Run(o).Groups.Count==2,"Name");
        o.Mode=MatchMode.NameSize;Check(Run(o).Groups.Count==1,"Name + size");
        o.Mode=MatchMode.Size;Check(Run(o).Groups.Max(g=>g.Count)==4,"Size");
        o.Mode=MatchMode.Exact;o.Minimum=1;o.Roots=new[]{root};o.Recursive=false;
        Check(Run(o).Extra==4,"Minimum & top level only");
        o.Recursive=true;
        string link=root+"\\alias";bool linked=CreateHardLink(link,root+"\\same.txt",IntPtr.Zero);
        if(!linked)Console.WriteLine("SKIP Physical hard-link fixture unavailable");
        if(linked){r=Run(o);Check(r.Extra==8 && r.Issues.Count==1,"Hard link");File.Delete(link);}
        o.Roots=new[]{root,root.ToUpperInvariant()};
        r=Run(o);Check(r.Extra==8 && r.Issues.Any(x=>x.Why.Contains("same file")),"Duplicate identity via alternate path");
        o.Roots=new[]{root};
        using(var hold=new FileStream(root+"\\renamed.txt",FileMode.Open,FileAccess.Read,FileShare.None)){
            r=Run(o);Check(r.Issues.Count==1 && r.Extra==4,"Locked file");
        }
        string offline=root+"\\offline.txt";File.WriteAllText(offline,"abcd");
        if(SetFileAttributes(offline,0x1000)){
            r=Run(o);Check(r.Issues.Any(i=>i.Path==offline) && r.Extra==8,"Offline attribute");
            SetFileAttributes(offline,128);
        }
        var big=new byte[2100001];big[2100000]=127;
        File.WriteAllBytes(sub+"\\sample.bin",big); File.WriteAllBytes(root+"\\copy.bin",big);
        big[2100000]=0;File.WriteAllBytes(sub+"\\different.bin",big);
        o.Minimum=1000;Check(Run(o).Extra==2100001,"Large file, last byte different");
        var cancel=new CancellationTokenSource();bool ok=false;
        try{new Scanner(o,cancel.Token,p=>cancel.Cancel()).Run();}catch(OperationCanceledException){ok=true;}
        Check(ok,"Cancellation");
        var file=new Entry{Name="=test,\"ok\".txt",Size=123,Time=DateTime.UtcNow.ToFileTimeUtc(),Dir=root};
        var group=new Match(new System.Collections.Generic.List<Entry>{file,file},"digest");
        string csv=root+"\\export.csv";Csv.Save(csv,new[]{group},MatchMode.Exact);
        var lines=File.ReadAllLines(csv);
        Check(lines.Length==3 && lines[1].Contains("'=test,\"\"ok\"\".txt") && lines[1].EndsWith(",123")&&lines[2].EndsWith(","),"CSV escaping and totals");
        bool collision=false;
        try{Csv.Save(csv,new[]{group},MatchMode.Exact);}catch(IOException){collision=true;}
        Check(collision,"No CSV overwrite");
        Csv.Errors(root+"\\skips.csv",new System.Collections.Generic.List<Issue>{new Issue{Path=csv,Why="Offline"}});
        Check(File.ReadAllLines(root+"\\skips.csv").Length==2,"Skipped item CSV");
        var screen=Directory.CreateDirectory(root+"\\frames").FullName;
        var mirror=Directory.CreateDirectory(screen+"\\backup").FullName;
        for(int k=85;k<=103;k++)File.WriteAllText(screen+"\\Role3-"+k+".bmp","frame");
        var strict=new Options{Roots=new[]{screen}};
        Check(strict.Mode==MatchMode.NameAndContent && Run(strict).Groups.Count==0,"Default excludes 19 identical numbered screenshots");
        strict.Mode=MatchMode.Exact;
        var any=Run(strict);
        Check(any.Groups.Count==1 && any.Groups[0].Count==19 && any.Groups[0].DifferentNames,"Any-name mode reports repeated frames");
        File.WriteAllText(mirror+"\\Role3-100.bmp","frame");
        File.WriteAllText(mirror+"\\Role3-101.bmp","other");
        File.WriteAllText(mirror+"\\Role3-102.bmp","longer");
        File.WriteAllText(mirror+"\\ROLE3-103.BMP","frame");
        File.WriteAllText(mirror+"\\Role3-99.png","frame");
        strict.Mode=MatchMode.NameAndContent;
        var checkedFiles=Run(strict);
        Check(checkedFiles.Groups.Count==1 && checkedFiles.Groups[0].Title=="Role3-100.bmp" &&
            checkedFiles.Groups[0].Hash.Length==64 && checkedFiles.Groups[0].Count==2 &&
            checkedFiles.Hashed==4 && checkedFiles.Extra==5,"Strict requires identical name, case, extension, length and bytes");
        var many=Directory.CreateDirectory(root+"\\many").FullName;
        var hidden=many+"\\hidden.txt";File.WriteAllText(hidden,"a");
        File.SetAttributes(hidden,FileAttributes.Hidden);
        o.Minimum=0;o.Hidden=false;o.Roots=new[]{many};
        r=Run(o);Check(r.Filtered==1 && r.Files==0,"Hidden option");
        File.SetAttributes(hidden,FileAttributes.Normal);File.Delete(hidden);
        for(int i=0;i<1024;i++){
            var bytes=BitConverter.GetBytes(i);
            File.WriteAllBytes(many+"\\a-"+i,bytes);File.WriteAllBytes(many+"\\b-"+i,bytes);
        }
        r=new Scanner(o,CancellationToken.None,null).Run();
        Check(r.Groups.Count==1024 && r.Hashed==2048 && r.Files==2048 && r.Extra==4096 && r.Issues.Count==0,"2,048 equal-size files, 1,024 exact groups");
        Csv.Save(root+"\\many.csv",r.Groups,MatchMode.Exact);
        Check(File.ReadAllLines(root+"\\many.csv").Length==2049,"Large report row count");
    } finally {Directory.Delete(root,true);}
}
}
