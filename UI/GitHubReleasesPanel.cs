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
		if( !m_App.GitHub.IsSignedIn )
		{
			return;
		}

		GitHubReleaseCatalog catalog = m_App.GitHubReleases;

		ImGui.TextUnformatted( "Private releases" );
		ImGui.SameLine();
		ImGui.TextDisabled( GitHubRepositoryOptions.FullName );
		ImGui.SameLine();

		if( ImGui.Button( "Check for new releases##githubReleases" ) )
		{
			catalog.Refresh();
		}

		ImGui.SameLine();

		if( ImGui.Button( "Open repository##githubReleases" ) )
		{
			UrlLauncher.Open( m_App, GitHubRepositoryOptions.HtmlUrl );
		}

		if( catalog.IsLoading )
		{
			ImGui.SameLine();
			ImGui.TextDisabled( "Checking..." );
		}
		else if( catalog.Error is { } error )
		{
			ImGui.TextWrapped( error );
		}
		else if( catalog.Loaded )
		{
			ImGui.SameLine();
			ImGui.TextDisabled( $"{catalog.Releases.Count} release(s)" );

			if( catalog.FromCache )
			{
				ImGui.SameLine();
				ImGui.TextColored( Theme.WarningColor, "· cached" );
			}

			if( catalog.LastChecked is { } lastChecked )
			{
				ImGui.SameLine();
				ImGui.TextDisabled( $"· last checked {lastChecked:HH:mm:ss}" );
			}
		}
		else
		{
			ImGui.TextDisabled( "Press \"Check for new releases\" to load the latest releases." );
		}

		if( catalog.Loaded )
		{
			DrawReleaseList( catalog.Releases );
		}
	}

	private void DrawReleaseList( IReadOnlyList<GitHubRelease> releases )
	{
		if( releases.Count == 0 )
		{
			ImGui.TextDisabled( "No releases found in this repository." );
			return;
		}

		ImGui.BeginChild( "##githubReleaseList", new Vector2( 0, 160 ), true );

		for( int index = 0; index < releases.Count; index++ )
		{
			GitHubRelease release = releases[index];

			string title = string.IsNullOrWhiteSpace( release.Name )
				? release.TagName ?? "(untitled release)"
				: $"{release.Name} ({release.TagName})";

			ImGui.TextUnformatted( title );

			if( index == 0 && !release.Draft )
			{
				ImGui.SameLine();
				ImGui.TextColored( Theme.SuccessColor, "[latest]" );
			}

			if( release.Draft )
			{
				ImGui.SameLine();
				ImGui.TextColored( Theme.WarningColor, "[draft]" );
			}

			if( release.Prerelease )
			{
				ImGui.SameLine();
				ImGui.TextColored( Theme.WarningColor, "[pre-release]" );
			}

			if( release.PublishedAt is not null )
			{
				ImGui.SameLine();
				ImGui.TextDisabled( release.PublishedAt.Value.ToLocalTime().ToString( "yyyy-MM-dd HH:mm" ) );
			}

			if( release.HtmlUrl is not null )
			{
				ImGui.SameLine();

				if( ImGui.SmallButton( $"Open##release{index}" ) )
				{
					UrlLauncher.Open( m_App, release.HtmlUrl );
				}
			}

			foreach( GitHubReleaseAsset asset in release.Assets )
			{
				ImGui.TextDisabled( $"  - {asset.Name ?? "(unnamed asset)"} ({FormatSize( asset.Size )})" );
			}

			if( index < releases.Count - 1 )
			{
				ImGui.Separator();
			}
		}

		ImGui.EndChild();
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
