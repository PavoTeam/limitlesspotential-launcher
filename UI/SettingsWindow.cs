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
	private static readonly LogLevel[] LogLevels =
	{
		LogLevel.Trace,
		LogLevel.Debug,
		LogLevel.Info,
		LogLevel.Success,
		LogLevel.Warning,
		LogLevel.Error,
		LogLevel.Critical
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

		string title = Sentences.Get( "settings.title" ) + "##launcherSettings";
		if( !ImGui.Begin( title, ref m_Visible, ImGuiWindowFlags.NoSavedSettings ) )
		{
			ImGui.End();
			return;
		}

		if( ImGui.BeginTabBar( "##settingsTabs" ) )
		{
			if( ImGui.BeginTabItem( Sentences.Get( "settings.tab.general" ) ) )
			{
				DrawGeneralTab();
				ImGui.EndTabItem();
			}

			if( ImGui.BeginTabItem( Sentences.Get( "settings.tab.logging" ) ) )
			{
				DrawLoggingTab();
				ImGui.EndTabItem();
			}

			if( ImGui.BeginTabItem( Sentences.Get( "settings.tab.discord" ) ) )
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
		ImGui.TextWrapped( Sentences.Get( "settings.logging.description" ) );
		ImGui.Separator();

		for( int i = 0; i < LogLevels.Length; i++ )
		{
			LogLevel level = LogLevels[i];
			string name = level.ToString();
			string key = name.ToLowerInvariant();
			string label = Sentences.Get( $"loglevel.{key}" );
			string description = Sentences.Get( $"loglevel.{key}.description" );
			string id = "##loglevel_" + key;

			ImGui.ColorButton( "##logcolor_" + i, LogLevelColors.Get( level ), ImGuiColorEditFlags.NoTooltip, new Vector2( 14, 14 ) );
			ImGui.SameLine();

			bool enabled = m_App.Cache.IsLogLevelEnabled( name );

			if( ImGui.Checkbox( label + id, ref enabled ) )
			{
				m_App.Cache.SetLogLevelEnabled( name, enabled );
				m_App.Cache.Save();
			}

			if( ImGui.IsItemHovered() )
			{
				ImGui.SetTooltip( description );
			}
		}

		ImGui.Separator();

		if( ImGui.Button( Sentences.Get( "settings.logging.enable_all" ) ) )
		{
			m_App.Cache.ResetLogLevels();
			m_App.Cache.Save();
		}
	}

	private void DrawDiscordRPC()
	{
		if( m_App.DiscordPresence is { } discord )
		{
			bool enabled = discord.IsEnabled;

			if( ImGui.Checkbox( Sentences.Get( "settings.discord_rpc" ) + "##settingsDiscordRpc", ref enabled ) )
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
				ImGui.SetTooltip( Sentences.Get( "settings.discord_rpc.tooltip" ) );
			}

			ImGui.Separator();
		}
	}

	private void DrawGeneralTab()
	{
		ImGui.TextWrapped( Sentences.Get( "settings.general.settings_file", m_App.Cache.FilePath ) );
		string gameDir = m_App.HalfLifeDirectory ?? Sentences.Get( "settings.general.game_directory.not_set" );
		ImGui.TextWrapped( Sentences.Get( "settings.general.game_directory", gameDir ) );
		ImGui.TextDisabled( Sentences.Get( "settings.general.autosave" ) );
	}
}
