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
			throw new InvalidOperationException( Sentences.Get( "updater.no_source_dir" ) );
		}

		string? processPath = Environment.ProcessPath;

		if( string.IsNullOrWhiteSpace( processPath ) || !File.Exists( processPath ) )
		{
			throw new InvalidOperationException( Sentences.Get( "updater.no_exe" ) );
		}

		string executableName = Path.GetFileName( processPath );
		string currentExecutable = Path.Join( targetDirectory, executableName );

		if( !File.Exists( currentExecutable ) )
		{
			throw new InvalidOperationException( Sentences.Get( "updater.not_published" ) );
		}

		EnsureDirectoryWritable( targetDirectory );

		string helperDirectory = CreateHelperDirectory( targetDirectory );

		try
		{
			CopyDirectory( targetDirectory, helperDirectory );

			string helperExecutable = Path.Join( helperDirectory, executableName );

			if( !File.Exists( helperExecutable ) )
			{
				throw new InvalidOperationException( Sentences.Get( "updater.prepare_failed" ) );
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
				throw new InvalidOperationException( Sentences.Get( "updater.start_helper_failed" ) );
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
					Log( Sentences.Get( "updater.inspect_failed", directory, error.Message ) );
				}
			}
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException )
		{
			Log( Sentences.Get( "updater.inspect_failed", root, error.Message ) );
		}
	}

	private static int ApplyUpdate( string[] args )
	{
		if( args.Length < 6 || !int.TryParse( args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parentProcessId ) )
		{
			Log( Sentences.Get( "updater.invalid_args" ) );
			return 2;
		}

		string targetDirectory = Path.GetFullPath( args[2] );
		string sourceDirectory = Path.GetFullPath( args[3] );
		string cleanupDirectory = Path.GetFullPath( args[4] );
		string helperDirectory = Path.GetFullPath( args[5] );

		Log( Sentences.Get( "updater.waiting_exit", parentProcessId ) );

		if( !WaitForProcessExit( parentProcessId ) )
		{
			Log( Sentences.Get( "updater.did_not_exit", parentProcessId ) );
			return 3;
		}

		Thread.Sleep( 500 );

		try
		{
			Log( Sentences.Get( "updater.copying", sourceDirectory, targetDirectory ) );
			CopyDirectory( sourceDirectory, targetDirectory );

			string? executable = FindLauncherExecutable( targetDirectory );

			if( executable is null )
			{
				throw new InvalidOperationException( Sentences.Get( "updater.no_updated_exe" ) );
			}

			MakeExecutable( executable );
			StartLauncher( executable, targetDirectory, helperDirectory );

			Log( Sentences.Get( "updater.updated" ) );
			return 0;
		}
		catch( Exception error )
		{
			Log( Sentences.Get( "updater.apply_failed", error ) );

			try
			{
				Log( Sentences.Get( "updater.restoring", helperDirectory ) );
				CopyDirectory( helperDirectory, targetDirectory );
			}
			catch( Exception rollbackError )
			{
				Log( Sentences.Get( "updater.restore_failed", rollbackError ) );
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
				Log( Sentences.Get( "updater.restart_failed", restartError ) );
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
			throw new InvalidOperationException( Sentences.Get( "updater.start_updated_failed" ) );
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
			throw new InvalidOperationException( Sentences.Get( "updater.not_writable", directory ), error );
		}
		finally
		{
			try
			{
				File.Delete( probe );
			}
			catch( Exception error ) when( error is IOException or UnauthorizedAccessException or NotSupportedException )
			{
				Log( Sentences.Get( "updater.probe_remove_failed", probe, error.Message ) );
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
				Log( Sentences.Get( "updater.helper_dir_failed", sibling, error.Message ) );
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
			Log( Sentences.Get( "updater.mark_exec_failed", path, error.Message ) );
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
			Log( Sentences.Get( "updater.copy_perms_failed", source, destination, error.Message ) );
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
			Log( Sentences.Get( "updater.remove_dir_failed", directory, error.Message ) );
		}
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
