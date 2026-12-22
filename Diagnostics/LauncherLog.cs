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

	/// <param name="echoToConsole">
	/// When true (CLI mode), every log entry is also written to stdout/stderr.
	/// When false (UI mode), entries are only kept for the UI console panel.
	/// </param>
	public LauncherLog( bool echoToConsole = false )
	{
		m_EchoToConsole = echoToConsole;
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

	public void Add( string message, LogLevel level = LogLevel.Info )
	{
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
			switch( level )
			{
				case LogLevel.Error:
				{
					Console.Error.WriteLine( message );
					break;
				}
				case LogLevel.Warning:
				{
					Console.Error.WriteLine( $"[Warning] {message}" );
					break;
				}
				default:
				{
					Console.WriteLine( message );
					break;
				}
			}
		}
	}
}
