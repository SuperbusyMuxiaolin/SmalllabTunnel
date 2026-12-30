using System;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class StartupTests
{
    [STAThread]
    private static int Main()
    {
        try
        {
            RegistrationRoundTrip();
            StartupRetryAndCancellation();
            Console.WriteLine("PASS: registration round trip, quoted path, retry scheduling, cancellation, manual startup.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static void RegistrationRoundTrip()
    {
        const string runPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string valueName = "SmalllabTunnel";
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(runPath))
        {
            object previous = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            RegistryValueKind previousKind = previous == null ? RegistryValueKind.String : key.GetValueKind(valueName);
            try
            {
                StartupRegistration.SetEnabled(false);
                Assert(!StartupRegistration.IsEnabled(), "Disable must remove registration.");
                StartupRegistration.SetEnabled(true);
                Assert(StartupRegistration.IsEnabled(), "Enable must persist registration.");
                Assert(Object.Equals(key.GetValue(valueName), "\"" + Application.ExecutablePath + "\" --startup"),
                    "Executable path with spaces must be quoted and include the startup argument.");
                Assert(key.GetValueKind(valueName) == RegistryValueKind.String, "Registration must be REG_SZ.");
                key.SetValue(valueName, "\"C:\\old location\\SmalllabTunnel.exe\" --startup");
                Assert(!StartupRegistration.IsEnabled(), "A moved executable must not report enabled at its new path.");
                StartupRegistration.SetEnabled(true);
                Assert(StartupRegistration.IsEnabled(), "Re-enabling must update the executable path.");
                StartupRegistration.SetEnabled(false);
                StartupRegistration.SetEnabled(false);
                Assert(key.GetValue(valueName) == null, "Repeated disable must be safe.");
            }
            finally
            {
                if (previous == null)
                    key.DeleteValue(valueName, false);
                else
                    key.SetValue(valueName, previous, previousKind);
            }
            Assert(Object.Equals(key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames), previous),
                "The original startup setting must be restored after the test.");
        }
    }

    private static void StartupRetryAndCancellation()
    {
        Application.EnableVisualStyles();
        using (var tray = new TunnelTray(17897, false))
        {
            Assert(Field<int>(tray, "startupAttempts") == 0, "Manual launch must not auto-connect.");
            Assert(!Field<Timer>(tray, "timer").Enabled, "Manual launch must leave the timer stopped.");
        }
        using (var tray = new TunnelTray(17897, true))
        {
            Assert(Field<int>(tray, "startupAttempts") == 8, "Login launch must schedule eight attempts.");
            Assert(Field<Timer>(tray, "timer").Enabled, "Login launch must start checking.");
            Call(tray, "ShowError", "Test: network not ready");
            double delay = (Field<DateTime>(tray, "nextStartupAttempt") - DateTime.UtcNow).TotalSeconds;
            Assert(delay > 13 && delay <= 15, "An initial failure must schedule a retry in 15 seconds.");
            Assert(Field<Timer>(tray, "timer").Enabled, "A pending retry must keep checking.");
            Call(tray, "Toggle");
            Assert(Field<int>(tray, "startupAttempts") == 0, "Toggle must cancel pending startup attempts.");
            Assert(!Field<Timer>(tray, "timer").Enabled, "Cancel must stop checking.");
        }
    }

    private static T Field<T>(object target, string name)
    {
        return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    }

    private static void Call(object target, string name, params object[] arguments)
    {
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, arguments);
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }
}
