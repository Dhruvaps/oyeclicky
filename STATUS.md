# OyeClicky status

The remote advertised no refs. The initial checkout had no commits or existing files. This Linux x64 host exposes 5 CPUs and a 32 GiB memory limit. The requested Windows machine and D drive were unavailable.

## Verified here

- Microsoft .NET 10.0.405 SDK archive matched the release metadata SHA-512. Locked restore succeeded twice.
- Release execution of Checks passed all 10 cases for monitor mapping, invalid inputs, DPI scaling and overflow.
- The Desktop Compile target generated OyeClicky.dll containing the cursor interop implementation. No Windows runtime behavior has been verified.
- Reference repository metadata and installed package declarations are recorded in DEPENDENCIES.md. Documentation and redistribution review remain incomplete.

## Windows validation

See [WINDOWS.md](WINDOWS.md) for CI downloads and local setup. All 15 mapping checks passed locally including five inverse mapping tests. Linux checks compile managed code only. Windows run 49698475940 built the solution, passed all 15 checks and published locally on the runner. Pre-upload checks found no published app index even after querying the project-specific PRI name. The panel title now uses a RESW resource. Setup copies the generated project index and checks PanelTitle via MakePri dump. See the latest Windows x64 run for artifact status.

## Interactive validation pending

Use Windows CI for MakePri and WINDOWS.md for interactive Windows 11 x64 checks. No speech, AI, capture, automated input, memory, installer or performance gates have passed. The desktop code currently implements only a cursor diagnostic.
