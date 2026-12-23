using System;
using System.Windows;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace ACTU {
class Smoke {
 [STAThread] static int Main(){
 try{
 typeof(Program).GetMethod("UsePreviewDirectories",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,null);
 LlamaEngine.InitDirs();ForgeEngine.InitDirs();ToolsAndMemory.InitDirs();
 Application app=new Application(); WpfTheme.LoadInto(app);
 var w=new MainWindow();w.TestViews();return 0;
 }catch(Exception e){Console.WriteLine(e);return 1;}
 }
}
public partial class MainWindow {
 void TestUpdate(){
 string digest=new string('a',64);
 string url="https://github.com/the-decrypter/LMT-Local-Model-Trainer-/releases/download/v7.2.0/LMT-Setup-7.2.0.exe";
 string json=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new{draft=false,prerelease=false,tag_name="v7.2.0",assets=new[]{new{name="LMT-Setup-7.2.0.exe",size=110000,digest="sha256:"+digest,browser_download_url=url}}});
 var result=AutoUpdater.Parse(json);
 if(!result.HasUpdate || AutoUpdater.Parse(json.Replace("github.com/","example.org/")).HasUpdate || AutoUpdater.Parse(json.Replace("7.2.0","7.0.0")).HasUpdate || AutoUpdater.Parse(json.Replace("sha256","bad")).HasUpdate)throw new Exception("update selection");
 var bytes=new byte[110000];
 using(var sha=System.Security.Cryptography.SHA256.Create())result.Digest=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
 AutoUpdater.Verify(new MemoryStream(bytes),result);
 bytes[12]=1;
 try{AutoUpdater.Verify(new MemoryStream(bytes),result);throw new Exception("checksum accepted");}catch(InvalidDataException){}
 Console.WriteLine("Version, source, digest and corruption checks OK");
 }
 public void TestViews(){
 UiPollTimer.Stop();
 HW=HardwareEngine.DetectAll();ApplyProfile(false);UpdateTrainingEstimate();
 TestUpdate();
 var probe=new System.Windows.Controls.Slider{Minimum=20,Maximum=500,Value=30};
 var row=(System.Windows.Controls.Panel)NumberRow("Test",probe,"count");
 var field=(System.Windows.Controls.TextBox)((System.Windows.Controls.Panel)row.Children[row.Children.Count-1]).Children[0];
 foreach(string input in new[]{"43","invalid","900","0"}){
 field.SetCurrentValue(System.Windows.Controls.TextBox.TextProperty,input);
 CommitNumber(field);
 if(probe.Value!=(input=="900"?500:input=="0"?20:43))throw new Exception("number editor");
 }
 Console.WriteLine("Integer entry, invalid text and range limits OK");
 var clock=(System.Diagnostics.Stopwatch)typeof(ForgeEngine).GetField("Clock",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetValue(null);
 ForgeEngine.TrainRunning=true;ForgeEngine.TrainEtaSec=20;clock.Restart();
 System.Threading.Thread.Sleep(1150);
 var metrics=ForgeEngine.GetLiveTrainState();
 int sec=(int)metrics["elapsed_sec"];
 if(sec<1 || sec+(int)metrics["eta_sec"]!=20)throw new Exception("time drift");
 clock.Stop();ForgeEngine.TrainRunning=false;
 Console.WriteLine("Timer and ETA OK");
 foreach(bool advanced in new[]{false,true,false}){
 UserSettings.Advanced=advanced; ApplyProfile(true);
 if(UserSettings.Profile==1 && tTeacher.SelectedIndex!=LlamaEngine.Catalog.Length-1)throw new Exception("teacher");
 if(advanced){
 tMode.SelectedIndex=3;
 if(!CollectTrainerSpec().ActuNativeOnly || tSteps.Value<1200)throw new Exception("checkpoint");
 tMode.SelectedIndex=0;
 }
 if(tMode.Items.Count!=(advanced?4:2)) throw new Exception("mode");
 foreach(string code in new[]{"01","06","11","03","models","help","02","04","05","07","08","09","10","12","13","14"}){
 if(!advanced && AdvancedOnly(code))continue; SwitchModule(code,code);
 var v=(FrameworkElement)Content;
 v.Measure(new Size(1180,720));v.Arrange(new Rect(0,0,1180,720)); v.UpdateLayout();
 if(code=="01"||code=="06"||code=="03"||code=="11"||code=="02"||code=="09"){
 var bmp=new RenderTargetBitmap(1180,720,96,96,PixelFormats.Pbgra32);bmp.Render(v);
 var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(code+advanced+".png"))enc.Save(f);
 }
 }
 Go("01");
 var compact=(FrameworkElement)Content;
 Action layout=delegate{compact.Measure(new Size(1024,640));compact.Arrange(new Rect(0,0,1024,640));compact.UpdateLayout();};
 layout();
 ToggleTree();ToggleLog();layout();
 if(treeColumn.ActualWidth!=0 || outputRow.ActualHeight!=0)throw new Exception("collapse");
 ToggleTree();ToggleLog();layout();
 if(treeColumn.ActualWidth<165 || outputRow.ActualHeight<64 || !nodes["01"].IsSelected)throw new Exception("restore");
 Monitor();layout();ShowWorkspaceView("01",0);layout();
 Console.WriteLine("View cycle OK, advanced="+advanced);
 }
 }
}
}