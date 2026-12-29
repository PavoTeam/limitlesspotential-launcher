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

namespace Launcher.Diagnostics;

/// <summary>
/// Single source of truth for log colors in both the UI console and the CLI console.
/// </summary>
internal static class LogLevelColors
{
	public static readonly Vector4 PrintColor = new( 1.00f, 1.00f, 1.00f, 1f );
	public static readonly Vector4 TraceColor = new( 0.55f, 0.78f, 1.00f, 1f );
	public static readonly Vector4 DebugColor = new( 0.35f, 0.95f, 0.95f, 1f );
	public static readonly Vector4 InfoColor = new( 0.45f, 0.90f, 0.48f, 1f );
	public static readonly Vector4 SuccessColor = new( 0.55f, 0.85f, 0.55f, 1f );
	public static readonly Vector4 WarningColor = new( 1.00f, 0.75f, 0.25f, 1f );
	public static readonly Vector4 ErrorColor = new( 1.00f, 0.35f, 0.35f, 1f );
	public static readonly Vector4 CriticalColor = new( 1.00f, 0.12f, 0.12f, 1f );
	public static readonly Vector4 FailedColor = new( 1.00f, 0.12f, 0.12f, 1f );

	public static Vector4 Get( LogLevel level ) => level switch
	{
		LogLevel.Trace => TraceColor,
		LogLevel.Debug => DebugColor,
		LogLevel.Info => InfoColor,
		LogLevel.Success => SuccessColor,
		LogLevel.Warning => WarningColor,
		LogLevel.Error => ErrorColor,
		LogLevel.Critical => CriticalColor,
		LogLevel.Failed => FailedColor,
		_ => PrintColor
	};

	public static ConsoleColor GetConsoleColor( LogLevel level ) => level switch
	{
		LogLevel.Trace => ConsoleColor.Blue,
		LogLevel.Debug => ConsoleColor.Cyan,
		LogLevel.Info => ConsoleColor.Green,
		LogLevel.Success => ConsoleColor.Green,
		LogLevel.Warning => ConsoleColor.Yellow,
		LogLevel.Error => ConsoleColor.DarkRed,
		LogLevel.Critical => ConsoleColor.Red,
		LogLevel.Failed => ConsoleColor.Red,
		_ => ConsoleColor.White
	};
}
