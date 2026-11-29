using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;

namespace RevitCDE.Server.Controllers
{
    [ApiController]
    public class UpdatesController : ControllerBase
    {
        private static readonly string SolutionRoot = FindSolutionRoot();

        private static string FindSolutionRoot()
        {
            string dir = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(dir))
            {
                if (Directory.Exists(Path.Combine(dir, "src")) || System.IO.File.Exists(Path.Combine(dir, "RevitCDE.slnx")))
                {
                    return dir;
                }
                dir = Path.GetDirectoryName(dir);
            }
            return AppContext.BaseDirectory;
        }

        private static string ResolvePluginFile(string fileName, params string[] fallbackDirs)
        {
            string cloudBundle = Path.Combine(AppContext.BaseDirectory, "plugin_bundle", fileName);
            if (System.IO.File.Exists(cloudBundle)) return cloudBundle;

            string repoBundle = Path.Combine(SolutionRoot, "plugin_bundle", fileName);
            if (System.IO.File.Exists(repoBundle)) return repoBundle;

            foreach (var dir in fallbackDirs)
            {
                string candidate = Path.Combine(dir, fileName);
                if (System.IO.File.Exists(candidate)) return candidate;
            }
            return cloudBundle;
        }

        [HttpGet("api/updates/check")]
        public ActionResult CheckForUpdates([FromQuery] string? currentVersion)
        {
            string pluginDll = ResolvePluginFile("RevitCDE.Plugin.dll", Path.Combine(SolutionRoot, "src", "RevitCDE.Plugin", "bin", "Debug"));
            DateTime lastModified = System.IO.File.Exists(pluginDll)
                ? System.IO.File.GetLastWriteTimeUtc(pluginDll)
                : DateTime.UtcNow;

            string latestVer = "2.0.0";

            return Ok(new
            {
                LatestVersion = latestVer,
                LastBuildTimeUtc = lastModified,
                DownloadUrl = "/api/updates/bundle.zip",
                InstallerUrl = "/api/installer/download",
                ReleaseNotes = "Portal Cliente minimalista, Branding corporativo, Niveles anti-obstrucción, Corte Gumball/Section Box con Hatch y Exportación BCF 2.1."
            });
        }

        [HttpGet("api/updates/bundle.zip")]
        public Task<IActionResult> DownloadUpdateBundle()
        {
            string pluginDir = Path.Combine(SolutionRoot, "src", "RevitCDE.Plugin", "bin", "Debug");
            string loaderDir = Path.Combine(SolutionRoot, "src", "RevitCDE.Loader", "bin", "Debug");
            string coreDir = Path.Combine(SolutionRoot, "src", "RevitCDE.Core", "bin", "Debug", "netstandard2.0");

            var filesToZip = new[]
            {
                ResolvePluginFile("RevitCDE.Plugin.dll", pluginDir),
                ResolvePluginFile("RevitCDE.Core.dll", pluginDir, coreDir),
                ResolvePluginFile("RevitCDE.Loader.dll", loaderDir)
            };

            var memoryStream = new MemoryStream();
            using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, leaveOpen: true))
            {
                var added = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in filesToZip)
                {
                    if (System.IO.File.Exists(file))
                    {
                        string name = Path.GetFileName(file);
                        if (added.Add(name))
                        {
                            archive.CreateEntryFromFile(file, name, CompressionLevel.Optimal);
                        }
                    }
                }
            }

            memoryStream.Position = 0;
            return Task.FromResult<IActionResult>(File(memoryStream, "application/zip", "RevitCDE_Bundle.zip"));
        }

        [HttpGet("api/installer/download")]
        public IActionResult DownloadInstaller()
        {
            string[] possiblePaths = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "plugin_bundle", "RevitCDE-Setup.exe"),
                Path.Combine(SolutionRoot, "plugin_bundle", "RevitCDE-Setup.exe"),
                Path.Combine(SolutionRoot, "src", "RevitCDE.Installer", "bin", "Release", "net48", "RevitCDE-Setup.exe"),
                Path.Combine(SolutionRoot, "src", "RevitCDE.Installer", "bin", "Debug", "net48", "RevitCDE-Setup.exe")
            };

            string? installerPath = System.Linq.Enumerable.FirstOrDefault(possiblePaths, System.IO.File.Exists);
            if (string.IsNullOrEmpty(installerPath))
            {
                return NotFound("El instalador RevitCDE-Setup.exe aún no ha sido compilado en el servidor.");
            }

            var stream = new FileStream(installerPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return File(stream, "application/vnd.microsoft.portable-executable", "RevitCDE-Setup.exe");
        }
    }
}
