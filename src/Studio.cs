using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
namespace ACTU {
 public partial class MainWindow {
    TextBlock planTime, planBase, planCount, planDevice, planNote, phaseLine;
    readonly WrapPanel secondary=new WrapPanel();
    readonly string[][] sections={
      new[]{"Training","01","Train"},
      new[]{"Data","02","Collect","04","Examples","07","References"},
      new[]{"Models","models","My models","06","Browse"},
      new[]{"Chat","03","Conversation","13","Agent team"},
      new[]{"Evaluate","08","Test","05","Compare"},
      new[]{"Tools","09","Hardware","10","GPU diagnostics","12","Local API","14","Utilities"},
      new[]{"Settings","11","Preferences"},
      new[]{"Help","help","Help"}
    };
    bool AdvancedOnly(string code){return Array.IndexOf(new[]{"13","05","10","12","14"},code)>=0;}
    static TextBlock Label71(string s,double size,string color,bool strong){
        var t=DashboardText(s,size,color,strong,new Thickness(0));t.VerticalAlignment=VerticalAlignment.Center;return t;
    }
    static void Dock71(DockPanel panel,FrameworkElement el,Dock side){DockPanel.SetDock(el,side);panel.Children.Add(el);}
    Button Tab71(string caption,Action open){
        Button b=DashboardButton(caption,open,false);
        b.Padding=new Thickness(12,9,12,9);b.FontSize=14;b.FontWeight=FontWeights.Normal;
        return b;
    }
    void SelectTab(Button b,bool selected){
        b.SetResourceReference(Button.ForegroundProperty,selected?"SignalBrush":"MutedBrush");
        b.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
        b.SetResourceReference(Button.BorderBrushProperty,selected?"SignalBrush":"BgBrush");
        b.BorderThickness=new Thickness(0,0,0,selected?2:0);
    }
    void Navigation(string code){
        foreach(Button b in NavButtons){
            var set=(string[])b.Tag;
            bool active=Array.IndexOf(set,code)>=0;
            SelectTab(b,active);
            if(!active)continue;
            secondary.Children.Clear();
            for(int j=1;j<set.Length;j+=2){
                string key=set[j];
                if(!UserSettings.Advanced && AdvancedOnly(key))continue;
                var link=Tab71(set[j+1],delegate{SwitchModule(key,key);});
                SelectTab(link,key==code);secondary.Children.Add(link);
            }
            secondary.Visibility=secondary.Children.Count>1?Visibility.Visible:Visibility.Collapsed;
        }
    }
    FrameworkElement StudioShell(){
        var shell=new DockPanel();
        var top=new DockPanel{Margin=new Thickness(24,8,20,0)};
        var logo=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,24,0)};
        for(int i=0;i<3;i++){
            var bar=new Border{Width=4,Height=new double[]{12,24,18}[i],Margin=new Thickness(0,0,3,0),VerticalAlignment=VerticalAlignment.Bottom};
            bar.SetResourceReference(Border.BackgroundProperty,"SignalBrush");logo.Children.Add(bar);
        }
        var word=Label71("LMT",21,"InkBrush",true);word.Margin=new Thickness(6,0,0,0);logo.Children.Add(word);
        Dock71(top,logo,Dock.Left);
        var search=Tab71("Find   Ctrl+K",OpenCommandPalette);
        Dock71(top,search,Dock.Right);
        var nav=new WrapPanel();
        foreach(var group in sections){
            var g=group;
            var btn=Tab71(g[0],delegate{SwitchModule(g[1],g[0]);});btn.Tag=g;NavButtons.Add(btn);nav.Children.Add(btn);
        }
        top.Children.Add(nav);
        Dock71(shell,top,Dock.Top);
        var rule=new Border{Height=1};rule.SetResourceReference(Border.BackgroundProperty,"LineBrush");Dock71(shell,rule,Dock.Top);
        secondary.Margin=new Thickness(22,4,0,0);Dock71(shell,secondary,Dock.Top);
        var foot=new DockPanel{Margin=new Thickness(20,0,20,0)};
        var status=new Border{Child=foot,Padding=new Thickness(0,4,0,4)};
        status.SetResourceReference(Border.BackgroundProperty,"SurfaceBrush");Dock71(shell,status,Dock.Bottom);
        workspaceStatus=Label71("Reading device details…",12,"MutedBrush",false);
        phaseLine=Label71("",12,"SignalBrush",true);
        NavUpdBadge=Label71("7.1.0",12,"MutedBrush",false);
        var update=DashboardButton(NavUpdBadge,delegate{SwitchModule("11","Settings");},false);
        update.Padding=new Thickness(10,2,0,2);Dock71(foot,update,Dock.Right);
        ThemeToggleBtn=Tab71("Light theme",delegate{
            WpfTheme.SetThemeMode(Application.Current,this,!WpfTheme.IsPaperMode);
            ThemeToggleBtn.Content=WpfTheme.IsPaperMode?"Dark theme":"Light theme";
            UserSettings.Light=WpfTheme.IsPaperMode;try{UserSettings.Save();}catch(Exception e){MessageBox.Show(e.Message);}
        });
        ThemeToggleBtn.Content=UserSettings.Light?"Dark theme":"Light theme";ThemeToggleBtn.FontSize=12;ThemeToggleBtn.Padding=new Thickness(8,2,8,2);
        Dock71(foot,ThemeToggleBtn,Dock.Right);
        Dock71(foot,phaseLine,Dock.Right);
        foot.Children.Add(workspaceStatus);
        RailVramLbl=new TextBlock();RailStatusLbl=new TextBlock();RailLed=new Border();
        RailVramOuter=WpfTheme.MeterBar(out RailVramFill,5);
        NavTrainBadge=new TextBlock();NavResBadge=new TextBlock();NavDsBadge=new TextBlock();NavApiBadge=new TextBlock();
        TopCodeLbl=new TextBlock();TopSpeedLbl=new TextBlock();TopActiveLbl=new TextBlock();
        ModuleHost=new Grid();shell.Children.Add(ModuleHost);return shell;
    }
    void AddPlan(Border editor,FrameworkElement run,StackPanel form,StackPanel preBar){
        var layout=new DockPanel();
        var column=new StackPanel{Margin=new Thickness(24,20,24,24)};
        var inspector=new ScrollViewer{Content=column,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Width=316};
        inspector.SetResourceReference(BackgroundProperty,"SurfaceBrush");
        Dock71(layout,inspector,Dock.Right);layout.Children.Add(editor);
        column.Children.Add(Label71("Run summary",22,"InkBrush",true));
        planBase=Label71("",15,"InkBrush",true);
        planCount=Label71("",14,"InkBrush",false);
        planDevice=Label71("",14,"InkBrush",false);
        planTime=Label71("",28,"InkBrush",false);
        planNote=Label71("",13,"MutedBrush",false);
        Action<string,TextBlock> field=delegate(string key,TextBlock val){
            var cap=Label71(key,13,"MutedBrush",false);cap.Margin=new Thickness(0,20,0,4);column.Children.Add(cap);column.Children.Add(val);
        };
        field("Starting weights",planBase);field("Training limit",planCount);field("Computer",planDevice);field("Estimated duration",planTime);
        planNote.Margin=new Thickness(0,4,0,22);column.Children.Add(planNote);
        var review=DashboardButton("Review training",delegate{ShowWorkspaceView("01",1);},true);review.HorizontalAlignment=HorizontalAlignment.Stretch;
        column.Children.Add(review);
        var browse=Tab71("Browse other models",delegate{SwitchModule("06","Browse");});
        browse.Margin=new Thickness(0,8,0,0);column.Children.Add(browse);
        var presets=new WrapPanel();while(preBar.Children.Count>0){var el=preBar.Children[0];preBar.Children.RemoveAt(0);presets.Children.Add(el);}
        presets.Margin=new Thickness(0,0,0,20);form.Children.Insert(0,presets);
        var title=Label71("Training setup",28,"InkBrush",true);title.Margin=new Thickness(0,0,0,16);form.Children.Insert(0,title);
        layout.SizeChanged+=delegate{inspector.Width=layout.ActualWidth<960?248:316;};
        RegisterTabbedWorkspace("01",new[]{"Setup","Run and logs"},layout,run);
        UpdateTrainingEstimate();
    }
    void RefreshPlan(TrainingEstimate estimate){
        if(planBase==null)return;
        var spec=CollectTrainerSpec();
        planBase.Text=spec.TrainingMode=="scratch"?"Random initialization":spec.StudentHfRepoId.Substring(spec.StudentHfRepoId.LastIndexOf('/')+1);
        planCount.Text=estimate.PlannedSteps.ToString("N0")+" steps"+(spec.TrainingMode=="scratch"?"":" across "+spec.TrainingEpochs+" epochs");
        planDevice.Text=!scanned?"Reading device details…":HW.GpuVendor=="NVIDIA"?"NVIDIA  /  "+(HW.VramTotalMb/1024).ToString("0.#")+" GB VRAM":"CPU"+(HW.RamTotalGb>0?"  /  "+HW.RamTotalGb.ToString("0.#")+" GB RAM":"");
        planTime.Text=scanned && spec.StudentHfRepoId!=hubId?"~ "+Theme.FormatSeconds(estimate.TotalSeconds):"Pending";
        planNote.Text="Excludes first-time downloads. Timing adjusts during training.";
    }
 }
}