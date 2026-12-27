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
using System.Globalization;

using Launcher.Diagnostics;

namespace Launcher.Updates;

internal static class LauncherUpdater
{
	private const string ApplyUpdateArgument = "--apply-update";
	private const string CleanupArgument = "--cleanup";
	private const string TemporaryRootName = "LimitlessPotentialLauncher";
	private const string HelperDirectoryPrefix = ".LPLauncher-update-";
	private const string LogFileName = "update.log";

	private static readonly Sentences s_Sentences = CreateSentences();

	private static Sentences CreateSentences()
	{
		Sentences sentences = new();
		sentences.SetLanguage( new Cache().Language );
		return sentences;
	}

	private static string T( string key, string fallback, params object?[]? args )
		=> s_Sentences.Get( key, fallback, args );
	private const int ParentExitTimeout = 120000;

	private static readonly string[] LauncherExecutables =
		OperatingSystem.IsWindows() ? new[] { "LPLauncher.exe" } : new[] { "LPLauncher", "LPLauncher.exe" };

	private static readonly UnixFileMode ExecutableMode =
		UnixFileMode.UserRead |
		UnixFileMode.UserWrite |
		UnixFileMode.UserExecute |
		UnixFileMode.GroupRead |
		UnixFileMode.GroupExecute |
		UnixFileMode.OtherRead |
		UnixFileMode.OtherExecute;

	public static bool TryHandleCommandLine( string[] args, out int exitCode )
	{
		exitCode = 0;

		if( args.Length == 0 )
		{
			return false;
		}

		if( string.Equals( args[0], ApplyUpdateArgument, StringComparison.Ordinal ) )
		{
			exitCode = ApplyUpdate( args );
			return true;
		}

		if( string.Equals( args[0], CleanupArgument, StringComparison.Ordinal ) )
		{
			ScheduleCleanup( args );
			return false;
		}

		return false;
	}

	public static string? FindLauncherDirectory( string root )
	{
		if( !Directory.Exists( root ) )
		{
			return null;
		}

		if( FindLauncherExecutable( root ) is not null )
		{
			return root;
		}

		foreach( string directory in Directory.EnumerateDirectories( root, "*", SearchOption.AllDirectories ) )
		{
			if( FindLauncherExecutable( directory ) is not null )
			{
				return directory;
			}
		}

		return null;
	}

	/// <summary>
	/// Copies the running launcher to a temporary folder and starts it again with
	/// the arguments needed to replace this launcher's files once it exits.
	/// </summary>
	public static void StartSelfUpdate( string sourceDirectory, string cleanupDirectory )
	{
		string targetDirectory = Path.TrimEndingDirectorySeparator( AppContext.BaseDirectory );

		if( !Directory.Exists( sourceDirectory ) )
		{
			throw new InvalidOperationException( T( "updater.no_source_dir", "The downloaded launcher folder does not exist." ) );
		}

		string? processPath = Environment.ProcessPath;

		if( string.IsNullOrWhiteSpace( processPath ) || !File.Exists( processPath ) )
		{
			throw new InvalidOperationException( T( "updater.no_exe", "The launcher cannot locate its own executable." ) );
		}

		string executableName = Path.GetFileName( processPath );
		string currentExecutable = Path.Join( targetDirectory, executableName );

		if( !File.Exists( currentExecutable ) )
		{
			throw new InvalidOperationException( T( "updater.not_published", "The launcher is not running from a published build, so it cannot update itself." ) );
		}

		EnsureDirectoryWritable( targetDirectory );

		string helperDirectory = CreateHelperDirectory( targetDirectory );

		try
		{
			CopyDirectory( targetDirectory, helperDirectory );

			string helperExecutable = Path.Join( helperDirectory, executableName );

			if( !File.Exists( helperExecutable ) )
			{
				throw new InvalidOperationException( T( "updater.prepare_failed", "Could not prepare the launcher update helper." ) );
			}

			MakeExecutable( helperExecutable );

			ProcessStartInfo startInfo = new ProcessStartInfo
			{
				FileName = helperExecutable,
				WorkingDirectory = helperDirectory,
				UseShellExecute = false,
				CreateNoWindow = true
			};

			startInfo.ArgumentList.Add( ApplyUpdateArgument );
			startInfo.ArgumentList.Add( Environment.ProcessId.ToString( CultureInfo.InvariantCulture ) );
			startInfo.ArgumentList.Add( targetDirectory );
			startInfo.ArgumentList.Add( Path.GetFullPath( sourceDirectory ) );
			startInfo.ArgumentList.Add( Path.GetFullPath( cleanupDirectory ) );
			startInfo.ArgumentList.Add( helperDirectory );

			Process? helper = Process.Start( startInfo );

			if( helper is null )
			{
				throw new InvalidOperationException( T( "updater.start_helper_failed", "Could not start the launcher update helper." ) );
			}

			helper.Dispose();
		}
		catch
		{
			TryDeleteDirectory( helperDirectory );
			throw;
		}
	}

	public static void CleanupStaleDirectories()
	{
		DateTime cutoff = DateTime.UtcNow - TimeSpan.FromDays( 1 );

		CleanupStaleDirectories( TemporaryRoot, null, cutoff );

		string targetDirectory = Path.TrimEndingDirectorySeparator( AppContext.BaseDirectory );
		string? parent = Path.GetDirectoryName( targetDirectory );

		if( !string.IsNullOrWhiteSpace( parent ) )
		{
			CleanupStaleDirectories( parent, HelperDirectoryPrefix, cutoff );
		}
	}

	private static void CleanupStaleDirectories( string root, string? prefix, DateTime cutoff )
	{
		if( !Directory.Exists( root ) )
		{
			return;
		}

		try
		{
			foreach( string directory in Directory.EnumerateDirectories( root, $"{prefix}*" ) )
			{
				try
				{
					if( Directory.GetLastWriteTimeUtc( directory ) < cutoff )
					{
						TryDeleteDirectory( directory );
					}
				}
				catch( Exception error ) when( error is IOException or UnauthorizedAccessException )
				{
					Log( "updater.inspect_failed", "Could not inspect {0}: {1}", directory, error.Message );
				}
			}
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException )
		{
			Log( "updater.inspect_failed", "Could not inspect {0}: {1}", root, error.Message );
		}
	}

	private static int ApplyUpdate( string[] args )
	{
		if( args.Length < 6 || !int.TryParse( args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parentProcessId ) )
		{
			Log( "updater.invalid_args", "The update helper received invalid arguments." );
			return 2;
		}

		string targetDirectory = Path.GetFullPath( args[2] );
		string sourceDirectory = Path.GetFullPath( args[3] );
		string cleanupDirectory = Path.GetFullPath( args[4] );
		string helperDirectory = Path.GetFullPath( args[5] );

		Log( "updater.waiting_exit", "Waiting for launcher process {0} to exit.", parentProcessId );

		if( !WaitForProcessExit( parentProcessId ) )
		{
			Log( "updater.did_not_exit", "Launcher process {0} did not exit in time.", parentProcessId );
			return 3;
		}

		Thread.Sleep( 500 );

		try
		{
			Log( "updater.copying", "Copying {0} to {1}.", sourceDirectory, targetDirectory );
			CopyDirectory( sourceDirectory, targetDirectory );

			string? executable = FindLauncherExecutable( targetDirectory );

			if( executable is null )
			{
				throw new InvalidOperationException( T( "updater.no_updated_exe", "The updated launcher does not contain an executable." ) );
			}

			MakeExecutable( executable );
			StartLauncher( executable, targetDirectory, helperDirectory );

			Log( "updater.updated", "The launcher was updated and restarted." );
			return 0;
		}
		catch( Exception error )
		{
			Log( "updater.apply_failed", "Could not apply the launcher update: {0}", error );

			try
			{
				Log( "updater.restoring", "Restoring the previous launcher from {0}.", helperDirectory );
				CopyDirectory( helperDirectory, targetDirectory );
			}
			catch( Exception rollbackError )
			{
				Log( "updater.restore_failed", "Could not restore the previous launcher: {0}", rollbackError );
			}

			try
			{
				string? executable = FindLauncherExecutable( targetDirectory );

				if( executable is not null )
				{
					StartLauncher( executable, targetDirectory, helperDirectory );
				}
			}
			catch( Exception restartError )
			{
				Log( "updater.restart_failed", "Could not restart the previous launcher: {0}", restartError );
			}

			return 1;
		}
		finally
		{
			TryDeleteDirectory( cleanupDirectory );
		}
	}

	private static bool WaitForProcessExit( int processId )
	{
		try
		{
			using Process process = Process.GetProcessById( processId );
			return process.WaitForExit( ParentExitTimeout );
		}
		catch( ArgumentException )
		{
			return true;
		}
		catch( InvalidOperationException )
		{
			return true;
		}
	}

	private static void StartLauncher( string executable, string workingDirectory, string helperDirectory )
	{
		ProcessStartInfo startInfo = new ProcessStartInfo
		{
			FileName = executable,
			WorkingDirectory = workingDirectory,
			UseShellExecute = false,
			CreateNoWindow = true
		};

		startInfo.ArgumentList.Add( CleanupArgument );
		startInfo.ArgumentList.Add( Environment.ProcessId.ToString( CultureInfo.InvariantCulture ) );
		startInfo.ArgumentList.Add( helperDirectory );

		Process? launcher = Process.Start( startInfo );

		if( launcher is null )
		{
			throw new InvalidOperationException( T( "updater.start_updated_failed", "Could not start the updated launcher." ) );
		}

		launcher.Dispose();
	}

	private static void ScheduleCleanup( string[] args )
	{
		if( args.Length < 3
		|| !int.TryParse( args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int processId ) )
		{
			return;
		}

		string directory = Path.GetFullPath( args[2] );

		_ = Task.Run( () =>
		{
			WaitForProcessExit( processId );
			TryDeleteDirectory( directory );
		} );
	}

	private static string? FindLauncherExecutable( string directory )
	{
		foreach( string name in LauncherExecutables )
		{
			string candidate = Path.Join( directory, name );

			if( File.Exists( candidate ) )
			{
				return candidate;
			}
		}

		return null;
	}

	private static void EnsureDirectoryWritable( string directory )
	{
		string probe = Path.Join( directory, $".update-{Guid.NewGuid():N}.tmp" );

		try
		{
			File.WriteAllText( probe, string.Empty );
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or NotSupportedException )
		{
			throw new InvalidOperationException( T( "updater.not_writable", "The launcher folder {0} is not writable. Move the launcher to a folder you can modify and try again.", directory ), error );
		}
		finally
		{
			try
			{
				File.Delete( probe );
			}
			catch( Exception error ) when( error is IOException or UnauthorizedAccessException or NotSupportedException )
			{
				Log( "updater.probe_remove_failed", "Could not remove the update probe {0}: {1}", probe, error.Message );
			}
		}
	}

	/// <summary>
	/// Prefers a folder next to the launcher so the helper can run even when the
	/// temporary folder is mounted as noexec, and falls back to the temp folder.
	/// </summary>
	private static string CreateHelperDirectory( string targetDirectory )
	{
		string? parent = Path.GetDirectoryName( targetDirectory );

		if( !string.IsNullOrWhiteSpace( parent ) )
		{
			string sibling = Path.Join( parent, $"{HelperDirectoryPrefix}{Guid.NewGuid():N}" );

			try
			{
				Directory.CreateDirectory( sibling );
				return sibling;
			}
			catch( Exception error ) when( error is IOException or UnauthorizedAccessException or NotSupportedException )
			{
				Log( "updater.helper_dir_failed", "Could not create the helper folder {0}: {1}", sibling, error.Message );
			}
		}

		return CreateTemporaryDirectory();
	}

	private static string CreateTemporaryDirectory()
	{
		string directory = Path.Join( TemporaryRoot, Guid.NewGuid().ToString( "N" ) );
		Directory.CreateDirectory( directory );
		return directory;
	}

	private static string TemporaryRoot => Path.Join( Path.GetTempPath(), TemporaryRootName );

	private static void MakeExecutable( string path )
	{
		if( OperatingSystem.IsWindows() )
		{
			return;
		}

		try
		{
			File.SetUnixFileMode( path, ExecutableMode );
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or PlatformNotSupportedException )
		{
			Log( "updater.mark_exec_failed", "Could not mark {0} as executable: {1}", path, error.Message );
		}
	}

	private static void CopyDirectory( string source, string destination )
	{
		Directory.CreateDirectory( destination );

		foreach( string file in Directory.EnumerateFiles( source, "*", SearchOption.AllDirectories ) )
		{
			string relative = Path.GetRelativePath( source, file );
			string target = Path.Join( destination, relative );
			string? targetDirectory = Path.GetDirectoryName( target );

			if( targetDirectory is not null )
			{
				Directory.CreateDirectory( targetDirectory );
			}

			File.Copy( file, target, true );
			CopyUnixMode( file, target );
		}
	}

	private static void CopyUnixMode( string source, string destination )
	{
		if( OperatingSystem.IsWindows() )
		{
			return;
		}

		try
		{
			File.SetUnixFileMode( destination, File.GetUnixFileMode( source ) );
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or PlatformNotSupportedException )
		{
			Log( "updater.copy_perms_failed", "Could not copy permissions from {0} to {1}: {2}", source, destination, error.Message );
		}
	}

	private static void TryDeleteDirectory( string directory )
	{
		try
		{
			if( Directory.Exists( directory ) )
			{
				Directory.Delete( directory, true );
			}
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or NotSupportedException )
		{
			Log( "updater.remove_dir_failed", "Could not remove {0}: {1}", directory, error.Message );
		}
	}

	private static void Log( string key, string fallback, params object?[]? args )
	{
		Log( T( key, fallback, args ) );
	}

	private static void Log( string message )
	{
		try
		{
			Directory.CreateDirectory( TemporaryRoot );
			string line = $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}";
			File.AppendAllText( Path.Join( TemporaryRoot, LogFileName ), line );
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or NotSupportedException )
		{
		}
	}
}
