using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Diagnostics;
using System.IO;

namespace ACTU {
 public partial class MainWindow {
    readonly Dictionary<string,TreeViewItem> nodes=new Dictionary<string,TreeViewItem>();
    readonly List<MenuItem> expertMenus=new List<MenuItem>();
    TreeView explorer;
    ColumnDefinition treeColumn;
    RowDefinition outputRow;
    GridSplitter treeGrip,logGrip;
    DockPanel outputPane,treePane;
    TextBlock planned,phaseLine,logCaption;
    bool navigating;
    Button runButton,stopButton;
    MenuItem runCommand,stopCommand;
    double treeWidth=209,logHeight=142;
    bool AdvancedOnly(string code){return Array.IndexOf(new[]{"13","05","10","12","14"},code)>=0;}
    static TextBlock Label71(string s,double size,string color,bool strong){
        var t=DashboardText(s,size,color,strong,new Thickness(0));t.VerticalAlignment=VerticalAlignment.Center;return t;
    }
    static void Dock71(DockPanel panel,FrameworkElement el,Dock side){DockPanel.SetDock(el,side);panel.Children.Add(el);}
    Button Tab71(string caption,Action open){
        Button b=DashboardButton(caption,open,false);
        b.Padding=new Thickness(8,4,8,4);b.FontSize=12;b.FontWeight=FontWeights.Normal;
        return b;
    }
    void SelectTab(Button b,bool selected){
        b.SetResourceReference(Button.ForegroundProperty,selected?"InkBrush":"MutedBrush");
        b.SetResourceReference(Button.BackgroundProperty,selected?"WellBrush":"SurfaceBrush");
        b.SetResourceReference(Button.BorderBrushProperty,selected?"SignalBrush":"LineBrush");
        b.BorderThickness=new Thickness(0,selected?2:0,0,0);
    }
    void Navigation(string code){
        if(!nodes.ContainsKey(code))return;
        navigating=true;
        try{
            foreach(var pair in nodes)pair.Value.Visibility=AdvancedOnly(pair.Key)&&!UserSettings.Advanced?Visibility.Collapsed:Visibility.Visible;
            foreach(var entry in expertMenus)entry.Visibility=UserSettings.Advanced?Visibility.Visible:Visibility.Collapsed;
            var item=nodes[code];
            item.IsSelected=true;
            if(item.Parent is TreeViewItem)((TreeViewItem)item.Parent).IsExpanded=true;
            item.BringIntoView();
            Title=item.ToolTip.ToString()+" - Local Model Trainer "+Theme.AppVersion;
        }finally{navigating=false;}
    }
    static TextBlock Symbol(string glyph,string brush){
        var icon=Label71(glyph,14,brush,false);
        icon.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        icon.Margin=new Thickness(2,0,6,0);icon.Width=16;
        return icon;
    }
    void Group(string group,params string[] entries){
        var root=new TreeViewItem{Header=group,IsExpanded=true,FontWeight=FontWeights.SemiBold,Padding=new Thickness(3,4,6,4)};
        root.SetResourceReference(ForegroundProperty,"InkBrush");explorer.Items.Add(root);
        for(int i=0;i<entries.Length;i+=3){
            string id=entries[i],caption=entries[i+1];
            var line=new StackPanel{Orientation=Orientation.Horizontal};
            line.Children.Add(Symbol(entries[i+2],"SignalBrush"));
            line.Children.Add(Label71(caption,12.5,"InkBrush",false));
            var child=new TreeViewItem{Header=line,ToolTip=caption,Tag=id,Padding=new Thickness(1,4,10,4),FontWeight=FontWeights.Normal};
            System.Windows.Automation.AutomationProperties.SetName(child,caption);
            root.Items.Add(child);nodes.Add(id,child);
        }
    }
    static MenuItem Entry(ItemsControl owner,string text,Action action,string keys){
        var mi=new MenuItem{Header=text,InputGestureText=keys};
        if(action!=null)mi.Click+=delegate{action();};
        owner.Items.Add(mi);return mi;
    }
    void Go(string id){SwitchModule(id,id);}
    void OpenSetup(){Go("01"); ShowWorkspaceView("01",0);LoadBlueprintFile();}
    void SaveSetup(){CommitNumber(Keyboard.FocusedElement as TextBox);SaveBlueprintFile();}
    void Monitor(){Go("01");ShowWorkspaceView("01",1);}
    void StartFromDesktop(){
        CommitNumber(Keyboard.FocusedElement as TextBox);
        Monitor();
        if(!ForgeEngine.TrainRunning && tStartBtn.IsEnabled)StartRealTraining();
    }
    void StopFromDesktop(){if(ForgeEngine.TrainRunning)ForgeEngine.StopTraining();}
    void ToggleTheme(){
        WpfTheme.SetThemeMode(Application.Current,this,!WpfTheme.IsPaperMode);
        UserSettings.Light=WpfTheme.IsPaperMode;
        try{UserSettings.Save();}catch(Exception ex){MessageBox.Show(ex.Message);}
    }
    void ToggleTree(){
        bool show=treePane.Visibility!=Visibility.Visible;
        if(!show)treeWidth=treeColumn.ActualWidth;
        treePane.Visibility=treeGrip.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        treeColumn.MinWidth=show?165:0;treeColumn.Width=new GridLength(show?treeWidth:0);
    }
    void ToggleLog(){
        bool show=outputPane.Visibility!=Visibility.Visible;
        if(!show)logHeight=outputRow.ActualHeight;
        outputPane.Visibility=logGrip.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        outputRow.MinHeight=show?64:0;outputRow.Height=new GridLength(show?logHeight:0);
    }
    Menu AppMenu(){
        var bar=new Menu{FontSize=12,Padding=new Thickness(2,0,0,0),Background=SystemColors.MenuBrush,Foreground=SystemColors.MenuTextBrush};
        var file=Entry(bar,"_File",null,"");
        Entry(file,"_Open training setup…",OpenSetup,"Ctrl+O");
        Entry(file,"_Save training setup as…",SaveSetup,"Ctrl+Shift+S");
        Entry(file,"_Import model…",delegate{ImportNativeModel(null);},"");
        file.Items.Add(new Separator());
        Entry(file,"Open data _folder",delegate{Process.Start("explorer.exe",LlamaEngine.AppDataDir);},"");
        Entry(file,"E_xit",Close,"Alt+F4");
        var edit=Entry(bar,"_Edit",null,"");
        foreach(var c in new RoutedUICommand[]{ApplicationCommands.Undo,ApplicationCommands.Redo,ApplicationCommands.Cut,ApplicationCommands.Copy,ApplicationCommands.Paste,ApplicationCommands.SelectAll})
            edit.Items.Add(new MenuItem{Command=c});
        var view=Entry(bar,"_View",null,"");
        Entry(view,"_Explorer",ToggleTree,"Ctrl+B");Entry(view,"_Output",ToggleLog,"Ctrl+J");
        Entry(view,"_Find command…",OpenCommandPalette,"Ctrl+K");
        Entry(view,"Switch light / dark theme",ToggleTheme,"");
        var train=Entry(bar,"_Training",null,"");
        Entry(train,"_Properties",delegate{Go("01");ShowWorkspaceView("01",0);},"Ctrl+1");
        Entry(train,"_Monitor",Monitor,"");
        runCommand=Entry(train,"_Start training",StartFromDesktop,"F5");
        stopCommand=Entry(train,"S_top training",StopFromDesktop,"Shift+F5");stopCommand.IsEnabled=false;
        var tools=Entry(bar,"T_ools",null,"");
        Entry(tools,"_Model catalog",delegate{Go("06");},"");
        Entry(tools,"_Hardware",delegate{Go("09");},"");
        expertMenus.Add(Entry(tools,"Local _API",delegate{Go("12");},""));
        Entry(tools,"_Options…",delegate{Go("11");},"Ctrl+,");
        var help=Entry(bar,"_Help",null,"");
        Entry(help,"_Help",delegate{Go("help");},"F1");
        Entry(help,"Check for _updates",delegate{Go("11");CheckReleases(true);},"");
        Entry(help,"_About LMT",delegate{MessageBox.Show(this,"Local Model Trainer "+Theme.AppVersion+"\nFormerly ACTU\nWindows x64","About LMT");},"");
        return bar;
    }
    Button Tool(ToolBar bar,string icon,string label,string tip,Action click,string ink){
        var content=new StackPanel{Orientation=Orientation.Horizontal};
        content.Children.Add(Symbol(icon,ink));if(label!="")content.Children.Add(Label71(label,12,"InkBrush",false));
        var b=Tab71("",click);b.Content=content;b.ToolTip=tip;b.Padding=new Thickness(5,5,2,5);
        System.Windows.Automation.AutomationProperties.SetName(b,tip);
        bar.Items.Add(b);return b;
    }
    FrameworkElement ToolsRow(){
        var tray=new ToolBarTray{IsLocked=true};tray.SetResourceReference(BackgroundProperty,"SurfaceBrush");
        var bar=new ToolBar{Padding=new Thickness(0),BorderThickness=new Thickness(0),Background=Brushes.Transparent};
        Tool(bar,"\uE8E5","","Open setup (Ctrl+O)",OpenSetup,"WarnBrush");
        Tool(bar,"\uE74E","","Save setup as (Ctrl+Shift+S)",SaveSetup,"SignalBrush");
        bar.Items.Add(new Separator());
        Tool(bar,"\uE896","Import","Import model",delegate{ImportNativeModel(null);},"InkBrush");
        Tool(bar,"\uE721","Find","Find command (Ctrl+K)",OpenCommandPalette,"InkBrush");
        bar.Items.Add(new Separator());
        runButton=Tool(bar,"\uE768","Start","Start training (F5)",StartFromDesktop,"OkBrush");
        stopButton=Tool(bar,"\uE71A","Stop","Stop training (Shift+F5)",StopFromDesktop,"BanBrush");stopButton.IsEnabled=false;
        Tool(bar,"\uE9D9","Monitor","Training progress",Monitor,"SignalBrush");
        bar.Items.Add(new Separator());
        Tool(bar,"\uE8A0","","Toggle Explorer (Ctrl+B)",ToggleTree,"InkBrush");
        Tool(bar,"\uE756","","Toggle Output (Ctrl+J)",ToggleLog,"InkBrush");
        Tool(bar,"\uE713","","Options (Ctrl+,)",delegate{Go("11");},"InkBrush");
        tray.ToolBars.Add(bar);return tray;
    }
    DockPanel Pane(string name,Action close){
        var box=new DockPanel();box.SetResourceReference(BackgroundProperty,"SurfaceBrush");
        var title=new DockPanel();title.SetResourceReference(BackgroundProperty,"ElevBrush");
        var x=Tab71("×",close);x.ToolTip="Hide "+name;x.Padding=new Thickness(8,1,8,2);x.FontSize=15;
        Dock71(title,x,Dock.Right);
        var label=Label71(name,12,"InkBrush",true);label.Margin=new Thickness(8,3,0,3);
        if(name=="Output")logCaption=label;
        title.Children.Add(label);Dock71(box,title,Dock.Top);
        return box;
    }
    GridSplitter Divider(bool horizontal){
        var g=new GridSplitter{ResizeDirection=horizontal?GridResizeDirection.Rows:GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,ShowsPreview=true};
        if(horizontal)g.Height=5;else g.Width=5;
        g.SetResourceReference(BackgroundProperty,"LineBrush");return g;
    }
 }
}