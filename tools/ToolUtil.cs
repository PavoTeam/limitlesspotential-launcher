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

namespace Launcher.Tools;

/// <summary>
/// Utilities for launcher tools (paths, common helpers). Extend as needed.
/// </summary>
internal static class ToolUtil
{
	public static string? GetGameDirectory( LauncherApp app )
	{
		return string.IsNullOrWhiteSpace( app.HalfLifeDirectory ) ? null : app.HalfLifeDirectory;
	}

	public static string? GetModDirectory( LauncherApp app )
	{
		string? gameDir = GetGameDirectory( app );
		return string.IsNullOrWhiteSpace( gameDir ) ? null : Path.Join( gameDir, "lp" );
	}

	public static string? GetExternalModsDirectory( LauncherApp app )
	{
		string? gameDir = GetGameDirectory( app );
		return string.IsNullOrWhiteSpace( gameDir ) ? null : Path.Join( gameDir, "lp_addons" );
	}

	public static string NormalizeCliName( string name )
	{
		return name.Trim().TrimStart( '-' ).ToLowerInvariant();
	}
}

