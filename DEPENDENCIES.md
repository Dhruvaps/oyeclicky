# Dependency inventory

.NET SDK 10.0.405. NuGet package metadata from the Linux restore, including build tools and targeting packs. File names refer to the corresponding package root. Review redistribution terms before shipping.

|Package|Version|License declaration|
|---|---|---|
| Microsoft.NETCore.App.Host.win-x64 | 10.0.16 | MIT |
| Microsoft.Web.WebView2 | 1.0.3179.45 | LICENSE.txt |
| Microsoft.Windows.SDK.BuildTools | 10.0.26100.4654 | https://aka.ms/WinSDKLicenseURL |
| Microsoft.Windows.SDK.BuildTools.MSIX | 1.7.20250829.1 | sdk_license.txt |
| Microsoft.Windows.SDK.NET.Ref | 10.0.19041.57 | https://aka.ms/WinSDKLicenseURL |
| Microsoft.WindowsAppSDK | 1.8.260921001 | license.txt |
| Microsoft.WindowsAppSDK.AI | 1.8.79 | license.txt |
| Microsoft.WindowsAppSDK.Base | 1.8.251216001 | license.txt |
| Microsoft.WindowsAppSDK.DWrite | 1.8.25122902 | license.txt |
| Microsoft.WindowsAppSDK.Foundation | 1.8.260505001 | license.txt |
| Microsoft.WindowsAppSDK.Foundation | 1.8.260803002 | license.txt |
| Microsoft.WindowsAppSDK.InteractiveExperiences | 1.8.260708001 | license.txt |
| Microsoft.WindowsAppSDK.ML | 1.8.2223 | license.txt |
| Microsoft.WindowsAppSDK.Runtime | 1.8.260921001 | license.txt |
| Microsoft.WindowsAppSDK.Widgets | 1.8.251231004 | license.txt |
| Microsoft.WindowsAppSDK.WinUI | 1.8.260803003 | license.txt |
| Microsoft.WindowsDesktop.App.Ref | 10.0.16 | MIT |
| System.Numerics.Tensors | 9.0.0 | MIT |

GitHub metadata for references only. farzaa/clicky, prasanthsasikumar/openclicky and morluto/rea report MIT. k2-fsa/sherpa-onnx reports Apache-2.0. No reference code or model weights were imported. Model licenses require independent review.

## Capture and voice packages

|Package|Version|License declaration|
|---|---|---|
| NAudio.Core | 2.2.1 | MIT |
| NAudio.Wasapi | 2.2.1 | MIT |
| SharpGen.Runtime | 2.4.2-beta | MIT |
| SharpGen.Runtime.COM | 2.4.2-beta | MIT |
| Vortice.DXGI | 3.8.3 | MIT |
| Vortice.Direct3D11 | 3.8.3 | MIT |
| Vortice.DirectX | 3.8.3 | MIT |
| Vortice.Mathematics | 2.1.0 | MIT |
| org.k2fsa.sherpa.onnx | 1.13.8 | Apache-2.0 |
| org.k2fsa.sherpa.onnx.runtime.android-arm64 | 1.13.8 | Apache-2.0 |
| org.k2fsa.sherpa.onnx.runtime.android-x64 | 1.13.8 | Apache-2.0 |
| org.k2fsa.sherpa.onnx.runtime.linux-arm64 | 1.13.8 | Apache-2.0 |
| org.k2fsa.sherpa.onnx.runtime.linux-x64 | 1.13.8 | Apache-2.0 |
| org.k2fsa.sherpa.onnx.runtime.osx-arm64 | 1.13.8 | Apache-2.0 |
| org.k2fsa.sherpa.onnx.runtime.osx-x64 | 1.13.8 | Apache-2.0 |
| org.k2fsa.sherpa.onnx.runtime.win-arm64 | 1.13.8 | Apache-2.0 |
| org.k2fsa.sherpa.onnx.runtime.win-x64 | 1.13.8 | Apache-2.0 |
| org.k2fsa.sherpa.onnx.runtime.win-x86 | 1.13.8 | Apache-2.0 |

Model files are separate downloads from k2-fsa/sherpa-onnx. The Kokoro archive includes Apache-2.0. Check [Kroko ASR terms](https://huggingface.co/Banafo/Kroko-ASR) before use. License access was blocked here. Review each model and bundled eSpeak data before redistribution. The setup script pins SHA-256 values.

## Companion

- Interop.UIAutomationClient 10.19041.0 (MIT, Roman) supplies Windows UI Automation COM interfaces.
- OpenAI Codex CLI rust-v0.178.0 (Apache-2.0). The Windows build downloads the official x64 release, verifies SHA-256 and includes its license. The .NET integration speaks the app-server JSON-RPC protocol over stdio. No browser cookies or authentication files are imported.
