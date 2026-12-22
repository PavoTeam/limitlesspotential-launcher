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

using Launcher.Auth;
using Launcher.Diagnostics;
using Launcher.Game;
using Launcher.Packages;

namespace Launcher;

internal sealed class LauncherApp
{
	private bool m_HalfLifeDirectoryDetected;
	private bool m_ReleaseCheckStarted;
	private bool m_WasSignedIn;

	public LauncherApp( bool echoToConsole = false )
	{
		Log = new LauncherLog( echoToConsole );
		GitHub = new GitHubAuth( new GitHubTokenStore() );
		GitHubReleases = new GitHubReleaseCatalog( GitHub );
		Packages = new PackageCatalog( GitHub, GitHubReleases );

		GitHub.RestoreSession();
	}

	public LauncherLog Log { get; }

	public GitHubAuth GitHub { get; }

	public GitHubReleaseCatalog GitHubReleases { get; }

	public PackageCatalog Packages { get; }

	public string? HalfLifeDirectory { get; set; }

	public string? StatusMessage { get; set; }

	public bool StatusIsError { get; set; }

	public bool ExitRequested { get; private set; }

	public System.Diagnostics.Process? PendingGameProcess { get; set; }

	/// <summary>
	/// Advances launcher state without rendering any UI.
	/// </summary>
	public void Update()
	{
		GitHub.DrainMessages( Log );
		GitHubReleases.DrainMessages( Log );
		Packages.DrainMessages( Log );

		if( Packages.RestartRequested )
		{
			ExitRequested = true;
			Log.Add( "Restarting the launcher to apply the update.", LogLevel.Info );
			return;
		}

		UpdateReleaseCatalog();

		DetectHalfLifeDirectory();
		Packages.EnsureLoaded();
	}

	private void UpdateReleaseCatalog()
	{
		bool signedIn = GitHub.IsSignedIn;

		if( !m_ReleaseCheckStarted )
		{
			m_ReleaseCheckStarted = true;
			m_WasSignedIn = signedIn;

			// Public releases do not require a GitHub account.
			// So they are loaded on startup.
			// Internal releases are added by a later refresh once a signed-in account is available.
			GitHubReleases.Refresh();
			return;
		}

		if( signedIn == m_WasSignedIn )
		{
			return;
		}

		m_WasSignedIn = signedIn;

		if( signedIn )
		{
			GitHubReleases.Refresh();
		}
		else
		{
			GitHubReleases.ClearInternal();
		}
	}

	public void DetectHalfLifeDirectory()
	{
		if( m_HalfLifeDirectoryDetected )
		{
			return;
		}

		m_HalfLifeDirectoryDetected = true;

		if( string.IsNullOrWhiteSpace( HalfLifeDirectory ) )
		{
			HalfLifeDirectory = Utils.Steam.Path.Game( "Half-Life" );
		}

		Packages.SetGameDirectory( HalfLifeDirectory );

		string? executablePath = GameLocator.FindExecutable( HalfLifeDirectory ?? string.Empty );

		if( executablePath is not null )
		{
			Log.Add( $"Half-Life auto-detected: {executablePath}", LogLevel.Success );
		}
		else if( !string.IsNullOrWhiteSpace( HalfLifeDirectory ) )
		{
			Log.Add( $"Steam folder found but no Half-Life executable in: {HalfLifeDirectory}", LogLevel.Warning );
		}
		else
		{
			Log.Add( "Half-Life was not auto-detected. Select the game folder manually.", LogLevel.Warning );
		}
	}

	public void SuspendForGameRun()
	{
		Packages.SuspendForGame();
	}

	public void ResumeFromGameRun()
	{
		Packages.ResumeAfterGame();
	}
}
