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

		if( !ImGui.Begin( "Settings##launcherSettings", ref m_Visible, ImGuiWindowFlags.NoSavedSettings ) )
		{
			ImGui.End();
			return;
		}

		if( ImGui.BeginTabBar( "##settingsTabs" ) )
		{
			if( ImGui.BeginTabItem( "General" ) )
			{
				DrawGeneralTab();
				ImGui.EndTabItem();
			}

			if( ImGui.BeginTabItem( "Logging" ) )
			{
				DrawLoggingTab();
				ImGui.EndTabItem();
			}

			if( ImGui.BeginTabItem( "Discord" ) )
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
		ImGui.TextWrapped( "Choose which log levels appear in the console. Print messages are always shown." );
		ImGui.Separator();

		for( int i = 0; i < LogLevels.Length; i++ )
		{
			( LogLevel level, string description ) = LogLevels[i];
			string id = "##loglevel_" + level.ToString().ToLowerInvariant();

			ImGui.ColorButton( "##logcolor_" + i, LogLevelColors.Get( level ), ImGuiColorEditFlags.NoTooltip, new Vector2( 14, 14 ) );
			ImGui.SameLine();

			bool enabled = m_App.Cache.IsLogLevelEnabled( level );

			if( ImGui.Checkbox( level.ToString() + id, ref enabled ) )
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

		if( ImGui.Button( "Enable all" ) )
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

			if( ImGui.Checkbox( "Discord RPC##settingsDiscordRpc", ref enabled ) )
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
				ImGui.SetTooltip( "Toggle Discord Rich Presence." );
			}

			ImGui.Separator();
		}
	}

	private void DrawGeneralTab()
	{
		ImGui.TextWrapped( $"Settings file: {m_App.Cache.FilePath}" );
		ImGui.TextWrapped( $"Game directory: {m_App.HalfLifeDirectory ?? "(not set)"}" );
		ImGui.TextDisabled( "Changes to settings.json are saved automatically." );
	}
}
