/**
 * LocalPDF Studio - Offline PDF Toolkit
 * ======================================
 * 
 * @author      Md. Alinur Hossain <alinur1160@gmail.com>
 * @license     AGPL 3.0 (GNU Affero General Public License version 3)
 * @website     https://alinur1.github.io/LocalPDF_Studio_Website/
 * @repository  https://github.com/Alinur1/LocalPDF_Studio
 * 
 * Copyright (c) 2025 Md. Alinur Hossain. All rights reserved.
 * 
 * Architecture:
 * - Frontend: Electron + HTML/CSS/JS
 * - Backend: ASP.NET Core Web API, Python
 * - PDF Engine: PdfSharp + Mozilla PDF.js
**/


using LocalPDF_Studio_api.BLL.Interfaces;
using LocalPDF_Studio_api.BLL.Utils;
using LocalPDF_Studio_api.DAL.Models.LockUnlockPdfModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace LocalPDF_Studio_api.BLL.Services
{
    public class PdfRepairService : IPdfRepairInterface
    {
        private readonly ILogger<PdfRepairService> _logger;
        private readonly string _pythonExePath;
        private readonly string _scriptPath;
        private readonly string _vendorPath;

        public PdfRepairService(ILogger<PdfRepairService> logger)
        {
            _logger = logger;

            // AppContext.BaseDirectory should be '.../assets/backend_win/', '.../assets/backend_linux/' and '.../assets/backend_mac/'.
            var baseDir = AppContext.BaseDirectory;
            bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            _pythonExePath = Path.Combine(baseDir, "PyBackend", "Engine", isWindows ? "python.exe" : "bin/python3");
            _scriptPath = Path.Combine(baseDir, "PyBackend", "Scripts", "localpdf_studio_python.py");
            _vendorPath = Path.Combine(baseDir, "PyBackend", "vendor");
        }

        public string Repair(string filePath, string? password = null)
        {
            if (!File.Exists(filePath))
                throw new FileNotFoundException($"File not found: {filePath}", filePath);

            if (!File.Exists(_pythonExePath))
                throw new FileNotFoundException($"Python Engine not found: {_pythonExePath}");

            string outputPath = Path.Combine(Path.GetTempPath(), $"localpdf_repair_{Guid.NewGuid():N}.pdf");
            string requestPath = Path.Combine(Path.GetTempPath(), $"localpdf_repair_{Guid.NewGuid():N}.json");

            try
            {
                var payload = new
                {
                    file_path = filePath,
                    output_path = outputPath,
                    password
                };
                File.WriteAllText(requestPath, JsonSerializer.Serialize(payload));

                var (stdout, stderr, exitCode) = RunPython(requestPath);

                if (exitCode != 0)
                    throw new InvalidOperationException($"PDF repair process failed (Code {exitCode}): {stderr}");

                var result = PythonJsonParser.CleanAndDeserialize<PythonPdfRepairResult>(stdout);

                if (!result.Success || string.IsNullOrWhiteSpace(result.OutputPath) || !File.Exists(result.OutputPath))
                    throw new InvalidOperationException(result.Error ?? "PDF repair did not produce an output file.");

                _logger.LogInformation("PDF repair produced: {OutputPath}", result.OutputPath);
                return result.OutputPath;
            }
            catch
            {
                DeleteFileIfExists(outputPath);
                throw;
            }
            finally
            {
                DeleteFileIfExists(requestPath);
            }
        }

        private (string StdOut, string StdErr, int ExitCode) RunPython(string requestPath)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = _pythonExePath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            // Use ArgumentList so each value is passed as a discrete OS argument.
            startInfo.ArgumentList.Add(_scriptPath);
            startInfo.ArgumentList.Add("repair_pdf");
            startInfo.ArgumentList.Add(requestPath);
            startInfo.EnvironmentVariables["PYTHONPATH"] = _vendorPath;

            using var process = new Process { StartInfo = startInfo };
            process.Start();

            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(120_000))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* Cleanup best effort */ }
                throw new TimeoutException("PDF repair process timed out.");
            }

            Task.WaitAll(outputTask, errorTask);

            return (outputTask.Result.Trim(), errorTask.Result.Trim(), process.ExitCode);
        }

        private static void DeleteFileIfExists(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;

            try { File.Delete(path); } catch { /* Cleanup best effort */ }
        }
    }
}
