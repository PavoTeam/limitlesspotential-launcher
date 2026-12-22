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

using System.Text;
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
				app.Log.Add( BuildHelp() );
				return 0;
			}
			case "version":
			case "--version":
			case "-v":
			{
				app.Log.Add( g_ProjectInfo.Version.ToString() );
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

		app.Log.Add( $"Unknown command: {args[0]}", LogLevel.Error );
		app.Log.Add( BuildHelp(), LogLevel.Warning );
		return 2;
	}

	private static string BuildHelp()
	{
		StringBuilder builder = new StringBuilder();
		builder.AppendLine( "Limitless Potential Launcher" );
		builder.AppendLine();
		builder.AppendLine( "Usage:" );
		builder.AppendLine( "  LPLauncher                       Launch the GUI" );
		builder.AppendLine( "  LPLauncher help                  Show this help" );
		builder.AppendLine( "  LPLauncher version               Print launcher version" );
		builder.AppendLine( "  LPLauncher detect [path]         Detect Half-Life installation" );
		builder.AppendLine( "  LPLauncher packages [--game dir] List packages and installed versions" );
		builder.AppendLine( "  LPLauncher releases [--refresh]  List known releases" );
		builder.AppendLine( "  LPLauncher install <name> [--version X.Y.Z] [--game dir]" );
		builder.AppendLine( "                                   Install/update a package" );

		ITool[] tools = ToolRegistry.CliTools.ToArray();
		if( tools.Length > 0 )
		{
			builder.AppendLine();
			builder.AppendLine( "Tools:" );
			foreach( ITool tool in tools )
			{
				string name = "--" + ToolUtil.NormalizeCliName( tool.GetCLIName() ?? tool.GetName() );
				builder.AppendLine( $"  LPLauncher {name,-24} {tool.GetDescription()}" );
			}
			builder.AppendLine( "  Run 'LPLauncher --<tool> --help' to list a tool's options." );
		}

		builder.AppendLine();
		builder.AppendLine( "Notes:" );
		builder.AppendLine( "  - Running with no arguments opens the ImGui launcher." );
		builder.AppendLine( "  - 'install' downloads from the same release catalog used by the GUI." );
		builder.AppendLine( "  - Tools can also be invoked as: LPLauncher <toolname> [args]" );
		return builder.ToString().TrimEnd();
	}

	private static string BuildToolHelp( ITool tool, IReadOnlyList<ToolArgument> arguments )
	{
		StringBuilder builder = new StringBuilder();
		string name = "--" + ToolUtil.NormalizeCliName( tool.GetCLIName() ?? tool.GetName() );
		builder.AppendLine( $"Tool: {tool.GetName()} ({name})" );

		if( !string.IsNullOrWhiteSpace( tool.GetDescription() ) )
		{
			builder.AppendLine( tool.GetDescription() );
		}

		builder.AppendLine();
		builder.AppendLine( "Options:" );

		foreach( ToolArgument argument in arguments )
		{
			builder.AppendLine( "  " + ToolArgumentParser.Describe( argument ) );
		}

		return builder.ToString().TrimEnd();
	}

	private static int RunTool( LauncherApp app, ITool tool, string[] rawArgs )
	{
		ToolArgument[]? definitions = tool.GetArguments();

		if( definitions is not null && rawArgs.Any( arg => arg is "--help" or "-h" or "/?" ) )
		{
			app.Log.Add( BuildToolHelp( tool, definitions ) );
			return 0;
		}

		string[] toolArgs = rawArgs;

		if( definitions is not null )
		{
			if( !ToolArgumentParser.TryParse( definitions, rawArgs, out Dictionary<string, object> values, out string? error ) )
			{
				app.Log.Add( $"[tool:{tool.GetName()}] {error}", LogLevel.Error );
				string name = "--" + ToolUtil.NormalizeCliName( tool.GetCLIName() ?? tool.GetName() );
				app.Log.Add( $"Use 'LPLauncher {name} --help' for available options.", LogLevel.Warning );
				return 2;
			}

			// Normalize to the canonical --name=value format shared with the UI.
			toolArgs = ToolArgumentParser.Serialize( definitions, values );
		}
		else if( rawArgs.Length > 0 )
		{
			app.Log.Add( $"[tool:{tool.GetName()}] This tool takes no arguments: {string.Join( " ", rawArgs )}", LogLevel.Error );
			return 2;
		}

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
			app.Log.Add( "Cancelled.", LogLevel.Warning );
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
				app.Log.Add( executable );
				return 0;
			}

			app.Log.Add( $"Steam folder found but no Half-Life executable in: {directory}", LogLevel.Warning );
			return 1;
		}

		app.Log.Add( "Half-Life was not detected.", LogLevel.Error );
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
			app.Log.Add( error, LogLevel.Error );
			return 1;
		}

		foreach( PackageStatus status in app.Packages.GetStatuses() )
		{
			string latest = status.LatestRelease is null ? "-" : status.LatestText;
			string marker = status.IsUpdateAvailable ? "*" : " ";
			app.Log.Add( $"{marker} {status.Name}\tinstalled={status.InstalledText}\tlatest={latest}" );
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
			app.Log.Add( "No releases loaded." );
			if( app.GitHubReleases.Error is { } err )
			{
				app.Log.Add( err, LogLevel.Error );
				return 1;
			}
			return 0;
		}

		foreach( ReleaseEntry entry in releases )
		{
			string channel = entry.IsInternal ? "internal" : "public";
			app.Log.Add( $"{entry.PackageName}\t{entry.VersionText}\t{channel}\t{entry.TagText}" );
		}

		return 0;
	}

	private static int RunInstall( LauncherApp app, string[] args )
	{
		if( args.Length < 2 )
		{
			app.Log.Add( "Missing package name.", LogLevel.Error );
			app.Log.Add( "Usage: LPLauncher install <name> [--version X.Y.Z] [--game dir]", LogLevel.Warning );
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
			app.Log.Add( $"Unknown package: {packageName}", LogLevel.Error );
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
				app.Log.Add( $"Invalid version: {versionText}", LogLevel.Error );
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
			app.Log.Add( $"No release found for {packageName}.", LogLevel.Error );
			return 1;
		}

		app.Log.Add( $"Installing {entry.PackageName} {entry.VersionText} ({entry.ChannelText})..." );
		app.Packages.InstallRelease( entry, status.Description );
		WaitFor( () => !app.Packages.IsInstalling );
		Drain( app );

		if( app.Packages.InstallFailed )
		{
			app.Log.Add( app.Packages.InstallMessage ?? "Installation failed.", LogLevel.Error );
			return 1;
		}

		app.Log.Add( app.Packages.InstallMessage ?? "Done.", LogLevel.Success );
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

	/// <summary>
	/// Drains queued messages into the log. In CLI mode LauncherLog echoes them to the console automatically.
	/// So no direct Console writes are needed here.
	/// </summary>
	private static void Drain( LauncherApp app )
	{
		app.Update();
	}
}
