
# CMCore for Windows

CMCore is a native Windows desktop control center for managing my Ubuntu workstation (OpenBench) and Samsung TV from one interface. It brings frequently used power, remote access, hardware monitoring, media, and television controls together on the local network.

Built in C# with .NET 10 and WPF, the project emphasizes a consistent interface, on-demand connections, clear feedback, and service-level separation of responsibilities.

## Features

| Area | Capabilities |
| --- | --- |
| Dashboard | Device availability, quick power and remote controls, manual or interval-based refresh |
| OpenBench | Wake-on-LAN, restart and shutdown, CPU/GPU/memory/storage readings, media controls |
| Remote access | SSH terminal, mirrored or extended GNOME desktop through an SSH tunnel, Deskflow keyboard and mouse sharing |
| Samsung TV | Wake and power toggle, navigation, channels, inputs, mute, volume control, pairing |
| Settings | Connection diagnostics, local configuration access, application information |

Hardware monitoring is optional. Requests are paused when the OpenBench page is hidden, the window is minimized, or OpenBench becomes unavailable. Higher absolute TV volume increases require confirmation.

## Technology

- **C# / .NET 10 / WPF (XAML):** Native Windows application and interface
- **OpenSSH:** Authenticated Linux commands and local SSH port forwarding
- **Python:** Embedded Linux hardware diagnostics, executed remotely
- **WebSocket and JSON:** Samsung TV remote commands and pairing
- **HTTP / UPnP SOAP:** Samsung TV volume queries and changes
- **Wake-on-LAN:** Device wake requests
- **GNOME Remote Desktop / Deskflow:** Remote display and input sharing

## Project structure

```text
CMCore/
├── Assets/              Application logo and icon
├── Models/              Local application settings
├── RemoteDesktop/       Example RDP profile
├── Services/
│   ├── OpenBench/       Linux hardware, media and remote access
│   │   └── Scripts/     Embedded Python hardware script
│   ├── Shared/          Network checks, wake packets and process cleanup
│   ├── Ssh/             SSH commands, terminal and tunneling
│   └── Tv/              Discovery, remote commands, volume and token storage
├── Styles/              Shared colors, icons, buttons and control templates
├── Views/
│   ├── Dialogs/         Confirmation and keyring dialogs
│   ├── Pages/           TV remote and settings
│   └── Shell/           Main window, dashboard and OpenBench UI logic
├── App.xaml
└── CMCore.csproj
```

The window coordinates application state and navigation; services handle device communication. Dashboard and OpenBench share the shell layout and state, while TV Remote and Settings are dedicated views. The Samsung TV service shares one discovery instance across its remote and volume implementations.

## Requirements

CMCore is designed around a configured personal home network, rather than a universal plug-and-play device manager.

- Windows x64 with the Windows OpenSSH client and Remote Desktop Connection
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build from source
- Ubuntu/OpenBench with SSH key authentication, Python 3 and a configured Wake-on-LAN interface
- A compatible Samsung TV with network remote control, network wake support where available, and the supported RenderingControl volume endpoint
- A local IPv4 /24 network

Optional integrations require additional device-side setup:

- **Power:** OpenBench must permit the intended restart/shutdown commands through its configured non-interactive sudo permissions.
- **Media:** Install `playerctl` on OpenBench and use a player that exposes MPRIS metadata.
- **GPU:** NVIDIA readings use `nvidia-smi` when available; unsupported readings are omitted.
- **Remote desktop:** Configure GNOME Remote Desktop and its credentials. The optional keyring unlock path expects a local helper at `~/.local/bin/cm-core-unlock.py` on OpenBench, which is not distributed by this repository.
- **Deskflow:** Install and configure Deskflow on both machines. The Windows service expects `C:\Program Files\Deskflow\deskflow-core.exe`; the Linux client is launched as a user systemd service.

## Getting started

Clone and build the repository:

```powershell
git clone https://github.com/corbooo/cm-core.git
cd cm-core
dotnet build -c Release
```

### Local configuration

CMCore reads settings from:

```text
%LOCALAPPDATA%\CMCore\appsettings.json
```

On first launch, if no configuration exists, CMCore creates a blank template and exits with a configuration message. Fill in every field for your setup before launching again:

```json
{
  "SshHost": "",
  "MacAddress": "",
  "BroadcastAddress": "",
  "TvMacAddress": "",
  "TvCertificateSha256": ""
}
```

| Setting | Description |
| --- | --- |
| `SshHost` | An existing OpenSSH host alias or hostname, with the user and identity configured in OpenSSH |
| `MacAddress` | OpenBench network adapter MAC address |
| `BroadcastAddress` | The broadcast address of the configured IPv4 /24 network |
| `TvMacAddress` | Samsung TV network adapter MAC address |
| `TvCertificateSha256` | The independently verified TV certificate SHA-256 fingerprint, as 64 hexadecimal characters |

Configure the SSH host alias in your Windows OpenSSH configuration and verify the host key and key-based authentication independently before using the application. Do not disable host or certificate verification.

For Remote Desktop, copy the included example only if you do not already have a local profile:

```powershell
if (-not (Test-Path .\RemoteDesktop\OpenBench.rdp)) {
    Copy-Item .\RemoteDesktop\OpenBench.example.rdp .\RemoteDesktop\OpenBench.rdp
}
```

The profile connects to the loopback endpoint created by CMCore's SSH tunnel. Set any required RDP preferences locally; do not commit your configured profile or credentials.

Run the application:

```powershell
dotnet run -c Release
```

Use **Settings → Run diagnostics** to verify your configuration. Pair the TV in **TV Remote** and approve the request on the television if prompted.

## Install locally (Windows x64)

Publish a self-contained Release build to a per-user installation directory:

```powershell
$install = Join-Path $env:LOCALAPPDATA "Programs\CMCore"
dotnet publish .\CMCore.csproj -c Release -r win-x64 --self-contained true -o $install
```

Run the installed executable:

```powershell
Start-Process (Join-Path $install "CMCore.exe")
```

The self-contained build includes the .NET runtime. Keep the entire publish directory together. Existing settings and the saved TV pairing token remain in the separate application data directory. OpenSSH, Remote Desktop and the optional integrations still need to be installed or configured separately.

To add a Start menu shortcut, create a shortcut to `CMCore.exe` in the user's Start menu Programs folder. To update, close the running app and publish again to the same installation folder.

## Local data and connection safeguards

- Application settings and TV pairing data are kept outside source control, under `%LOCALAPPDATA%\CMCore`.
- TV authorization tokens are encrypted using Windows DPAPI for the current user.
- SSH requires known host keys and uses non-interactive authentication.
- TV discovery checks the configured network and matches a configured certificate fingerprint.
- Remote Desktop uses a loopback SSH tunnel.
- The public TV volume interface validates ranges and confirms increases above the configured limit when setting an absolute value.

CMCore is intended for trusted local-network use. Not every Samsung TV model or Linux desktop environment is supported. Do not commit personal configurations, RDP profiles, pairing tokens or private keys. A published folder from a configured development machine may include a private RDP profile and should not be distributed as-is.

## Author

**Corbin Moseman** · [GitHub](https://github.com/corbooo)

A personal project exploring native desktop development, Linux integration, networking, asynchronous device communication, and maintainable software architecture.
