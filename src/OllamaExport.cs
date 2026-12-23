using System;
using System.Globalization;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using System.IO;
using System.Text;

namespace ACTU
{
    internal static class OllamaExport
    {
        private const string ScratchTemplate = "{{ if .System }}<user>{{ .System }}<end>{{ end }}" +
            "{{ if .Messages }}{{ range .Messages }}" +
            "{{ if eq .Role \"user\" }}<user>{{ .Content }}{{ end }}" +
            "{{ if eq .Role \"assistant\" }}<assistant>{{ .Content }}<end>{{ end }}" +
            "{{ end }}{{ else }}<user>{{ .Prompt }}{{ end }}<assistant>";

        private static string IdentityPrompt(ChildAiSpec agent)
        {
            string name = Regex.Replace(agent.Name ?? "LMT Model", @"[\s""\p{C}]+", " ").Trim();
            string purpose = Regex.Replace(agent.Purpose ?? "", @"[\s""\p{C}]+", " ").Trim();
            return "Your name is " + (name.Length == 0 ? "LMT Model" : name) +
                ". Use this name when asked who you are." +
                (purpose.Length > 0 ? " Your purpose is: " + purpose : "");
        }

        private static string GetModelName(string name)
        {
            string safe = Regex.Replace((name ?? "").ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
            return safe.Length == 0 ? "actu-model" : safe;
        }

        private static HttpWebRequest LocalRequest(string method, string path, int timeout)
        {
            var request = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:11434/api/" + path);
            request.Method = method;
            request.Timeout = timeout;
            request.ReadWriteTimeout = timeout;
            request.Proxy = null;
            request.AllowAutoRedirect = false;
            return request;
        }

        private static string ReadResponse(HttpWebRequest request)
        {
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                return reader.ReadToEnd();
        }

        public static string ImportLocal(ChildAiSpec agent)
        {
            string basePath, adapter;
            var json = new JavaScriptSerializer();
            string name = GetModelName(agent.Name);
            try
            {
                var listing = json.Deserialize<Dictionary<string, object>>(ReadResponse(LocalRequest("GET", "tags", 15000)));
                foreach (Dictionary<string, object> model in (IEnumerable)listing["models"])
                {
                    if (string.Equals(Convert.ToString(model["name"]), name + ":latest", StringComparison.OrdinalIgnoreCase))
                    {
                        name += "-" + Guid.NewGuid().ToString("N");
                        break;
                    }
                }
            }
            catch (WebException)
            {
                throw new InvalidOperationException("Open the Ollama desktop app, then use Add to Ollama Chat in Workbench.");
            }

            bool standalone = GetWeights(agent, out basePath, out adapter);
            if(agent.ActuNativeOnly || !standalone)
            {
                string cache = Path.Combine(LlamaEngine.AppDataDir, "ollama-import",Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(cache);
                string generated = Path.Combine(cache,"model.gguf");
                if(agent.ActuNativeOnly) ConvertCheckpoint(agent,generated);
                else MergeAdapter(agent,adapter,generated);
                basePath=generated;
            }
            return Register(name, agent, basePath, standalone, json);
        }

        private static string Register(string name, ChildAiSpec agent, string basePath, bool standalone, JavaScriptSerializer json)
        {
            var parameters = new Dictionary<string, object>
            {
                { "temperature", Math.Max(0.05, Math.Min(1.5, agent.Temperature)) }
            };
            var create = new Dictionary<string, object>
            {
                { "model", name }, { "stream", false }, { "parameters", parameters }, { "system", IdentityPrompt(agent) },
                { "files", new Dictionary<string, string> { { "model.gguf", UploadBlob(basePath) } } }
            };
            if (standalone)
            {
                create["template"] = ScratchTemplate;
                parameters.Add("stop", new[] { "<end>", "<user>" });
                parameters.Add("repeat_penalty", 1.25);
                parameters.Add("num_ctx", agent.ScratchContext);
            }

            byte[] body = Encoding.UTF8.GetBytes(json.Serialize(create));
            var request = LocalRequest("POST", "create", 600000);
            request.ContentType = "application/json";
            request.ContentLength = body.Length;
            using (var destination = request.GetRequestStream()) destination.Write(body, 0, body.Length);
            try
            {
                var result = json.Deserialize<Dictionary<string, object>>(ReadResponse(request));
                object status;
                if (!result.TryGetValue("status", out status) || !string.Equals(Convert.ToString(status), "success"))
                    throw new InvalidOperationException("Ollama did not finish registering the model.");
                return name;
            }
            catch (WebException ex)
            {
                if (ex.Response == null) throw;
                using (var response = ex.Response)
                using (var reader = new StreamReader(response.GetResponseStream()))
                    throw new InvalidOperationException("Ollama could not register the model. " + reader.ReadToEnd(), ex);
            }
        }

        private static void MergeAdapter(ChildAiSpec agent, string adapter, string output)
        {
            string python = ForgeEngine.GetTrainerPythonExe();
            string peft = Path.Combine(Path.GetDirectoryName(adapter), "peft_adapter");
            if (string.IsNullOrEmpty(python) || !File.Exists(Path.Combine(peft, "adapter_model.safetensors")) ||
                !File.Exists(Path.Combine(peft, "adapter_config.json")))
                throw new InvalidOperationException("Ollama requires merged weights. LMT needs the original PEFT adapter files to merge this model.");
            string script = Path.Combine(ForgeEngine.TrainerDir, "train_student.py");
            string args = "\"" + script + "\" --merge-ollama \"" + peft + "\" --merged-output \"" + output
                + "\" --base-model-id \"" + agent.StudentHfRepoId + "\"";
            string details = "";
            int exit = HardwareEngine.RunProcessStreamingCancellable(python, args,
                delegate(string line) { if (!string.IsNullOrWhiteSpace(line)) details = line.Trim(); }, null);
            if (exit != 0 || !File.Exists(output))
                throw new InvalidOperationException("LMT could not merge the trained model for Ollama. " + details);
        }

        private static string UploadBlob(string file)
        {
            using (var source = File.OpenRead(file))
            using (var sha = SHA256.Create())
            {
                string digest = "sha256:" + BitConverter.ToString(sha.ComputeHash(source)).Replace("-", "").ToLowerInvariant();
                try
                {
                    using (var present = LocalRequest("HEAD", "blobs/" + digest, 15000).GetResponse()) { }
                    return digest;
                }
                catch (WebException ex)
                {
                    using (var missing = ex.Response as HttpWebResponse)
                        if (missing == null || missing.StatusCode != HttpStatusCode.NotFound) throw;
                }
                source.Position = 0;
                var upload = LocalRequest("POST", "blobs/" + digest, 600000);
                upload.AllowWriteStreamBuffering = false;
                upload.ContentType = "application/octet-stream";
                upload.ContentLength = source.Length;
                using (var destination = upload.GetRequestStream()) source.CopyTo(destination);
                using (var response = upload.GetResponse()) { }
                return digest;
            }
        }

        private static void ConvertCheckpoint(ChildAiSpec agent, string output)
        {
                string source=agent.ScratchCheckpointPath;
                string python=ForgeEngine.GetTrainerPythonExe();
                if(!File.Exists(source)||!File.Exists(python))throw new InvalidOperationException("Check the checkpoint and trainer installation.");
                string script=Path.Combine(ForgeEngine.TrainerDir,"export_lmt.py");
                if(File.Exists(output))throw new IOException("Choose a new export destination.");
                string last="";
                int exit=HardwareEngine.RunProcessStreamingCancellable(python,"\""+script+"\" \""+source+"\" \""+output+"\" --noncommercial",delegate(string line){if(!string.IsNullOrWhiteSpace(line))last=line;},null);
                if(exit!=0||!File.Exists(output))throw new InvalidOperationException("Conversion failed. "+last);
                 
        }

        private static bool GetWeights(ChildAiSpec agent, out string basePath, out string adapter)
        {
            if(agent.ActuNativeOnly){
                basePath=null;adapter=null;return true;
            }
            bool standalone = !string.IsNullOrEmpty(agent.ScratchGgufPath) && File.Exists(agent.ScratchGgufPath);
            basePath = standalone ? agent.ScratchGgufPath : Path.Combine(LlamaEngine.GgufDir, agent.BaseGgufFile ?? "");
            adapter = standalone ? "" : agent.LoraAdapterPath;
            if (!standalone && (agent.TrainingMode == "scratch" || string.IsNullOrEmpty(adapter) || !File.Exists(adapter)))
                throw new InvalidOperationException("Train a custom GGUF or a GGUF LoRA adapter before exporting to Ollama.");
            if (!File.Exists(basePath)) throw new FileNotFoundException("The matching local GGUF base is missing.", basePath);
            return standalone;
        }

        public static string CreatePackage(ChildAiSpec agent, string destination, out string modelName)
        {
            modelName = GetModelName(agent.Name);
            string basePath, adapter;
            bool standalone = GetWeights(agent, out basePath, out adapter);

            string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            string package = Path.Combine(destination, modelName + "-ollama-" + suffix);
            string staging = package + ".building";
            Directory.CreateDirectory(staging);
            string destinationModel = Path.Combine(staging, "model.gguf");
            if(agent.ActuNativeOnly) ConvertCheckpoint(agent,destinationModel);
            else if (standalone) File.Copy(basePath, destinationModel);
            else MergeAdapter(agent, adapter, destinationModel);
            StringBuilder modelfile = new StringBuilder("FROM ./model.gguf\n");
            modelfile.Append("SYSTEM \"\"\"").Append(IdentityPrompt(agent)).Append("\"\"\"\n");
            if (standalone)
            {
                modelfile.Append("TEMPLATE \"\"\"").Append(ScratchTemplate).Append("\"\"\"\n");
                modelfile.Append("PARAMETER stop <end>\nPARAMETER stop <user>\nPARAMETER repeat_penalty 1.25\n");
                modelfile.Append("PARAMETER num_ctx ").Append(agent.ScratchContext).Append('\n');
            }
            modelfile.Append("PARAMETER temperature ").Append(Math.Max(0.05, Math.Min(1.5, agent.Temperature)).ToString(CultureInfo.InvariantCulture)).Append('\n');
            File.WriteAllText(Path.Combine(staging, "Modelfile"), modelfile.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(staging, "Import.txt"),
                "Open a shell in this folder and run:\r\nollama create " + modelName +
                " -f Modelfile\r\nollama run " + modelName + "\r\n", new UTF8Encoding(false));
            Directory.Move(staging, package);
            return package;
        }
    }
}
