using System.Diagnostics;
using ImGuiNET;
using Veldrid;
using Veldrid.StartupUtilities;

namespace Launcher;

internal static class Program
{
    private static void Main()
    {
        var windowCreateInfo = new WindowCreateInfo
        {
            X = 100,
            Y = 100,
            WindowWidth = 1280,
            WindowHeight = 720,
            WindowTitle = "Launcher"
        };
        var graphicsDeviceOptions = new GraphicsDeviceOptions(
            debug: false,
            swapchainDepthFormat: null,
            syncToVerticalBlank: true,
            resourceBindingModel: ResourceBindingModel.Improved,
            preferStandardClipSpaceYDirection: true,
            preferDepthRangeZeroToOne: true);

        VeldridStartup.CreateWindowAndGraphicsDevice(
            windowCreateInfo,
            graphicsDeviceOptions,
            out var window,
            out var graphicsDevice);
            using var graphicsDeviceLifetime = graphicsDevice;
            using var commandList = graphicsDevice.ResourceFactory.CreateCommandList();
            using var imguiRenderer = new ImGuiRenderer(
            graphicsDevice,
            graphicsDevice.MainSwapchain.Framebuffer.OutputDescription,
            window.Width,
            window.Height);

        window.Resized += () =>
        {
            graphicsDevice.MainSwapchain.Resize((uint)window.Width, (uint)window.Height);
            imguiRenderer.WindowResized(window.Width, window.Height);
        };

        var stopwatch = Stopwatch.StartNew();
        var previousFrameTime = stopwatch.Elapsed;
        var showDemoWindow = true;

        while (window.Exists)
        {
            InputSnapshot input = window.PumpEvents();
            if (!window.Exists)
            {
                break;
            }

            var currentFrameTime = stopwatch.Elapsed;
            var deltaSeconds = (float)(currentFrameTime - previousFrameTime).TotalSeconds;
            previousFrameTime = currentFrameTime;

            imguiRenderer.Update(deltaSeconds, input);

            ImGui.Begin("Launcher");
            ImGui.Text("ImGui is ready.");
            ImGui.Checkbox("Show demo window", ref showDemoWindow);
            ImGui.End();

            if (showDemoWindow)
            {
                ImGui.ShowDemoWindow(ref showDemoWindow);
            }

            commandList.Begin();
            commandList.SetFramebuffer(graphicsDevice.MainSwapchain.Framebuffer);
            commandList.ClearColorTarget(0, new RgbaFloat(0.10f, 0.10f, 0.12f, 1f));
            imguiRenderer.Render(graphicsDevice, commandList);
            commandList.End();

            graphicsDevice.SubmitCommands(commandList);
            graphicsDevice.SwapBuffers(graphicsDevice.MainSwapchain);
        }

        graphicsDevice.WaitForIdle();
    }
}
