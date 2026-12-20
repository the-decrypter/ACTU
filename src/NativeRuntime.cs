using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ACTU
{
    internal static class NativeRuntime
    {
        private static readonly object Calls = new object();
        private static readonly object State = new object();
        private static Process worker;
        private static string loadedPath;
        private static DateTime loadedTimestamp;
        private static string device;
        private static bool canGenerate;
        private static bool closing;

        internal static string Warm(string path, bool requireCuda = false)
        {
            lock (Calls)
            {
                Ensure(path, requireCuda);
                if (requireCuda && !canGenerate)
                    throw new InvalidOperationException("The selected native teacher did not pass its held-out answer threshold.");
                return device;
            }
        }

        internal static string Reply(string path, string prompt, double temperature, int limit, bool requireCuda = false)
        {
            lock (Calls)
            {
                Process process = Ensure(path, requireCuda);
                if (requireCuda && !canGenerate)
                    throw new InvalidOperationException("The selected native teacher did not pass its held-out answer threshold.");
                var json = new JavaScriptSerializer();
                try
                {
                    byte[] payload = Encoding.UTF8.GetBytes(json.Serialize(new { prompt, temperature, limit }) + "\n");
                    Stream input = process.StandardInput.BaseStream;
                    input.Write(payload, 0, payload.Length);
                    input.Flush();
                    return Convert.ToString(Read(process, 120000)["answer"]);
                }
                catch
                {
                    Release();
                    throw;
                }
            }
        }

        private static Process Ensure(string path, bool requireCuda)
        {
            Process process;
            DateTime stamp = File.GetLastWriteTimeUtc(path);
            lock (State)
            {
                if (closing) throw new InvalidOperationException("ACTU is closing.");
                if (worker != null && !worker.HasExited && loadedPath == path && loadedTimestamp == stamp &&
                    (!requireCuda || device == "cuda")) return worker;
                Release();
                string python = ForgeEngine.GetTrainerPythonExe();
                if (string.IsNullOrEmpty(python)) throw new InvalidOperationException("Set up the ACTU trainer in Hardware first.");
                string script = Path.Combine(ForgeEngine.TrainerDir, "native_runtime.py");
                var start = new ProcessStartInfo(python, MainWindow.QuoteProcessArgument(script) +
                    " --checkpoint " + MainWindow.QuoteProcessArgument(path) + (requireCuda ? " --require-cuda" : ""))
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                start.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                process = Process.Start(start);
                worker = process;
                process.ErrorDataReceived += delegate { };
                process.BeginErrorReadLine();
            }
            try
            {
                var initial = Read(process, 90000);
                device = Convert.ToString(initial["device"]);
                canGenerate = Convert.ToBoolean(initial["can_generate"]);
                loadedPath = path;
                loadedTimestamp = stamp;
                return process;
            }
            catch
            {
                Release();
                throw;
            }
        }

        private static Dictionary<string, object> Read(Process process, int timeout)
        {
            Task<string> line = process.StandardOutput.ReadLineAsync();
            if (!line.Wait(timeout)) throw new TimeoutException("The ACTU runtime did not respond in time.");
            if (string.IsNullOrWhiteSpace(line.Result)) throw new InvalidOperationException("The ACTU runtime stopped.");
            var payload = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(line.Result);
            object error;
            if (payload.TryGetValue("error", out error)) throw new InvalidOperationException(Convert.ToString(error));
            return payload;
        }

        internal static void Release(bool shutdown = false)
        {
            lock (State)
            {
                closing |= shutdown;
                var process = worker;
                worker = null;
                loadedPath = "";
                if (process == null) return;
                try { process.StandardInput.Close(); }
                catch (IOException) { }
                try { if (!process.HasExited) process.Kill(); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
                process.Dispose();
            }
        }
    }
}
