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

using System.Numerics;
using ImGuiNET;
using Launcher.Auth;
using Launcher.Models;

namespace Launcher.UI;

internal sealed class GitHubReleasesPanel
{
	private readonly LauncherApp m_App;

	public GitHubReleasesPanel( LauncherApp app )
	{
		m_App = app;
	}

	public void Draw()
	{
		GitHubReleaseCatalog catalog = m_App.GitHubReleases;

		ImGui.TextUnformatted( "Release catalog" );
		ImGui.SameLine();

		if( ImGui.SmallButton( "Check##githubReleases" ) )
		{
			catalog.Refresh();
		}

		if( ImGui.IsItemHovered() )
		{
			ImGui.SetTooltip( "Check all release repositories for new releases." );
		}

		ImGui.SameLine();

		if( ImGui.SmallButton( "Open##githubReleases" ) )
		{
			UrlLauncher.Open( m_App, ReleaseCatalogOptions.Game.HtmlUrl );
		}

		if( ImGui.IsItemHovered() )
		{
			ImGui.SetTooltip( $"Open {ReleaseCatalogOptions.Game.HtmlUrl} in the browser." );
		}

		if( catalog.IsLoading )
		{
			ImGui.TextDisabled( "Checking..." );
		}
		else if( catalog.Loaded )
		{
			string status = $"{catalog.Releases.Count} release(s)";

			if( catalog.FromCache )
			{
				status += " · cached";
			}

			if( catalog.LastChecked is { } lastChecked )
			{
				status += $" · last checked {lastChecked:HH:mm:ss}";
			}

			ImGui.TextDisabled( status );
		}
		else
		{
			ImGui.TextDisabled( "Public releases are available without signing in." );
		}

		ImGui.BeginChild( "##githubReleaseList", new Vector2( 0, Math.Clamp( ImGui.GetContentRegionAvail().Y * 0.45f, 160f, 260f ) ), true );

		IReadOnlyList<ReleaseRepositoryStatus> statuses = catalog.GetRepositoryStatuses();

		DrawRepositoryGroup( "Public releases", statuses.Where( status => !status.Repository.IsInternal ).ToArray() );

		ImGui.Separator();
		DrawInternalGroup( statuses.Where( status => status.Repository.IsInternal ).ToArray() );

		ImGui.EndChild();
	}

	private void DrawRepositoryGroup( string title, IReadOnlyList<ReleaseRepositoryStatus> statuses )
	{
		ImGui.TextUnformatted( title );

		foreach( ReleaseRepositoryStatus status in statuses )
		{
			DrawRepository( status );
		}
	}

	private void DrawInternalGroup( IReadOnlyList<ReleaseRepositoryStatus> statuses )
	{
		ImGui.TextUnformatted( "Internal releases" );
		ImGui.SameLine();

		if( !m_App.GitHub.IsSignedIn )
		{
			ImGui.TextDisabled( "· sign in with GitHub to show them" );
			return;
		}

		if( m_App.GitHubReleases.InternalAccessDenied )
		{
			ImGui.TextColored( Theme.WarningColor, "· no read access" );
		}
		else if( !m_App.GitHubReleases.InternalVerified )
		{
			ImGui.TextDisabled( "· access not checked yet" );
		}
		else
		{
			ImGui.TextColored( Theme.SuccessColor, "· read access granted" );
		}

		foreach( ReleaseRepositoryStatus status in statuses )
		{
			DrawRepository( status );
		}
	}

	private void DrawRepository( ReleaseRepositoryStatus status )
	{
		string label = $"{status.Repository.FullName} · {( status.Repository.IsInternal ? "internal" : "public" )}";
		ImGui.TextDisabled( label );

		if( status.IsLoading )
		{
			ImGui.SameLine();
			ImGui.TextDisabled( "checking..." );
			return;
		}

		if( status.AccessDenied )
		{
			ImGui.SameLine();
			ImGui.TextColored( Theme.WarningColor, "no read access" );
			return;
		}

		if( status.Error is { } error )
		{
			ImGui.SameLine();
			ImGui.TextColored( Theme.ErrorColor, error );
			return;
		}

		if( status.Releases.Count == 0 )
		{
			ImGui.SameLine();
			ImGui.TextDisabled( status.Loaded ? "no releases" : "not checked" );
			return;
		}

		ImGui.SameLine();
		ImGui.TextDisabled( $"{status.Releases.Count} release(s)" );

		foreach( ReleaseEntry entry in status.Releases )
		{
			DrawRelease( entry );
		}
	}

	private void DrawRelease( ReleaseEntry entry )
	{
		string title = string.IsNullOrWhiteSpace( entry.Release.Name )
			? $"{entry.PackageName} {entry.VersionText}"
			: $"{entry.PackageName} {entry.VersionText} — {entry.Release.Name}";

		ImGui.TextUnformatted( title );
		ImGui.SameLine();
		ImGui.TextDisabled( $"({entry.TagText})" );

		if( entry.IsPrerelease )
		{
			ImGui.SameLine();
			ImGui.TextColored( Theme.WarningColor, "[pre-release]" );
		}

		if( entry.Release.PublishedAt is { } publishedAt )
		{
			ImGui.SameLine();
			ImGui.TextDisabled( publishedAt.ToLocalTime().ToString( "yyyy-MM-dd" ) );
		}

		if( ReleaseCatalogOptions.IsInstallable( entry.PackageName ) )
		{
			ImGui.SameLine();

			if( ImGui.SmallButton( $"Install##install{entry.Repository.Name}{entry.TagText}" ) )
			{
				m_App.Packages.InstallRelease( entry, ReleaseCatalogOptions.Description( entry.PackageName ) );
			}
		}

		if( !string.IsNullOrWhiteSpace( entry.Release.HtmlUrl ) )
		{
			ImGui.SameLine();

			if( ImGui.SmallButton( $"Open##open{entry.Repository.Name}{entry.TagText}" ) )
			{
				UrlLauncher.Open( m_App, entry.Release.HtmlUrl );
			}
		}

		foreach( GitHubReleaseAsset asset in entry.Release.Assets )
		{
			ImGui.TextDisabled( $"  - {asset.Name ?? "(unnamed asset)"} ({FormatSize( asset.Size )})" );
		}
	}

	private static string FormatSize( long bytes )
	{
		string[] units = { "B", "KB", "MB", "GB" };
		double size = bytes;
		int unit = 0;

		while( size >= 1024.0 && unit < units.Length - 1 )
		{
			size /= 1024.0;
			unit++;
		}

		return $"{size:0.#} {units[unit]}";
	}
}
