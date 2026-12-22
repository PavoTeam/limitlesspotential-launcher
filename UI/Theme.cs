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
using Launcher.Diagnostics;

namespace Launcher.UI;

internal static class Theme
{
	public static readonly Vector4 PrintColor = LogLevelColors.PrintColor;
	public static readonly Vector4 TraceColor = LogLevelColors.TraceColor;
	public static readonly Vector4 DebugColor = LogLevelColors.DebugColor;
	public static readonly Vector4 InfoColor = LogLevelColors.InfoColor;
	public static readonly Vector4 SuccessColor = LogLevelColors.SuccessColor;
	public static readonly Vector4 WarningColor = LogLevelColors.WarningColor;
	public static readonly Vector4 ErrorColor = LogLevelColors.ErrorColor;
	public static readonly Vector4 CriticalColor = LogLevelColors.CriticalColor;
	public static readonly Vector4 InvalidFrameColor = new( 0.42f, 0.12f, 0.12f, 1f );
	public static readonly Vector4 InvalidFrameHoveredColor = new( 0.50f, 0.15f, 0.15f, 1f );
	public static readonly Vector4 InvalidFrameActiveColor = new( 0.56f, 0.18f, 0.18f, 1f );
	public static readonly Vector4 InvalidButtonColor = new( 0.55f, 0.14f, 0.14f, 1f );
	public static readonly Vector4 InvalidButtonHoveredColor = new( 0.64f, 0.18f, 0.18f, 1f );
	public static readonly Vector4 InvalidButtonActiveColor = new( 0.72f, 0.22f, 0.22f, 1f );
	public static readonly Vector4 InternalColor = new( 0.74f, 0.42f, 0.95f, 1f );
	public static readonly Vector4 UpdateButtonColor = new( 0.16f, 0.34f, 0.52f, 1f );
	public static readonly Vector4 UpdateButtonHoveredColor = new( 0.20f, 0.41f, 0.62f, 1f );
	public static readonly Vector4 UpdateButtonActiveColor = new( 0.24f, 0.48f, 0.72f, 1f );

	public static Vector4 GetLogColor( LogLevel level ) => LogLevelColors.Get( level );
}
