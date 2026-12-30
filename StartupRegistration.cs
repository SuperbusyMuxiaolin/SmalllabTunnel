using System;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SmalllabTunnel";

    internal static bool IsEnabled()
    {
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
            return key != null && String.Equals(key.GetValue(ValueName) as string,
                Command(), StringComparison.OrdinalIgnoreCase);
    }

    internal static void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            string command = Command();
            if (command.Length > 260)
                throw new InvalidOperationException("程序路径过长，请先把程序移到较短的固定路径再开启自启。");
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                key.SetValue(ValueName, command, RegistryValueKind.String);
        }
        else
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                if (key != null)
                    key.DeleteValue(ValueName, false);
        }
    }

    private static string Command()
    {
        return "\"" + Application.ExecutablePath + "\" --startup";
    }
}
