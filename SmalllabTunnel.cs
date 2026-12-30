using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        bool startup = Array.Exists(args, arg => String.Equals(arg, "--startup", StringComparison.OrdinalIgnoreCase));
        bool firstInstance;
        using (var instance = new Mutex(true, @"Local\Smalllab.SshTunnel.Tray", out firstInstance))
        {
            if (!firstInstance)
            {
                if (!startup)
                    MessageBox.Show("程序已经运行。请在任务栏右下角找到 smalllab 托盘图标。", "smalllab 隧道");
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var tray = new TunnelTray(17897, startup))
                Application.Run(tray);
        }
    }
}

internal sealed class TunnelTray : ApplicationContext
{
    private readonly int remotePort;
    private readonly TrayIcons statusIcons;
    private readonly NotifyIcon icon;
    private readonly TrayMenu menu;
    private readonly System.Windows.Forms.Timer timer;
    private TunnelSession session;
    private string error;
    private int startupAttempts;
    private DateTime nextStartupAttempt;

    internal TunnelTray(int remotePort, bool startup)
    {
        this.remotePort = remotePort;
        statusIcons = new TrayIcons();
        menu = new TrayMenu(Toggle, () => MessageBox.Show(error, "smalllab 隧道",
            MessageBoxButtons.OK, MessageBoxIcon.Warning), ExitThread);
        icon = new NotifyIcon { ContextMenuStrip = menu };
        icon.MouseClick += (sender, args) => { if (args.Button == MouseButtons.Left) Toggle(); };
        timer = new System.Windows.Forms.Timer { Interval = 250 };
        timer.Tick += (sender, args) => CheckSession();
        ShowState("隧道已关闭", statusIcons.Disconnected, "开启隧道");
        icon.Visible = true;
        if (startup)
        {
            // Network / SSH agent may still be starting when Windows logs in.
            startupAttempts = 8;
            nextStartupAttempt = DateTime.UtcNow;
            ShowState("等待自动连接", statusIcons.Connecting, "取消连接");
            timer.Start();
        }
    }

    private void Toggle()
    {
        if (session != null || startupAttempts > 0)
        {
            startupAttempts = 0;
            CloseSession();
            ShowState("隧道已关闭", statusIcons.Disconnected, "开启隧道");
            return;
        }

        StartSession();
    }

    private void StartSession()
    {
        error = null;
        try
        {
            session = new TunnelSession(remotePort);
            ShowState("正在连接", statusIcons.Connecting, "关闭隧道");
            timer.Start();
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private void CheckSession()
    {
        if (session == null)
        {
            if (startupAttempts > 0 && DateTime.UtcNow >= nextStartupAttempt)
            {
                startupAttempts--;
                StartSession();
            }
            return;
        }
        if (session.HasExited)
        {
            string details = session.GetExitDetails();
            CloseSession();
            ShowError(details);
        }
        else if (session.IsReady)
        {
            startupAttempts = 0;
            ShowState("隧道已开启", statusIcons.Connected, "关闭隧道");
        }
        else if (session.Elapsed > TimeSpan.FromSeconds(20))
        {
            CloseSession();
            ShowError("SSH 启动超时。请确认本机可以连接 smalllab，再点击重试。");
        }
    }

    private void ShowError(string details)
    {
        timer.Stop();
        error = details;
        if (startupAttempts > 0)
        {
            nextStartupAttempt = DateTime.UtcNow.AddSeconds(15);
            ShowState("等待自动重试", statusIcons.Connecting, "取消连接");
            timer.Start();
            return;
        }
        ShowState("隧道连接失败", statusIcons.Failed, "重试开启隧道");
        icon.ShowBalloonTip(4000, "smalllab 隧道", "连接失败。右键托盘图标可查看错误。", ToolTipIcon.Error);
    }

    private void ShowState(string status, Icon picture, string action)
    {
        string tooltip = "smalllab · " + status;
        if (icon.Text != tooltip)
        {
            icon.Text = tooltip;
            icon.Icon = picture;
            menu.UpdateState(status, action, error != null);
        }
    }

    private void CloseSession()
    {
        timer.Stop();
        if (session == null)
            return;
        session.Dispose();
        session = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseSession();
            timer.Dispose();
            icon.Visible = false;
            icon.Dispose();
            statusIcons.Dispose();
            menu.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class TunnelSession : IDisposable
{
    private readonly int remotePort;
    private readonly Process ssh;
    private readonly SafeFileHandle job;
    private readonly string expectedForward;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly StringBuilder errors = new StringBuilder();
    private volatile bool ready;
    private bool started;

    internal TunnelSession(int remotePort)
    {
        this.remotePort = remotePort;
        string sshPath = Path.Combine(Environment.SystemDirectory, @"OpenSSH\ssh.exe");
        if (!File.Exists(sshPath))
            throw new FileNotFoundException("找不到 Windows OpenSSH 客户端。请在 Windows 可选功能中安装 OpenSSH 客户端。");

        expectedForward = "remote forward success for: listen 127.0.0.1:" + remotePort + ",";
        job = ProcessJob.Create();
        ssh = new Process { StartInfo = new ProcessStartInfo {
            FileName = sshPath,
            Arguments = "-v -N -T -o BatchMode=yes -o ExitOnForwardFailure=yes " +
                "-o StrictHostKeyChecking=yes -o UpdateHostKeys=no -o ConnectTimeout=8 " +
                "-o ServerAliveInterval=30 -o ServerAliveCountMax=3 " +
                "-R 127.0.0.1:" + remotePort + ":127.0.0.1:7897 smalllab",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        } };

        try
        {
            ssh.ErrorDataReceived += ReadSshMessage;
            started = ssh.Start();
            ProcessJob.Attach(job, ssh.Handle);
            ssh.BeginErrorReadLine();
        }
        catch
        {
            try { if (started && !ssh.HasExited) ssh.Kill(); }
            catch (InvalidOperationException) { }
            finally { Dispose(); }
            throw;
        }
    }

    internal bool HasExited { get { return ssh.HasExited; } }
    internal bool IsReady { get { return ready; } }
    internal TimeSpan Elapsed { get { return clock.Elapsed; } }

    private void ReadSshMessage(object sender, DataReceivedEventArgs args)
    {
        string line = args.Data;
        if (String.IsNullOrWhiteSpace(line))
            return;
        if (line.IndexOf(expectedForward, StringComparison.OrdinalIgnoreCase) >= 0)
            ready = true;
        if (line.StartsWith("debug", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("OpenSSH_", StringComparison.OrdinalIgnoreCase))
            return;
        lock (errors)
        {
            if (errors.Length < 1800)
                errors.AppendLine(line);
        }
    }

    internal string GetExitDetails()
    {
        ssh.WaitForExit();
        string detail;
        lock (errors)
            detail = errors.ToString().Trim();
        if (detail.IndexOf("remote port forwarding failed", StringComparison.OrdinalIgnoreCase) >= 0)
            return "服务器的 127.0.0.1:" + remotePort + " 端口绑定失败，可能已被另一台电脑或旧隧道占用。" +
                "请先关闭占用该端口的隧道，再重试；已连接的隧道不会被替换。也请检查服务器是否允许端口转发。\n\n" + detail;
        if (detail.Length == 0)
            return "SSH 隧道已断开。退出代码 " + ssh.ExitCode + "。";
        return detail;
    }

    public void Dispose()
    {
        job.Dispose();
        if (started)
            ssh.WaitForExit(1200);
        ssh.Dispose();
    }
}

internal static class ProcessJob
{
    // Closing the handle also closes the SSH connection if the tray app exits unexpectedly.
    private const uint KillOnClose = 0x2000;
    private const int ExtendedLimitInformation = 9;

    internal static SafeFileHandle Create()
    {
        SafeFileHandle job = CreateJobObject(IntPtr.Zero, null);
        var settings = new ExtendedLimits();
        settings.Basic.LimitFlags = KillOnClose;
        if (!job.IsInvalid && SetInformationJobObject(job, ExtendedLimitInformation, ref settings, Marshal.SizeOf(typeof(ExtendedLimits))))
            return job;
        int error = Marshal.GetLastWin32Error();
        job.Dispose();
        throw new Win32Exception(error);
    }

    internal static void Attach(SafeFileHandle job, IntPtr process)
    {
        if (!AssignProcessToJobObject(job, process))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTime, PerJobUserTime;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSet, MaximumWorkingSet;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperations, WriteOperations, OtherOperations;
        public ulong ReadBytes, WriteBytes, OtherBytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public IoCounters Io;
        public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref ExtendedLimits settings, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
}
