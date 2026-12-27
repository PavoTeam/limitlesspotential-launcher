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
using Launcher.GitHub;
using Launcher.Models;
using Launcher.Packages;

namespace Launcher.UI;

internal sealed class PackagesPanel
{
	private const string PopupId = "Update package##packageUpdate";

	private readonly LauncherApp m_App;

	private string? m_SelectedPackage;
	private ReleaseEntry? m_SelectedRelease;
	private bool m_OpenPopup;

	public PackagesPanel( LauncherApp app )
	{
		m_App = app;
	}

	public void Draw()
	{
		PackageCatalog catalog = m_App.Packages;

		ImGui.SelectableText( m_App.Sentences.Get( "packages.title", "Packages" ) );
		ImGui.SameLine();

		if( ImGui.SmallButton( m_App.Sentences.Get( "packages.refresh", "Refresh" ) + "##packages" ) )
		{
			catalog.Refresh();
		}

		ImGui.SameLine();

		if( ImGui.SmallButton( m_App.Sentences.Get( "packages.check_releases", "Check releases" ) + "##packages" ) )
		{
			m_App.GitHubReleases.Refresh();
		}

		ImGui.TextDisabled( catalog.HasManifest ? m_App.Sentences.Get( "packages.source_manifest", "Source: lp/manifest.json" ) : m_App.Sentences.Get( "packages.source_default", "Source: package.json / built-in catalog" ) );

		IReadOnlyList<PackageStatus> statuses = Array.Empty<PackageStatus>();

		if( catalog.IsLoading )
		{
			ImGui.TextDisabled( m_App.Sentences.Get( "packages.loading_status", "Loading packages..." ) );
		}
		else if( catalog.Error is { } error )
		{
			ImGui.SelectableTextWrapped( error );
		}
		else if( !catalog.Loaded )
		{
			ImGui.TextDisabled( m_App.Sentences.Get( "packages.none_loaded", "Packages have not been loaded yet." ) );
		}
		else
		{
			statuses = catalog.GetStatuses();

			if( statuses.Count == 0 )
			{
				ImGui.TextDisabled( m_App.Sentences.Get( "packages.no_objects", "No package objects were found." ) );
			}

			for( int index = 0; index < statuses.Count; index++ )
			{
				DrawPackage( statuses[index], index );
			}
		}

		if( catalog.IsInstalling )
		{
			ImGui.SelectableTextColored( m_App.Sentences.Get( "packages.installing", "Installing {0}...", catalog.InstallingPackage ?? "package" ), Theme.WarningColor );
		}
		else if( catalog.InstallMessage is { } installMessage )
		{
			ImGui.PushStyleColor( ImGuiCol.Text, catalog.InstallFailed ? Theme.ErrorColor : Theme.SuccessColor );
			ImGui.SelectableTextWrapped( installMessage );
			ImGui.PopStyleColor();
		}

		DrawPopup( catalog, statuses );
	}

	private void DrawPackage( PackageStatus status, int index )
	{
		string channel = status.LatestEntry?.IsInternal == true ? m_App.Sentences.Get( "packages.channel_internal_short", " [internal]" ) : string.Empty;

		string label = status.IsUpdateAvailable
			? $"{status.Name}  {status.InstalledText} -> {status.LatestText}{channel}##package{index}"
			: $"{status.Name}  {status.InstalledText}##package{index}";

		if( status.IsUpdateAvailable )
		{
			ImGui.PushStyleColor( ImGuiCol.Button, Theme.UpdateButtonColor );
			ImGui.PushStyleColor( ImGuiCol.ButtonHovered, Theme.UpdateButtonHoveredColor );
			ImGui.PushStyleColor( ImGuiCol.ButtonActive, Theme.UpdateButtonActiveColor );
		}

		bool clicked = ImGui.Button( label, new Vector2( -1, 0 ) );

		if( status.IsUpdateAvailable )
		{
			ImGui.PopStyleColor( 3 );
		}

		if( clicked )
		{
			m_SelectedPackage = status.Name;
			m_SelectedRelease = status.LatestEntry ?? status.Releases.FirstOrDefault();
			m_OpenPopup = true;
		}

		if( status.IsLauncher )
		{
			if( status.IsUpdateAvailable )
			{
				ImGui.TextColored( Theme.WarningColor, m_App.Sentences.Get( "packages.new_release", "New release: {0}", status.LatestText ) );
			}
			else if( status.LatestRelease is not null )
			{
				ImGui.TextColored( Theme.SuccessColor, m_App.Sentences.Get( "packages.up_to_date", "Up to date." ) );
			}
		}
		else if( status.LatestRelease is null )
		{
			ImGui.TextDisabled( m_App.Sentences.Get( "packages.no_releases_hint2", "No releases loaded. Use \"Check releases\"." ) );
		}
		else if( status.IsUpdateAvailable )
		{
			ImGui.TextColored( Theme.WarningColor, status.IsInstalled ? m_App.Sentences.Get( "packages.update_available", "Update available: {0}", status.LatestText ) : m_App.Sentences.Get( "packages.not_installed_latest", "Not installed; latest is {0}", status.LatestText ) );
		}
		else
		{
			ImGui.TextColored( Theme.SuccessColor, m_App.Sentences.Get( "packages.up_to_date", "Up to date." ) );
		}

		if( status.Releases.Count > 0 )
		{
			ImGui.TextDisabled( m_App.Sentences.Get( "packages.versions_available", "{0} version(s) available.", status.Releases.Count ) );
		}

		if( !string.IsNullOrWhiteSpace( status.Description ) )
		{
			ImGui.PushStyleColor( ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled] );
			ImGui.SelectableTextWrapped( status.Description, "pkgdesc_" + index );
			ImGui.PopStyleColor();
		}

		ImGui.Spacing();
	}

	private void DrawPopup( PackageCatalog catalog, IReadOnlyList<PackageStatus> statuses )
	{
		if( m_OpenPopup )
		{
			ImGui.OpenPopup( PopupId );
			m_OpenPopup = false;
		}

		if( m_SelectedPackage is null )
		{
			return;
		}

		PackageStatus? status = null;

		foreach( PackageStatus candidate in statuses )
		{
			if( string.Equals( candidate.Name, m_SelectedPackage, StringComparison.OrdinalIgnoreCase ) )
			{
				status = candidate;
				break;
			}
		}

		if( status is null )
		{
			m_SelectedPackage = null;
			m_SelectedRelease = null;
			return;
		}

		if( m_SelectedRelease is null || !status.Releases.Contains( m_SelectedRelease ) )
		{
			m_SelectedRelease = status.Releases.FirstOrDefault();
		}

		bool open = true;

		ImGui.SetNextWindowSizeConstraints( new Vector2( 620, 0 ), new Vector2( 620, float.MaxValue ) );

		if( !ImGui.BeginPopupModal( PopupId, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings ) )
		{
			if( !open )
			{
				m_SelectedPackage = null;
				m_SelectedRelease = null;
			}

			return;
		}

		ImGui.TextUnformatted( m_App.Sentences.Get( "packages.title", "Package: {0}", status.Name ) );

		if( !string.IsNullOrWhiteSpace( status.Description ) )
		{
			ImGui.PushStyleColor( ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled] );
			ImGui.PushTextWrapPos( ImGui.GetCursorPosX() + 560 );
			ImGui.SelectableTextWrapped( status.Description, "pkgdesc_popup_" + status.Name );
			ImGui.PopTextWrapPos();
			ImGui.PopStyleColor();
		}

		ImGui.Separator();
		ImGui.TextUnformatted( m_App.Sentences.Get( "packages.installed_version", "Installed version: {0}", status.InstalledText ) );
		ImGui.TextUnformatted( m_App.Sentences.Get( "packages.latest_version", "Latest available: {0}", status.LatestText ) );

		ImGui.Separator();
		ImGui.TextUnformatted( m_App.Sentences.Get( "packages.available_versions", "Available versions" ) );

		if( status.Releases.Count == 0 )
		{
			ImGui.PushStyleColor( ImGuiCol.Text, Theme.WarningColor );
			ImGui.TextWrapped( m_App.Sentences.Get( "packages.no_release_info_modal", "No release information has been fetched yet. Use \"Check releases\"." ) );
			ImGui.PopStyleColor();
		}
		else
		{
			ImGui.BeginChild( "##packageVersions", new Vector2( -1, 170 ), true );

			for( int i = 0; i < status.Releases.Count; i++ )
			{
				ReleaseEntry release = status.Releases[i];
				string source = release.IsInternal ? m_App.Sentences.Get( "packages.channel_internal", "  [internal]" ) : string.Empty;
				string date = release.Release.PublishedAt is { } publishedAt
					? publishedAt.ToLocalTime().ToString( "yyyy-MM-dd HH:mm" )
					: m_App.Sentences.Get( "packages.unknown_date", "unknown date" );
				string prerelease = release.IsPrerelease ? m_App.Sentences.Get( "packages.prerelease2", " [pre-release]" ) : string.Empty;
				string label = $"{release.VersionText}{source}  {date}{prerelease}##release{release.TagText}";

				Vector4 color = release.IsInternal
					? Theme.InternalColor
					: i == 0 ? Theme.SuccessColor : Theme.PrintColor;

				ImGui.PushStyleColor( ImGuiCol.Text, color );

				if( ImGui.Selectable( label, ReferenceEquals( release, m_SelectedRelease ) ) )
				{
					m_SelectedRelease = release;
				}

				ImGui.PopStyleColor();
			}

			ImGui.EndChild();
		}

		if( m_SelectedRelease is { } selected )
		{
			ImGui.Separator();
			ImGui.TextUnformatted( m_App.Sentences.Get( "packages.selected", "Selected: {0} ({1})", selected.VersionText, selected.ChannelText ) );
			ImGui.TextDisabled( m_App.Sentences.Get( "packages.release_detail", "Release: {0} · {1}", selected.TagText, selected.Repository.FullName ) );

			if( selected.Release.PublishedAt is not null )
			{
				ImGui.TextDisabled( m_App.Sentences.Get( "packages.published", "Published {0}", selected.Release.PublishedAt.Value.ToLocalTime().ToString( "yyyy-MM-dd HH:mm" ) ) );
			}

			if( status.IsUpdateAvailable && PackageVersion.Compare( selected.Version, status.InstalledVersion ?? Array.Empty<int>() ) > 0 )
			{
				ImGui.TextColored( Theme.WarningColor, status.IsLauncher ? m_App.Sentences.Get( "packages.update_launcher_available", "A new launcher release is available." ) : m_App.Sentences.Get( "packages.update_available_generic", "An update is available." ) );
			}

			if( !string.IsNullOrWhiteSpace( selected.Release.Body ) )
			{
				ImGui.Separator();
				ImGui.TextUnformatted( m_App.Sentences.Get( "packages.release_notes", "Release notes" ) );
				ImGui.BeginChild( "##packageChangelog", new Vector2( -1, 160 ), true );
				ImGui.SelectableTextWrapped( selected.Release.Body, "changelog" );
				ImGui.EndChild();
			}

			string installLabel;

			if( status.IsLauncher )
			{
				installLabel = status.IsUpdateAvailable ? m_App.Sentences.Get( "packages.update_restart", "Update and restart" ) : m_App.Sentences.Get( "packages.install_restart", "Install and restart" );
			}
			else if( status.IsUpdateAvailable )
			{
				installLabel = m_App.Sentences.Get( "packages.install_selected", "Install {0}", selected.VersionText );
			}
			else if( status.IsInstalled )
			{
				installLabel = m_App.Sentences.Get( "packages.reinstall_selected", "Reinstall {0}", selected.VersionText );
			}
			else
			{
				installLabel = m_App.Sentences.Get( "packages.install_selected", "Install {0}", selected.VersionText );
			}

			if( ImGui.Button( installLabel ) )
			{
				catalog.InstallRelease( selected, status.Description );
				ImGui.CloseCurrentPopup();
				open = false;
				m_SelectedPackage = null;
				m_SelectedRelease = null;
			}

			if( !string.IsNullOrWhiteSpace( selected.Release.HtmlUrl ) )
			{
				ImGui.SameLine();

				if( ImGui.Button( m_App.Sentences.Get( "packages.open_release", "Open release" ) ) )
				{
					UrlLauncher.Open( m_App, selected.Release.HtmlUrl );
				}
			}

			if( status.IsLauncher )
			{
				ImGui.PushStyleColor( ImGuiCol.Text, Theme.WarningColor );
				ImGui.PushTextWrapPos( ImGui.GetCursorPosX() + 560 );
				ImGui.TextWrapped( m_App.Sentences.Get( "packages.restart_note", "The launcher will close, replace its files, and reopen automatically." ) );
				ImGui.PopTextWrapPos();
				ImGui.PopStyleColor();
			}
		}

		ImGui.Separator();

		if( ImGui.Button( m_App.Sentences.Get( "packages.close", "Close" ) ) )
		{
			open = false;
			ImGui.CloseCurrentPopup();
			m_SelectedPackage = null;
			m_SelectedRelease = null;
		}

		ImGui.EndPopup();

		if( !open )
		{
			m_SelectedPackage = null;
			m_SelectedRelease = null;
		}
	}
}
