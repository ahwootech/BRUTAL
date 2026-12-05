/*
 * Browser build of the WebGPU triangle and the ImGui button.
 * The page cannot block, so the frame runs from emscripten_set_main_loop.
 * Adapter and device requests stay on callbacks.
 *
 *   dotnet publish samples/WebGpuBrowser -c Release
 * Serve AppBundle (index.html plus _framework). The page needs a canvas with id "canvas".
 *
 * .NET 11's wasm workload (Emscripten 6) links Dawn's emdawnwebgpu port, which implements
 * the same webgpu.h as these bindings: WGPUFuture, callback-info structs, and the canvas
 * surface source. The .NET 10 workload's -sUSE_WEBGPU port is the previous header.
 */

using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Backends;
using Brutal.Numerics;
using Brutal.WebGpuApi;

if (!Glfw.Init())
    throw new InvalidOperationException("Failed to initialize GLFW.");

Glfw.WindowHint(GlfwWindowHint.ClientApi, Glfw.Constants.GLFW_NO_API);
using var window = Glfw.CreateWindow(new GlfwWindow.CreateInfo { Title = "WebGPU", Size = new int2(800, 600) });

// The browser publish links Emscripten's GLFW, not the native Dear ImGui library.
var ui = false;
GlfwBackend? glfwBackend = null;
try
{
    ImGui.CreateContext();
    ImGui.GetIO().IniFilename = null;
    glfwBackend = new GlfwBackend(window, GlfwBackend.ClientApi.Unknown);
    ui = true;
}
catch (Exception ex) when (ex is DllNotFoundException or PlatformNotSupportedException
    || (ex is TypeInitializationException && ex.InnerException is DllNotFoundException or PlatformNotSupportedException))
{
    ui = false;
}

var instance = Instance.Create();
var surface = Surface.FromGlfwWindow(instance, window);
Adapter? adapter = null;
Device? device = null;
Queue? queue = null;
GpuBuffer? vertices = null;
RenderPipeline? pipeline = null;
WebGpuBackend? renderer = null;
var ready = false;
var clicks = 0;
var format = WGPUTextureFormat.BGRA8Unorm;

instance.RequestAdapter(found =>
{
    adapter = found;
    found?.RequestDevice(instance, created =>
    {
        device = created;
        queue = created?.Queue;
    });
});

// The infinite-loop flag throws a wasm exception that aborts this runtime, and returning
// from Main exits the process and cancels the scheduled frame. Schedule the loop, then wait.
GlfwEmscripten.SetMainLoop(Frame, simulateInfiniteLoop: false);
await Task.Delay(Timeout.Infinite);

void Frame()
{
    instance.ProcessEvents();
    Glfw.PollEvents();
    if (device is null || queue is null)
        return;

    if (!ready)
    {
        var size = window.FramebufferSize;
        surface.Configure(device, format, (uint)Math.Max(size.X, 1), (uint)Math.Max(size.Y, 1));
        CreateTriangle(device, queue, format);
        if (ui)
        {
            renderer = new WebGpuBackend(
                new WebGpuBackend.CreateInfo
                {
                    Device = device,
                    Queue = queue,
                    RenderTargetFormat = format,
                    FramesInFlight = 1,
                }
            );
        }
        ready = true;
    }

    Draw();
}

unsafe void CreateTriangle(Device gpu, Queue gpuQueue, WGPUTextureFormat targetFormat)
{
    using var shader = gpu.CreateShaderModule(
        """
        struct VertexOutput {
            @builtin(position) position: vec4<f32>,
            @location(0) color: vec3<f32>,
        };

        @vertex
        fn vs(@location(0) position: vec2<f32>, @location(1) color: vec3<f32>) -> VertexOutput {
            var output: VertexOutput;
            output.position = vec4<f32>(position, 0.0, 1.0);
            output.color = color;
            return output;
        }

        @fragment
        fn fs(input: VertexOutput) -> @location(0) vec4<f32> {
            return vec4<f32>(input.color, 1.0);
        }
        """
    );

    float[] data = [0f, 0.6f, 1f, 0.2f, 0.2f, -0.6f, -0.5f, 0.2f, 1f, 0.3f, 0.6f, -0.5f, 0.2f, 0.4f, 1f];
    var bytes = new byte[data.Length * sizeof(float)];
    Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
    vertices = gpu.CreateBuffer(WGPUBufferUsage.CopyDst | WGPUBufferUsage.Vertex, (ulong)bytes.Length);
    gpuQueue.WriteBuffer(vertices, 0, bytes);

    var attributes = stackalloc WGPUVertexAttribute[2];
    attributes[0] = new WGPUVertexAttribute { Format = WGPUVertexFormat.Float32x2, Offset = 0, ShaderLocation = 0 };
    attributes[1] = new WGPUVertexAttribute { Format = WGPUVertexFormat.Float32x3, Offset = 8, ShaderLocation = 1 };
    var layout = new WGPUVertexBufferLayout
    {
        ArrayStride = 20,
        StepMode = WGPUVertexStepMode.Vertex,
        AttributeCount = 2,
        Attributes = attributes,
    };
    using var vsEntry = new Utf8("vs");
    using var fsEntry = new Utf8("fs");
    var target = new WGPUColorTargetState { Format = targetFormat, WriteMask = WGPUColorWriteMask.All };
    var fragment = new WGPUFragmentState
    {
        Module = shader.Handle,
        EntryPoint = fsEntry.View,
        TargetCount = 1,
        Targets = &target,
    };
    pipeline = gpu.CreateRenderPipeline(
        new WGPURenderPipelineDescriptor
        {
            Vertex = new WGPUVertexState
            {
                Module = shader.Handle,
                EntryPoint = vsEntry.View,
                BufferCount = 1,
                Buffers = &layout,
            },
            Primitive = new WGPUPrimitiveState
            {
                Topology = WGPUPrimitiveTopology.TriangleList,
                FrontFace = WGPUFrontFace.CW,
                CullMode = WGPUCullMode.None,
            },
            Multisample = new WGPUMultisampleState(),
            Fragment = &fragment,
        }
    );
}

unsafe void Draw()
{
    if (ui)
    {
        glfwBackend!.NewFrame();
        renderer!.NewFrame();
        ImGui.NewFrame();
    ImGui.SetNextWindowSize(new float2(280, 100), ImGuiCond.FirstUseEver);
    if (ImGui.Begin("WebGPU"u8))
    {
        ImGui.Text("Hello from the browser"u8);
        if (ImGui.Button("Click me"u8))
            clicks++;
        ImGui.Text($"Clicks: {clicks}");
    }

    ImGui.End();
    ImGui.Render();
    }

    using var texture = surface.Acquire();
    using var view = texture.CreateView();
    using var encoder = device!.CreateCommandEncoder();
    var color = new WGPURenderPassColorAttachment
    {
        View = view.Handle,
        LoadOp = WGPULoadOp.Clear,
        StoreOp = WGPUStoreOp.Store,
        ClearValue = new WGPUColor { R = 0.08, G = 0.09, B = 0.12, A = 1 },
    };
    var passDescriptor = new WGPURenderPassDescriptor { ColorAttachmentCount = 1, ColorAttachments = &color };
    using var pass = encoder.BeginRenderPass(passDescriptor);
    pass.SetPipeline(pipeline!);
    pass.SetVertexBuffer(0, vertices!, 0, 60);
    pass.Draw(3);
    if (ui)
        renderer!.RenderDrawData(ImGui.GetDrawData(), pass);
    pass.End();
    using var commands = encoder.Finish();
    queue!.Submit([commands.Handle]);
    surface.Present();
}
