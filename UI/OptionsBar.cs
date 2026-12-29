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
		if( !ImGui.BeginMenu( Sentences.Get( "menu.game" ) ) )
		{
			return;
		}

		if( m_App.GameDirectoryIsValid && ImGui.MenuItem( Sentences.Get( "menu.launch_half_life" ) ) )
		{
			LaunchGame();
		}

		if( ImGui.MenuItem( Sentences.Get( "menu.exit" ) ) )
		{
			m_App.RequestExit();
		}

		ImGui.EndMenu();
	}

	private void DrawToolsMenu()
	{
		if( !ImGui.BeginMenu( Sentences.Get( "menu.tools" ) ) )
		{
			return;
		}

		IReadOnlyList<ITool> tools = ToolRegistry.All;

		if( tools.Count == 0 )
		{
			ImGui.MenuItem( Sentences.Get( "menu.no_tools" ), enabled: false );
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
		if( !ImGui.BeginMenu( Sentences.Get( "menu.settings" ) ) )
		{
			return;
		}

		if( ImGui.BeginMenu( Sentences.Get( "menu.game" ) ) )
		{
			if( ImGui.MenuItem( Sentences.Get( "menu.game_path" ) ) )
			{
				OpenGameDirectoryBrowser();
			}

			ImGui.EndMenu();
		}

		DrawGithubMenu();
		DrawLanguageMenu();

		if( ImGui.MenuItem( Sentences.Get( "menu.config" ) ) )
		{
			m_Settings.Open();
		}

		ImGui.Separator();

		ImGui.EndMenu();
	}

	private void DrawLanguageMenu()
	{
		if( !ImGui.BeginMenu( Sentences.Get( "menu.language" ) ) )
		{
			return;
		}

		foreach( string code in Sentences.AvailableLanguages )
		{
			bool selected = string.Equals( Sentences.Language, code, StringComparison.OrdinalIgnoreCase );

			// Label is simply the JSON file name (without extension) so external users can drop new files in trans/.
			string label = $"{code}##lang_{code}";

			if( ImGui.MenuItem( label, string.Empty, selected, true ) && !selected )
			{
				Sentences.SetLanguage( code );
				m_App.Cache.Language = code;
				m_App.Cache.Save();
			}
		}

		ImGui.EndMenu();
	}

	private void DrawGithubMenu()
	{
		if( !ImGui.BeginMenu( Sentences.Get( "menu.github" ) ) )
		{
			return;
		}

		GitHubAuth auth = m_App.GitHub;

		if( auth.IsSignedIn )
		{
			string logout = Sentences.Get( "github.logout", auth.Login ?? Sentences.Get( "github.unknown_user" ) );
			if( ImGui.MenuItem( logout ) )
			{
				SignOut();
			}
		}
		else if( auth.IsBusy )
		{
			if( ImGui.MenuItem( Sentences.Get( "github.show_device_code" ) ) )
			{
				m_GitHubLogin.Open();
			}

			if( ImGui.MenuItem( Sentences.Get( "github.cancel_sign_in" ) ) )
			{
				auth.CancelSignIn();
			}
		}
		else
		{
			if( ImGui.MenuItem( Sentences.Get( "github.login" ) ) )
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
		m_App.Log.Print( "log.opening_dir_browser" );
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
