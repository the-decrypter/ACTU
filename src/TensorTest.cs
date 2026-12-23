using System.IO;
namespace ACTU { public static class TensorTest {
public static string RunTensorBenchmark()
        {
            string py = ForgeEngine.GetTrainerPythonExe();
            if (string.IsNullOrEmpty(py)) return "PyTorch CUDA Trainer venv is not installed yet. Open Tools and set up the trainer first.";
            string script = Path.Combine(ForgeEngine.TrainerDir, "bench_tensor.py");
            if (!File.Exists(script)) return "Missing trainer\\bench_tensor.py.";
            string outTxt = HardwareEngine.RunProcessCapture(py, "\"" + script + "\"", 60000);
            return string.IsNullOrEmpty(outTxt) ? "Benchmark returned no output." : outTxt;
        }

        }}
