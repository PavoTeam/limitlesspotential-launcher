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

namespace Launcher.UI;

public static class ImGuiExtensions
{
	extension( ImGui )
	{
		public static void SelectableText( string? text, string? id = null )
		{
			DrawSelectableText( text, wrap: false, null, id );
		}

		public static void SelectableTextColored( string? text, Vector4 color, string? id = null )
		{
			DrawSelectableText( text, wrap: false, color, id );
		}

		public static void SelectableTextWrappedColored( string? text, Vector4 color, string? id = null )
		{
			DrawSelectableText( text, wrap: true, color, id );
		}

		public static void SelectableTextWrapped( string? text, string? id = null )
		{
			DrawSelectableText( text, wrap: true, null, id );
		}

		private static void DrawSelectableText( string? text, bool wrap, Vector4? color, string? id )
		{
			string value = string.IsNullOrEmpty( text ) ? " " : text;
			string label = string.IsNullOrEmpty( id ) ? $"##selectable_{value.GetHashCode():X8}" : $"##selectable_{id}";

			ImGui.PushID( label );

			if( color.HasValue )
			{
				ImGui.PushStyleColor( ImGuiCol.Text, color.Value );
			}

			ImGui.PushStyleColor( ImGuiCol.FrameBg, new Vector4( 0, 0, 0, 0 ) );
			ImGui.PushStyleColor( ImGuiCol.FrameBgHovered, new Vector4( 0, 0, 0, 0 ) );
			ImGui.PushStyleColor( ImGuiCol.FrameBgActive, new Vector4( 0, 0, 0, 0 ) );
			ImGui.PushStyleVar( ImGuiStyleVar.FramePadding, new Vector2( 0, 0 ) );

			uint bufferSize = (uint)Math.Max( System.Text.Encoding.UTF8.GetByteCount( value ) + 8, 64 );

			if( wrap )
			{
				float wrapWidth = ImGui.GetContentRegionAvail().X;
				float innerWidth = Math.Max( wrapWidth, 1.0f );
				Vector2 textSize = ImGui.CalcTextSize( value, innerWidth );
				float height = Math.Max( ImGui.GetTextLineHeightWithSpacing(), textSize.Y + 4.0f );
				ImGui.InputTextMultiline(
					"##text",
					ref value,
					bufferSize,
					new Vector2( wrapWidth, height ),
					ImGuiInputTextFlags.ReadOnly | ImGuiInputTextFlags.NoHorizontalScroll
				);
			}
			else
			{
				float width = Math.Min( ImGui.CalcTextSize( value ).X + 2.0f, ImGui.GetContentRegionAvail().X );
				ImGui.SetNextItemWidth( Math.Max( width, 1.0f ) );
				ImGui.InputText( "##text", ref value, bufferSize, ImGuiInputTextFlags.ReadOnly );
			}

			ImGui.PopStyleVar();
			ImGui.PopStyleColor( 3 );

			if( color.HasValue )
			{
				ImGui.PopStyleColor();
			}

			ImGui.PopID();
		}
	}
}
