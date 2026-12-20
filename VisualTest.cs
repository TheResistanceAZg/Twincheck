using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading;
using Twincheck;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;
using System.Linq;
class UiTest {
static readonly string Screens=Directory.CreateDirectory("ui-check-"+Guid.NewGuid().ToString("N")).FullName;
static void Wait(int ms){
 var f=new DispatcherFrame();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};timer.Tick+=(s,e)=>{timer.Stop();f.Continue=false;};timer.Start();Dispatcher.PushFrame(f);
}
static void Require(bool test,string name){if(!test)throw new Exception(name);Console.WriteLine("PASS "+name);}
static TextBlock PathBlock(DependencyObject parent){
 var block=parent as TextBlock;
 if(block!=null && block.Name=="FullPathText")return block;
 for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
   var found=PathBlock(VisualTreeHelper.GetChild(parent,i));
   if(found!=null)return found;
 }
 return null;
}
static void CheckPaths(ListBox list,bool narrow){
 list.UpdateLayout();
 for(int i=0;i<list.Items.Count;i++){
   var row=list.ItemContainerGenerator.ContainerFromIndex(i);
   var entry=(Entry)list.Items[i];
   var block=PathBlock(row);
   var bounds=block.TransformToAncestor((Visual)Window.GetWindow(list).Content).TransformBounds(new Rect(block.RenderSize));
   Require(bounds.Bottom <= ((FrameworkElement)Window.GetWindow(list).Content).ActualHeight-33 && block.TransformToAncestor(list).TransformBounds(new Rect(block.RenderSize)).Bottom <= list.ActualHeight, "Path visible inside comparison pane");
   Require(block!=null && block.Text==Path.Combine(entry.Dir,entry.Name) &&
     block.TextTrimming==TextTrimming.None && block.TextWrapping==TextWrapping.Wrap &&
     block.ActualWidth<=list.ActualWidth && (!narrow || block.ActualHeight>24),
     "Complete path in row "+i+" at "+(int)list.ActualWidth+" px");
 }
}
static void Photo(Window w,string name) {
 w.UpdateLayout();Wait(100);
 var root=(FrameworkElement)w.Content;
 int width=(int)root.ActualWidth,height=(int)root.ActualHeight;
 Console.WriteLine(name+" "+width+" "+height);
 var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
 bmp.Render(root);
 var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
 using(var str=File.Create(Path.Combine(Screens,name+".png")))enc.Save(str);
}
[DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
static extern bool SHGetPathFromIDListW(IntPtr pidl,StringBuilder path);
static void ClickAll(App ui){
 var btn=ui.Get<Button>("OpenAll");
 Require(btn.IsVisible && btn.IsEnabled,"Bulk button available");
 btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 for(int i=0;i<100 && ui.Get<TextBlock>("OpenAllLabel").Text=="Stop opening";i++)Wait(50);
 Require(ui.Get<TextBlock>("OpenAllLabel").Text!="Stop opening","Shell worker finished");
}
static void CheckOpening(App ui,string tmp){
 var dirs=new[]{"Desktop","Backup 1","Backup 2"}.Select(n=>Directory.CreateDirectory(Path.Combine(tmp,n)).FullName).ToArray();
 var data=new List<Entry>();
 foreach(var dir in dirs){
   var f=new Entry{Dir=dir, Name="Solar Panel Proposal.pptx",Size=6, Time=DateTime.UtcNow.ToFileTimeUtc()};
   File.WriteAllText(f.Full,"sample");data.Add(f);
 }
 var calls=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
 // Exercise the native shell IDs and the button without opening Explorer on the test desktop.
 ui.ExplorerSelection=(folder,count,ids,flags)=>{
   var path=new StringBuilder(1024);
   if(!SHGetPathFromIDListW(folder,path)) throw new Exception("Invalid folder PIDL");
   if(flags!=0 || ids.Length!=count || ids.Any(x=>x==IntPtr.Zero||Marshal.ReadInt16(x)<=0))throw new Exception("Invalid child list");
   calls.Add(path.ToString(),(int)count);return 0;
 };
 ui.Get<ComboBox>("Mode").SelectedIndex=(int)MatchMode.NameAndContent;
 var result=new Result{Mode=MatchMode.NameAndContent,Files=3,Hashed=3,Extra=12};
 result.Groups.Add(new Match(data,new string('b',64)));
 ui.Present(result,TimeSpan.Zero);
 Wait(180);
 Require(ui.Get<TextBlock>("OpenAllLabel").Text=="Open all folders (3)","Three-folder label");
 ClickAll(ui);
 Require(calls.Count==3 && dirs.All(p=>calls[p]==1) && ui.Get<TextBlock>("FolderStatus").Text=="Opened 3 folders","One request per folder for three matching files");
 calls.Clear();
 var second=new Entry{Dir=dirs[0],Name="Proposal backup.pptx",Size=6,Time=DateTime.UtcNow.ToFileTimeUtc()};
 File.WriteAllText(second.Full,"sample");
 ui.Get<ComboBox>("Mode").SelectedIndex=(int)MatchMode.Exact;
 var batch=new Result{Mode=MatchMode.Exact,Files=4,Hashed=4,Extra=18};
 batch.Groups.Add(new Match(data.Concat(new[]{second}).ToList(),new string('b',64)));
 ui.Present(batch,TimeSpan.Zero); Wait(180);ClickAll(ui);
 Require(calls.Count==3 && calls[dirs[0]]==2,"Shared folder opens once with both files selected");
 calls.Clear();
 File.Delete(second.Full);
 File.Delete(data.First(f=>f.Dir==dirs[1]).Full);
 ClickAll(ui);
 Require(calls.Count==2 && calls[dirs[0]]==1 && ui.Get<TextBlock>("FolderStatus").Text.Contains("1 unavailable") && ui.Get<TextBlock>("FolderStatus").Text.Contains("1 file skipped"),"Missing files do not block remaining folders");
 calls.Clear();
 var single=new Result{Mode=MatchMode.Exact,Files=2,Hashed=2,Extra=6};
 File.WriteAllText(second.Full,"sample");
 single.Groups.Add(new Match(new List<Entry>{data.First(f=>f.Dir==dirs[0]),second},new string('b',64)));
 ui.Present(single,TimeSpan.Zero);Wait(180);
 Require(ui.Get<TextBlock>("OpenAllLabel").Text=="Open folder","Single folder label");
 ClickAll(ui);Require(calls.Count==1 && calls[dirs[0]]==2,"Single-folder group selects all copies");
}
[STAThread]static int Main(){
 try{
 var app=new Application();
 var ui=new App();var w=ui.w;
 w.ShowInTaskbar=false;w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=-10000;w.Top=-10000;
 w.ShowActivated=false; w.Show(); Wait(120);Photo(w,"start");
 string tmp=Directory.CreateDirectory("demo-"+Guid.NewGuid().ToString("N")).FullName;
 try{
   string src=Directory.CreateDirectory(tmp+"\\Documents").FullName;
   string dst=Directory.CreateDirectory(tmp+"\\Backup archive").FullName;
   var names=new[]{"Holiday photos.zip","Taxes 2025.pdf","Class notes.docx","Setup_123.exe","Logo design.png","Annual report - a very long file name exceeding the width of the list.zip","école.pdf","=sum(1,2).txt"};
   for(int i=0;i<names.Length;i++){
      byte[] data=new byte[1100000-i*110000];data[0]=123;
      File.WriteAllBytes(src+"\\"+names[i],data);File.WriteAllBytes(dst+"\\"+(i%2==0?"Copy of ":"")+names[i],data);
   }
   ui.AddPaths(new[]{src,dst});
   ui.Scan();
   for(int t=0;t<150&&!ui.Get<Button>("Export").IsEnabled;t++) Wait(100);
   Require(ui.Get<ComboBox>("Mode").SelectedIndex==0 && ui.Get<ListBox>("Groups").Items.Count==4 &&
      ui.Get<TextBlock>("Locations").Text.Contains("same name and content") && ui.Get<TextBlock>("Hash").Text.StartsWith("SHA-256"),"Strict default with checksum and name match");
   Photo(w,"strict");
   ui.Get<ComboBox>("Mode").SelectedIndex=(int)MatchMode.Exact;ui.Scan();
   for(int t=0;t<150&&!ui.Get<Button>("Export").IsEnabled;t++) Wait(100);
   Require(ui.Get<TextBlock>("Locations").Text.Contains("different names"),"Different names explicitly labeled");
   Photo(w,"scan");
   var groups=ui.Get<ListBox>("Groups");
   Require(groups.Items.Count==8 && ui.Get<ListBox>("Files").Items.Count==2,"Exact results and locations");
   CheckPaths(ui.Get<ListBox>("Files"),false);
   w.Width=1650;Wait(150);Photo(w,"wide");CheckPaths(ui.Get<ListBox>("Files"),false);
   ui.Get<TextBox>("Search").Text=((Match)groups.Items[0]).Hash.Substring(0,18);Wait(370);
   Require(groups.Items.Count==1,"Checksum lookup");
   ui.Get<TextBox>("Search").Clear();Wait(370);
   ui.Get<ComboBox>("Sort").SelectedIndex=3;
   Wait(250);Require(((Match)groups.Items[0]).Title.StartsWith("="),"Sorting");
   ui.Get<TextBox>("Search").Text="taxes";Wait(350);
   Require(groups.Items.Count==1,"Filter");
   ui.Get<TextBox>("Search").Clear();Wait(350);
   Require(groups.Items.Count==8,"Restore full list");
   w.Width=965;w.Height=620;Wait(140);Photo(w,"small");CheckPaths(ui.Get<ListBox>("Files"),true);
   ui.Get<ComboBox>("Mode").SelectedIndex=(int)MatchMode.NameSize;ui.Scan();
   for(int t=0;t<100&&!ui.Get<Button>("Export").IsEnabled;t++)Wait(100);
   Require(groups.Items.Count==4 && ui.Get<TextBlock>("Saving").Text=="—","Metadata results");
   Photo(w,"metadata");CheckPaths(ui.Get<ListBox>("Files"),true);
   CheckOpening(ui,tmp);
   ui.Get<TextBox>("MinSize").Text="3000000";ui.Scan();Wait(500);
   Require(ui.Get<TextBlock>("EmptyTitle").Text=="No files scanned","Empty scan");
 }finally{Directory.Delete(tmp,true);}
 w.Close();return 0;
 }catch(Exception ex){Console.WriteLine(ex.ToString());return 1;}
}
}

