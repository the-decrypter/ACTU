using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Diagnostics;
namespace ACTU {
 public partial class MainWindow {
    readonly List<FrameworkElement> advancedViews=new List<FrameworkElement>();
    TextBlock workspaceStatus;
    string hubId="",hubGguf="";
    bool detected,scanned;
    Window Dialog(string title, StackPanel body,int width){
        body.Margin=new Thickness(26);
        var w=new Window{Owner=this,Title=title,Width=Math.Min(width,SystemParameters.WorkArea.Width),
            SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height-30,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
            Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        w.SetResourceReference(Window.BackgroundProperty,"BgBrush");
        w.SetResourceReference(Window.ForegroundProperty,"InkBrush");
        return w;
    }
    void ApplyProfile(bool reset){
        bool fast=UserSettings.Profile==2 || (UserSettings.Profile==0 && HW.RamTotalGb>=16 && HW.VramTotalMb>=7500 && HW.GpuVendor=="NVIDIA");
        if(!reset)scanned=true;
        if(workspaceStatus!=null) workspaceStatus.Text=!scanned?"Reading device details…":(UserSettings.Advanced?"Advanced":"Basic")+"     /     "+
            (UserSettings.Profile==0?"Auto · ":"")+(fast?"Performance":"Low memory")+"     /     "+
            ((HW.RamTotalGb>0?HW.RamTotalGb.ToString("0")+" GB RAM":"Memory unavailable")+(HW.VramTotalMb>0?"     "+(HW.VramTotalMb/1024).ToString("0.#")+" GB VRAM":""));
        if(!reset && (detected || UserSettings.Profile!=0))return;
        if(!reset)detected=true;
        PaletteCommands.Clear(); RegisterPaletteCommands();
        foreach(var v in advancedViews)v.Visibility=UserSettings.Advanced?Visibility.Visible:Visibility.Collapsed;
        if(!UserSettings.Advanced){
            if(tMode.SelectedIndex>1)tMode.SelectedIndex=0;
            if(tStudent.Items.Count>LlamaEngine.StudentBases.Length)tStudent.Items.RemoveAt(LlamaEngine.StudentBases.Length);
            while(tMode.Items.Count>2)tMode.Items.RemoveAt(2);
            tImportOllama.IsChecked=false;
            tLr.Text="0.0002";tLoraMods.SelectedIndex=0;
        }else if(tMode.Items.Count==2){
            tMode.Items.Add("Train from scratch · GGUF (Beta)");
            tMode.Items.Add("LMT checkpoint · Beta");
        }
        if(!reset && (tTeacher.SelectedIndex!=LlamaEngine.Catalog.Length-1 || ForgeEngine.TrainRunning || tStudent.SelectedIndex!=0))return;
        tStudent.SelectedIndex=fast?2:0;
        tTeacher.SelectedIndex=fast?2:LlamaEngine.Catalog.Length-1;
        tTrainSequence.SelectedIndex=fast?1:0;
        tScratchBatch.SelectedIndex=fast?2:0;tScratchWidth.SelectedIndex=fast?1:0;tScratchLayers.SelectedIndex=fast?1:0;
        tTeacherSlots.SelectedIndex=fast?2:0;
        tCtx.SelectedIndex=fast?2:0;
        tRank.SelectedIndex=fast?1:0;
        UpdateTrainingEstimate();
    }
    FrameworkElement Preferences(bool first){
        var button=Tab71("Change experience and computer profile…",PreferencesDialog);button.HorizontalAlignment=HorizontalAlignment.Left;button.Margin=new Thickness(0,0,0,12);return button;
    }
    void PreferencesDialog(){
        var body=new StackPanel();
        var w=Dialog("LMT 7.1   /   Setup",body,550);
        DashboardHeading(body,"Local Model Trainer","Formerly ACTU. Change these choices anytime in Settings.");
        var level=MakeCombo(new[]{"Basic","Advanced"},UserSettings.Advanced?1:0);
        var pc=MakeCombo(new[]{"Auto-detect","Low memory","Performance"},Math.Max(0,UserSettings.Profile));
        body.Children.Add(WpfTheme.Field("Experience",level));
        body.Children.Add(DashboardText("Basic uses the built-in fine-tuning catalog. Advanced adds scratch training, custom models and experimental controls.",14,"MutedBrush",false,new Thickness(0,3,0,18)));
        body.Children.Add(WpfTheme.Field("Computer",pc));
        body.Children.Add(DashboardText("Applying a profile resets model selection, context, batch size, rank and teacher concurrency. Auto uses the smaller defaults below 16 GB RAM or 7.5 GB NVIDIA VRAM.",14,"MutedBrush",false,new Thickness(0,3,0,20)));
        body.Children.Add(DashboardButton("Apply settings",delegate{
            if(ForgeEngine.TrainRunning){MessageBox.Show("Wait until training finishes.");return;}
            UserSettings.Advanced=level.SelectedIndex==1;UserSettings.Profile=pc.SelectedIndex;UserSettings.Configured=true;
            try{UserSettings.Save();ApplyProfile(true); if(!UserSettings.Advanced && AdvancedOnly(TopCodeLbl.Text))Go("01");else Navigation(TopCodeLbl.Text);if(UserSettings.DefaultNativeTraining && UserSettings.Advanced)tMode.SelectedIndex=3;w.DialogResult=true;}catch(Exception e){MessageBox.Show(e.Message);}
        },true));
        w.ShowDialog();
    }
    bool ConfirmUse(){
        var body=new StackPanel();
        var w=Dialog("Model use",body,550);
        DashboardHeading(body,"Before creating GGUF files","LMT keeps native checkpoints separate to make the noncommercial policy clear before conversion. This includes Ollama packages and adapters. The original model and dataset licenses still apply.");
        var check=new CheckBox{Content=new TextBlock{Text="I will not use this model for profit or commercial returns.",TextWrapping=TextWrapping.Wrap},Margin=new Thickness(0,0,0,16)};
        body.Children.Add(check);
        var ok=DashboardButton("Continue",delegate{if(check.IsChecked==true)w.DialogResult=true;},true);
        ok.IsEnabled=false;check.Checked+=delegate{ok.IsEnabled=true;};check.Unchecked+=delegate{ok.IsEnabled=false;};
        body.Children.Add(ok);
        body.Children.Add(DashboardButton("Request commercial permission…",delegate{
            string file=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"permission-url.txt");
            Uri u;
            try{
                if(!File.Exists(file)||!Uri.TryCreate(File.ReadAllText(file).Trim(),UriKind.Absolute,out u)||u.Scheme!="https"){
                    MessageBox.Show("Private requests are not configured in this build. No request was sent. Commercial permission has not been granted.");return;}
                Process.Start(u.AbsoluteUri);
            }catch(Exception e){MessageBox.Show(e.Message);}
        },false));
        return w.ShowDialog()==true;
    }
    Button HubButton(){
        Button btn=Tab71("Find a training model on Hugging Face (Beta)",OpenHub);btn.HorizontalAlignment=HorizontalAlignment.Left;
        advancedViews.Add(btn);return btn;
    }
    void OpenHub(){
        var body=new StackPanel();var w=Dialog("Hugging Face",body,650);
        DashboardHeading(body,"Find a starting model","Search public text generators or enter an exact owner/model ID. New models require matching GGUF weights for local chat. Architecture and license compatibility vary.");
        bool compact=UserSettings.Profile==1 || (UserSettings.Profile==0 && (HW.RamTotalGb<16 || HW.VramTotalMb<7500 || HW.GpuVendor!="NVIDIA"));
        var query=new TextBox{MaxLength=140,Text=compact?"SmolLM2":""};
        body.Children.Add(WpfTheme.Field("Name or repository ID",query));
        var list=new ListBox{Height=210,Margin=new Thickness(0,8,0,10)};
        var state=DashboardText("",13,"MutedBrush",false,new Thickness(0,5,0,10));
        Button search=null;
        Action find=delegate{
            if(!search.IsEnabled)return;
            string q=query.Text.Trim();list.Items.Clear();state.Text="Searching…";search.IsEnabled=false;
            ThreadPool.QueueUserWorkItem(delegate{
                try{
                    string url="https://huggingface.co/api/models?filter=text-generation&limit=50&sort=downloads&direction=-1&search="+Uri.EscapeDataString(q);
                    var req=(HttpWebRequest)WebRequest.Create(url);req.Timeout=12000;req.ReadWriteTimeout=12000;
                    string data;using(var response=req.GetResponse())using(var reader=new StreamReader(response.GetResponseStream()))data=reader.ReadToEnd();
                    var rows=new JavaScriptSerializer().Deserialize<List<Dictionary<string,object>>>(data);
                    Ui(delegate{foreach(var row in rows)if(row.ContainsKey("id"))list.Items.Add(row["id"].ToString());
                        state.Text=list.Items.Count+" results by downloads. Refine the name or enter an exact ID.";search.IsEnabled=true;});
                }catch(Exception e){Ui(delegate{state.Text="Search unavailable. Enter an exact ID. "+e.Message;search.IsEnabled=true;});}
            });
        };
        search=DashboardButton("Search",find,false);body.Children.Add(search);
        query.KeyDown+=(o,e)=>{if(e.Key==System.Windows.Input.Key.Enter)find();};
        query.TextChanged+=delegate{list.SelectedIndex=-1;};
        body.Children.Add(list);body.Children.Add(state);
        body.Children.Add(DashboardButton("Use for fine-tuning",delegate{
            string id=list.SelectedItem as string ?? query.Text.Trim();
            if(!Regex.IsMatch(id,@"^[a-zA-Z0-9_-][\w.-]*/[a-zA-Z0-9_-][\w.-]*$")||id.Contains("..")){state.Text="Use the form owner/model.";return;}
            int index=Array.FindIndex(LlamaEngine.StudentBases,x=>x.HfRepoId==id);
            if(index<0){
                var path=PickFile("Matching base GGUF|*.gguf");if(string.IsNullOrEmpty(path))return;
                try{using(var b=new BinaryReader(File.OpenRead(path)))if(b.ReadUInt32()!=0x46554747)throw new InvalidDataException("Invalid GGUF header.");}
                catch(Exception e){state.Text=e.Message;return;}
                hubId=id;hubGguf=path;index=LlamaEngine.StudentBases.Length;
                if(tStudent.Items.Count>index)tStudent.Items.RemoveAt(index);
                tStudent.Items.Add(id+" · Beta");
            }
            tMode.SelectedIndex=0;tStudent.SelectedIndex=index;w.Close();SwitchModule("01","Model trainer");
        },true));
        find();w.ShowDialog();
    }
 }
}