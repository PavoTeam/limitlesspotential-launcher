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
	[STAThread]
	private static int Main( string[] args )
	{
		// Early init: Cache, Sentences and Logger should be valid.
		Cache cache = new Cache( null, new LauncherLog() );
		AppLogger.Initialize( echoToConsole: false, cache );
		Sentences.SetLanguage( cache.Language );

		if( args.Length > 0 )
		{
			CliConsole.Initialize();
			AppLogger.SetEchoToConsole( true );
		}

		try
		{
			if( LauncherUpdater.TryHandleCommandLine( args, out int exitCode ) )
			{
				return exitCode;
			}

			LauncherUpdater.CleanupStaleDirectories();

			using LauncherApp app = new LauncherApp( echoToConsole: false, cache: cache, enableDiscord: args.Length == 0 );

			try
			{
				if( args.Length > 0 )
				{
					return LauncherCli.Run( app, args );
				}

				app.Log.Info( "log.startup", g_ProjectInfo.Version, RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture );
				UI.LauncherWindowHost.Run( app );
				return 0;
			}
			finally
			{
				app.Cache.Save();
			}
		}
		finally
		{
			CliConsole.Flush();
		}
	}
}
