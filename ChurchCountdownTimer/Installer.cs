using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace ChurchCountdownTimer;

/// <summary>
/// The one exe is also its own installer and updater: run a newer copy and it offers to
/// install or update, makes Desktop and Start menu shortcuts (replacing the old version's
/// "Church Countdown Timer" desktop shortcut) and adds itself to Windows' "Uninstall a program" list.
/// Installs for the current Windows user, so it needs no administrator password.
/// </summary>
internal static class Installer
{
    private const string AppName = "Church Countdown Timer";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ChurchCountdownTimer";

    public static string InstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);
    public static string InstalledExe => Path.Combine(InstallDir, "ChurchCountdownTimer.exe");
    private static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");
    private static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");

    private static string CurrentExe => Environment.ProcessPath ?? "";
    private static Version CurrentVersion => typeof(Installer).Assembly.GetName().Version ?? new Version(0, 0);

    private static Version? InstalledVersion
    {
        get
        {
            if (!File.Exists(InstalledExe)) return null;
            var v = FileVersionInfo.GetVersionInfo(InstalledExe).FileVersion;
            return Version.TryParse(v, out var parsed) ? parsed : new Version(0, 0);
        }
    }

    /// <summary>Returns true when this process should carry on and open the timer.</summary>
    public static bool HandleStartup(string[] args)
    {
        if (args.Contains("--uninstall")) { Uninstall(); return false; }
        if (string.Equals(CurrentExe, InstalledExe, StringComparison.OrdinalIgnoreCase)) return true;
        if (args.Contains("--portable")) return true;

        var installed = InstalledVersion;
        string question = installed == null
            ? $"Install {AppName} {Short(CurrentVersion)} on this computer?\n\nThis adds it to the Desktop and Start menu."
            : installed < CurrentVersion
                ? $"Update {AppName} from {Short(installed)} to {Short(CurrentVersion)}?\n\nYour settings are kept."
                : $"{AppName} {Short(installed)} is already installed.\n\nReinstall it from this file?";
        var answer = MessageBox.Show(question + "\n\nYes = install and open\nNo = just open this copy without installing",
            AppName, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Cancel) return false;
        if (answer == MessageBoxResult.No) return true;

        if (!CloseRunningCopies()) return false;
        try
        {
            Install();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not install: {ex.Message}\n\nThis copy will open instead.", AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
            return true;
        }
        Process.Start(new ProcessStartInfo(InstalledExe) { UseShellExecute = true, WorkingDirectory = InstallDir });
        return false;
    }

    private static string Short(Version v) => $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";

    private static bool CloseRunningCopies()
    {
        var me = Environment.ProcessId;
        // Match any copy, whatever its file is called (ChurchCountdownTimer-Setup.exe, "...Setup 2.2.exe", ...).
        var others = Process.GetProcesses()
            .Where(p => p.Id != me && p.ProcessName.Contains("Countdown", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (others.Count == 0) return true;
        var ok = MessageBox.Show("The timer is open right now. Close it so it can be updated?\n\n" +
                                 "(If it is on screen during a service, choose No and update afterwards.)",
            AppName, MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (ok != MessageBoxResult.Yes) return false;
        foreach (var p in others)
        {
            try { p.CloseMainWindow(); if (!p.WaitForExit(5000)) { p.Kill(); p.WaitForExit(3000); } } catch { }
        }
        return true;
    }

    private static void Install()
    {
        Directory.CreateDirectory(InstallDir);
        File.Copy(CurrentExe, InstalledExe, overwrite: true);
        CreateShortcut(DesktopLink, InstalledExe);
        CreateShortcut(StartMenuLink, InstalledExe);

        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", AppName);
        key.SetValue("DisplayVersion", Short(CurrentVersion));
        key.SetValue("Publisher", "Church Timer App");
        key.SetValue("DisplayIcon", InstalledExe);
        key.SetValue("InstallLocation", InstallDir);
        key.SetValue("UninstallString", $"\"{InstalledExe}\" --uninstall");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", (int)(new FileInfo(InstalledExe).Length / 1024), RegistryValueKind.DWord);
    }

    private static void Uninstall()
    {
        if (MessageBox.Show($"Remove {AppName} from this computer?", AppName, MessageBoxButton.YesNo, MessageBoxImage.Question)
            != MessageBoxResult.Yes) return;
        foreach (var link in new[] { DesktopLink, StartMenuLink })
            try { if (File.Exists(link)) File.Delete(link); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
        // The exe cannot delete itself while running; let a short-lived command do it after we exit.
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c timeout /t 2 /nobreak >nul & rmdir /s /q \"{InstallDir}\"")
        { CreateNoWindow = true, UseShellExecute = false });
        MessageBox.Show($"{AppName} has been removed. Your settings were left in case you reinstall.", AppName);
    }

    private static void CreateShortcut(string linkPath, string target)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is unavailable");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic link = shell.CreateShortcut(linkPath);
        link.TargetPath = target;
        link.WorkingDirectory = Path.GetDirectoryName(target);
        link.IconLocation = target + ",0";
        link.Description = "Countdown timer for services and events";
        link.Save();
    }
}
