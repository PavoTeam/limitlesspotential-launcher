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

namespace Launcher.Diagnostics;

/// <summary>
/// Configures formatting (localized via Sentences) and printing (ImGui console buffer + CLI stdout/stderr)
/// </summary>
internal static class AppLogger
{
	extension( Logger.Logger logger )
	{
		public Logger.Level? Notice => logger.First( "Notice" );
		public Logger.Level? Debug => logger.First( "Debug" );
		public Logger.Level? Trace => logger.First( "Trace" );
		public Logger.Level Success => logger.FirstOrDefault( "Success" )!;
		public Logger.Level Failed => logger.FirstOrDefault( "Failed" )!;
	}

	private const int MaxEntries = 500;

	/// <summary>Levels that can be toggled in Settings. Logger.Print is always shown.</summary>
	public static readonly string[] ToggleableLevels =
	{
		"Trace",
		"Debug",
		"Info",
		"Warning"
	};

	private static readonly object s_Lock = new();
	private static readonly List<LogEntry> s_Entries = new();
	private static readonly LauncherLog s_GlobalLog = new LauncherLog();
	private static bool s_EchoToConsole;

	public static void Initialize( bool echoToConsole, Cache? cache = null )
	{
		lock( s_Lock )
		{
			s_EchoToConsole = echoToConsole;
			Logger.GlobalLogger.Formater = Format;
			Logger.GlobalLogger.Printer = WriteTarget;
		}

		foreach( string level in ToggleableLevels )
		{
			Logger.GlobalLogger.SetAllLevels( level, true, setDefaultState: true );
		}

		// Apply persisted levels before any component logs.
		cache?.ApplyLogLevels();
	}

	public static void SetEchoToConsole( bool echoToConsole )
	{
		lock( s_Lock )
		{
			s_EchoToConsole = echoToConsole;
		}
	}

	public static IReadOnlyList<LogEntry> Entries
	{
		get
		{
			lock( s_Lock )
			{
				return s_Entries.ToArray();
			}
		}
	}

	public static int Count
	{
		get
		{
			lock( s_Lock )
			{
				return s_Entries.Count;
			}
		}
	}

	public static void Clear()
	{
		lock( s_Lock )
		{
			s_Entries.Clear();
		}
	}

	public static string LevelName( LogLevel level ) => level == LogLevel.None ? "Print" : level.ToString();

	public static LogLevel ParseLevel( string? levelName )
	{
		return levelName?.ToLowerInvariant() switch
		{
			"trace" => LogLevel.Trace,
			"debug" => LogLevel.Debug,
			"info" => LogLevel.Info,
			"success" => LogLevel.Success,
			"failed" => LogLevel.Failed,
			"warning" => LogLevel.Warning,
			"error" => LogLevel.Error,
			"critical" => LogLevel.Critical,
			_ => LogLevel.None
		};
	}

	/// <summary>
	/// Formater callback: resolves keys (or English sentences) through Sentences and formats arguments.
	/// </summary>
	private static string Format( Logger.Logger logger, Logger.Level level, string message, ReadOnlySpan<object?> args )
	{
		string text = Sentences.Get( message, args );

		StringBuilder builder = new StringBuilder();

		if( !string.IsNullOrEmpty( logger.Name ) )
		{
			builder.Append( '[' ).Append( logger.Name ).Append( "] " );
		}

		if( level.Name is not null )
		{
			string levelKey = "loglevel." + level.Name.ToLowerInvariant();
			string levelLabel = Sentences.Get( levelKey );

			if( string.Equals( levelLabel, levelKey, StringComparison.Ordinal ) )
			{
				levelLabel = level.Name;
			}

			builder.Append( '[' ).Append( levelLabel ).Append( "] " );
		}

		return builder.Append( text ).ToString();
	}

	/// <summary>
	/// Printer callback: stores in the bounded UI console buffer and echoes to console when requested.
	/// </summary>
	private static bool WriteTarget( Logger.Logger logger, Logger.Level level, string message )
	{
		LogLevel logLevel = ParseLevel( level.Name );
		string line = message.TrimEnd( '\r', '\n' );
		bool echo;

		lock( s_Lock )
		{
			s_Entries.Add( new LogEntry( DateTime.Now, logLevel, line ) );

			if( s_Entries.Count > MaxEntries )
			{
				s_Entries.RemoveRange( 0, s_Entries.Count - MaxEntries );
			}

			echo = s_EchoToConsole;
		}

		if( echo )
		{
			WriteConsole( line, logLevel );
		}

		return true;
	}

	private static void WriteConsole( string line, LogLevel level )
	{
		CliConsole.WriteLine( line, level );
	}
}
