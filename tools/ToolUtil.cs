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

namespace Launcher.Tools;

/// <summary>
/// Utilities for launcher tools (paths, common helpers). Extend as needed.
/// </summary>
internal static class ToolUtil
{
	public static string? GetGameDirectory( LauncherApp app )
	{
		return string.IsNullOrWhiteSpace( app.HalfLifeDirectory ) ? null : app.HalfLifeDirectory;
	}

	public static string? GetModDirectory( LauncherApp app )
	{
		string? gameDir = GetGameDirectory( app );
		return string.IsNullOrWhiteSpace( gameDir ) ? null : Path.Join( gameDir, "lp" );
	}

	public static string? GetExternalModsDirectory( LauncherApp app )
	{
		string? gameDir = GetGameDirectory( app );
		return string.IsNullOrWhiteSpace( gameDir ) ? null : Path.Join( gameDir, "lp_addons" );
	}

	public static string NormalizeCliName( string name )
	{
		return name.Trim().TrimStart( '-' ).ToLowerInvariant();
	}

	/// <summary>Resolves relative paths against the launcher directory.</summary>
	public static string ResolvePath( string path )
	{
		if( string.IsNullOrWhiteSpace( path ) )
		{
			return string.Empty;
		}

		try
		{
			return Path.GetFullPath( path, AppContext.BaseDirectory );
		}
		catch( Exception error ) when( error is ArgumentException or NotSupportedException or PathTooLongException )
		{
			return path;
		}
	}

	/// <summary>
	/// Ensures a directory exists. In UI mode, asks the user whether to create a missing
	/// directory and awaits the answer; returning false means the tool should stop.
	/// In CLI mode the directory is created directly.
	/// </summary>
	public static async Task<bool> EnsureDirectoryAsync( LauncherApp app, string path, CancellationToken cancellationToken = default )
	{
		string fullPath = ResolvePath( path );

		if( string.IsNullOrWhiteSpace( fullPath ) )
		{
			app.Log.Error( "tool.dir_empty", "Directory path is empty." );
			return false;
		}

		if( Directory.Exists( fullPath ) )
		{
			return true;
		}

		if( app.Dialogs is not null )
		{
			cancellationToken.ThrowIfCancellationRequested();
			bool create = await app.Dialogs.ConfirmCreateDirectoryAsync( fullPath, cancellationToken ).ConfigureAwait( false );

			if( !create )
			{
				app.Log.Warning( "tool.dir_declined", "Directory creation declined: {0}", fullPath );
				return false;
			}
		}

		try
		{
			Directory.CreateDirectory( fullPath );
			app.Log.Info( "tool.dir_created", "Created directory: {0}", fullPath );
			return true;
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PathTooLongException )
		{
			app.Log.Error( "tool.dir_create_failed", "Could not create directory '{0}': {1}", fullPath, error.Message );
			return false;
		}
	}

	/// <summary>
	/// Validates a file that a tool needs to read. Logs an error and returns false
	/// when missing, so the tool can stop its execution.
	/// </summary>
	public static bool RequireFile( LauncherApp app, string path )
	{
		string fullPath = ResolvePath( path );

		if( string.IsNullOrWhiteSpace( fullPath ) || !File.Exists( fullPath ) )
		{
			app.Log.Error( "tool.file_not_found", "File not found: {0}", string.IsNullOrWhiteSpace( fullPath ) ? path : fullPath );
			return false;
		}

		return true;
	}
}
