# Microsoft DirectX Shader Compiler

Editor-only dependency used by automatic custom Shader recognition.

## Windows x64 (1.10.2611.19)

- Package: `Microsoft.Direct3D.DXC` `1.10.2611.19`
- Source: `https://api.nuget.org/v3-flatcontainer/microsoft.direct3d.dxc/1.10.2611.19/microsoft.direct3d.dxc.1.10.2611.19.nupkg`
- Package SHA-256: `DF55C8830E00DBDA9B43331BC9FDED0C48F9429F5CA1A5349D8B5AAC4BB22A9D`
- Binary: `1.10.2611.19/x64/dxcompiler.dll`
- Binary SHA-256: `518CCA724267F5D89E1AB5610B70CDCB29311ED65BB9F20CE956F451E7245238`
- License files extracted from the same package: `LICENCE-MIT.txt`, `LICENSE-LLVM.txt`, `LICENSE-MS.txt`.

`DxcDependency` probes candidates lazily after Editor startup (never during
`[InitializeOnLoadMethod]`) in unified priority order:
1. Project-local copy (`Library/ParticleBaker/Tools/DXC/<version>/...`),
2. Platform-compatible package-local binary (`Editor/Plugins/DXC/<version>/...`),
3. macOS only: the Unity Editor's `<applicationContentsPath>/Tools/libdxcompiler.dylib`.

Each candidate is validated with an HLSL parse probe. Windows never probes the Unity Editor's
bundled `dxcompiler.dll` because Unity 2019.4–2022.3 ships DXC 1.6 whose native parser crashes;
Windows uses only the SHA-256-pinned `1.10.2611.19` Project/Bundled copy or the pinned NuGet
download.

The package-local copies are Editor-only and are not included in Player builds.
DXC's non-Windows `IUnknown` ABI changed across releases. Legacy libraries such as the
1.6.0.3244 build shipped with Unity 2022.3 and Tuanjie, and the verified Unity 2021.3 build,
declare a virtual destructor, so the Itanium ABI shifts every interface method slot by two.
DXC 1.10.2611.19 no longer declares that destructor and uses zero bias. `DxcDependency`
accepts only the two verified legacy SHA-256 hashes, the verified self-built main SHA-256,
or a library carrying the exact `1.10.2611.19` version marker, and rejects unrecognized
macOS libraries before loading them.

## macOS arm64 (self-built main 9c9779de, binary 1.10.0.10001)

- Binary: `1.10.2611.19/libdxcompiler.dylib` (the macOS path matching Windows `1.10.2611.19/x64/dxcompiler.dll`)
- Source: `microsoft/DirectXShaderCompiler` main `9c9779de3d7a60f9ff6bf7e3fdc566dd32de8956` (2026-12-18)
- Build: Release, CMake + Ninja, built on macOS 26.6.1 arm64 with Apple clang 21.0.0
- Binary version: `1.10.0.10001 (main, 9c9779de)` (dev build, no `1.10.2611.19` marker)
- Minimum OS: macOS 26.0 (`LC_BUILD_VERSION minos 26.0`); `DxcDependency` only offers this copy on arm64 macOS 26+
- SHA-256: `D0FCEA62CC7E3357B43149AC63574E9FDE5335AC57F0367CF879B66F3992912B`
- ABI: no virtual `IUnknown` destructor, vtable slot bias 0
- Replaces the Unity 2022.3.14f1c1 bundled DXC 1.6.0.3244 copy (same bytes as Unity
  2022.3.62f3c1's copy), whose syntax parsing was insufficient. The shared `1.10.2611.19`
  directory name is the Windows package version.
