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

using Launcher.GitHub;
using Launcher.Diagnostics;
using Launcher.Game;
using Launcher.Models;
using Launcher.Packages;

namespace Launcher;

internal sealed class LauncherApp : IDisposable
{
	private bool m_HalfLifeDirectoryDetected;
	private bool m_ReleaseCheckStarted;
	private bool m_WasSignedIn;
	private bool m_Disposed;

	public LauncherApp( bool echoToConsole = false, Cache? cache = null, bool enableDiscord = true )
	{
		Log = new LauncherLog( echoToConsole );
		Cache = cache ?? new Cache( null, Log );
		Log.SetLevelFilter( Cache.IsLogLevelEnabled );
		Sentences = new Sentences( Log );
		Sentences.SetLanguage( Cache.Language );
		Log.Sentences = Sentences;
		GitHub = new GitHubAuth( new GitHubTokenStore(), Sentences );
		GitHubReleases = new GitHubReleaseCatalog( GitHub, Sentences );
		Packages = new PackageCatalog( GitHub, GitHubReleases, Sentences );
		DiscordPresence = enableDiscord ? new DiscordRPC( this ) : null;

		GitHub.RestoreSession();
	}

	public LauncherLog Log { get; }

	public Cache Cache { get; }

	/// <summary>Localized UI strings loaded from trans/*.json with English fallback in code.</summary>
	public Sentences Sentences { get; }

	/// <summary>Shared Discord Rich Presence instance; null in CLI mode.</summary>
	public DiscordRPC? DiscordPresence { get; }

	/// <summary>Set by the UI host so background tools can ask interactive questions. Null in CLI mode.</summary>
	public IToolDialogs? Dialogs { get; set; }

	public GitHubAuth GitHub { get; }

	public GitHubReleaseCatalog GitHubReleases { get; }

	public PackageCatalog Packages { get; }

	public string? HalfLifeDirectory { get; set; }

	public string? StatusMessage { get; set; }

	public bool StatusIsError { get; set; }

	public bool ExitRequested { get; private set; }

	public void RequestExit() => ExitRequested = true;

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
			Log.Info( "log.restart_update", "Restarting the launcher to apply the update." );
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

	public bool GameDirectoryIsValid => m_HalfLifeDirectoryDetected;

	public bool DetectHalfLifeDirectory()
	{
		if( m_HalfLifeDirectoryDetected )
			return true;

		m_HalfLifeDirectoryDetected = true;

		if( string.IsNullOrWhiteSpace( HalfLifeDirectory ) )
		{
			HalfLifeDirectory = Cache.InstallationPath;
		}

		if( string.IsNullOrWhiteSpace( HalfLifeDirectory ) )
		{
			HalfLifeDirectory = Utils.Steam.Path.Game( "Half-Life" );

			if( Cache.TrySetInstallationPath( HalfLifeDirectory ) )
			{
				HalfLifeDirectory = Cache.InstallationPath;
			}
		}

		Packages.SetGameDirectory( HalfLifeDirectory );

		string? executablePath = GameLocator.FindExecutable( HalfLifeDirectory ?? string.Empty );

		if( executablePath is not null )
		{
			Log.Success( "log.hl_autodetected", "Half-Life auto-detected: {0}", executablePath );
			return true;
		}

		if( !string.IsNullOrWhiteSpace( HalfLifeDirectory ) )
		{
			Log.Warning( "log.steam_no_executable", "Steam folder found but no Half-Life executable in: {0}", HalfLifeDirectory );
		}
		else
		{
			Log.Warning( "log.hl_not_autodetected", "Half-Life was not auto-detected. Select the game folder manually." );
		}

		return false;
	}

	/// <summary>
	/// Applies a game directory chosen by the user (UI or CLI). Valid directories are
	/// cached in settings.json; invalid ones are still applied to the current session.
	/// </summary>
	public bool SetHalfLifeDirectory( string? path )
	{
		bool valid = Cache.TrySetInstallationPath( path );
		HalfLifeDirectory = valid ? Cache.InstallationPath : path;
		Packages.SetGameDirectory( HalfLifeDirectory );

		if( !valid && !string.IsNullOrWhiteSpace( path ) )
		{
			Log.Warning( "log.no_executable_in", "No {0} was found in: {1}", string.Join( " | ", GameLocator.Executables ), path );
		}

		m_HalfLifeDirectoryDetected = valid;

		return valid;
	}

	public void SuspendForGameRun()
	{
		Packages.SuspendForGame();
	}

	public void ResumeFromGameRun()
	{
		Packages.ResumeAfterGame();
	}

	public void Dispose()
	{
		if( m_Disposed )
		{
			return;
		}

		m_Disposed = true;
		DiscordPresence?.Dispose();
	}
}
