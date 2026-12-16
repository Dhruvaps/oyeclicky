# OyeClicky status

The remote advertised no refs. The initial checkout had no commits or existing files. This Linux x64 host exposes 5 CPUs and a 32 GiB memory limit. The requested Windows machine and D drive were unavailable.

## Verified here

- Microsoft .NET 10.0.405 SDK archive matched the release metadata SHA-512. Locked restore succeeded twice.
- Release execution of Checks passed all 10 cases for monitor mapping, invalid inputs, DPI scaling and overflow.
- The Desktop Compile target generated OyeClicky.dll containing the cursor interop implementation. No Windows runtime behavior has been verified.
- Reference repository metadata and installed package declarations are recorded in DEPENDENCIES.md. Documentation and redistribution review remain incomplete.

## Windows validation

See [WINDOWS.md](WINDOWS.md) for CI downloads and local setup. All 15 mapping checks passed locally including five inverse mapping tests. Linux checks compile managed code only. The first Windows job failed before artifact upload. Check the latest Windows x64 run for the current result.

## Blocked during Phase 1

Full build failed at Windows MakePri.exe with MSB6003 on Linux. Continue with BUILD_PLAN.md on Windows 11 x64. No speech, AI, capture, automated input, memory, installer or performance gates have passed. The desktop code currently implements only a cursor diagnostic.
