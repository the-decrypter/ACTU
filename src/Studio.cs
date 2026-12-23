using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
namespace ACTU {
 public partial class MainWindow {
    FrameworkElement StudioShell(){
        var shell=new DockPanel();
        Dock71(shell,AppMenu(),Dock.Top);Dock71(shell,ToolsRow(),Dock.Top);
        var status=new StatusBar{Padding=new Thickness(4,0,6,0),Height=24};
        status.SetResourceReference(BackgroundProperty,"ElevBrush");Dock71(shell,status,Dock.Bottom);
        workspaceStatus=Label71("Detecting hardware",12,"MutedBrush",false);
        phaseLine=Label71("Ready",12,"InkBrush",false);
        NavUpdBadge=Label71(Theme.AppVersion,12,"MutedBrush",false);
        var update=DashboardButton(NavUpdBadge,delegate{Go("11");},false);update.Padding=new Thickness(4,0,4,0);
        status.Items.Add(phaseLine);status.Items.Add(new Separator());status.Items.Add(workspaceStatus);
        status.Items.Add(new Separator());status.Items.Add(update);
        RailVramLbl=new TextBlock();RailStatusLbl=new TextBlock();RailLed=new Border();
        RailVramOuter=WpfTheme.MeterBar(out RailVramFill,5);
        NavTrainBadge=new TextBlock();NavResBadge=new TextBlock();NavDsBadge=new TextBlock();NavApiBadge=new TextBlock();
        TopCodeLbl=new TextBlock();TopSpeedLbl=new TextBlock();TopActiveLbl=new TextBlock();
        var grid=new Grid{Margin=new Thickness(3)};
        treeColumn=new ColumnDefinition{Width=new GridLength(treeWidth),MinWidth=165,MaxWidth=420};
        grid.ColumnDefinitions.Add(treeColumn);
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        grid.ColumnDefinitions.Add(new ColumnDefinition{MinWidth=300});
        treePane=Pane("Explorer",ToggleTree);
        explorer=new TreeView{BorderThickness=new Thickness(0),Padding=new Thickness(2,6,0,4),FontSize=12.5};
        explorer.SetResourceReference(BackgroundProperty,"SurfaceBrush");
        foreach(var key in new[]{SystemColors.HighlightBrushKey,SystemColors.InactiveSelectionHighlightBrushKey})
            explorer.Resources[key]=new SolidColorBrush(Color.FromRgb(46,80,123));
        Group("Training","01","Model setup","\uE9D2","08","Test prompts","\uE73A","05","Compare models","\uE8B1");
        Group("Data","02","Collect data","\uE774","04","Training examples","\uE80A","07","References","\uE8F1");
        Group("Models","models","Local models","\uE8B7","06","Model catalog","\uE721","03","Chat","\uE8BD","13","Agent team","\uE716");
        Group("System","09","Hardware","\uE7F4","10","GPU diagnostics","\uE9D9","12","Local API","\uE968","14","Utilities","\uE90F","11","Options","\uE713","help","Help","\uE897");
        explorer.SelectedItemChanged+=delegate{
            var entry=explorer.SelectedItem as TreeViewItem;
            if(!navigating && entry!=null && entry.Tag!=null)Go((string)entry.Tag);
        };
        treePane.Children.Add(explorer);grid.Children.Add(treePane);
        treeGrip=Divider(false);Grid.SetColumn(treeGrip,1);grid.Children.Add(treeGrip);
        var center=new Grid();Grid.SetColumn(center,2);grid.Children.Add(center);
        center.RowDefinitions.Add(new RowDefinition{MinHeight=200});
        center.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        outputRow=new RowDefinition{MinHeight=64,Height=new GridLength(logHeight)};
        center.RowDefinitions.Add(outputRow);
        ModuleHost=new Grid();center.Children.Add(ModuleHost);
        logGrip=Divider(true);Grid.SetRow(logGrip,1);center.Children.Add(logGrip);
        outputPane=Pane("Output",ToggleLog);Grid.SetRow(outputPane,2);center.Children.Add(outputPane);
        shell.Children.Add(grid);return shell;
    }
    FrameworkElement Prop(string label,FrameworkElement field,string hint){
        var line=new Grid{Margin=new Thickness(0,2,0,2),MinHeight=27};
        line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(147)});
        line.ColumnDefinitions.Add(new ColumnDefinition());
        var name=Label71(label,12.5,"InkBrush",false);name.Margin=new Thickness(10,0,6,0);
        line.Children.Add(name);Grid.SetColumn(field,1);line.Children.Add(field);
        System.Windows.Automation.AutomationProperties.SetName(field,label);
        if(!String.IsNullOrEmpty(hint))line.ToolTip=hint;
        if(field is TextBox)((TextBox)field).Padding=new Thickness(7,3,7,3);
        return line;
    }
    static void CommitNumber(TextBox box){
        if(box==null || !(box.Tag is Slider))return;
        var slider=(Slider)box.Tag;
        int value;
        if(int.TryParse(box.Text,out value))slider.Value=Math.Max(slider.Minimum,Math.Min(slider.Maximum,value));
        box.GetBindingExpression(TextBox.TextProperty).UpdateTarget();
    }
    FrameworkElement NumberRow(string label,Slider slider,string explanation){
        var box=new TextBox{Width=72,Padding=new Thickness(6,3,6,3),VerticalContentAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Right};
        box.SetBinding(TextBox.TextProperty,new Binding("Value"){Source=slider,Mode=BindingMode.OneWay});
        box.SetBinding(IsEnabledProperty,new Binding("IsEnabled"){Source=slider});
        box.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){box.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));e.Handled=true;}};
        box.LostKeyboardFocus+=delegate{CommitNumber(box);};
        box.Tag=slider;
        System.Windows.Automation.AutomationProperties.SetName(box,label);
        var row=new DockPanel();Dock71(row,box,Dock.Left);
        var caption=Label71(explanation,12,"MutedBrush",false);caption.Margin=new Thickness(12,0,0,0);row.Children.Add(caption);
        return Prop(label,row,"Range "+slider.Minimum+" to "+slider.Maximum);
    }
    void Section(StackPanel form,string title){
        var line=new DockPanel{Margin=new Thickness(0,8,0,5)};
        var caption=Label71(title,13,"SignalBrush",true);caption.Margin=new Thickness(0,0,10,0);
        Dock71(line,caption,Dock.Left);var rule=new Border{Height=1};rule.SetResourceReference(BackgroundProperty,"LineBrush");line.Children.Add(rule);form.Children.Add(line);
    }
    void AddPlan(Border editor,FrameworkElement run){
        var root=new DockPanel();
        planned=Label71("",12,"MutedBrush",false);planned.Margin=new Thickness(10,5,8,5);Dock71(root,planned,Dock.Bottom);
        root.Children.Add(editor);
        tConsole.MinHeight=0;tConsole.Height=Double.NaN;tConsole.Margin=new Thickness(0);tConsole.Padding=new Thickness(8,4,8,4);
        tConsole.Text="Ready. Open a setup file or select a model and training method.";
        outputPane.Children.Add(tConsole);
        RegisterTabbedWorkspace("01",new[]{"Model properties","Training monitor"},root,run);
        UpdateTrainingEstimate();
    }
    void RefreshPlan(TrainingEstimate estimate){
        if(planned==null)return;
        planned.Text="Planned steps   "+estimate.PlannedSteps.ToString("N0")+"        Estimated time   "+(scanned && CollectTrainerSpec().StudentHfRepoId!=hubId?Theme.FormatSeconds(estimate.TotalSeconds):"Unavailable")+"        Saved examples   "+(ResearchEngine.SavedPairs<0?"Counting…":ResearchEngine.SavedPairs.ToString("N0"));
        planned.ToolTip="Estimate excludes first-time downloads.";
    }
 }
}