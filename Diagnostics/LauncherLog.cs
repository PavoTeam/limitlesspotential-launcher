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

namespace Launcher.Diagnostics;

internal sealed class LauncherLog
{
	private const int MaxEntries = 500;

	private static readonly object s_ConsoleLock = new();

	private readonly object m_Lock = new();
	private readonly List<LogEntry> m_Entries = new List<LogEntry>();
	private readonly bool m_EchoToConsole;
	private Func<LogLevel, bool>? m_IsLevelEnabled;

	/// <param name="echoToConsole">
	/// When true (CLI mode), every log entry is also written to stdout/stderr with its level color.
	/// When false (UI mode), entries are only kept for the UI console panel.
	/// </param>
	public LauncherLog( bool echoToConsole = false )
	{
		m_EchoToConsole = echoToConsole;
	}

	/// <summary>
	/// Installs a level filter backed by user settings. LogLevel.None (Print) is never filtered.
	/// </summary>
	public void SetLevelFilter( Func<LogLevel, bool>? isLevelEnabled )
	{
		lock( m_Lock )
		{
			m_IsLevelEnabled = isLevelEnabled;
		}
	}

	public IReadOnlyList<LogEntry> Entries
	{
		get
		{
			lock( m_Lock )
			{
				return m_Entries.ToArray();
			}
		}
	}

	public int Count
	{
		get
		{
			lock( m_Lock )
			{
				return m_Entries.Count;
			}
		}
	}

	/// <summary>Core entry point, used when the level comes from a queue or variable.</summary>
	public bool Add( string message, LogLevel level, params object?[]? args )
	{
		Func<LogLevel, bool>? filter;

		lock( m_Lock )
		{
			filter = m_IsLevelEnabled;
		}

		if( level != LogLevel.None && filter is not null && !filter( level ) )
		{
			return false;
		}

		string levelName = level.ToString();
		string content = "";

		if( level != LogLevel.None )
		{
			content = $"[{Sentences.Get( $"loglevel.{levelName.ToLower()}" ) ?? levelName}] ";
		}

		content += Sentences.Get( message ) ?? message;

		if( !content.EndsWith( '\n' ) )
			content += '\n';

		lock( m_Lock )
		{
			m_Entries.Add( new LogEntry( DateTime.Now, level, content ) );

			if( m_Entries.Count > MaxEntries )
			{
				m_Entries.RemoveRange( 0, m_Entries.Count - MaxEntries );
			}
		}

		if( m_EchoToConsole )
		{
			WriteConsole( content, level );
		}

		return true;
	}

	public bool Print( string message, params object?[]? args ) => Add( message, LogLevel.None, args );
	public bool Trace( string message, params object?[]? args ) => Add( message, LogLevel.Trace, args );
	public bool Debug( string message, params object?[]? args ) => Add( message, LogLevel.Debug, args );
	public bool Info( string message, params object?[]? args ) => Add( message, LogLevel.Info, args );
	public bool Success( string message, params object?[]? args ) => Add( message, LogLevel.Success, args );
	public bool Warning( string message, params object?[]? args ) => Add( message, LogLevel.Warning, args );
	public bool Error( string message, params object?[]? args ) => Add( message, LogLevel.Error, args );
	public bool Critical( string message, params object?[]? args ) => Add( message, LogLevel.Critical, args );

	public void Clear()
	{
		lock( m_Lock )
		{
			m_Entries.Clear();
		}
	}

	private static void WriteConsole( string message, LogLevel level )
	{
		lock( s_ConsoleLock )
		{
			bool isError = level is LogLevel.Critical or LogLevel.Error or LogLevel.Warning;
			bool isRedirected = isError ? Console.IsErrorRedirected : Console.IsOutputRedirected;

			if( isRedirected )
			{
				WriteLine( message, isError );
				return;
			}

			try
			{
				Console.ForegroundColor = LogLevelColors.GetConsoleColor( level );
				WriteLine( message, isError );
			}
			finally
			{
				Console.ResetColor();
			}
		}
	}

	private static void WriteLine( string message, bool isError )
	{
		if( isError )
		{
			Console.Error.WriteLine( message );
		}
		else
		{
			Console.WriteLine( message );
		}
	}
}
