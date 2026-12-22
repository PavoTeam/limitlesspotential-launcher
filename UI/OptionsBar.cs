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

using ImGuiNET;
using Launcher.Game;
using Launcher.GitHub;
using Launcher.Models;
using Launcher.Tools;

namespace Launcher.UI;

/// <summary>
/// Horizontal options bar at the top of the launcher window.
/// </summary>
internal sealed class OptionsBar
{
	private readonly LauncherApp m_App;
	private readonly SettingsWindow m_Settings;
	private readonly ToolsPanel m_Tools;
	private readonly PathBrowser m_PathBrowser;
	private readonly GitHubLoginPanel m_GitHubLogin;

	public OptionsBar(
		LauncherApp app,
		SettingsWindow settings,
		ToolsPanel tools,
		PathBrowser pathBrowser,
		GitHubLoginPanel gitHubLogin )
	{
		m_App = app;
		m_Settings = settings;
		m_Tools = tools;
		m_PathBrowser = pathBrowser;
		m_GitHubLogin = gitHubLogin;
	}

	public void Draw()
	{
		if( !ImGui.BeginMainMenuBar() )
		{
			return;
		}

		DrawGameMenu();
		DrawToolsMenu();
		DrawSettingsMenu();

		ImGui.EndMainMenuBar();
	}

	private void DrawGameMenu()
	{
		if( !ImGui.BeginMenu( "Game" ) )
		{
			return;
		}

		if( ImGui.MenuItem( "Launch Half-Life" ) )
		{
			LaunchGame();
		}

		if( ImGui.MenuItem( "Path..." ) )
		{
			OpenGameDirectoryBrowser();
		}

		ImGui.EndMenu();
	}

	private void DrawToolsMenu()
	{
		if( !ImGui.BeginMenu( "Tools" ) )
		{
			return;
		}

		IReadOnlyList<ITool> tools = ToolRegistry.All;

		if( tools.Count == 0 )
		{
			ImGui.MenuItem( "No tools available", enabled: false );
		}
		else
		{
			foreach( ITool tool in tools )
			{
				if( ImGui.MenuItem( tool.GetName() ) )
				{
					m_Tools.StartTool( tool );
				}
			}
		}

		ImGui.EndMenu();
	}

	private void DrawSettingsMenu()
	{
		if( !ImGui.BeginMenu( "Settings" ) )
		{
			return;
		}

		if( ImGui.BeginMenu( "Game" ) )
		{
			if( ImGui.MenuItem( "Launch Half-Life" ) )
			{
				LaunchGame();
			}

			if( ImGui.MenuItem( "Path..." ) )
			{
				OpenGameDirectoryBrowser();
			}

			ImGui.EndMenu();
		}

		DrawGithubMenu();

		if( ImGui.MenuItem( "Logging" ) )
		{
			m_Settings.Open();
		}

		ImGui.Separator();

		if( ImGui.MenuItem( "Exit" ) )
		{
			m_App.RequestExit();
		}

		ImGui.EndMenu();
	}

	private void DrawGithubMenu()
	{
		if( !ImGui.BeginMenu( "Github" ) )
		{
			return;
		}

		GitHubAuth auth = m_App.GitHub;

		if( auth.IsSignedIn )
		{
			if( ImGui.MenuItem( $"Log out {auth.Login ?? "unknown"}" ) )
			{
				SignOut();
			}
		}
		else if( auth.IsBusy )
		{
			if( ImGui.MenuItem( "Show device code..." ) )
			{
				m_GitHubLogin.Open();
			}

			if( ImGui.MenuItem( "Cancel sign in" ) )
			{
				auth.CancelSignIn();
			}
		}
		else
		{
			if( ImGui.MenuItem( "Log in" ) )
			{
				auth.BeginSignIn();
				m_GitHubLogin.Open();
			}
		}

		if( auth.Error is { } error )
		{
			ImGui.PushStyleColor( ImGuiCol.Text, Theme.ErrorColor );
			ImGui.TextWrapped( error );
			ImGui.PopStyleColor();
		}

		ImGui.EndMenu();
	}

	private void SignOut()
	{
		m_App.GitHub.SignOut();
		m_App.GitHubReleases.ClearInternal();
		m_App.Packages.Clear();
	}

	private void OpenGameDirectoryBrowser()
	{
		m_PathBrowser.Open( PathBrowser.Mode.Directory, onSelected: path => m_App.SetHalfLifeDirectory( path ) );
		m_App.Log.Print( "Opening the directory browser." );
	}

	private void LaunchGame()
	{
		m_App.StatusIsError = !GameLauncher.TryLaunch( m_App.HalfLifeDirectory, m_App.Log, out string statusMessage, out System.Diagnostics.Process? gameProcess );
		m_App.StatusMessage = statusMessage;

		if( !m_App.StatusIsError && gameProcess is not null )
		{
			m_App.PendingGameProcess = gameProcess;
		}
	}
}
