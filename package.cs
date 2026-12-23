using System;
using System.IO;
using System.Linq;
using ACTU;
class CheckPackage {
static void Main(string[] args) {
 ForgeEngine.VenvDir=args[0];
 string input=Path.GetFullPath(args[1]);
 var before=File.ReadAllBytes(input);
 var model=new ChildAiSpec{Name="Local sample",Purpose="Sample",ActuNativeOnly=true,ScratchCheckpointPath=input,ScratchContext=256};
 string name;
 string package=OllamaExport.CreatePackage(model,Directory.GetCurrentDirectory(),out name);
 foreach(var f in new[]{"model.gguf","Modelfile","Import.txt"})if(new FileInfo(Path.Combine(package,f)).Length==0)throw new Exception(f);
 if(!before.SequenceEqual(File.ReadAllBytes(input)))throw new Exception("Source changed");
 try{OllamaExport.CreatePackage(model,input,out name);throw new Exception("Invalid destination accepted");}
 catch(IOException){}
 if(!before.SequenceEqual(File.ReadAllBytes(input)))throw new Exception("Source changed on failed export");
 string gguf=Path.Combine(package,"model.gguf");
 model.ActuNativeOnly=false;model.ScratchGgufPath=gguf;
 byte[] originalGguf=File.ReadAllBytes(gguf);
 OllamaExport.CreatePackage(model,Directory.GetCurrentDirectory(),out name);
 if(!originalGguf.SequenceEqual(File.ReadAllBytes(gguf)))throw new Exception("GGUF changed");
 Console.WriteLine("LMT success, failed destination and GGUF copy preserved source bytes.");
}
}