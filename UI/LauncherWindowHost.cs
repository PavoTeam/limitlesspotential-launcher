/**
MIT License

Copyright (c) 2026 Mikk155

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
**/

using System.Diagnostics;
using Launcher.Diagnostics;
using Veldrid;
using Veldrid.Sdl2;
using Veldrid.StartupUtilities;

namespace Launcher.UI;

internal static class LauncherWindowHost
{
	private const string WindowTitle = "Limitless Potential Launcher";

	public static void Run( LauncherApp app )
	{
		WindowCreateInfo windowCreateInfo = new WindowCreateInfo
		{
			X = 100,
			Y = 100,
			WindowInitialState = WindowState.Maximized,
			WindowWidth = 720,
			WindowHeight = 720,
			WindowTitle = WindowTitle
		};

		GraphicsDeviceOptions graphicsDeviceOptions = new GraphicsDeviceOptions(
			debug: false,
			swapchainDepthFormat: null,
			syncToVerticalBlank: true,
			resourceBindingModel: ResourceBindingModel.Improved,
			preferStandardClipSpaceYDirection: true,
			preferDepthRangeZeroToOne: true);

		VeldridStartup.CreateWindowAndGraphicsDevice(
			windowCreateInfo,
			graphicsDeviceOptions,
			out Sdl2Window window,
			out GraphicsDevice graphicsDevice
		);

		app.Log.Print( "window.created", "Window created ({0}x{1}).", window.Width, window.Height );
		app.Log.Print( "window.backend", "Graphics backend: {0}.", graphicsDevice.BackendType );

		using GraphicsDevice graphicsDeviceLifetime = graphicsDevice;
		using CommandList commandList = graphicsDevice.ResourceFactory.CreateCommandList();
		using ImGuiRenderer imguiRenderer = new ImGuiRenderer(
			graphicsDevice,
			graphicsDevice.MainSwapchain.Framebuffer.OutputDescription,
			window.Width,
			window.Height);

		window.Resized += () =>
		{
			graphicsDevice.MainSwapchain.Resize( (uint)window.Width, (uint)window.Height );
			imguiRenderer.WindowResized( window.Width, window.Height );
		};

		ToolDialogService dialogs = new ToolDialogService( () => app.Sentences );
		app.Dialogs = dialogs;
		LauncherWindow ui = new LauncherWindow( app, dialogs );

		Stopwatch stopwatch = Stopwatch.StartNew();
		TimeSpan previousFrameTime = stopwatch.Elapsed;

		System.Diagnostics.Process? monitoredGameProcess = null;
		bool launcherSuspendedForGame = false;

		while( window.Exists )
		{
			InputSnapshot input = window.PumpEvents();
			if( !window.Exists )
			{
				break;
			}

			TimeSpan currentFrameTime = stopwatch.Elapsed;
			float deltaSeconds = (float)(currentFrameTime - previousFrameTime).TotalSeconds;
			previousFrameTime = currentFrameTime;

			imguiRenderer.Update( deltaSeconds, input );

			app.Update();
			ui.Draw();

			if( app.PendingGameProcess is not null )
			{
				monitoredGameProcess = app.PendingGameProcess;
				app.PendingGameProcess = null;
				app.Log.Print( "window.suspending", "Suspending launcher data and minimizing while game is running." );

				try
				{
					app.SuspendForGameRun();
					launcherSuspendedForGame = true;
				}
				catch( Exception ex )
				{
					app.Log.Warning( "window.suspend_failed", "Could not suspend launcher data: {0}", ex.Message );
				}

				try
				{
					window.WindowState = WindowState.Minimized;
				}
				catch( Exception ex )
				{
					app.Log.Warning( "window.minimize_failed", "Could not minimize launcher window: {0}", ex.Message );
				}
			}

			if( monitoredGameProcess is not null )
			{
				try
				{
					if( monitoredGameProcess.HasExited )
					{
						app.Log.Success( "window.restored", "Game exited; restoring launcher window." );
						monitoredGameProcess.Dispose();
						monitoredGameProcess = null;
						try
						{
							window.WindowState = WindowState.Maximized;
						}
						catch( Exception ex )
						{
							app.Log.Warning( "window.restore_failed", "Could not restore launcher window: {0}", ex.Message );
						}

						if( launcherSuspendedForGame )
						{
							launcherSuspendedForGame = false;
							try
							{
								app.ResumeFromGameRun();
							}
							catch( Exception ex )
							{
								app.Log.Warning( "window.resume_failed", "Could not resume launcher data: {0}", ex.Message );
							}
						}
					}
				}
				catch( Exception )
				{
					monitoredGameProcess?.Dispose();
					monitoredGameProcess = null;
				}
			}

			if( app.ExitRequested )
			{
				break;
			}

			if( window.WindowState == WindowState.Minimized )
			{
				Thread.Sleep( 1000 );
				continue;
			}

			commandList.Begin();
			commandList.SetFramebuffer( graphicsDevice.MainSwapchain.Framebuffer );
			commandList.ClearColorTarget( 0, new RgbaFloat( 0.10f, 0.10f, 0.12f, 1.0f ) );
			imguiRenderer.Render( graphicsDevice, commandList );
			commandList.End();

			graphicsDevice.SubmitCommands( commandList );
			graphicsDevice.SwapBuffers( graphicsDevice.MainSwapchain );
		}

		graphicsDevice.WaitForIdle();
		dialogs.CancelAll();
		app.Dialogs = null;
	}
}
