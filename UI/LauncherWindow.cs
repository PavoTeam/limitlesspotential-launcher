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
using Launcher.Diagnostics;
using Launcher.Game;

namespace Launcher.UI;

internal sealed class LauncherWindow
{
	private const int PathBufferSize = 1024;

	private static readonly ImGuiWindowFlags WindowFlags =
		ImGuiWindowFlags.NoDecoration |
		ImGuiWindowFlags.NoMove |
		ImGuiWindowFlags.NoResize |
		ImGuiWindowFlags.NoSavedSettings |
		ImGuiWindowFlags.NoCollapse |
		ImGuiWindowFlags.NoNavFocus;

	private readonly LauncherApp m_App;
	private readonly ConsolePanel m_Console;
	private readonly DirectoryBrowser m_DirectoryBrowser;
	private readonly GitHubLoginPanel m_GitHubLoginPanel;
	private readonly GitHubReleasesPanel m_GitHubReleasesPanel;
	private readonly PackagesPanel m_PackagesPanel;
	private readonly ToolsPanel m_ToolsPanel;

	public LauncherWindow( LauncherApp app )
	{
		m_App = app;
		m_Console = new ConsolePanel( app.Log );
		m_DirectoryBrowser = new DirectoryBrowser( app );
		m_GitHubLoginPanel = new GitHubLoginPanel( app );
		m_GitHubReleasesPanel = new GitHubReleasesPanel( app );
		m_PackagesPanel = new PackagesPanel( app );
		m_ToolsPanel = new ToolsPanel( app );
	}

	public void Draw()
	{
		ImGui.SetNextWindowPos( Vector2.Zero, ImGuiCond.Always );
		ImGui.SetNextWindowSize( ImGui.GetIO().DisplaySize, ImGuiCond.Always );
		ImGui.Begin( "Launcher", WindowFlags );

		float consoleHeight = Math.Clamp( ImGui.GetContentRegionAvail().Y * 0.32f, 120f, 280f );

		ImGui.BeginChild( "##launcherContent", new Vector2( 0, -consoleHeight - ImGui.GetStyle().ItemSpacing.Y ) );

		float availableWidth = ImGui.GetContentRegionAvail().X;
		float packagesWidth = Math.Clamp( availableWidth * 0.30f, 180f, 360f );
		float mainWidth = Math.Max( availableWidth - packagesWidth - ImGui.GetStyle().ItemSpacing.X, 160f );

		ImGui.BeginChild( "##launcherMain", new Vector2( mainWidth, 0 ) );

		ImGui.SelectableText( $"Launcher version: {g_ProjectInfo.Version}" );

		ImGui.Separator();

		m_GitHubLoginPanel.Draw();

		ImGui.Separator();

		string halfLifeDirectory = m_App.HalfLifeDirectory ?? string.Empty;
		bool directoryValid = GameLocator.FindExecutable( halfLifeDirectory ) is not null;

		ImGui.SetNextItemWidth( 512 );

		if( !directoryValid )
		{
			ImGui.PushStyleColor( ImGuiCol.FrameBg, Theme.InvalidFrameColor );
			ImGui.PushStyleColor( ImGuiCol.FrameBgHovered, Theme.InvalidFrameHoveredColor );
			ImGui.PushStyleColor( ImGuiCol.FrameBgActive, Theme.InvalidFrameActiveColor );
		}

		if( ImGui.InputText( "Game directory", ref halfLifeDirectory, PathBufferSize ) )
		{
			m_App.HalfLifeDirectory = halfLifeDirectory;
		}

		if( !directoryValid )
		{
			ImGui.PopStyleColor( 3 );
		}

		if( ImGui.IsItemDeactivatedAfterEdit() )
		{
			m_App.Packages.SetGameDirectory( halfLifeDirectory );
			m_App.Log.Add( $"Game directory: {halfLifeDirectory}",
				GameLocator.FindExecutable( halfLifeDirectory ) is not null ? LogLevel.Info : LogLevel.Warning
			);
		}

		ImGui.SameLine();
		if( ImGui.Button( "Browse..." ) )
		{
			m_DirectoryBrowser.Open();
			m_App.Log.Print( "Opening the directory browser." );
		}

		if( !directoryValid )
		{
			ImGui.SelectableTextColored( $"No {string.Join( " or ", GameLocator.Executables )} was found in this directory.", Theme.WarningColor );
		}

		ImGui.Spacing();

		if( !directoryValid )
		{
			ImGui.PushStyleColor( ImGuiCol.Button, Theme.InvalidButtonColor );
			ImGui.PushStyleColor( ImGuiCol.ButtonHovered, Theme.InvalidButtonHoveredColor );
			ImGui.PushStyleColor( ImGuiCol.ButtonActive, Theme.InvalidButtonActiveColor );
		}

		bool launchClicked = ImGui.Button( "Launch Half-Life" );

		if( !directoryValid )
		{
			ImGui.PopStyleColor( 3 );
		}

		if( launchClicked )
		{
			m_App.StatusIsError = !GameLauncher.TryLaunch( m_App.HalfLifeDirectory, m_App.Log, out string statusMessage, out System.Diagnostics.Process? gameProcess );
			m_App.StatusMessage = statusMessage;

			if( !m_App.StatusIsError && gameProcess is not null )
			{
				m_App.PendingGameProcess = gameProcess;
			}
		}

		ImGui.SameLine();
		if( ImGui.Button( "Exit" ) )
		{
			Environment.Exit( 0 );
		}

		if( m_App.StatusMessage is not null )
		{
			ImGui.Spacing();
			ImGui.SelectableTextColored( m_App.StatusIsError ? $"Error: {m_App.StatusMessage}" : m_App.StatusMessage, m_App.StatusIsError ? Theme.ErrorColor : Theme.SuccessColor );
		}

		ImGui.EndChild();

		ImGui.SameLine();

		ImGui.BeginChild( "##launcherSidebar", new Vector2( 0, 0 ), true );
		m_GitHubReleasesPanel.Draw();
		ImGui.Separator();
		m_PackagesPanel.Draw();
		ImGui.Separator();
		m_ToolsPanel.Draw();
		ImGui.EndChild();

		ImGui.EndChild();

		m_Console.Draw( consoleHeight );

		m_DirectoryBrowser.Draw();

		ImGui.End();
	}
}
