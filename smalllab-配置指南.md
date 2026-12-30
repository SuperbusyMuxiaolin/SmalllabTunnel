# smalllab 代理隧道配置指南

Codex 桌面端和 VS Code Remote-SSH 的 Codex 插件共用 `smalllab` 上的代理入口 `http://127.0.0.1:17897`。SSH 隧道把这个入口转到 Windows 上的代理 `127.0.0.1:7897`。两个客户端可以同时使用同一条隧道。

```text
smalllab 上的 Codex 和 VS Code 插件
    ↓ 127.0.0.1:17897
SSH 反向端口转发
    ↓ 127.0.0.1:7897
Windows 上的 HTTP 代理
```

## 日常使用

1. 启动 Windows 上的代理，确认 HTTP 或混合代理端口是 `7897`。
2. 第一次切换到托盘程序时，如果原来的 PowerShell `ssh -N` 隧道还在运行，在那个窗口按 `Ctrl+C` 释放服务器上的 `17897` 端口。
3. 双击 `SmalllabTunnel.exe`，在任务栏右下角找到 `smalllab` 图标。图标可能收在 `^` 展开菜单里。
4. 左键单击图标开关隧道。**绿色连环**表示已连接，**灰色断链**表示已关闭，琥珀色时钟表示正在连接，红色感叹号表示连接失败。右键菜单用文字显示状态和操作。退出会关闭由程序启动的隧道。
5. 图标显示「隧道已开启」后，照常连接 Codex 桌面端和 VS Code。使用期间保持 Windows 代理和托盘隧道运行。

程序适用于 Windows x64，调用系统自带的 OpenSSH 客户端。手动启动时默认关闭隧道，使用当前 Windows 用户的 SSH 配置。首次连接的新主机需要先在 PowerShell 里运行 `ssh smalllab`，核对主机指纹后确认，以便留存主机记录。

## 开机自启

右键托盘图标，点击「开机自启：未开启」，切换成「开机自启：已开启」即可。再次点击可以关闭。默认不启用，不需要管理员权限，只影响当前 Windows 用户。

开启后，**当前用户登录 Windows 时**程序会在后台启动，并自动连接隧道。若网络或 SSH agent 尚未就绪，会间隔 15 秒重试，最多尝试 8 次；成功后停止重试，全部失败后显示错误，可以手动重试。等待或连接过程中，左键图标或点击「取消连接／关闭隧道」即可停止本次自动连接。已经连通后断线，仍需手动重试。

手动双击启动仍默认关闭隧道。开启自启不会立即改变当前连接；退出程序会关闭当前连接，但保留下次登录自启的设置。请让本机代理也在登录后启动，隧道连接成功不代表代理已可用。

自启项保存在当前用户的 `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`，名称为 `SmalllabTunnel`，指向当前程序的完整路径并带有 `--startup` 参数。请把程序放在固定目录；移动程序后，在新位置重新开启自启，删除程序前先关闭自启。如果在 Windows 的「启动应用」中禁用了本程序，也需要在那里重新启用。

## 两台电脑同时连接

**按当前配置，两台电脑同时开启隧道会冲突**：它们都会申请监听同一台服务器的 `127.0.0.1:17897`，这个地址和端口只能由一条隧道占用。先连接成功的继续运行，后连接的会报远端端口绑定失败，不会把原来的连接顶掉。本机的 `7897` 位于各自电脑上，不会相互冲突。

- **轮流使用**：在电脑 A 关闭隧道，再在电脑 B 开启。如果 A 直接断网或休眠，服务器可能需要一段时间才会释放旧连接；此时稍后重试。两台电脑都要分别配置 `smalllab` 的 SSH 登录和本机代理。
- **两台都要连接服务器工作**：可以只让其中一台提供隧道。服务器上使用 `http://127.0.0.1:17897` 的进程会共用这台电脑的代理，与从哪台电脑登录服务器无关。提供代理的电脑需要保持联网、代理和隧道运行。
- **两台都要提供独立隧道**：需要不同的服务器端口，例如 A 用 `17897`、B 用 `17898`，再让服务器上对应进程使用各自的代理地址。目前托盘程序的服务器端口固定为 `17897`。B 可以临时使用下面的命令。如果服务器按下文配置，代理仍指向 A 的 `17897`，不会自动切换到 B。

  ```powershell
  ssh -N -T -o ExitOnForwardFailure=yes -o ServerAliveInterval=30 -o ServerAliveCountMax=3 -R 127.0.0.1:17898:127.0.0.1:7897 smalllab
  ```

通常建议只在负责提供代理的电脑上启用隧道自启。

## Windows SSH 配置

托盘程序固定使用 SSH 别名 `smalllab`。如果已能用该别名登录，保留现有配置即可。首次配置时，在 Windows 的 `%USERPROFILE%\.ssh\config` 中添加下面的示例，将 `HostName`、`User`、`IdentityFile` 分别替换为服务器地址、登录用户名和本机私钥路径，按需调整端口。真实配置和私钥请留在本机，不要提交到仓库。

```sshconfig
Host smalllab
    HostName ssh.example.com
    User your_username
    Port 22
    IdentityFile ~/.ssh/your_private_key
```

将对应的公钥添加到服务器上登录用户的 `~/.ssh/authorized_keys`。托盘程序使用后台登录。如果私钥设置了口令，先把它加载到 Windows 的 `ssh-agent`。在 PowerShell 中运行下面的命令，成功时会显示实际的远端用户名。

```powershell
ssh -o BatchMode=yes smalllab whoami
```

## 服务器端统一配置

以下配置适用于使用 Bash 的远端账户。

1. 用 SSH 登录服务器后，编辑自己的 `~/.bashrc`，把下面四行放在文件顶部，位于非交互 shell 的 `return` 判断之前。

   ```bash
   export HTTP_PROXY=http://127.0.0.1:17897
   export HTTPS_PROXY="$HTTP_PROXY"
   export http_proxy="$HTTP_PROXY"
   export https_proxy="$HTTP_PROXY"
   ```

2. 确认 Bash 的登录启动文件会加载 `~/.bashrc`。如果尚未加载，在实际生效的登录文件（`~/.bash_profile`、`~/.bash_login` 或 `~/.profile`）中加入下面的代码。代理地址只在 `~/.bashrc` 设置一次。

   ```bash
   if [ -n "$BASH_VERSION" ] && [ -f "$HOME/.bashrc" ]; then
       . "$HOME/.bashrc"
   fi
   ```

3. 新进程会读取配置。首次配置或更换代理地址后，如果已有客户端进程还在使用旧环境，分别刷新一次。

   - **Codex 桌面端**。在服务器的 Bash 登录会话里运行 `codex app-server daemon restart`，然后在桌面端重新连接 `smalllab`。如果有远端 Codex 任务正在运行，等任务结束后再重启。
   - **VS Code Remote-SSH**。保存编辑内容，按 `Ctrl+Shift+P`，执行 **Remote-SSH: Kill VS Code Server on Host...**，选择 `smalllab`，然后重新连接。

   如果 `smalllab` 的登录会话提示找不到 `codex`，可以直接调用当前桌面端管理的可执行文件。

   ```bash
   "$HOME/.codex/packages/app-server-daemon/current/bin/codex" app-server daemon restart
   ```

## 验证与排查

在服务器上运行这两条。第一条会显示远端 `127.0.0.1:17897` 正在监听。第二条通过 Bash 登录环境测试访问，正常时返回 `HTTP 200`。

```bash
ss -ltn 'sport = :17897'
bash -lc 'curl -sS --max-time 10 -o /dev/null -w "HTTP %{http_code}\n" https://chatgpt.com/'
```

- **提示远端端口绑定失败**。确认旧 PowerShell 隧道或另一台电脑的隧道已关闭；若仍失败，检查服务器是否允许端口转发。也可以查看托盘右键菜单中的错误详情。
- **图标显示已开启，但访问超时**。检查 Windows 代理是否仍在运行，HTTP 或混合端口是否仍是 `7897`。
- **服务器能访问，但 VS Code 仍显示账户加载失败**。确认代理设置在 `~/.bashrc` 的提前返回之前，并按上面的步骤重启 VS Code Server。

需要临时改回 PowerShell 时，先关闭托盘隧道，再运行下面这条。维持窗口打开，按 `Ctrl+C` 结束。

```powershell
ssh -N -T -o ExitOnForwardFailure=yes -o ServerAliveInterval=30 -o ServerAliveCountMax=3 -R 127.0.0.1:17897:127.0.0.1:7897 smalllab
```
