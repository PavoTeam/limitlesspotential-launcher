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

	public ConsolePanel( LauncherLog log )
	{
		m_Log = log;
	}

	public void Draw( float height )
	{
		ImGui.BeginChild( "##console", new Vector2( 0, height ), true );

		ImGui.TextUnformatted( "Console" );
		ImGui.SameLine();

		if( ImGui.Button( "Clear" ) )
		{
			m_Log.Clear();
			m_Log.Add( "Console cleared." );
		}

		ImGui.SameLine();
		ImGui.TextDisabled( $"{m_Log.Count} entries" );

		ImGui.BeginChild( "##consoleScroll", new Vector2( 0, ImGui.GetContentRegionAvail().Y ), false, ImGuiWindowFlags.HorizontalScrollbar );

		bool wasAtBottom = ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - 1.0f;

		foreach( LogEntry entry in m_Log.Entries )
		{
			ImGui.PushStyleColor( ImGuiCol.Text, Theme.GetLogColor( entry.Level ) );
			ImGui.TextUnformatted( $"[{entry.Time:HH:mm:ss}] {entry.Message}" );
			ImGui.PopStyleColor();
		}

		if( wasAtBottom )
		{
			ImGui.SetScrollHereY( 1.0f );
		}

		ImGui.EndChild();
		ImGui.EndChild();
	}
}
