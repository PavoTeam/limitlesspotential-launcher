#pragma warning disable CA1416

using System.Diagnostics;
using System.Numerics;
using System.Text.Json.Serialization;
using ImGuiNET;
using Veldrid;
using Veldrid.Sdl2;
using Veldrid.StartupUtilities;

#if WINDOWS
using System.Windows.Forms;
#endif

namespace Launcher;

internal static class Program
{
    private const string WindowTitle = "Limitless Potential Launcher";

	private static string? m_HalfLifeDirectory;
	private static bool m_HalfLifeDirectoryUserChange;

	private static string GetGameExecutableName()
	{
		return OperatingSystem.IsWindows() ? "hl.exe" : "hl";
	}

	private static string GetHalfLifeDirectory()
	{
		if( !m_HalfLifeDirectoryUserChange )
		{
			if( string.IsNullOrWhiteSpace( m_HalfLifeDirectory ) )
				m_HalfLifeDirectory = Utils.Steam.Path.HalfLife();

			if( !string.IsNullOrWhiteSpace( m_HalfLifeDirectory )
			&& Directory.Exists( m_HalfLifeDirectory )
			&& File.Exists( Path.Join( m_HalfLifeDirectory, GetGameExecutableName() ) ) )
			{
				return m_HalfLifeDirectory;
			}

#if WINDOWS
			DialogResult result = MessageBox.Show("Half-Life was not found. Select the game folder containing the game executable to continue.",
				WindowTitle, MessageBoxButtons.OKCancel, MessageBoxIcon.Information);

			if( result == DialogResult.Cancel )
			{
				Environment.Exit(0);
				return null;
			}
#else
			m_HalfLifeDirectoryUserChange = false;
			return m_HalfLifeDirectory ?? string.Empty;
#endif
		}

#if WINDOWS
		using( FolderBrowserDialog dialog = new FolderBrowserDialog() )
		{
			dialog.Description = "Select the Half-Life folder containing hl.exe.";
			dialog.SelectedPath = m_HalfLifeDirectory is not null && Directory.Exists( m_HalfLifeDirectory ) ? m_HalfLifeDirectory : string.Empty;
			dialog.ShowNewFolderButton = false;

			_ = dialog.ShowDialog();

			m_HalfLifeDirectory = dialog.SelectedPath;
			m_HalfLifeDirectoryUserChange = false;

			return GetHalfLifeDirectory();
		}
#else
		m_HalfLifeDirectoryUserChange = false;
		return m_HalfLifeDirectory ?? string.Empty;
#endif
	}

    private static readonly ImGuiWindowFlags LauncherWindowFlags =
        ImGuiWindowFlags.NoDecoration |
        ImGuiWindowFlags.NoMove |
        ImGuiWindowFlags.NoResize |
        ImGuiWindowFlags.NoSavedSettings |
        ImGuiWindowFlags.NoCollapse |
        ImGuiWindowFlags.NoNavFocus;

    [STAThread]
    private static void Main()
    {
		RunWindow();
    }

    private static void RunWindow()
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
            out GraphicsDevice graphicsDevice);
			using GraphicsDevice graphicsDeviceLifetime = graphicsDevice;
			using CommandList commandList = graphicsDevice.ResourceFactory.CreateCommandList();
			using ImGuiRenderer imguiRenderer = new ImGuiRenderer(
            graphicsDevice,
            graphicsDevice.MainSwapchain.Framebuffer.OutputDescription,
            window.Width,
            window.Height);
#if WINDOWS
        IWin32Window dialogOwner = new WindowHandleWrapper( window.Handle );
#endif

        window.Resized += () =>
        {
            graphicsDevice.MainSwapchain.Resize( (uint)window.Width, (uint)window.Height );
            imguiRenderer.WindowResized( window.Width, window.Height );
        };

        Stopwatch stopwatch = Stopwatch.StartNew();
        TimeSpan previousFrameTime = stopwatch.Elapsed;
        string? statusMessage = null;
        bool statusIsError = false;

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
            DrawLauncher( ref statusMessage, ref statusIsError );

            commandList.Begin();
            commandList.SetFramebuffer( graphicsDevice.MainSwapchain.Framebuffer );
            commandList.ClearColorTarget( 0, new RgbaFloat( 0.10f, 0.10f, 0.12f, 1f ) );
            imguiRenderer.Render( graphicsDevice, commandList );
            commandList.End();

            graphicsDevice.SubmitCommands( commandList );
            graphicsDevice.SwapBuffers( graphicsDevice.MainSwapchain );
        }

        graphicsDevice.WaitForIdle();
    }

    private static void DrawLauncher( ref string? statusMessage, ref bool statusIsError )
    {
        ImGui.SetNextWindowPos( Vector2.Zero, ImGuiCond.Always );
        ImGui.SetNextWindowSize( ImGui.GetIO().DisplaySize, ImGuiCond.Always );
        ImGui.Begin( "Launcher", LauncherWindowFlags );

        ImGui.TextUnformatted( $"Game version: <Unimplemented>" );
        ImGui.TextUnformatted( $"Launcher version: {g_ProjectInfo.Version}" );

		ImGui.Separator();

		string halfLifeDirectory = GetHalfLifeDirectory();

		if( OperatingSystem.IsWindows() )
		{
			ImGui.AlignTextToFramePadding();
			if( ImGui.Button( "Change Game directory" ) )
				m_HalfLifeDirectoryUserChange = true;
			ImGui.SameLine();
		}

		ImGui.SetNextItemWidth( 512 );
		ImGuiInputTextFlags directoryFlags = OperatingSystem.IsWindows() ? ImGuiInputTextFlags.ReadOnly : ImGuiInputTextFlags.None;
		ImGui.InputText( "##halfLifeDirectory", ref halfLifeDirectory, 512, directoryFlags );

		m_HalfLifeDirectory = halfLifeDirectory;

		if( ImGui.Button( "Launch Half-Life" ) )
		{
			statusIsError = !TryLaunchGame( halfLifeDirectory, out statusMessage );
		}

        if( statusMessage is not null )
        {
            ImGui.Spacing();
            ImGui.TextUnformatted( statusIsError ? $"Error: {statusMessage}" : statusMessage );
        }

        ImGui.Spacing();

        if( ImGui.Button( "Exit" ) )
        {
			Environment.Exit(0);
        }

		ImGui.End();
    }

    private static bool TryLaunchGame( string? halfLifeDirectory, out string statusMessage )
    {
		if( string.IsNullOrWhiteSpace( halfLifeDirectory ) )
		{
			statusMessage = "Select the Half-Life directory first.";
			return false;
		}

		string executablePath = Path.Join( halfLifeDirectory, GetGameExecutableName() );

        try
        {
            Process? gameProcess = Process.Start(
                new ProcessStartInfo
                {
                    FileName = executablePath,
                    WorkingDirectory = halfLifeDirectory,
                    UseShellExecute = true
                });
            if( gameProcess is null )
            {
                statusMessage = "The game executable did not start.";
                return false;
            }

            gameProcess.Dispose();
            statusMessage = "Half-Life launched.";
            return true;
        }
        catch( IOException error )
        {
            statusMessage = error.Message;
            return false;
        }
        catch( UnauthorizedAccessException error )
        {
            statusMessage = error.Message;
            return false;
        }
        catch( InvalidOperationException error )
        {
            statusMessage = error.Message;
            return false;
        }
        catch( System.ComponentModel.Win32Exception error )
        {
            statusMessage = error.Message;
            return false;
        }
    }

    private sealed class PackageManifest
    {
        [JsonPropertyName( "game" )]
        public PackageEntry? Game { get; set; }

        [JsonPropertyName( "launcher" )]
        public PackageEntry? Launcher { get; set; }
    }

    private sealed class PackageEntry
    {
        [JsonPropertyName( "version" )]
        public uint[]? Version { get; set; }
    }

#if WINDOWS
    private sealed class WindowHandleWrapper : IWin32Window
    {
        public WindowHandleWrapper( IntPtr handle )
        {
            Handle = handle;
        }

        public IntPtr Handle { get; }
    }
#endif
}
