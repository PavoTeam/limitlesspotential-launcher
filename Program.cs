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

using System.Runtime.InteropServices;
using Launcher.Diagnostics;
using Launcher.Updates;

namespace Launcher;

internal static class Program
{
	private const int AttachParentProcess = -1;

	[STAThread]
	private static int Main( string[] args )
	{
		if( LauncherUpdater.TryHandleCommandLine( args, out int exitCode ) )
		{
			return exitCode;
		}

		LauncherUpdater.CleanupStaleDirectories();

		if( args.Length > 0 )
		{
			EnsureCliConsole();
		}

		LauncherApp app = new LauncherApp( echoToConsole: args.Length > 0 );

		try
		{
			if( args.Length > 0 )
			{
				return LauncherCli.Run( app, args );
			}

			app.Log.Print( $"Launcher {g_ProjectInfo.Version} starting on {RuntimeInformation.OSDescription} ({RuntimeInformation.ProcessArchitecture})." );
			using Discord discord = new Discord();
			UI.LauncherWindowHost.Run( app );
			return 0;
		}
		finally
		{
			app.Cache.Save();
		}
	}

	/// <summary>
	/// The project is built as WinExe (no console window for the GUI).
	/// In CLI mode attach to the parent console, or allocate one when launched without a terminal.
	/// </summary>
	private static void EnsureCliConsole()
	{
		// Redirected stdout/stderr is already wired to the parent's pipes, even for a WinExe.
		// Attaching or allocating a console here would steal the standard handles and lose output.
		if( !OperatingSystem.IsWindows() || Console.IsOutputRedirected )
			return;

		bool attached = AttachConsole( AttachParentProcess );

		if( !attached )
		{
			AllocConsole();
		}

		// Standard streams must be reopened after attaching to a console.
		Console.SetOut( new StreamWriter( Console.OpenStandardOutput() ) { AutoFlush = true } );
		Console.SetError( new StreamWriter( Console.OpenStandardError() ) { AutoFlush = true } );
	}

	[DllImport( "kernel32.dll", SetLastError = true )]
	[return: MarshalAs( UnmanagedType.Bool )]
	private static extern bool AttachConsole( int dwProcessId );

	[DllImport( "kernel32.dll", SetLastError = true )]
	[return: MarshalAs( UnmanagedType.Bool )]
	private static extern bool AllocConsole();
}
