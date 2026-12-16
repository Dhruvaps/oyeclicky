# Windows 11 x64

## Launch a CI build

1. Sign in to GitHub and open [Windows x64 runs](https://github.com/Dhruvaps/oyeclicky/actions/workflows/windows.yml). Select a green push run on main and check its commit.
2. Under **Artifacts**, click **OyeClicky-win-x64**. Extract the entire ZIP into a new folder, for example `D:\OyeClicky-build`. Keep the DLLs, PRI files and subdirectories together.
3. Open that folder and double-click **OyeClicky.exe**. This is an unsigned, unpackaged cursor diagnostic. The build bundles .NET and Windows App SDK libraries. Use an up-to-date Windows 11 x64 system with the Microsoft Visual C++ x64 runtime. If Windows blocks launch, verify the source and organization policy before proceeding.

## Develop locally

With Git and x64 PowerShell, clone once into an empty destination.

```powershell
git clone https://github.com/Dhruvaps/oyeclicky.git D:\OyeClicky
Set-Location D:\OyeClicky
.\scripts\setup-windows.ps1
.\scripts\run-windows.ps1 -NoBuild
```

For an existing checkout start with Set-Location. Close the diagnostic before rebuilding with `.\scripts\run-windows.ps1`. Setup uses the pinned SDK or downloads a SHA-512-verified Microsoft SDK into the current user's LocalAppData directory. The SDK supplies MSBuild. Locked NuGet restore supplies Windows SDK BuildTools including MakePri and the Windows App SDK. Internet access is required on first setup. Output goes to `artifacts\win-x64`.

## Interactive checks still required

Record the commit, OS build, resolution and DPI. Enable **Highlight cursor** and check the ring follows the pointer across displays, allows clicks through to a test control, never steals focus, disappears when disabled and exits with the panel. Confirm placement at 3440x1440 and mixed scaling. CI checks math, build and publish outputs only. Microphone, capture, GPU inference and automation each require separate implementation and interactive tests.
