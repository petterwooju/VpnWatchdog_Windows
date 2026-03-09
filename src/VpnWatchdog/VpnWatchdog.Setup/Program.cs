using System.Diagnostics;

namespace VpnWatchdog.Setup;

internal static class Program
{
    /// <summary>
    /// A tiny MSI bootstrapper that always runs elevated (UAC prompt)
    /// and then launches msiexec to install VpnWatchdog.msi.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            static void Run(string fileName, string arguments)
            {
                var p = Process.Start(new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                p?.WaitForExit();
            }

            // 0) Best-effort: stop service to prevent file-in-use during reinstall
            // (Service recovery may restart it; we temporarily disable start.)
            Run("sc.exe", "stop \"VpnWatchdog\"");
            Run("sc.exe", "config \"VpnWatchdog\" start= disabled");

            // 1) Resolve MSI path
            // Priority: first arg -> same folder -> fallback to current directory.
            var exeDir = AppContext.BaseDirectory;
            var defaultMsi = Path.Combine(exeDir, "VpnWatchdog.msi");

            var msiPath = args.Length >= 1 ? args[0] : defaultMsi;
            msiPath = Path.GetFullPath(msiPath);

            if (!File.Exists(msiPath))
            {
                // No fancy UI to keep dependencies minimal.
                Console.Error.WriteLine($"MSI not found: {msiPath}");
                return 2;
            }

            // 2) Prepare log path
            var logPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "VpnWatchdog",
                "logs",
                $"msi-install-{DateTime.Now:yyyyMMdd-HHmmss}.log");

            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);

            // 3) Launch msiexec
            // /i: install
            // /norestart: don't reboot automatically
            // /l*v: verbose log
            var psi = new ProcessStartInfo
            {
                FileName = "msiexec.exe",
                // /qn: fully silent (prevents Midscene/accidental UI cancel)
                // /norestart: don't reboot automatically
                // /l*v: verbose log
                // Force reinstall all files even if same version is already installed.
                // REINSTALLMODE=vomus: rewrite older versions, reinstall if missing/old, etc.
                Arguments = $"/i \"{msiPath}\" REINSTALL=ALL REINSTALLMODE=vomus /qn /norestart /l*v \"{logPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using var p = Process.Start(psi);
            if (p is null)
            {
                Console.Error.WriteLine("Failed to start msiexec.");
                return 3;
            }

            p.WaitForExit();

            // 0 = success, 3010 = success (reboot required)
            if (p.ExitCode == 0 || p.ExitCode == 3010)
            {
                // Restore service start mode and start it
                Run("sc.exe", "config \"VpnWatchdog\" start= auto");
                Run("sc.exe", "start \"VpnWatchdog\"");
                return 0;
            }

            Console.Error.WriteLine($"msiexec failed. ExitCode={p.ExitCode}. Log={logPath}");
            return p.ExitCode;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
    }
}
