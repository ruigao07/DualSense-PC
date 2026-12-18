using System.ComponentModel;
using System.Diagnostics;
using DualSensePcController.Core;

namespace DualSensePcController;

static class ServicePrompt
{
    static int asked;

    public static void Ask(string language, bool force = false)
    {
        if (InputInstall.IsRunning() && InputInstall.MatchesApp())
            return;
        if (!force && Interlocked.Exchange(ref asked, 1) == 1)
            return;
        Interlocked.Exchange(ref asked, 1);
        try
        {
            var answer = System.Windows.MessageBox.Show(
                UiText.InstallService(language),
                "DualSense PC",
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Information);
            if (answer != System.Windows.MessageBoxResult.Yes)
                return;
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
                return;
            var path = exe;
            ThreadPool.QueueUserWorkItem(_ => Install(path));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("安装输入服务失败。 " + ex.Message);
        }
    }

    static void Install(string exe)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--install-input-service",
                UseShellExecute = true,
                Verb = "runas"
            });
            process?.WaitForExit(20000);
            InputClient.ForgetPause();
            InputClient.Probe();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // The administrator prompt was dismissed.
        }
        catch (Exception ex)
        {
            ErrorLog.Write("安装输入服务失败。 " + ex.Message);
        }
    }
}
