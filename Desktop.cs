using System;
using System.Linq;
using System.Text;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Twincheck {
internal static class Folders {
    [ComImport,Guid("d57c7288-d4ad-4768-be02-9d969532d960"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOpenDialog {
        [PreserveSig]int Show(IntPtr owner);
        void SetFileTypes();void SetFileTypeIndex();void GetFileTypeIndex();void Advise();void Unadvise();
        void SetOptions(uint flags);void GetOptions(out uint flags);
        void SetDefaultFolder();void SetFolder();void GetFolder();void GetCurrentSelection();void SetFileName();void GetFileName();
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string title);
        void SetFileNameLabel();void GetResult();void AddPlace();void SetDefaultExtension();void Close();void SetClientGuid();void ClearClientData();void SetFilter();
        void GetResults(out IShellItemArray items);void GetSelectedItems();
    }
    [ComImport,Guid("b63ea76d-1f85-456f-a19c-48159efa858b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemArray {
        void BindToHandler();void GetPropertyStore();void GetPropertyDescriptionList();void GetAttributes();
        void GetCount(out uint count);void GetItemAt(uint i,out IShellItem item);void EnumItems();
    }
    [ComImport,Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem {
        void BindToHandler();void GetParent();
        void GetDisplayName(uint type,[MarshalAs(UnmanagedType.LPWStr)]out string name);
        void GetAttributes();void Compare();
    }
    public static List<string> Pick(Window w) {
        var list=new List<string>();
        var d=(IFileOpenDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("dc1c5a9c-e88a-4dde-a5a1-60f82a20aef7")));
        try{
            uint flags;d.GetOptions(out flags);
            d.SetOptions(flags|0x20u|0x40u|0x200u|0x800u|0x02000000u);
            d.SetTitle("Choose folders or drives to compare");d.SetOkButtonLabel("Add folders");
            int hr=d.Show(new WindowInteropHelper(w).Handle);
            if(hr==unchecked((int)0x800704C7))return list;
            Marshal.ThrowExceptionForHR(hr);
            IShellItemArray arr;d.GetResults(out arr);
            try {
                uint count;arr.GetCount(out count);
                for(uint i=0;i<count;i++){
                    IShellItem item;arr.GetItemAt(i,out item);
                    try{string path;item.GetDisplayName(0x80058000,out path);list.Add(path);}
                    finally{Marshal.ReleaseComObject(item);}
                }
            }finally{Marshal.ReleaseComObject(arr);}
        }finally{Marshal.ReleaseComObject(d);}
        return list;
    }
    public static void Reveal(string path){
        if(Native.GetFileAttributesW(Format.Long(path))==uint.MaxValue)throw new IOException("That file is no longer available. Scan again to refresh the results.");
        var p=new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+path+"\"");
        p.UseShellExecute=false;
        using(var proc=System.Diagnostics.Process.Start(p)){}
    }
}
public static class Csv {
    static string Cell(string value) {
        string s=value??"";
        if(s.TrimStart().Length>0 && "=+-@".IndexOf(s.TrimStart()[0])>=0)s="'"+s;
        return "\""+s.Replace("\"","\"\"")+"\"";
    }
    static void Write(string dest,Action<StreamWriter> body){
        string temp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var output=new StreamWriter(new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(true)))body(output);
            File.Move(temp,dest);
        } finally {if(File.Exists(temp))File.Delete(temp);}
    }
    public static void Save(string dest, IList<Match> groups,MatchMode mode) {
        Write(dest,w=>{
            w.WriteLine("Group,Comparison,Byte verified,File count,Name,Full path,Bytes,Modified UTC,SHA-256,Group extra bytes (once)");
            int index=0;
            foreach(var m in groups){
                index++;bool first=true;
                foreach(var f in m.Items){
                    w.WriteLine(string.Join(",",index.ToString(),mode.ToString(),m.Hash==null?"No":"Yes",m.Count.ToString(),Cell(f.Name),Cell(f.Full),f.Size.ToString(),Cell(DateTime.FromFileTimeUtc(f.Time).ToString("o")),Cell(m.Hash),first&&m.Hash!=null?m.Extra.ToString():""));
                    first=false;
                }
            }
        });
    }
    public static void Errors(string dest,List<Issue> issues) {
        Write(dest,w=>{w.WriteLine("Path,Reason");foreach(var i in issues)w.WriteLine(Cell(i.Path)+","+Cell(i.Why));});
    }
}
public class FolderItem {
    public string Full {get;set;}
    public string ShortPath {get{return Full.Length<=26?Full:Full.Substring(0,9)+"..."+Full.Substring(Full.Length-14);}}
    public string Name {get { string n=Path.GetFileName(Full);return string.IsNullOrEmpty(n)?Full:n; }}
}
}
