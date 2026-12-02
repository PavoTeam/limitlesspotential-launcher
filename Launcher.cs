using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using ImGuiNET;
using Veldrid;
using Veldrid.Sdl2;
using Veldrid.StartupUtilities;

namespace Launcher;

internal enum LogLevel
{
	Info,
	Success,
	Warning,
	Error
}

internal readonly record struct LogEntry(DateTime Time, LogLevel Level, string Message);

internal static class Program
{
	private const string WindowTitle = "Limitless Potential Launcher";
	private const string DirectoryBrowserTitle = "Select the Half-Life folder";
	private const int PathBufferSize = 1024;
	private static readonly string[] GameExecutables = OperatingSystem.IsWindows()
		? new[] { "hl.exe" }
		: new[] { "hl", "hl.sh", "hl_linux" };

	private static string? m_HalfLifeDirectory;
	private static bool m_HalfLifeDirectoryDetected;

	private static bool m_DirectoryBrowserRequested;
	private static bool m_DirectoryBrowserVisible;
	private static string m_DirectoryBrowserPath = string.Empty;
	private static string? m_DirectoryBrowserError;
	private static readonly List<string> m_DirectoryBrowserEntries = new();

	private const int MaxLogEntries = 500;
	private static readonly List<LogEntry> m_Logs = new();

	private static readonly ImGuiWindowFlags LauncherWindowFlags =
		ImGuiWindowFlags.NoDecoration |
		ImGuiWindowFlags.NoMove |
		ImGuiWindowFlags.NoResize |
		ImGuiWindowFlags.NoSavedSettings |
		ImGuiWindowFlags.NoCollapse |
		ImGuiWindowFlags.NoNavFocus;

	private static readonly Vector4 WarningColor = new( 1f, 0.75f, 0.25f, 1f );
	private static readonly Vector4 ErrorColor = new( 1f, 0.35f, 0.35f, 1f );
	private static readonly Vector4 SuccessColor = new( 0.55f, 0.85f, 0.55f, 1f );
	private static readonly Vector4 InfoColor = new( 0.80f, 0.80f, 0.84f, 1f );
	private static readonly Vector4 InvalidFrameColor = new( 0.42f, 0.12f, 0.12f, 1f );
	private static readonly Vector4 InvalidFrameHoveredColor = new( 0.50f, 0.15f, 0.15f, 1f );
	private static readonly Vector4 InvalidFrameActiveColor = new( 0.56f, 0.18f, 0.18f, 1f );
	private static readonly Vector4 InvalidButtonColor = new( 0.55f, 0.14f, 0.14f, 1f );
	private static readonly Vector4 InvalidButtonHoveredColor = new( 0.64f, 0.18f, 0.18f, 1f );
	private static readonly Vector4 InvalidButtonActiveColor = new( 0.72f, 0.22f, 0.22f, 1f );

	[STAThread]
	private static void Main()
	{
		Log( $"Launcher {g_ProjectInfo.Version} starting on {RuntimeInformation.OSDescription} ({RuntimeInformation.ProcessArchitecture})." );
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

		Log( $"Window created ({window.Width}x{window.Height})." );
		Log( $"Graphics backend: {graphicsDevice.BackendType}." );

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
		DetectHalfLifeDirectory();

		ImGui.SetNextWindowPos( Vector2.Zero, ImGuiCond.Always );
		ImGui.SetNextWindowSize( ImGui.GetIO().DisplaySize, ImGuiCond.Always );
		ImGui.Begin( "Launcher", LauncherWindowFlags );

		float consoleHeight = Math.Clamp( ImGui.GetContentRegionAvail().Y * 0.32f, 120f, 280f );

		ImGui.BeginChild( "##launcherContent", new Vector2( 0, -consoleHeight - ImGui.GetStyle().ItemSpacing.Y ) );

		ImGui.TextUnformatted( $"Game version: <Unimplemented>" );
		ImGui.TextUnformatted( $"Launcher version: {g_ProjectInfo.Version}" );

		ImGui.Separator();

		string halfLifeDirectory = m_HalfLifeDirectory ?? string.Empty;
		bool directoryValid = FindGameExecutable( halfLifeDirectory ) is not null;

		ImGui.SetNextItemWidth( 512 );

		if( !directoryValid )
		{
			ImGui.PushStyleColor( ImGuiCol.FrameBg, InvalidFrameColor );
			ImGui.PushStyleColor( ImGuiCol.FrameBgHovered, InvalidFrameHoveredColor );
			ImGui.PushStyleColor( ImGuiCol.FrameBgActive, InvalidFrameActiveColor );
		}

		if( ImGui.InputText( "Game directory", ref halfLifeDirectory, PathBufferSize ) )
		{
			m_HalfLifeDirectory = halfLifeDirectory;
		}

		if( !directoryValid )
		{
			ImGui.PopStyleColor( 3 );
		}

		if( ImGui.IsItemDeactivatedAfterEdit() )
		{
			Log(
				$"Game directory: {halfLifeDirectory}",
				FindGameExecutable( halfLifeDirectory ) is not null ? LogLevel.Info : LogLevel.Warning );
		}

		ImGui.SameLine();
		if( ImGui.Button( "Browse..." ) )
		{
			m_DirectoryBrowserRequested = true;
			Log( "Opening the directory browser." );
		}

		if( !directoryValid )
		{
			ImGui.TextColored( WarningColor, $"No {string.Join( " or ", GameExecutables )} was found in this directory." );
		}

		ImGui.Spacing();

		if( !directoryValid )
		{
			ImGui.PushStyleColor( ImGuiCol.Button, InvalidButtonColor );
			ImGui.PushStyleColor( ImGuiCol.ButtonHovered, InvalidButtonHoveredColor );
			ImGui.PushStyleColor( ImGuiCol.ButtonActive, InvalidButtonActiveColor );
		}

		bool launchClicked = ImGui.Button( "Launch Half-Life" );

		if( !directoryValid )
		{
			ImGui.PopStyleColor( 3 );
		}

		if( launchClicked )
		{
			statusIsError = !TryLaunchGame( m_HalfLifeDirectory, out statusMessage );
		}

		ImGui.SameLine();
		if( ImGui.Button( "Exit" ) )
		{
			Environment.Exit( 0 );
		}

		if( statusMessage is not null )
		{
			ImGui.Spacing();
			ImGui.TextColored( statusIsError ? ErrorColor : SuccessColor, statusIsError ? $"Error: {statusMessage}" : statusMessage );
		}

		ImGui.EndChild();

		DrawConsole( consoleHeight );

		DrawDirectoryBrowser();

		ImGui.End();
	}

	private static void DrawConsole( float height )
	{
		ImGui.BeginChild( "##console", new Vector2( 0, height ), true );

		ImGui.TextUnformatted( "Console" );
		ImGui.SameLine();

		if( ImGui.Button( "Clear" ) )
		{
			m_Logs.Clear();
			Log( "Console cleared." );
		}

		ImGui.SameLine();
		ImGui.TextDisabled( $"{m_Logs.Count} entries" );

		ImGui.BeginChild(
			"##consoleScroll",
			new Vector2( 0, ImGui.GetContentRegionAvail().Y ),
			false,
			ImGuiWindowFlags.HorizontalScrollbar );

		bool wasAtBottom = ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - 1f;

		foreach( LogEntry entry in m_Logs )
		{
			ImGui.PushStyleColor( ImGuiCol.Text, GetLogColor( entry.Level ) );
			ImGui.TextUnformatted( $"[{entry.Time:HH:mm:ss}] {entry.Message}" );
			ImGui.PopStyleColor();
		}

		if( wasAtBottom )
		{
			ImGui.SetScrollHereY( 1f );
		}

		ImGui.EndChild();
		ImGui.EndChild();
	}

	private static void Log( string message, LogLevel level = LogLevel.Info )
	{
		m_Logs.Add( new LogEntry( DateTime.Now, level, message ) );

		if( m_Logs.Count > MaxLogEntries )
		{
			m_Logs.RemoveRange( 0, m_Logs.Count - MaxLogEntries );
		}
	}

	private static Vector4 GetLogColor( LogLevel level )
	{
		return level switch
		{
			LogLevel.Success => SuccessColor,
			LogLevel.Warning => WarningColor,
			LogLevel.Error => ErrorColor,
			_ => InfoColor
		};
	}

	private static void DetectHalfLifeDirectory()
	{
		if( m_HalfLifeDirectoryDetected )
		{
			return;
		}

		m_HalfLifeDirectoryDetected = true;

		if( string.IsNullOrWhiteSpace( m_HalfLifeDirectory ) )
		{
			m_HalfLifeDirectory = Utils.Steam.Path.HalfLife();
		}

		string? executablePath = FindGameExecutable( m_HalfLifeDirectory ?? string.Empty );

		if( executablePath is not null )
		{
			Log( $"Half-Life auto-detected: {executablePath}", LogLevel.Success );
		}
		else if( !string.IsNullOrWhiteSpace( m_HalfLifeDirectory ) )
		{
			Log( $"Steam folder found but no Half-Life executable in: {m_HalfLifeDirectory}", LogLevel.Warning );
		}
		else
		{
			Log( "Half-Life was not auto-detected. Select the game folder manually.", LogLevel.Warning );
		}
	}

	private static string? FindGameExecutable( string directory )
	{
		if( string.IsNullOrWhiteSpace( directory ) || !Directory.Exists( directory ) )
		{
			return null;
		}

		foreach( string name in GameExecutables )
		{
			string candidate = Path.Join( directory, name );

			if( File.Exists( candidate ) )
			{
				return candidate;
			}
		}

		return null;
	}

	private static void DrawDirectoryBrowser()
	{
		if( m_DirectoryBrowserRequested )
		{
			m_DirectoryBrowserRequested = false;
			m_DirectoryBrowserVisible = true;

			string startDirectory = m_HalfLifeDirectory ?? string.Empty;

			if( string.IsNullOrWhiteSpace( startDirectory ) || !Directory.Exists( startDirectory ) )
			{
				startDirectory = Environment.GetFolderPath( Environment.SpecialFolder.UserProfile );
			}

			SetBrowserDirectory( startDirectory );
			ImGui.OpenPopup( DirectoryBrowserTitle );
		}

		if( !m_DirectoryBrowserVisible )
		{
			return;
		}

		ImGui.SetNextWindowSize( new Vector2( 640, 480 ), ImGuiCond.Appearing );

		if( !ImGui.BeginPopupModal( DirectoryBrowserTitle, ref m_DirectoryBrowserVisible, ImGuiWindowFlags.NoSavedSettings ) )
		{
			return;
		}

		ImGui.TextUnformatted( "Current folder (type a path and press Enter):" );
		ImGui.SetNextItemWidth( -1 );

		string browserPath = m_DirectoryBrowserPath;

		if( ImGui.InputText( "##directoryBrowserPath", ref browserPath, PathBufferSize, ImGuiInputTextFlags.EnterReturnsTrue ) )
		{
			SetBrowserDirectory( browserPath );
		}

		ImGui.Spacing();

		string? navigateTo = null;

		ImGui.BeginChild( "##directoryBrowserEntries", new Vector2( 0, -80 ), true );

		DirectoryInfo? parent = Directory.GetParent( m_DirectoryBrowserPath );

		if( parent is not null && ImGui.Selectable( ".." ) )
		{
			navigateTo = parent.FullName;
		}

		foreach( string directory in m_DirectoryBrowserEntries )
		{
			string name = Path.GetFileName( directory );

			if( ImGui.Selectable( string.IsNullOrEmpty( name ) ? directory : name ) )
			{
				navigateTo = directory;
			}
		}

		ImGui.EndChild();

		if( navigateTo is not null )
		{
			SetBrowserDirectory( navigateTo );
		}

		if( m_DirectoryBrowserError is not null )
		{
			ImGui.TextColored( ErrorColor, m_DirectoryBrowserError );
		}

		if( ImGui.Button( "Up" ) )
		{
			DirectoryInfo? parentDirectory = Directory.GetParent( m_DirectoryBrowserPath );

			if( parentDirectory is not null )
			{
				SetBrowserDirectory( parentDirectory.FullName );
			}
		}

		ImGui.SameLine();

		if( ImGui.Button( "Select this folder" ) )
		{
			m_HalfLifeDirectory = m_DirectoryBrowserPath;
			Log( $"Game directory set to {m_HalfLifeDirectory}" );
			m_DirectoryBrowserVisible = false;
			ImGui.CloseCurrentPopup();
		}

		ImGui.SameLine();

		if( ImGui.Button( "Cancel" ) )
		{
			Log( "Directory selection cancelled." );
			m_DirectoryBrowserVisible = false;
			ImGui.CloseCurrentPopup();
		}

		ImGui.EndPopup();
	}

	private static void SetBrowserDirectory( string path )
	{
		if( string.IsNullOrWhiteSpace( path ) )
		{
			m_DirectoryBrowserError = "Enter a directory path.";
			Log( m_DirectoryBrowserError, LogLevel.Warning );
			return;
		}

		string fullPath;

		try
		{
			fullPath = Path.GetFullPath( path );
		}
		catch( Exception error ) when( error is ArgumentException or NotSupportedException or PathTooLongException )
		{
			m_DirectoryBrowserError = error.Message;
			Log( $"Invalid directory path: {error.Message}", LogLevel.Warning );
			return;
		}

		if( !Directory.Exists( fullPath ) )
		{
			m_DirectoryBrowserError = $"Directory not found: {fullPath}";
			Log( m_DirectoryBrowserError, LogLevel.Warning );
			return;
		}

		m_DirectoryBrowserPath = fullPath;
		RefreshBrowserEntries();
	}

	private static void RefreshBrowserEntries()
	{
		m_DirectoryBrowserEntries.Clear();
		m_DirectoryBrowserError = null;

		try
		{
			EnumerationOptions options = new EnumerationOptions
			{
				IgnoreInaccessible = true,
				RecurseSubdirectories = false,
				AttributesToSkip = 0
			};

			m_DirectoryBrowserEntries.AddRange(
				Directory.EnumerateDirectories( m_DirectoryBrowserPath, "*", options )
					.OrderBy( entry => Path.GetFileName( entry ), StringComparer.OrdinalIgnoreCase ) );
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or ArgumentException )
		{
			m_DirectoryBrowserError = error.Message;
			Log( $"Could not read {m_DirectoryBrowserPath}: {error.Message}", LogLevel.Warning );
		}
	}

	private static bool TryLaunchGame( string? halfLifeDirectory, out string statusMessage )
	{
		if( string.IsNullOrWhiteSpace( halfLifeDirectory ) )
		{
			statusMessage = "Select the Half-Life directory first.";
			Log( statusMessage, LogLevel.Error );
			return false;
		}

		string? executablePath = FindGameExecutable( halfLifeDirectory );

		if( executablePath is null )
		{
			statusMessage = $"Could not find {string.Join( " or ", GameExecutables )} in the selected directory.";
			Log( statusMessage, LogLevel.Error );
			return false;
		}

		Log( $"Launching: {executablePath}" );

		try
		{
			Process? gameProcess = Process.Start(
				new ProcessStartInfo
				{
					FileName = executablePath,
					WorkingDirectory = halfLifeDirectory,
					UseShellExecute = false
				} );

			if( gameProcess is null )
			{
				statusMessage = "The game executable did not start.";
				Log( statusMessage, LogLevel.Error );
				return false;
			}

			gameProcess.Dispose();
			statusMessage = "Half-Life launched.";
			Log( statusMessage, LogLevel.Success );
			return true;
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception )
		{
			statusMessage = error.Message;
			Log( $"Failed to launch Half-Life: {error.Message}", LogLevel.Error );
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
}
