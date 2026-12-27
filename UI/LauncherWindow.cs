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
using Launcher.GitHub;

namespace Launcher.UI;

internal sealed class LauncherWindow
{
	private static readonly ImGuiWindowFlags WindowFlags =
		ImGuiWindowFlags.NoDecoration |
		ImGuiWindowFlags.NoMove |
		ImGuiWindowFlags.NoResize |
		ImGuiWindowFlags.NoSavedSettings |
		ImGuiWindowFlags.NoCollapse |
		ImGuiWindowFlags.NoBringToFrontOnFocus |
		ImGuiWindowFlags.NoNavFocus;

	private readonly LauncherApp m_App;
	private readonly ConsolePanel m_Console;
	private readonly PathBrowser m_PathBrowser;
	private readonly SettingsWindow m_Settings;
	private readonly OptionsBar m_OptionsBar;
	private readonly GitHubLoginPanel m_GitHubLoginPanel;
	private readonly GitHubReleasesPanel m_GitHubReleasesPanel;
	private readonly PackagesPanel m_PackagesPanel;
	private readonly ToolsPanel m_ToolsPanel;

	public LauncherWindow( LauncherApp app, ToolDialogService dialogs )
	{
		m_App = app;
		m_Console = new ConsolePanel( app );
		m_PathBrowser = new PathBrowser( app, () => app.HalfLifeDirectory, "game" );
		m_Settings = new SettingsWindow( app );
		m_GitHubLoginPanel = new GitHubLoginPanel( app );
		m_GitHubReleasesPanel = new GitHubReleasesPanel( app );
		m_PackagesPanel = new PackagesPanel( app );
		m_ToolsPanel = new ToolsPanel( app, dialogs );
		m_OptionsBar = new OptionsBar( app, m_Settings, m_ToolsPanel, m_PathBrowser, m_GitHubLoginPanel );
	}

	public void Draw()
	{
		m_OptionsBar.Draw();

		float menuBarHeight = ImGui.GetFrameHeight();
		ImGui.SetNextWindowPos( new Vector2( 0, menuBarHeight ), ImGuiCond.Always );
		ImGui.SetNextWindowSize( new Vector2( ImGui.GetIO().DisplaySize.X, ImGui.GetIO().DisplaySize.Y - menuBarHeight ), ImGuiCond.Always );
		ImGui.Begin( "Launcher", WindowFlags );

		float consoleHeight = Math.Clamp( ImGui.GetContentRegionAvail().Y * 0.32f, 120f, 280f );

		ImGui.BeginChild( "##launcherContent", new Vector2( 0, -consoleHeight - ImGui.GetStyle().ItemSpacing.Y ) );

		float availableWidth = ImGui.GetContentRegionAvail().X;
		float packagesWidth = Math.Clamp( availableWidth * 0.30f, 180f, 360f );
		float mainWidth = Math.Max( availableWidth - packagesWidth - ImGui.GetStyle().ItemSpacing.X, 160f );

		ImGui.BeginChild( "##launcherMain", new Vector2( mainWidth, 0 ) );

		if( m_App.StatusMessage is not null )
		{
			string msg = m_App.StatusIsError
				? m_App.Sentences.Get( "status.error_prefix", "Error: {0}", m_App.StatusMessage )
				: m_App.StatusMessage;
			ImGui.SelectableTextColored( msg, m_App.StatusIsError ? Theme.ErrorColor : Theme.SuccessColor );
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

		m_PathBrowser.Draw();
		m_Settings.Draw();
		m_GitHubLoginPanel.Draw();

		ImGui.End();
	}
}
