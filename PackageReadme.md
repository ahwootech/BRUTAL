# LiteboxNZ.Brutal WebGPU packages

Unofficial packages for WebGPU and browser-wasm on top of [BRUTAL](https://github.com/ahwootech/BRUTAL). Ahwoo supports the desktop libraries. These packages are published separately from this fork.

Web builds require the .NET 11 wasm workload. Target `net11.0-browser` with the `browser-wasm` runtime identifier. The .NET 11 workload ships Emscripten 6 and the `emdawnwebgpu` port, which matches these bindings. The .NET 10 wasm workload's `-sUSE_WEBGPU` port is the previous header. Desktop WebGPU can stay on .NET 10.

```xml
<PackageReference Include="LiteboxNZ.Brutal.Glfw" Version="0.1.0-preview.1" />
<PackageReference Include="LiteboxNZ.Brutal.WebGPU" Version="0.1.0-preview.1" />
<PackageReference Include="LiteboxNZ.Brutal.ImGui.WebGpu" Version="0.1.0-preview.1" />
```

Official Core, Numerics, ImGui, and ImGui.Backends stay on the Ahwoo packages.

`LiteboxNZ.Brutal.Glfw` is the browser-capable GLFW build. It keeps the `Brutal.Glfw` assembly name and removes `Ahwoo.BRUTAL.Glfw` / `Ahwoo.Brutal.Glfw` from the compile and copy-local set, so the browser static constructor is the one that runs. Drop this package after Ahwoo ships those guards.

`LiteboxNZ.Brutal.WebGPU` is the WebGPU binding generated from `webgpu.h`.

`LiteboxNZ.Brutal.ImGui.WebGpu` adds the WebGPU ImGui renderer. It loads beside `Ahwoo.Brutal.ImGui.Backends`.

A browser app still links GLFW and WebGPU with Emscripten (`-sUSE_GLFW=3 --use-port=emdawnwebgpu`) and registers the `glfw`, `webgpu`, and `emscripten` wasm P/Invoke modules before the managed-to-native table is generated. Dear ImGui's native library is not in that link, and official Core throws from `Platform` on browser-wasm, so ImGui startup has to stay optional until those upstream pieces exist.
