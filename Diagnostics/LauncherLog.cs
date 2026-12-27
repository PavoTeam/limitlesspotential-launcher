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

	/// <summary>Optional sentence catalog used by localized overloads.</summary>
	public Sentences? Sentences { get; set; }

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
	public void Add( string message, LogLevel level )
	{
		message = Sentences?.Translate( message ) ?? message;

		Func<LogLevel, bool>? filter;

		lock( m_Lock )
		{
			filter = m_IsLevelEnabled;
		}

		if( level != LogLevel.None && filter is not null && !filter( level ) )
		{
			return;
		}

		lock( m_Lock )
		{
			m_Entries.Add( new LogEntry( DateTime.Now, level, message ) );

			if( m_Entries.Count > MaxEntries )
			{
				m_Entries.RemoveRange( 0, m_Entries.Count - MaxEntries );
			}
		}

		if( m_EchoToConsole )
		{
			WriteConsole( message, level );
		}
	}

	/// <summary>Core entry point for key-based localized messages (queues, background tasks).</summary>
	public void AddLocalized( string key, string fallback, LogLevel level, params object?[]? args )
	{
		Add( Sentences is { } t ? t.Get( key, fallback, args ) : FormatFallback( fallback, args ), level );
	}

	public void Print( string message ) => Add( message, LogLevel.None );
	public void Trace( string message ) => Add( $"[Trace] {message}", LogLevel.Trace );
	public void Debug( string message ) => Add( $"[Debug] {message}", LogLevel.Debug );
	public void Info( string message ) => Add( $"[Info] {message}", LogLevel.Info );
	public void Success( string message ) => Add( $"[Success] {message}", LogLevel.Success );
	public void Warning( string message ) => Add( $"[Warning] {message}", LogLevel.Warning );
	public void Error( string message ) => Add( $"[Error] {message}", LogLevel.Error );
	public void Critical( string message ) => Add( $"[Critical] {message}", LogLevel.Critical );

	// Localized overloads (key + English fallback + optional format args).
	// Uses this.Sentences when available; otherwise falls back to the provided English text.
	public void Print( string key, string fallback, params object?[] args ) => Print( Resolve( key, fallback, args ) );
	public void Trace( string key, string fallback, params object?[] args ) => Trace( Resolve( key, fallback, args ) );
	public void Debug( string key, string fallback, params object?[] args ) => Debug( Resolve( key, fallback, args ) );
	public void Info( string key, string fallback, params object?[] args ) => Info( Resolve( key, fallback, args ) );
	public void Success( string key, string fallback, params object?[] args ) => Success( Resolve( key, fallback, args ) );
	public void Warning( string key, string fallback, params object?[] args ) => Warning( Resolve( key, fallback, args ) );
	public void Error( string key, string fallback, params object?[] args ) => Error( Resolve( key, fallback, args ) );
	public void Critical( string key, string fallback, params object?[] args ) => Critical( Resolve( key, fallback, args ) );

	public void Print( Sentences t, string key, string fallback, params object?[] args ) => Print( t.Get( key, fallback, args ) );
	public void Trace( Sentences t, string key, string fallback, params object?[] args ) => Trace( t.Get( key, fallback, args ) );
	public void Debug( Sentences t, string key, string fallback, params object?[] args ) => Debug( t.Get( key, fallback, args ) );
	public void Info( Sentences t, string key, string fallback, params object?[] args ) => Info( t.Get( key, fallback, args ) );
	public void Success( Sentences t, string key, string fallback, params object?[] args ) => Success( t.Get( key, fallback, args ) );
	public void Warning( Sentences t, string key, string fallback, params object?[] args ) => Warning( t.Get( key, fallback, args ) );
	public void Error( Sentences t, string key, string fallback, params object?[] args ) => Error( t.Get( key, fallback, args ) );
	public void Critical( Sentences t, string key, string fallback, params object?[] args ) => Critical( t.Get( key, fallback, args ) );

	private string Resolve( string key, string fallback, object?[]? args )
	{
		Sentences? t = this.Sentences;
		return t is null ? FormatFallback( fallback, args ) : t.Get( key, fallback, args );
	}

	private static string FormatFallback( string fallback, object?[]? args )
	{
		if( args is null || args.Length == 0 )
		{
			return fallback;
		}

		try
		{
			return string.Format( System.Globalization.CultureInfo.CurrentCulture, fallback, args );
		}
		catch( FormatException )
		{
			return fallback;
		}
	}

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
