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
using System.Text;
using ImGuiNET;
using Launcher.Diagnostics;

namespace Launcher.UI;

internal sealed class ConsolePanel
{
	private readonly LauncherApp m_App;
	private bool m_AutoScroll = true;
	private int m_LastRenderedCount = -1;
	private int m_LastRenderedHash;

	public ConsolePanel( LauncherApp app )
	{
		m_App = app;
	}

	public void Draw( float height )
	{
		Sentences t = m_App.Sentences;
		ImGui.Separator();

		ImGui.BeginChild( "##consolePanel", new Vector2( 0, height ), true );

		ImGui.SelectableText( t.Get( "console.title", "Console" ) );
		ImGui.SameLine();
		if( ImGui.Button( t.Get( "console.clear", "Clear" ) ) )
		{
			m_App.Log.Clear();
		}

		ImGui.SameLine();
		if( ImGui.Button( t.Get( "console.copy_all", "Copy all" ) ) )
		{
			ImGui.SetClipboardText( BuildConsoleText() );
		}

		ImGui.SameLine();
		ImGui.Checkbox( t.Get( "console.auto_scroll", "Auto-scroll" ), ref m_AutoScroll );

		ImGui.Separator();

		ImGui.BeginChild( "##consoleLog", new Vector2( 0, 0 ) );

		IReadOnlyList<LogEntry> entries = m_App.Log.Entries;

		for( int i = 0; i < entries.Count; i++ )
		{
			LogEntry entry = entries[i];
			string line = $"[{entry.Time:HH:mm:ss}] {entry.Message}";
			string id = $"log_{i}";

			ImGui.SelectableTextColored( line, Theme.GetLogColor( entry.Level ), id );
		}

		int contentHash = HashCode.Combine( entries.Count, entries.Count > 0 ? entries[^1].GetHashCode() : 0 );
		bool changed = m_LastRenderedCount != entries.Count || m_LastRenderedHash != contentHash;

		if( m_AutoScroll && changed )
		{
			ImGui.SetScrollY( ImGui.GetScrollMaxY() );
		}

		m_LastRenderedCount = m_App.Log.Count;
		m_LastRenderedHash = contentHash;

		ImGui.EndChild();
		ImGui.EndChild();
	}

	private string BuildConsoleText()
	{
		IReadOnlyList<LogEntry> entries = m_App.Log.Entries;
		if( entries.Count == 0 )
		{
			return string.Empty;
		}

		StringBuilder builder = new StringBuilder( entries.Count * 64 );

		for( int i = 0; i < entries.Count; i++ )
		{
			LogEntry entry = entries[i];

			if( i > 0 )
			{
				builder.Append( '\n' );
			}

			builder.Append( '[' );
			builder.Append( entry.Time.ToString( "HH:mm:ss" ) );
			builder.Append( "] " );
			builder.Append( entry.Message );
		}

		return builder.ToString();
	}
}
