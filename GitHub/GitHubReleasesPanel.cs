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
using Launcher.UI;

namespace Launcher.GitHub;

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

		ImGui.TextUnformatted( m_App.Sentences.Get( "releases.catalog", "Release catalog" ) );
		ImGui.SameLine();

		if( ImGui.SmallButton( m_App.Sentences.Get( "releases.check", "Check" ) + "##githubReleases" ) )
		{
			catalog.Refresh();
		}

		if( ImGui.IsItemHovered() )
		{
			ImGui.SetTooltip( m_App.Sentences.Get( "releases.check_tooltip", "Check all release repositories for new releases." ) );
		}

		if( catalog.IsLoading )
		{
			TextWrappedDisabled( m_App.Sentences.Get( "releases.checking", "Checking..." ) );
		}
		else if( catalog.Loaded )
		{
			string status = m_App.Sentences.Get( "releases.count", "{0} release(s)", catalog.Releases.Count );

			if( catalog.FromCache )
			{
				status += " - " + m_App.Sentences.Get( "releases.cached", "cached" );
			}

			if( catalog.LastChecked is { } lastChecked )
			{
				status += " - " + m_App.Sentences.Get( "releases.last_checked", "last checked {0:HH:mm:ss}", lastChecked.ToLocalTime() );
			}

			TextWrappedDisabled( status );
		}
		else
		{
			TextWrappedDisabled( m_App.Sentences.Get( "releases.not_checked", "Releases have not been checked yet." ) );
		}

		ImGui.BeginChild( "##githubReleaseList", new Vector2( 0, Math.Clamp( ImGui.GetContentRegionAvail().Y * 0.45f, 160f, 260f ) ), true, ImGuiWindowFlags.HorizontalScrollbar );

		IReadOnlyList<ReleaseRepositoryStatus> statuses = catalog.GetRepositoryStatuses();

		foreach( ReleaseRepositoryStatus status in statuses.Where( status => !status.Repository.IsInternal ) )
		{
			DrawRepository( status );
		}

		ImGui.Separator();
		DrawInternalGroup( statuses.Where( status => status.Repository.IsInternal ).ToArray() );

		ImGui.EndChild();
	}

	private void DrawInternalGroup( IReadOnlyList<ReleaseRepositoryStatus> statuses )
	{
		ImGui.TextColored( Theme.InternalColor, m_App.Sentences.Get( "releases.internal_title", "Internal releases" ) );
		ImGui.SameLine();

		if( !m_App.GitHub.IsSignedIn )
		{
			ImGui.TextDisabled( m_App.Sentences.Get( "releases.sign_in_hint", "- sign in to show them" ) );
return;
		}

		if( m_App.GitHubReleases.InternalAccessDenied )
		{
			ImGui.TextColored( Theme.WarningColor, m_App.Sentences.Get( "releases.no_access", "- no read access" ) );
}
		else if( !m_App.GitHubReleases.InternalVerified )
		{
			ImGui.TextDisabled( m_App.Sentences.Get( "releases.access_not_checked", "- access not checked yet" ) );
}
		else
		{
			ImGui.TextColored( Theme.SuccessColor, m_App.Sentences.Get( "releases.access_granted", "- read access granted" ) );
}

		foreach( ReleaseRepositoryStatus status in statuses )
		{
			DrawRepository( status );
		}
	}

	private void DrawRepository( ReleaseRepositoryStatus status )
	{
		if( status.Repository.IsInternal )
		{
			TextWrappedColored( m_App.Sentences.Get( "releases.repo_internal", "{0} - internal", status.Repository.FullName ), Theme.InternalColor );
		}
		else
		{
			TextWrappedDisabled( status.Repository.FullName );
		}

		if( status.IsLoading )
		{
			TextWrappedDisabled( m_App.Sentences.Get( "releases.repo_checking", "  checking..." ) );
			return;
		}

		if( status.AccessDenied )
		{
			TextWrappedColored( m_App.Sentences.Get( "releases.repo_no_access", "  no read access" ), Theme.WarningColor );
			return;
		}

		if( status.Error is { } error )
		{
			TextWrappedColored( m_App.Sentences.Get( "releases.repo_error", "  {0}", error ), Theme.ErrorColor );
			return;
		}

		if( status.Releases.Count == 0 )
		{
			TextWrappedDisabled( status.Loaded ? m_App.Sentences.Get( "releases.repo_no_releases", "  no releases" ) : m_App.Sentences.Get( "releases.repo_not_checked", "  not checked" ) );
			return;
		}

		TextWrappedDisabled( m_App.Sentences.Get( "releases.repo_count", "  {0} release(s)", status.Releases.Count ) );

		for( int i = 0; i < status.Releases.Count; i++ )
		{
			DrawRelease( status.Releases[i], isLatest: i == 0 );
		}
	}

	private void DrawRelease( ReleaseEntry entry, bool isLatest )
	{
		string title = string.IsNullOrWhiteSpace( entry.Release.Name )
			? $"{entry.PackageName} {entry.VersionText}"
			: $"{entry.PackageName} {entry.VersionText} — {entry.Release.Name}";

		if( entry.IsInternal )
		{
			ImGui.PushStyleColor( ImGuiCol.Text, Theme.InternalColor );
			ImGui.TextWrapped( title );
			ImGui.PopStyleColor();
		}
		else if( isLatest )
		{
			ImGui.PushStyleColor( ImGuiCol.Text, Theme.SuccessColor );
			ImGui.TextWrapped( title );
			ImGui.PopStyleColor();
		}
		else
		{
			ImGui.TextWrapped( title );
		}

		string metadata = $"({entry.TagText})";

		if( entry.IsPrerelease )
		{
			metadata += m_App.Sentences.Get( "packages.prerelease", " [prerelease]" );
		}

		if( entry.Release.PublishedAt is { } publishedAt )
		{
			metadata += $"  {publishedAt.ToLocalTime():yyyy-MM-dd}";
		}

		TextWrappedDisabled( metadata );

		bool installable = ReleaseCatalogOptions.IsInstallable( entry.PackageName );
		string? releaseUrl = entry.Release.HtmlUrl;

		if( installable )
		{
			if( ImGui.SmallButton( m_App.Sentences.Get( "releases.install_btn", "Install" ) + $"##install{entry.Repository.Name}{entry.TagText}" ) )
			{
				m_App.Packages.InstallRelease( entry, ReleaseCatalogOptions.Description( entry.PackageName, m_App.Sentences ) );
			}
		}

		if( !string.IsNullOrWhiteSpace( releaseUrl ) )
		{
			if( installable )
			{
				ImGui.SameLine();
			}

			if( ImGui.SmallButton( m_App.Sentences.Get( "releases.open_btn", "Open" ) + $"##open{entry.Repository.Name}{entry.TagText}" ) )
			{
				UrlLauncher.Open( m_App, releaseUrl );
			}
		}

		foreach( GitHubReleaseAsset asset in entry.Release.Assets )
		{
			TextWrappedDisabled( m_App.Sentences.Get( "releases.asset_line", "  - {0} ({1})", asset.Name ?? m_App.Sentences.Get( "releases.asset_unnamed", "(unnamed asset)" ), FormatSize( asset.Size ) ) );
		}

		ImGui.Spacing();
	}

	private static void TextWrappedDisabled( string text )
	{
		ImGui.SelectableTextWrapped( text );
	}

	private static void TextWrappedColored( string text, Vector4 color )
	{
		ImGui.SelectableTextWrappedColored( text, color );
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
