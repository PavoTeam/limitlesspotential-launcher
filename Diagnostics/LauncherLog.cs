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

using LoggerGlobal = Logger.GlobalLogger;

namespace Launcher.Diagnostics;

internal sealed class LauncherLog
{
	public LauncherLog( bool echoToConsole = false )
	{
		if( echoToConsole )
		{
			AppLogger.SetEchoToConsole( true );
		}
	}

	public IReadOnlyList<LogEntry> Entries => AppLogger.Entries;

	public int Count => AppLogger.Count;

	/// <summary>Core entry point, used when the level comes from a queue or variable.</summary>
	public bool Add( string message, LogLevel level, params object?[]? args )
	{
		if( level == LogLevel.None )
		{
			return LoggerGlobal.Log.Print( message, args );
		}

		return LoggerGlobal.Log.First( AppLogger.LevelName( level ) )?.Log( message, args ) ?? false;
	}

	public bool Print( string message, params object?[]? args ) => LoggerGlobal.Log.Print( message, args );
	public bool Trace( string message, params object?[]? args ) => Add( message, LogLevel.Trace, args );
	public bool Debug( string message, params object?[]? args ) => Add( message, LogLevel.Debug, args );
	public bool Info( string message, params object?[]? args ) => Add( message, LogLevel.Info, args );
	public bool Success( string message, params object?[]? args ) => Add( message, LogLevel.Success, args );
	public bool Warning( string message, params object?[]? args ) => Add( message, LogLevel.Warning, args );
	public bool Error( string message, params object?[]? args ) => Add( message, LogLevel.Error, args );
	public bool Critical( string message, params object?[]? args ) => Add( message, LogLevel.Critical, args );

	public void Clear()
	{
		AppLogger.Clear();
	}
}
