using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly:AssemblyTitle("Twincheck")]
[assembly:AssemblyDescription("Local duplicate file finder for Windows")]
[assembly:AssemblyProduct("Twincheck")]
[assembly:AssemblyVersion("1.3.0.0")]
[assembly:AssemblyFileVersion("1.3.0.0")]
namespace Twincheck {
class App {
    internal Window w;
    internal T Get<T>(string name) where T:FrameworkElement {return (T)w.FindName(name);}
    Button Btn(string s){return Get<Button>(s);}
    ComboBox Drop(string s){return Get<ComboBox>(s);}
    TextBlock Txt(string s){return Get<TextBlock>(s);}
    ListBox groups,files,roots;
    TextBox search;
    ObservableCollection<FolderItem> folders=new ObservableCollection<FolderItem>();
    List<Match> view=new List<Match>();
    CancellationTokenSource stop,filter;
    Result result;
    DispatcherTimer debounce;
    bool busy,configuring;
    internal Folders.ShowSelection ExplorerSelection=Folders.SHOpenFolderAndSelectItems;
    List<IGrouping<string,Entry>> locations;
    CancellationTokenSource opening;
    static readonly string[] Hints={
        "Match the full file name, including case and extension, then verify every byte.",
        "Ignore file names. Renamed copies and repeated screenshots can match.",
        "Match names and byte counts. Contents may differ.",
        "Match names including extensions, ignoring case. Contents may differ.",
        "Match byte counts only. Equal sizes do not prove identical content."};
    const string Ready="Ready  ·  Scans run locally. No files are moved or deleted.";
    [STAThread] static void Main(string[] args){
        try{var app=new Application();var ui=new App();ui.AddPaths(args);app.Run(ui.w);}
        catch(Exception e){MessageBox.Show(e.GetBaseException().Message,"Twincheck",MessageBoxButton.OK,MessageBoxImage.Error);}
    }
    internal App(){
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))w=(Window)XamlReader.Load(stream);
        var wa=SystemParameters.WorkArea;
        w.MinWidth=Math.Min(w.MinWidth,wa.Width);w.MinHeight=Math.Min(w.MinHeight,wa.Height);
        w.Width=Math.Min(wa.Width,w.Width);w.Height=Math.Min(wa.Height,w.Height);
        if(wa.Width<960 || wa.Height<610){
            var original=(UIElement)w.Content;w.Content=null;
            var scroll=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            ((FrameworkElement)original).MinWidth=940;((FrameworkElement)original).MinHeight=600;
            scroll.Content=original;w.Content=scroll;
        }
        w.SizeChanged+=(s,e)=>Compact();
        Compact();
        roots=Get<ListBox>("Roots");roots.ItemsSource=folders;
        groups=Get<ListBox>("Groups");files=Get<ListBox>("Files");search=Get<TextBox>("Search");
        debounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(180)};
        debounce.Tick+=(s,e)=>{debounce.Stop();ApplyFilter();};
        Btn("Add").Click+=(s,e)=>Choose();
        Btn("MainAction").Click+=(s,e)=>{if(folders.Count==0)Choose();else Scan();};
        Btn("Clear").Click+=(s,e)=>{folders.Clear();Reset();};
        Btn("Scan").Click+=(s,e)=>{if(busy)Cancel();else Scan();};
        Btn("Help").Click+=(s,e)=>Help();
        Btn("CopyHash").Click+=(s,e)=>{var m=groups.SelectedItem as Match;if(m!=null && m.Hash!=null)Copy(m.Hash);};
        Btn("OpenAll").Click+=(s,e)=>OpenLocations();
        Btn("CopyPath").Click+=(s,e)=>CopyPaths();
        Btn("Export").Click+=(s,e)=>Save(false);
        Btn("Skipped").Click+=(s,e)=>ShowIssues();
        Btn("ResetSearch").Click+=(s,e)=>{search.Clear();search.Focus();};
        w.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler(HandleRow));
        w.PreviewDragOver+=(s,e)=>{e.Effects=!busy&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        w.PreviewDrop+=(s,e)=>{if(!busy&&e.Data.GetDataPresent(DataFormats.FileDrop))AddPaths((string[])e.Data.GetData(DataFormats.FileDrop));e.Handled=true;};
        w.Closing+=(s,e)=>{Cancel();StopFiltering();if(opening!=null)opening.Cancel();};
        w.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape&&busy){Cancel();e.Handled=true;}
            else if(Keyboard.Modifiers==ModifierKeys.Control){
                if(e.Key==Key.O&&!busy){Choose();e.Handled=true;}
                else if(e.Key==Key.F&&search.IsVisible){search.Focus();search.SelectAll();e.Handled=true;}
                else if(e.Key==Key.C&&files.IsKeyboardFocusWithin){CopyPaths();e.Handled=true;}
            }
        };
        roots.KeyDown+=(s,e)=>{if(!busy&&e.Key==Key.Delete&&roots.SelectedIndex>=0){folders.RemoveAt(roots.SelectedIndex);Reset();}};
        files.MouseDoubleClick+=(s,e)=>{var original=e.OriginalSource as DependencyObject;if(original==null)return;
            var container=ItemsControl.ContainerFromElement(files,original) as ListBoxItem;
            if(container!=null && !(Mouse.DirectlyOver is Button))Reveal(container.DataContext as Entry);
        };
        files.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){Reveal(files.SelectedItem as Entry);e.Handled=true;}};
        groups.SelectionChanged+=(s,e)=>Details();
        files.SelectionChanged+=(s,e)=>Btn("CopyPath").IsEnabled=files.SelectedItems.Count>0;
        Drop("Mode").SelectionChanged+=(s,e)=>Reset();
        Drop("Units").SelectionChanged+=(s,e)=>Reset();
        Get<TextBox>("MinSize").TextChanged+=(s,e)=>Reset();
        foreach(var name in new[]{"Recursive","HiddenFiles"})Get<CheckBox>(name).Click+=(s,e)=>Reset();
        Drop("Sort").SelectionChanged+=(s,e)=>{if(!configuring&&result!=null)ApplyFilter();};
        search.TextChanged+=(s,e)=>{
            Show("Placeholder",search.Text.Length==0);Show("ResetSearch",search.Text.Length!=0);
            if(!configuring&&result!=null){StopFiltering();Btn("Export").IsEnabled=false;debounce.Start();}
        };
        Reset();
    }
    void Compact(){
        bool small=(w.ActualHeight>0?w.ActualHeight:w.Height)<710;
        ((RowDefinition)w.FindName("TopRow")).Height=new GridLength(small?53:70);
        ((RowDefinition)w.FindName("BottomRow")).Height=new GridLength(small?33:42);
        ((RowDefinition)w.FindName("StatsRow")).Height=new GridLength(small?70:94);
        Get<Border>("Sidebar").Padding=new Thickness(21,small?7:16,21,small?10:18);
        Get<Border>("Divide").Margin=small?new Thickness(0,5,0,6):new Thickness(0,13,0,15);
        Btn("Add").Margin=small?new Thickness(0,4,0,5):new Thickness(0,11,0,9);
        Btn("Scan").Margin=new Thickness(0,small?9:18,0,0);
        Txt("ModeHint").Margin=small?new Thickness(0,4,0,4):new Thickness(0,7,0,12);
    }
    void HandleRow(object s,RoutedEventArgs e){
        var b=e.OriginalSource as Button;if(b==null)return;
        if((string)b.Tag=="remove"&&!busy){folders.Remove((FolderItem)b.DataContext);Reset();}
        if((string)b.Tag=="show")Reveal(b.DataContext as Entry);
    }
    void Info(string msg){MessageBox.Show(w,msg,"Twincheck",MessageBoxButton.OK,MessageBoxImage.Information);}
    void Help(){
        Info("1. Add folders or whole drives with Ctrl+O, or drop folders into the window. The scan checks both within and across them.\n\n2. Same name + exact content requires matching file names, including capitalization and extensions. Exact content (any name) also finds renamed copies. Both check size, SHA-256 and every byte. Other modes only compare properties.\n\n3. Select a group and click Open all folders to reveal its files in Explorer, once per folder. Double-click one file to reveal it separately. Ctrl+C copies selected paths. Ctrl+F searches. Export CSV saves all files in the visible groups.\n\nSavings count extra logical bytes after keeping one copy. Disk allocation may differ. Review backups and app dependencies before making changes in Explorer.\n\nLinks, cloud-only files and unreadable items may be skipped. Review the skipped list after scanning. Escape stops a scan. Twincheck never deletes files.");
    }
    void Reveal(Entry f){if(f!=null)try{Folders.Reveal(f.Full);}catch(Exception ex){Info(ex.Message);}}
    void Copy(string value){try{Clipboard.SetText(value);Txt("Status").Text="Copied to the clipboard.";}catch(Exception ex){Info(ex.Message);}}
    void CopyPaths(){if(files.SelectedItems.Count>0)Copy(string.Join(Environment.NewLine,files.SelectedItems.Cast<Entry>().Select(x=>x.Full)));}
    void Choose(){try{AddPaths(Folders.Pick(w));}catch(Exception ex){Info("Could not open the folder picker. Drag a folder into the window instead.\n\n"+ex.Message);}}
    internal void AddPaths(IEnumerable<string> paths){
        int rejected=0,old=folders.Count;
        foreach(var original in paths){
            try{
                string p=Path.GetFullPath(original);
                if(p.Length>3)p=p.TrimEnd('\\');
                uint a=Native.GetFileAttributesW(Format.Long(p));
                if(a==uint.MaxValue||(a&16)==0){rejected++;continue;}
                if(!folders.Any(x=>x.Full==p))folders.Add(new FolderItem{Full=p});
            }catch{rejected++;}
        }
        if(old!=folders.Count)Reset();
        if(rejected>0)Txt("Status").Text="Add accessible folders or drives. Individual files and unavailable paths were ignored.";
    }
    void Show(string key,bool yes){Get<FrameworkElement>(key).Visibility=yes?Visibility.Visible:Visibility.Collapsed;}
    MatchMode SelectedMode {get{return (MatchMode)Drop("Mode").SelectedIndex;}}
    void SetStats(long count,int n,long extra){
        bool exact=SelectedMode.ChecksContent();
        Txt("GroupCaption").Text=exact?"Duplicate groups":"Possible groups";
        Txt("FileCount").Text=Format.Count(count);
        Txt("GroupCount").Text=Format.Count(n);
        Txt("Saving").Text=exact && !busy?Format.Size(extra):"—";
    }
    void StopFiltering(){debounce.Stop();if(filter!=null){filter.Cancel();filter=null;}}
    void Reset(){
        if(busy)return;
        if(opening!=null)opening.Cancel();
        StopFiltering();result=null;view=new List<Match>();groups.ItemsSource=null;files.ItemsSource=null;
        configuring=true;search.Clear();
        bool exact=SelectedMode.ChecksContent();
        ((ComboBoxItem)Drop("Sort").Items[0]).IsEnabled=exact;
        Drop("Sort").SelectedIndex=exact?0:1;configuring=false;
        Txt("ModeHint").Text=Hints[Drop("Mode").SelectedIndex];
        Get<Grid>("Settings").IsEnabled=true;
        int n=folders.Count;
        bool any=n>0;
        Txt("FolderTitle").Text=any?"Scan folders ("+n+")":"Scan folders";
        Show("Clear",any);Show("DropTip",!any);
        Show("Results",false);Show("Empty",true);Show("Skipped",false);Show("Progress",false);
        Txt("EmptyTitle").Text=any?"Ready to compare":"Find duplicate files";
        Txt("EmptyText").Text=!any?"Choose folders or drop them here. Select a comparison mode on the left to control which files match.":
            (SelectedMode==MatchMode.NameAndContent?"Only files with the same name, extension, size and contents will match. Numbered screenshots stay separate.":
            exact?"Files with identical contents will match even when their names differ.":"This mode finds possible matches using file properties only.");
        Txt("Current").Text="";Show("MainAction",true);Btn("MainAction").Content=any?"Start scan":"Choose folders";
        Btn("Export").IsEnabled=false;Btn("Scan").IsEnabled=any;
        Txt("ScanLabel").Text="Start scan";Txt("ScanIcon").Text="\uE721";Txt("Status").Text=Ready;Txt("Status").ToolTip=null;SetStats(0,0,0);
    }
    void Cancel(){
        if(stop!=null){stop.Cancel();Btn("Scan").IsEnabled=false;Txt("Status").Text="Stopping scan…";}
    }
    void OnProgress(ProgressInfo p){
        if(!busy||stop==null||stop.IsCancellationRequested)return;
        Txt("EmptyTitle").Text=p.Stage;
        Txt("Current").Text=p.Path;
        var bar=Get<ProgressBar>("Progress");
        bar.IsIndeterminate=p.Value<0;
        if(!bar.IsIndeterminate)bar.Value=p.Value;
        Txt("EmptyText").Text=p.Value<0?"Checking folders and reading file properties.":(p.Stage=="Verifying bytes"?"Checking every byte of matching files.":Math.Floor(p.Value)+"% of candidate "+(SelectedMode.ChecksContent()?"data hashed":"files checked"));
        SetStats(p.Files,p.Groups,0);
        Txt("Status").Text="Scanning locally   ·   "+Format.Count(p.Issues)+" skipped   ·   Press Esc to stop";
    }
    internal async void Scan(){
        if(busy||folders.Count==0)return;
        decimal n;int unit=Drop("Units").SelectedIndex;
        if(!decimal.TryParse(Get<TextBox>("MinSize").Text,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingWhite|NumberStyles.AllowTrailingWhite,CultureInfo.CurrentCulture,out n)||n<0||n>long.MaxValue/(decimal)(1L<<(10*unit))){
            Info("Enter a valid minimum size, such as 0 or 10.");return;
        }
        var options=new Options{Roots=folders.Select(x=>x.Full).ToArray(),Minimum=(long)Math.Ceiling(n*(1L<<(10*unit))),Mode=SelectedMode,Recursive=Get<CheckBox>("Recursive").IsChecked==true,Hidden=Get<CheckBox>("HiddenFiles").IsChecked==true};
        Reset();busy=true;stop=new CancellationTokenSource();var local=stop;
        Get<Grid>("Settings").IsEnabled=false;Show("MainAction",false);Show("Progress",true);
        Txt("ScanLabel").Text="Stop scan";Txt("ScanIcon").Text="\uE711";
        OnProgress(new ProgressInfo{Stage="Starting scan",Path="",Value=-1});
        var progress=new Progress<ProgressInfo>(p=>{if(local==stop)OnProgress(p);});
        var watch=System.Diagnostics.Stopwatch.StartNew();
        try{
            var r=await Task.Run(()=>new Scanner(options,local.Token,((IProgress<ProgressInfo>)progress).Report).Run());
            local.Token.ThrowIfCancellationRequested();
            busy=false;Reset();Present(r,watch.Elapsed);
        }catch(OperationCanceledException){busy=false;Reset();Txt("Status").Text="Scan stopped. No files were changed.";}
        catch(Exception e){busy=false;Reset();Info("Could not complete the scan.\n\n"+e.GetBaseException().Message);}
        finally{local.Dispose();stop=null;}
    }
    internal void Present(Result r,TimeSpan time){
        result=r;
        SetStats(r.Files,r.Groups.Count,r.Extra);
        bool matches=r.Groups.Count>0;
        Show("Empty",!matches);Show("Results",matches);
        Txt("ScanLabel").Text="Scan again";Btn("MainAction").Content="Scan again";
        Show("Skipped",r.Issues.Count>0);Btn("Skipped").Content=Format.Count(r.Issues.Count)+" skipped  ›";
        Txt("Status").Text="Finished in "+(time.TotalSeconds<1?"<1 s":time.ToString(@"hh\:mm\:ss"))+"   ·   "+Format.Size(r.Bytes)+" included   ·   "+Format.Count(r.Filtered)+" filtered   ·   "+(r.Mode.ChecksContent()?Format.Count(r.Hashed)+" hashed":"Metadata only — contents unverified");
        Txt("Status").ToolTip=Txt("Status").Text;
        if(!matches){
            Txt("EmptyTitle").Text=r.Files==0?"No files scanned":(r.Mode.ChecksContent()?"No duplicates found":"No matching files");
            Txt("EmptyText").Text=r.Files==0?"Check folder access and the minimum size, then scan again.":"No groups matched in the files checked. Try a different set of folders or comparison mode.";
            if(r.Issues.Count>0)Txt("EmptyText").Text+=" Review skipped items below.";
        }else ApplyFilter();
    }
    internal async void ApplyFilter(){
        if(result==null)return;
        StopFiltering();
        var source=filter=new CancellationTokenSource();
        var r=result;var token=source.Token;
        string query=search.Text.Trim();
        int order=Drop("Sort").SelectedIndex;
        Btn("Export").IsEnabled=false;
        try{
            var data=await Task.Run(()=>{
                IEnumerable<Match> list=r.Groups;
                if(query.Length>0)list=list.Where(m=>{
                    token.ThrowIfCancellationRequested();
                    return (m.Hash!=null&&m.Hash.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)||m.Items.Any(x=>x.Full.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0);
                });
                return list.OrderByDescending(m=>order==0?m.Extra:order==1?m.Size:order==2?m.Count:0L).ThenBy(m=>m.Title,StringComparer.CurrentCultureIgnoreCase).ToList();
            },token);
            if(token.IsCancellationRequested||source!=filter)return;
            view=data;groups.ItemsSource=view;
            Txt("ListTitle").Text=(r.Mode.ChecksContent()?"Verified":"Possible matches")+"  ·  "+Format.Count(view.Count);
            Show("NoHits",view.Count==0);Btn("Export").IsEnabled=view.Count>0;
            Btn("Export").ToolTip="Export all files in the "+Format.Count(view.Count)+" visible groups";
            if(view.Count>0){groups.SelectedIndex=0;groups.ScrollIntoView(view[0]);}else Details();
        }catch(OperationCanceledException){}
        finally{if(source==filter)filter=null;source.Dispose();}
    }
    void RefreshOpenButton(){
        if(locations==null)return;
        bool running=opening!=null;
        string label=running?"Stop opening":locations.Count==1?"Open folder":"Open all folders ("+Format.Count(locations.Count)+")";
        Txt("OpenAllLabel").Text=label;
        Btn("OpenAll").ToolTip=running?"Stop opening additional folders":"Show every file in this group in Explorer, once per folder";
        System.Windows.Automation.AutomationProperties.SetName(Btn("OpenAll"),label);
    }
    async void OpenLocations(){
        if(opening!=null){opening.Cancel();return;}
        var batch=locations;
        if(batch==null||batch.Count==0)return;
        if(batch.Count>10 && MessageBox.Show(w,"Open "+Format.Count(batch.Count)+" folders in File Explorer? This may open many windows.",
            "Twincheck",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        var cancel=opening=new CancellationTokenSource();
        RefreshOpenButton();
        Txt("FolderStatus").Text="Opening in File Explorer…";
        var completed=new TaskCompletionSource<bool>();
        int opened=0,missing=0;
        var failed=new List<string>();
        var progress=new Progress<int>(count=>{
            if(opening==cancel && batch==locations)Txt("FolderStatus").Text="Opening "+Format.Count(count)+" of "+Format.Count(batch.Count)+"…";
        });
        var worker=new Thread(()=>{
            try{
                // Shell APIs require COM initialization on the calling thread.
                int hr=CoInitializeEx(IntPtr.Zero,2);
                Marshal.ThrowExceptionForHR(hr);
                try{
                    foreach(var group in batch){
                        if(cancel.IsCancellationRequested)break;
                        ((IProgress<int>)progress).Report(opened+failed.Count+1);
                        try{
                            missing+=Folders.RevealLocation(group,ExplorerSelection);
                            opened++;
                        }catch(Exception e){failed.Add(group.Key+" — "+e.Message);}
                        if(batch.Count>10 && cancel.Token.WaitHandle.WaitOne(130))break;
                    }
                }finally{CoUninitialize();}
                completed.SetResult(true);
            }catch(Exception e){completed.SetException(e);}
        });
        try{
            worker.IsBackground=true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            await completed.Task;
            if(batch==locations){
                string summary=(cancel.IsCancellationRequested?"Stopped. ":"")+"Opened "+Format.Count(opened)+(opened==1?" folder":" folders");
                if(failed.Count>0)summary+=" · "+Format.Count(failed.Count)+" unavailable";
                if(missing>0)summary+=" · "+Format.Count(missing)+(missing==1?" file skipped":" files skipped");
                Txt("FolderStatus").Text=summary;
                Txt("FolderStatus").ToolTip=failed.Count==0?summary:string.Join("\n",failed.Take(10));
            }
        }catch(Exception e){if(w.IsVisible)Info("Could not open the folders. "+e.Message);}
        finally{opening=null;cancel.Dispose();RefreshOpenButton();}
    }
    [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved,uint flags);
    [DllImport("ole32.dll")] static extern void CoUninitialize();
    void Details(){
        var m=groups.SelectedItem as Match;
        bool has=m!=null;
        locations=has?Folders.Locations(m):null;
        Show("AllLocations",has);
        Txt("FolderStatus").Text="";
        Txt("FolderStatus").ToolTip=null;
        RefreshOpenButton();
        Show("CopyHash",has&&m.Hash!=null);Show("CopyPath",has);
        Txt("Locations").Text=!has?"":m.HowMany+(m.Hash==null?" possible matches":m.DifferentNames?" files · same content, different names":" files · same name and content");
        Txt("Hash").Text=!has?"":m.Hash==null?"Contents unverified. Choose a content mode to check every byte.":"SHA-256  "+m.Hash;
        Txt("Hash").ToolTip=Txt("Hash").Text;
        files.ItemsSource=has?m.Items:null;
        if(has){files.SelectedIndex=0;files.ScrollIntoView(m.Items[0]);}
    }
    async void Save(bool errors){
        if(result==null)return;
        var dialog=new SaveFileDialog{Title="Save CSV report",Filter="CSV report (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="Twincheck-"+(errors?"skipped":"results")+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv",OverwritePrompt=false};
        if(dialog.ShowDialog(w)!=true)return;
        var list=view;var report=result;
        string path=dialog.FileName;
        if(!path.EndsWith(".csv",StringComparison.OrdinalIgnoreCase)){Info("Choose a file with the .csv extension.");return;}
        if(Native.GetFileAttributesW(Format.Long(path))!=uint.MaxValue){Info("Choose a new report name. Twincheck leaves existing files untouched.");return;}
        try {
            await Task.Run(()=>{if(errors)Csv.Errors(path,report.Issues);else Csv.Save(path,list,report.Mode);});
            if(report==result){Txt("Status").Text="Saved report to "+path;Txt("Status").ToolTip=path;}
        }catch(Exception ex){Info("Could not save the report.\n\n"+ex.Message);}
    }
    void ShowIssues(){
        var win=new Window{Title="Twincheck   —   Skipped files and folders",Owner=w,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(830,w.ActualWidth),Height=Math.Min(490,w.ActualHeight),MinHeight=240,MinWidth=380,FontFamily=w.FontFamily,FontSize=13};
        var dock=new DockPanel{Margin=new Thickness(17)};
        var button=new Button{Content="Export skipped items to CSV",Margin=new Thickness(0,14,0,0),HorizontalAlignment=HorizontalAlignment.Right,Style=(Style)w.FindResource(typeof(Button))};
        button.Click+=(s,e)=>{win.Close();Save(true);};DockPanel.SetDock(button,Dock.Bottom);dock.Children.Add(button);
        var title=new TextBlock{Text="Skipped entries may include entire folders. Only accessible local files were compared.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
        DockPanel.SetDock(title,Dock.Top);dock.Children.Add(title);
        var grid=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,HeadersVisibility=DataGridHeadersVisibility.Column,GridLinesVisibility=DataGridGridLinesVisibility.Horizontal,HorizontalGridLinesBrush=System.Windows.Media.Brushes.Gainsboro,RowHeight=30};
        grid.Columns.Add(new DataGridTextColumn{Header="Reason",Binding=new System.Windows.Data.Binding("Why"),Width=310});
        grid.Columns.Add(new DataGridTextColumn{Header="Path",Binding=new System.Windows.Data.Binding("Path"),Width=DataGridLength.SizeToCells,MinWidth=430});
        grid.ItemsSource=result.Issues;dock.Children.Add(grid);win.Content=dock;win.ShowDialog();
    }
}
}

