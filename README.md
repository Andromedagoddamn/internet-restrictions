# Internet Restrictions

A lightweight Windows utility that lets you block or restore network access for any running application with a single click, using the built-in Windows Firewall.

**[Download for Windows](https://github.com/Andromedagoddamn/internet-restrictions/releases/latest/download/InternetRestrictions.exe)**

![Main window showing the application list and access control buttons](docs/screenshots/applications.png)

## How to Use

1. Run **InternetRestrictions.exe** (or the latest build from `builds/`) and approve the administrator elevation prompt.
2. Select an application by its process name and executable path. If you just launched it, click **Refresh**.
3. Click **Block Internet**. The checkbox in the last column indicates that a firewall block rule is active.
4. To restore access, select the same application and click **Allow Internet**.

Rules apply to both inbound and outbound traffic (including local network) and persist after closing the window. Blocking is tied to the `.exe` file path and applies to all instances of the application. If an app updates and its executable path changes, create a new rule for the updated file.

<details>
<summary>View window after blocking an app</summary>

![The notepad application with the Internet Blocked checkbox checked](docs/screenshots/blocked.png)

Both screenshots show the interface with a sample list of processes.

</details>

## Running the PowerShell Version

Open Windows PowerShell as Administrator in the project directory and run:

```powershell
powershell -ExecutionPolicy Bypass -File .\InternetRestrictions.ps1
```

## Building from Source

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /win32manifest:app.manifest /out:builds\InternetRestrictions1.exe InternetRestrictions.cs
```
