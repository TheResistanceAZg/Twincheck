using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading;
using Twincheck;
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
   ui.Get<TextBox>("MinSize").Text="3000000";ui.Scan();Wait(500);
   Require(ui.Get<TextBlock>("EmptyTitle").Text=="No files scanned","Empty scan");
 }finally{Directory.Delete(tmp,true);}
 w.Close();return 0;
 }catch(Exception ex){Console.WriteLine(ex.ToString());return 1;}
}
}
