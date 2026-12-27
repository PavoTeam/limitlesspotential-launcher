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

namespace Launcher.UI;

/// <summary>
/// Settings window with tabs; user preferences are persisted in Cache (settings.json).
/// </summary>
internal sealed class SettingsWindow
{
	private static readonly ( LogLevel Level, string Description )[] LogLevels =
	{
		( LogLevel.Trace, "Fine-grained tracing details." ),
		( LogLevel.Debug, "Diagnostic messages for debugging." ),
		( LogLevel.Info, "Informational messages." ),
		( LogLevel.Success, "Successful operation confirmations." ),
		( LogLevel.Warning, "Recoverable issues and warnings." ),
		( LogLevel.Error, "Errors that stopped an operation." ),
		( LogLevel.Critical, "Severe failures." )
	};

	private readonly LauncherApp m_App;
	private bool m_Visible;
	private bool m_FocusRequested;

	public SettingsWindow( LauncherApp app )
	{
		m_App = app;
	}

	public void Open()
	{
		m_Visible = true;
		m_FocusRequested = true;
	}

	public void Draw()
	{
		if( !m_Visible )
		{
			return;
		}

		ImGui.SetNextWindowSize( new Vector2( 480, 360 ), ImGuiCond.FirstUseEver );

		if( m_FocusRequested )
		{
			ImGui.SetNextWindowFocus();
			m_FocusRequested = false;
		}

		string title = m_App.Sentences.Get( "settings.title", "Settings" ) + "##launcherSettings";
		if( !ImGui.Begin( title, ref m_Visible, ImGuiWindowFlags.NoSavedSettings ) )
		{
			ImGui.End();
			return;
		}

		Sentences t = m_App.Sentences;

		if( ImGui.BeginTabBar( "##settingsTabs" ) )
		{
			if( ImGui.BeginTabItem( t.Get( "settings.tab.general", "General" ) ) )
			{
				DrawGeneralTab();
				ImGui.EndTabItem();
			}

			if( ImGui.BeginTabItem( t.Get( "settings.tab.logging", "Logging" ) ) )
			{
				DrawLoggingTab();
				ImGui.EndTabItem();
			}

			if( ImGui.BeginTabItem( t.Get( "settings.tab.discord", "Discord" ) ) )
			{
				DrawDiscordRPC();
				ImGui.EndTabItem();
			}

			ImGui.EndTabBar();
		}

		ImGui.End();
	}

	private void DrawLoggingTab()
	{
		Sentences t = m_App.Sentences;
		ImGui.TextWrapped( t.Get( "settings.logging.description", "Choose which log levels appear in the console. Print messages are always shown." ) );
		ImGui.Separator();

		for( int i = 0; i < LogLevels.Length; i++ )
		{
			( LogLevel level, string fallbackDescription ) = LogLevels[i];
			string key = level.ToString().ToLowerInvariant();
			string label = t.Get( $"loglevel.{key}", level.ToString() );
			string description = t.Get( $"loglevel.{key}.description", fallbackDescription );
			string id = "##loglevel_" + key;

			ImGui.ColorButton( "##logcolor_" + i, LogLevelColors.Get( level ), ImGuiColorEditFlags.NoTooltip, new Vector2( 14, 14 ) );
			ImGui.SameLine();

			bool enabled = m_App.Cache.IsLogLevelEnabled( level );

			if( ImGui.Checkbox( label + id, ref enabled ) )
			{
				m_App.Cache.SetLogLevelEnabled( level, enabled );
				m_App.Cache.Save();
			}

			if( ImGui.IsItemHovered() )
			{
				ImGui.SetTooltip( description );
			}
		}

		ImGui.Separator();

		if( ImGui.Button( t.Get( "settings.logging.enable_all", "Enable all" ) ) )
		{
			m_App.Cache.ResetLogLevels();
			m_App.Cache.Save();
		}
	}

	private void DrawDiscordRPC()
	{
		if( m_App.DiscordPresence is { } discord )
		{
			Sentences t = m_App.Sentences;
			bool enabled = discord.IsEnabled;

			if( ImGui.Checkbox( t.Get( "settings.discord_rpc", "Discord RPC" ) + "##settingsDiscordRpc", ref enabled ) )
			{
				if( enabled )
				{
					discord.Enable();
				}
				else
				{
					discord.Disable();
				}
			}

			if( ImGui.IsItemHovered() )
			{
				ImGui.SetTooltip( t.Get( "settings.discord_rpc.tooltip", "Toggle Discord Rich Presence." ) );
			}

			ImGui.Separator();
		}
	}

	private void DrawGeneralTab()
	{
		Sentences t = m_App.Sentences;
		ImGui.TextWrapped( t.Get( "settings.general.settings_file", "Settings file: {0}", m_App.Cache.FilePath ) );
		string gameDir = m_App.HalfLifeDirectory ?? t.Get( "settings.general.game_directory.not_set", "(not set)" );
		ImGui.TextWrapped( t.Get( "settings.general.game_directory", "Game directory: {0}", gameDir ) );
		ImGui.TextDisabled( t.Get( "settings.general.autosave", "Changes to settings.json are saved automatically." ) );
	}
}
