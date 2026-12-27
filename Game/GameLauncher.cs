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
using Launcher.Diagnostics;

namespace Launcher.Game;

internal static class GameLauncher
{
	public static bool TryLaunch( string? halfLifeDirectory, LauncherLog log, out string statusMessage, out Process? gameProcess )
	{
		gameProcess = null;

		if( string.IsNullOrWhiteSpace( halfLifeDirectory ) )
		{
			statusMessage = log.Sentences?.Get( "game.select_dir_first", "Select the Half-Life directory first." ) ?? "Select the Half-Life directory first.";
			log.Error( statusMessage );
			return false;
		}

		string? executablePath = GameLocator.FindExecutable( halfLifeDirectory );

		if( executablePath is null )
		{
			statusMessage = log.Sentences?.Get( "game.executable_missing", "Could not find {0} in the selected directory.", string.Join( " or ", GameLocator.Executables ) ) ?? "Could not find executable in the selected directory.";
			log.Error( statusMessage );
			return false;
		}

		log.Print( "game.launching", "Launching: {0}", executablePath );

		try
		{
			gameProcess = Process.Start(
				new ProcessStartInfo
				{
					FileName = executablePath,
					WorkingDirectory = halfLifeDirectory,
					UseShellExecute = false
				}
			);

			if( gameProcess is null )
			{
				statusMessage = log.Sentences?.Get( "game.did_not_start", "The game executable did not start." ) ?? "The game executable did not start.";
				log.Error( statusMessage );
				return false;
			}

			statusMessage = log.Sentences?.Get( "game.launched", "Half-Life launched." ) ?? "Half-Life launched.";
			log.Success( statusMessage );
			return true;
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception )
		{
			gameProcess?.Dispose();
			gameProcess = null;
			statusMessage = error.Message;
			log.Error( "game.launch_failed", "Failed to launch Half-Life: {0}", error.Message );
			return false;
		}
	}
}
