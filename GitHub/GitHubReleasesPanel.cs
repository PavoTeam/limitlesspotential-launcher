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

		ImGui.TextUnformatted( Sentences.Get( "releases.catalog" ) );
		ImGui.SameLine();

		if( ImGui.SmallButton( Sentences.Get( "releases.check" ) + "##githubReleases" ) )
		{
			catalog.Refresh();
		}

		if( ImGui.IsItemHovered() )
		{
			ImGui.SetTooltip( Sentences.Get( "releases.check_tooltip" ) );
		}

		if( catalog.IsLoading )
		{
			TextWrappedDisabled( Sentences.Get( "releases.checking" ) );
		}
		else if( catalog.Loaded )
		{
			string status = Sentences.Get( "releases.count", catalog.Releases.Count );

			if( catalog.FromCache )
			{
				status += " - " + Sentences.Get( "releases.cached" );
			}

			if( catalog.LastChecked is { } lastChecked )
			{
				status += " - " + Sentences.Get( "releases.last_checked", lastChecked.ToLocalTime() );
			}

			TextWrappedDisabled( status );
		}
		else
		{
			TextWrappedDisabled( Sentences.Get( "releases.not_checked" ) );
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
		ImGui.TextColored( Theme.InternalColor, Sentences.Get( "releases.internal_title" ) );
		ImGui.SameLine();

		if( !m_App.GitHub.IsSignedIn )
		{
			ImGui.TextDisabled( Sentences.Get( "releases.sign_in_hint" ) );
return;
		}

		if( m_App.GitHubReleases.InternalAccessDenied )
		{
			ImGui.TextColored( Theme.WarningColor, Sentences.Get( "releases.no_access" ) );
}
		else if( !m_App.GitHubReleases.InternalVerified )
		{
			ImGui.TextDisabled( Sentences.Get( "releases.access_not_checked" ) );
}
		else
		{
			ImGui.TextColored( Theme.SuccessColor, Sentences.Get( "releases.access_granted" ) );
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
			TextWrappedColored( Sentences.Get( "releases.repo_internal", status.Repository.FullName ), Theme.InternalColor );
		}
		else
		{
			TextWrappedDisabled( status.Repository.FullName );
		}

		if( status.IsLoading )
		{
			TextWrappedDisabled( Sentences.Get( "releases.repo_checking" ) );
			return;
		}

		if( status.AccessDenied )
		{
			TextWrappedColored( Sentences.Get( "releases.repo_no_access" ), Theme.WarningColor );
			return;
		}

		if( status.Error is { } error )
		{
			TextWrappedColored( Sentences.Get( "releases.repo_error", error ), Theme.ErrorColor );
			return;
		}

		if( status.Releases.Count == 0 )
		{
			TextWrappedDisabled( Sentences.Get( status.Loaded ? "releases.repo_no_releases" : "releases.repo_not_checked" ) );
			return;
		}

		TextWrappedDisabled( Sentences.Get( "releases.repo_count", status.Releases.Count ) );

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
			metadata += Sentences.Get( "packages.prerelease" );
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
			if( ImGui.SmallButton( Sentences.Get( "releases.install_btn" ) + $"##install{entry.Repository.Name}{entry.TagText}" ) )
			{
				m_App.Packages.InstallRelease( entry, ReleaseCatalogOptions.Description( entry.PackageName ) );
			}
		}

		if( !string.IsNullOrWhiteSpace( releaseUrl ) )
		{
			if( installable )
			{
				ImGui.SameLine();
			}

			if( ImGui.SmallButton( Sentences.Get( "releases.open_btn" ) + $"##open{entry.Repository.Name}{entry.TagText}" ) )
			{
				UrlLauncher.Open( m_App, releaseUrl );
			}
		}

		foreach( GitHubReleaseAsset asset in entry.Release.Assets )
		{
			TextWrappedDisabled( Sentences.Get( "releases.asset_line", asset.Name ?? Sentences.Get( "releases.asset_unnamed" ), FormatSize( asset.Size ) ) );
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
