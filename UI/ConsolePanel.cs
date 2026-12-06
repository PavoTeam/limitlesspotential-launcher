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

internal sealed class ConsolePanel
{
	private readonly LauncherLog m_Log;
	private bool m_AutoScroll = true;
	private string? m_LastAppendedEntryId;

	public ConsolePanel( LauncherLog log )
	{
		m_Log = log;
	}

	public void Draw( float height )
	{
		ImGui.Separator();

		ImGui.BeginChild( "##consolePanel", new Vector2( 0, height ), true );

		TextUtil.SelectableText( "Console" );
		ImGui.SameLine();
		if( ImGui.Button( "Clear" ) )
		{
			m_Log.Clear();
			m_LastAppendedEntryId = null;
		}

		ImGui.SameLine();
		ImGui.Checkbox( "Auto-scroll", ref m_AutoScroll );

		ImGui.Separator();

		ImGui.BeginChild( "##consoleLog", new Vector2( 0, 0 ) );

		foreach( LogEntry entry in m_Log.Entries )
		{
			string line = $"[{entry.Time:HH:mm:ss}] {entry.Message}";

			if( entry.Level == LogLevel.Success )
			{
				TextUtil.SelectableTextColored( line, Theme.SuccessColor );
			}
			else if( entry.Level == LogLevel.Warning )
			{
				TextUtil.SelectableTextColored( line, Theme.WarningColor );
			}
			else if( entry.Level == LogLevel.Error )
			{
				TextUtil.SelectableTextColored( line, Theme.ErrorColor );
			}
			else
			{
				TextUtil.SelectableText( line );
			}
		}

		bool shouldScroll = m_AutoScroll && m_LastAppendedEntryId != m_Log.LastEntryId;

		if( shouldScroll )
		{
			ImGui.SetScrollHereY( 1.0f );
			m_LastAppendedEntryId = m_Log.LastEntryId;
		}

		ImGui.EndChild();
		ImGui.EndChild();
	}
}
