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
using Launcher.Packages;

namespace Launcher.UI;

internal sealed class PackagesPanel
{
	private const string PopupId = "Update package##packageUpdate";

	private readonly LauncherApp m_App;

	private string? m_SelectedPackage;
	private bool m_OpenPopup;

	public PackagesPanel( LauncherApp app )
	{
		m_App = app;
	}

	public void Draw()
	{
		PackageCatalog catalog = m_App.Packages;

		ImGui.TextUnformatted( "Packages" );
		ImGui.SameLine();

		if( ImGui.SmallButton( "Refresh##packages" ) )
		{
			catalog.Refresh();
		}

		ImGui.SameLine();

		if( ImGui.SmallButton( "Releases##packages" ) )
		{
			m_App.GitHubReleases.Refresh();
		}

		ImGui.TextDisabled( catalog.HasManifest ? "Source: lp/manifest.json" : "Source: src/package.json" );

		IReadOnlyList<PackageStatus> statuses = Array.Empty<PackageStatus>();

		if( !m_App.GitHub.IsSignedIn )
		{
			ImGui.TextDisabled( "Log in with GitHub to load packages." );
		}
		else if( catalog.IsLoading )
		{
			ImGui.TextDisabled( "Loading packages..." );
		}
		else if( catalog.Error is { } error )
		{
			ImGui.TextWrapped( error );
		}
		else if( !catalog.Loaded )
		{
			ImGui.TextDisabled( "Packages have not been loaded yet." );
		}
		else
		{
			statuses = catalog.GetStatuses();

			if( statuses.Count == 0 )
			{
				ImGui.TextDisabled( "No package objects were found." );
			}

			for( int index = 0; index < statuses.Count; index++ )
			{
				DrawPackage( statuses[index], index );
			}
		}

		if( catalog.IsInstalling )
		{
			ImGui.TextColored( Theme.WarningColor, $"Installing {catalog.InstallingPackage ?? "package"}..." );
		}
		else if( catalog.InstallMessage is { } installMessage )
		{
			ImGui.PushStyleColor(
				ImGuiCol.Text,
				catalog.InstallFailed ? Theme.ErrorColor : Theme.SuccessColor );
			ImGui.TextWrapped( installMessage );
			ImGui.PopStyleColor();
		}

		DrawPopup( catalog, statuses );
	}

	private void DrawPackage( PackageStatus status, int index )
	{
		string label = status.IsUpdateAvailable
			? $"{status.Name}  {status.InstalledText} -> {status.LatestText}##package{index}"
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
			m_OpenPopup = true;
		}

		if( status.IsLauncher )
		{
			if( status.IsUpdateAvailable )
			{
				ImGui.TextColored( Theme.WarningColor, $"New release: {status.LatestText}" );
			}
			else if( status.LatestRelease is not null )
			{
				ImGui.TextColored( Theme.SuccessColor, "Up to date." );
			}
		}
		else if( status.LatestRelease is null )
		{
			ImGui.TextDisabled( "Latest: press \"Releases\" to check." );
		}
		else if( status.IsUpdateAvailable )
		{
			ImGui.TextColored(
				Theme.WarningColor,
				status.IsInstalled ? $"Update available: {status.LatestText}" : $"Not installed; latest is {status.LatestText}"
			);
		}
		else
		{
			ImGui.TextColored( Theme.SuccessColor, "Up to date." );
		}

		if( !string.IsNullOrWhiteSpace( status.Description ) )
		{
			ImGui.PushStyleColor( ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled] );
			ImGui.TextWrapped( status.Description );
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
			return;
		}

		bool open = true;

		ImGui.SetNextWindowSizeConstraints( new Vector2( 560, 0 ), new Vector2( 560, float.MaxValue ) );

		if( !ImGui.BeginPopupModal( PopupId, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings ) )
		{
			if( !open )
			{
				m_SelectedPackage = null;
			}

			return;
		}

		ImGui.TextUnformatted( $"Package: {status.Name}" );

		if( !string.IsNullOrWhiteSpace( status.Description ) )
		{
			ImGui.PushStyleColor( ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled] );
			ImGui.PushTextWrapPos( ImGui.GetCursorPosX() + 480 );
			ImGui.TextWrapped( status.Description );
			ImGui.PopTextWrapPos();
			ImGui.PopStyleColor();
		}

		ImGui.Separator();
		ImGui.TextUnformatted( $"Installed: {status.InstalledText}" );
		ImGui.TextUnformatted( $"Latest: {status.LatestText}" );

		if( status.LatestRelease is { } release )
		{
			string releaseName = string.IsNullOrWhiteSpace( release.Name )
				? release.TagName ?? "(untitled release)"
				: $"{release.Name} ({release.TagName})";

			ImGui.TextDisabled( releaseName );

			if( release.PublishedAt is not null )
			{
				ImGui.TextDisabled( $"Published {release.PublishedAt.Value.ToLocalTime():yyyy-MM-dd HH:mm}" );
			}

			if( status.IsUpdateAvailable )
			{
				ImGui.TextColored( Theme.WarningColor, status.IsLauncher ? "A new launcher release is available." : "An update is available." );
			}
			else
			{
				ImGui.TextColored( Theme.SuccessColor, "This package is up to date." );
			}

			if( !string.IsNullOrWhiteSpace( release.Body ) )
			{
				ImGui.Separator();
				ImGui.TextUnformatted( "Changelog" );
				ImGui.BeginChild( "##packageChangelog", new Vector2( -1, 160 ), true );
				ImGui.TextWrapped( release.Body );
				ImGui.EndChild();
			}

			if( status.IsLauncher )
			{
				if( !string.IsNullOrWhiteSpace( release.HtmlUrl ) && ImGui.Button( "Open release" ) )
				{
					UrlLauncher.Open( m_App, release.HtmlUrl );
				}
			}
			else
			{
				string installLabel = status.IsUpdateAvailable ? "Install update" : status.IsInstalled ? "Reinstall" : "Install";

				if( ImGui.Button( installLabel ) )
				{
					catalog.Install( status );
					ImGui.CloseCurrentPopup();
					open = false;
					m_SelectedPackage = null;
				}

				if( !string.IsNullOrWhiteSpace( release.HtmlUrl ) )
				{
					ImGui.SameLine();

					if( ImGui.Button( "Open release" ) )
					{
						UrlLauncher.Open( m_App, release.HtmlUrl );
					}
				}
			}

			if( status.IsUpdateAvailable && status.IsLauncher )
			{
				ImGui.PushStyleColor( ImGuiCol.Text, Theme.WarningColor );
				ImGui.PushTextWrapPos( ImGui.GetCursorPosX() + 480 );
				ImGui.TextWrapped( "The launcher cannot replace itself while it is running. Use the release page instead." );
				ImGui.PopTextWrapPos();
				ImGui.PopStyleColor();
			}
		}
		else
		{
			ImGui.PushStyleColor( ImGuiCol.Text, Theme.WarningColor );
			ImGui.TextWrapped( "No release information has been fetched yet. Use \"Releases\" to check." );
			ImGui.PopStyleColor();
		}

		ImGui.Separator();

		if( ImGui.Button( "Close" ) )
		{
			open = false;
			ImGui.CloseCurrentPopup();
			m_SelectedPackage = null;
		}

		ImGui.EndPopup();

		if( !open )
		{
			m_SelectedPackage = null;
		}
	}
}
