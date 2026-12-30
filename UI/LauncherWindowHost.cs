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
using Launcher.Models;
using Veldrid;
using Veldrid.Sdl2;
using Veldrid.StartupUtilities;

namespace Launcher.UI;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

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

		app.Log.Print( "window.created", window.Width, window.Height );
		app.Log.Print( "window.backend", graphicsDevice.BackendType );

		using GraphicsDevice graphicsDeviceLifetime = graphicsDevice;
		using CommandList commandList = graphicsDevice.ResourceFactory.CreateCommandList();
		using ImGuiRenderer imguiRenderer = new ImGuiRenderer(
			graphicsDevice,
			graphicsDevice.MainSwapchain.Framebuffer.OutputDescription,
			window.Width,
			window.Height);

		window.Resized += () =>
		{
			if( window.WindowState == WindowState.Minimized || window.Width <= 0 || window.Height <= 0 )
				return;

			graphicsDevice.MainSwapchain.Resize( (uint)window.Width, (uint)window.Height );
			imguiRenderer.WindowResized( window.Width, window.Height );
		};

		ToolDialogService dialogs = new ToolDialogService();
		app.Dialogs = dialogs;
		LauncherWindow ui = new LauncherWindow( app, dialogs );

		Stopwatch stopwatch = Stopwatch.StartNew();
		TimeSpan previousFrameTime = stopwatch.Elapsed;

		System.Diagnostics.Process? monitoredGameProcess = null;
		bool launcherSuspendedForGame = false;
		bool wasMinimized = window.WindowState == WindowState.Minimized;
		bool windowSuspended = false;

		// Idempotent wrappers over SaveRestore so SDL window-flag lag never double-fires Save or Restore.
		void SuspendWindow()
		{
			if( windowSuspended )
			{
				return;
			}

			windowSuspended = true;
			SaveRestore.Save();

			graphicsDevice.WaitForIdle();

			GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;

			GC.Collect( GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true );
			GC.WaitForPendingFinalizers();
			GC.Collect( GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true );

			if( OperatingSystem.IsWindows() )
			{
				EmptyWorkingSet( Process.GetCurrentProcess().Handle );
			}
			else if( OperatingSystem.IsLinux() )
			{
				malloc_trim(0);
			}
		}

		void ResumeWindow()
		{
			if( !windowSuspended )
			{
				return;
			}

			windowSuspended = false;
			SaveRestore.Restore();
		}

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

			bool hostChangedWindowState = false;

			if( app.PendingGameProcess is not null )
			{
				monitoredGameProcess = app.PendingGameProcess;
				app.PendingGameProcess = null;
				hostChangedWindowState = true;

				// Log before Save() clears m_Sentences so the message is formatted localized.
				app.Log.Print( "window.suspending" );

				try
				{
					app.SuspendForGameRun();
					launcherSuspendedForGame = true;
				}
				catch( Exception ex )
				{
					app.Log.Warning( "window.suspend_failed", ex.Message );
				}

				try
				{
					window.WindowState = WindowState.Minimized;
				}
				catch( Exception ex )
				{
					app.Log.Warning( "window.minimize_failed", ex.Message );
				}

				SuspendWindow();
			}

			if( monitoredGameProcess is not null )
			{
				try
				{
					if( monitoredGameProcess.HasExited )
					{
						monitoredGameProcess.Dispose();
						monitoredGameProcess = null;
						hostChangedWindowState = true;

						// Restore m_Sentences before logging so messages use localized strings again.
						ResumeWindow();

						try
						{
							window.WindowState = WindowState.Maximized;
						}
						catch( Exception ex )
						{
							app.Log.Warning( "window.restore_failed", ex.Message );
						}

						app.Log.Success( "window.restored" );

						if( launcherSuspendedForGame )
						{
							launcherSuspendedForGame = false;
							try
							{
								app.ResumeFromGameRun();
							}
							catch( Exception ex )
							{
								app.Log.Warning( "window.resume_failed", ex.Message );
							}
						}
					}
				}
				catch( Exception )
				{
					monitoredGameProcess?.Dispose();
					monitoredGameProcess = null;
					ResumeWindow();
				}
			}

			bool isMinimized = window.WindowState == WindowState.Minimized;

			if( !hostChangedWindowState )
			{
				if( isMinimized && !wasMinimized )
				{
					SuspendWindow();
				}
				else if( !isMinimized && wasMinimized )
				{
					ResumeWindow();
				}
			}

			wasMinimized = isMinimized;

			if( app.ExitRequested )
			{
				break;
			}

			// While suspended, do not run Update/Draw: Packages must stay unloaded and m_Sentences is empty.
			if( windowSuspended || isMinimized )
			{
				Thread.Sleep( 500 );
				continue;
			}

			imguiRenderer.Update( deltaSeconds, input );

			app.Update();
			ui.Draw();

			commandList.Begin();
			commandList.SetFramebuffer( graphicsDevice.MainSwapchain.Framebuffer );
			commandList.ClearColorTarget( 0, new RgbaFloat( 0.10f, 0.10f, 0.12f, 1.0f ) );
			imguiRenderer.Render( graphicsDevice, commandList );
			commandList.End();

			graphicsDevice.SubmitCommands( commandList );
			graphicsDevice.SwapBuffers( graphicsDevice.MainSwapchain );
		}

		// Ensure m_Sentences is populated again before shutdown cleanup/logs run.
		ResumeWindow();
		graphicsDevice.WaitForIdle();
		dialogs.CancelAll();
		app.Dialogs = null;
	}

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

	//-TODO Me not sure if this is right.
    [DllImport("libc", SetLastError = true)]
    private static extern int malloc_trim(nuint pad);
}
