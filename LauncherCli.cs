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

using Launcher.Diagnostics;
using Launcher.Game;
using Launcher.Models;
using Launcher.Packages;
using Launcher.Tools;

namespace Launcher;

internal static class LauncherCli
{
	public static int Run( LauncherApp app, string[] args )
	{
		string command = args[0].Trim().ToLowerInvariant();

		switch( command )
		{
			case "help":
			case "--help":
			case "-h":
			case "/?":
			{
				PrintHelp();
				return 0;
			}
			case "version":
			case "--version":
			case "-v":
			{
				Console.WriteLine( g_ProjectInfo.Version.ToString() );
				return 0;
			}
			case "detect":
			{
				return RunDetect( app );
			}
			case "packages":
			{
				return RunPackages( app, args );
			}
			case "releases":
			{
				return RunReleases( app, args );
			}
			case "install":
			{
				return RunInstall( app, args );
			}
		}

		ITool? tool = ToolRegistry.FindByCliName( args[0] );
		if( tool is not null )
		{
			return RunTool( app, tool, args.Skip( 1 ).ToArray() );
		}

		Console.Error.WriteLine( $"Unknown command: {args[0]}" );
		Console.Error.WriteLine();
		PrintHelp();
		return 2;
	}

	private static void PrintHelp()
	{
		Console.WriteLine( "Limitless Potential Launcher" );
		Console.WriteLine();
		Console.WriteLine( "Usage:" );
		Console.WriteLine( "  LPLauncher                       Launch the GUI" );
		Console.WriteLine( "  LPLauncher help                  Show this help" );
		Console.WriteLine( "  LPLauncher version               Print launcher version" );
		Console.WriteLine( "  LPLauncher detect [path]         Detect Half-Life installation" );
		Console.WriteLine( "  LPLauncher packages [--game dir] List packages and installed versions" );
		Console.WriteLine( "  LPLauncher releases [--refresh]  List known releases" );
		Console.WriteLine( "  LPLauncher install <name> [--version X.Y.Z] [--game dir]" );
		Console.WriteLine( "                                   Install/update a package" );

		ITool[] tools = ToolRegistry.CliTools.ToArray();
		if( tools.Length > 0 )
		{
			Console.WriteLine();
			Console.WriteLine( "Tools:" );
			foreach( ITool tool in tools )
			{
				string name = "--" + ToolUtil.NormalizeCliName( tool.GetCLIName() ?? tool.GetName() );
				Console.WriteLine( $"  LPLauncher {name,-24} {tool.GetDescription()}" );
			}
		}

		Console.WriteLine();
		Console.WriteLine( "Notes:" );
		Console.WriteLine( "  - Running with no arguments opens the ImGui launcher." );
		Console.WriteLine( "  - 'install' downloads from the same release catalog used by the GUI." );
		Console.WriteLine( "  - Tools can also be invoked as: LPLauncher <toolname> [args]" );
	}

	private static int RunTool( LauncherApp app, ITool tool, string[] toolArgs )
	{
		using CancellationTokenSource cts = new CancellationTokenSource();

		ConsoleCancelEventHandler handler = ( _, e ) =>
		{
			e.Cancel = true;
			try { cts.Cancel(); } catch { }
		};

		Console.CancelKeyPress += handler;
		try
		{
			Task<int> task = tool.Execute( app, toolArgs, cts.Token );
			return task.GetAwaiter().GetResult();
		}
		catch( OperationCanceledException )
		{
			Console.Error.WriteLine( "Cancelled." );
			return 130;
		}
		finally
		{
			Console.CancelKeyPress -= handler;
		}
	}

	private static int RunDetect( LauncherApp app )
	{
		app.DetectHalfLifeDirectory();
		string? directory = app.HalfLifeDirectory;

		if( !string.IsNullOrWhiteSpace( directory ) )
		{
			string? executable = GameLocator.FindExecutable( directory );
			if( executable is not null )
			{
				Console.WriteLine( executable );
				return 0;
			}

			Console.Error.WriteLine( $"Steam folder found but no Half-Life executable in: {directory}" );
			return 1;
		}

		Console.Error.WriteLine( "Half-Life was not detected." );
		return 1;
	}

	private static int RunPackages( LauncherApp app, string[] args )
	{
		string? gameDir = GetOption( args, "--game" );
		if( !string.IsNullOrWhiteSpace( gameDir ) )
		{
			app.HalfLifeDirectory = gameDir;
		}

		app.DetectHalfLifeDirectory();
		if( !string.IsNullOrWhiteSpace( app.HalfLifeDirectory ) )
		{
			app.Packages.SetGameDirectory( app.HalfLifeDirectory );
		}

		app.Packages.Refresh();
		WaitFor( () => !app.Packages.IsLoading );
		Drain( app );

		if( app.Packages.Error is { } error )
		{
			Console.Error.WriteLine( error );
			return 1;
		}

		foreach( PackageStatus status in app.Packages.GetStatuses() )
		{
			string latest = status.LatestRelease is null ? "-" : status.LatestText;
			string marker = status.IsUpdateAvailable ? "*" : " ";
			Console.WriteLine( $"{marker} {status.Name}\tinstalled={status.InstalledText}\tlatest={latest}" );
		}

		return 0;
	}

	private static int RunReleases( LauncherApp app, string[] args )
	{
		bool refresh = HasFlag( args, "--refresh" ) || args.Length == 1;
		if( refresh )
		{
			app.GitHubReleases.Refresh();
			WaitFor( () => !app.GitHubReleases.IsLoading );
		}

		Drain( app );

		IReadOnlyList<ReleaseEntry> releases = app.GitHubReleases.Releases;
		if( releases.Count == 0 )
		{
			Console.WriteLine( "No releases loaded." );
			if( app.GitHubReleases.Error is { } err )
			{
				Console.Error.WriteLine( err );
				return 1;
			}
			return 0;
		}

		foreach( ReleaseEntry entry in releases )
		{
			string channel = entry.IsInternal ? "internal" : "public";
			Console.WriteLine( $"{entry.PackageName}\t{entry.VersionText}\t{channel}\t{entry.TagText}" );
		}

		return 0;
	}

	private static int RunInstall( LauncherApp app, string[] args )
	{
		if( args.Length < 2 )
		{
			Console.Error.WriteLine( "Missing package name." );
			Console.Error.WriteLine( "Usage: LPLauncher install <name> [--version X.Y.Z] [--game dir]" );
			return 2;
		}

		string packageName = args[1];
		string? versionText = GetOption( args, "--version" );
		string? gameDir = GetOption( args, "--game" );

		if( !string.IsNullOrWhiteSpace( gameDir ) )
		{
			app.HalfLifeDirectory = gameDir;
		}

		app.DetectHalfLifeDirectory();
		if( !string.IsNullOrWhiteSpace( app.HalfLifeDirectory ) )
		{
			app.Packages.SetGameDirectory( app.HalfLifeDirectory );
		}

		// Load package definitions and releases.
		app.Packages.Refresh();
		app.GitHubReleases.Refresh();
		WaitFor( () => !app.Packages.IsLoading && !app.GitHubReleases.IsLoading );
		Drain( app );

		PackageStatus? status = null;
		foreach( PackageStatus candidate in app.Packages.GetStatuses() )
		{
			if( string.Equals( candidate.Name, packageName, StringComparison.OrdinalIgnoreCase ) )
			{
				status = candidate;
				break;
			}
		}

		if( status is null )
		{
			Console.Error.WriteLine( $"Unknown package: {packageName}" );
			return 1;
		}

		ReleaseEntry? entry = null;
		if( string.IsNullOrWhiteSpace( versionText ) )
		{
			entry = status.LatestEntry;
		}
		else
		{
			if( !PackageVersion.TryParse( versionText, out int[] wanted ) )
			{
				Console.Error.WriteLine( $"Invalid version: {versionText}" );
				return 2;
			}

			foreach( ReleaseEntry candidate in status.Releases )
			{
				if( PackageVersion.Compare( candidate.Version, wanted ) == 0 )
				{
					entry = candidate;
					break;
				}
			}
		}

		if( entry is null )
		{
			Console.Error.WriteLine( $"No release found for {packageName}." );
			return 1;
		}

		Console.WriteLine( $"Installing {entry.PackageName} {entry.VersionText} ({entry.ChannelText})..." );
		app.Packages.InstallRelease( entry, status.Description );
		WaitFor( () => !app.Packages.IsInstalling );
		Drain( app );

		if( app.Packages.InstallFailed )
		{
			Console.Error.WriteLine( app.Packages.InstallMessage ?? "Installation failed." );
			return 1;
		}

		Console.WriteLine( app.Packages.InstallMessage ?? "Done." );
		return 0;
	}

	private static string? GetOption( string[] args, string name )
	{
		for( int i = 0; i < args.Length - 1; i++ )
		{
			if( string.Equals( args[i], name, StringComparison.OrdinalIgnoreCase ) )
			{
				return args[i + 1];
			}
		}

		return null;
	}

	private static bool HasFlag( string[] args, string name )
	{
		foreach( string arg in args )
		{
			if( string.Equals( arg, name, StringComparison.OrdinalIgnoreCase ) )
			{
				return true;
			}
		}

		return false;
	}

	private static void WaitFor( Func<bool> condition )
	{
		while( !condition() )
		{
			Thread.Sleep( 100 );
		}
	}

	private static void Drain( LauncherApp app )
	{
		int before = app.Log.Entries.Count;
		app.Update();
		for( int i = before; i < app.Log.Entries.Count; i++ )
		{
			LogEntry entry = app.Log.Entries[i];
			string line = $"[{entry.Level}] {entry.Message}";
			if( entry.Level == LogLevel.Error )
			{
				Console.Error.WriteLine( line );
			}
			else
			{
				Console.WriteLine( line );
			}
		}
	}
}
