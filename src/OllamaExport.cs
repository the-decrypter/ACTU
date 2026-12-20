using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace ACTU
{
    internal static class OllamaExport
    {
        public static string CreatePackage(ChildAiSpec agent, string destination, out string modelName)
        {
            string safe = ToolsAndMemory.Sanitize(agent.Name).ToLowerInvariant().Replace('_', '-');
            modelName = string.IsNullOrEmpty(safe) ? "actu-model" : safe;
            string scratch = agent.ScratchGgufPath;
            bool standalone = !string.IsNullOrEmpty(scratch) && File.Exists(scratch);
            string basePath = standalone ? scratch : Path.Combine(LlamaEngine.GgufDir, agent.BaseGgufFile ?? "");
            if (!standalone && (agent.TrainingMode == "scratch" || string.IsNullOrEmpty(agent.LoraAdapterPath)
                || !File.Exists(agent.LoraAdapterPath)))
                throw new InvalidOperationException("Train a custom GGUF or a GGUF LoRA adapter before exporting to Ollama.");
            if (!File.Exists(basePath))
                throw new FileNotFoundException("The matching local GGUF base is missing.", basePath);

            string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            string package = Path.Combine(destination, modelName + "-ollama-" + suffix);
            string staging = package + ".building";
            Directory.CreateDirectory(staging);
            File.Copy(basePath, Path.Combine(staging, "model.gguf"));
            StringBuilder modelfile = new StringBuilder("FROM ./model.gguf\n");
            if (standalone)
            {
                modelfile.Append("TEMPLATE \"\"\"<user>{{ .Prompt }}<assistant>\"\"\"\n");
                modelfile.Append("PARAMETER stop <end>\nPARAMETER stop <user>\nPARAMETER repeat_penalty 1.25\n");
                modelfile.Append("PARAMETER num_ctx ").Append(agent.ScratchContext).Append('\n');
            }
            else
            {
                File.Copy(agent.LoraAdapterPath, Path.Combine(staging, "adapter.gguf"));
                modelfile.Append("ADAPTER ./adapter.gguf\n");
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
