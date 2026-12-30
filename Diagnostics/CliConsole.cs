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

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Launcher.Diagnostics;

/// <summary>
/// CLI output for a WinExe launcher.
///
/// Why not plain Console.WriteLine?
/// - A WinExe launched from cmd/PowerShell starts with GetStdHandle == NULL, so Console.IsOutputRedirected is
///   always true (which also disables Console.ForegroundColor in .NET).
/// - Writing UTF-8 bytes through StreamWriter to a real console handle (CONOUT$) is decoded by Windows using
///   the console's output code page (e.g. CP850), producing "gr├ífica" instead of "gráfica".
///
/// Strategy:
/// - Real console handles (GetConsoleMode succeeds): write UTF-16 directly with WriteConsoleW, which ignores
///   the code page entirely (works for any language and leaves the shell's chcp untouched), and set colors
///   via SetConsoleTextAttribute, restoring the previous attributes afterwards.
/// - Explicitly redirected pipes (PowerShell pipelines, | findstr, > file in PowerShell): encode using the
///   console output code page of the owning shell (powershell/pwsh/cmd), because those hosts decode native
///   pipes with [Console]::OutputEncoding (which tracks GetConsoleOutputCP). Non-shell parents (python, CI,
///   IDEs, bash) and non-console processes get UTF-8.
/// - Explicitly redirected files (cmd > file.txt): UTF-8 without BOM.
/// </summary>
internal static class CliConsole
{
	private const int AttachParentProcess = -1;
	private const int StdOutputHandle = -11;
	private const int StdErrorHandle = -12;
	private const uint FileTypeDisk = 0x0001;
	private const uint FileTypePipe = 0x0003;
	private const uint GenericReadWrite = 0xC0000000;
	private const uint FileShareReadWrite = 0x00000003;
	private const uint OpenExisting = 3;
	private const int Utf8CodePage = 65001;
	private const uint DuplicateSameAccess = 0x00000002;

	private static readonly object s_Lock = new();

	// Keep a strong reference so the finalizer never closes the console handle in use.
	private static SafeFileHandle? s_ConOutHandle;

	private static IntPtr s_StdOutConsole;
	private static IntPtr s_StdErrConsole;
	private static TextWriter? s_OutTextWriter;
	private static TextWriter? s_ErrTextWriter;

	public static void Initialize()
	{
		if( !OperatingSystem.IsWindows() )
		{
			return;
		}

		// Resolve stdout and stderr independently so partial redirections (2> err.txt, > out.txt)
		// keep the redirected stream untouched.
		// Duplicate redirected handles BEFORE any AttachConsole/FreeConsole: Windows overwrites
		// GetStdHandle slots on console attach and resets them to NULL on FreeConsole, which would
		// otherwise lose redirections like "cmd /c LPLauncher help > out.txt".
		IntPtr initialOut = GetStdHandle( StdOutputHandle );
		IntPtr initialErr = GetStdHandle( StdErrorHandle );
		uint outType = GetHandleFileType( initialOut );
		uint errType = GetHandleFileType( initialErr );

		bool outRedirected = outType is FileTypePipe or FileTypeDisk;
		bool errRedirected = errType is FileTypePipe or FileTypeDisk;

		IntPtr outHandle = outRedirected ? DuplicateStandardHandle( initialOut, initialOut ) : IntPtr.Zero;
		IntPtr errHandle = errRedirected ? DuplicateStandardHandle( initialErr, initialErr ) : IntPtr.Zero;

		if( !outRedirected || !errRedirected )
		{
			if( !AttachConsole( AttachParentProcess ) )
			{
				AllocConsole();
			}

			s_ConOutHandle = CreateFile( "CONOUT$", GenericReadWrite, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero );

			if( s_ConOutHandle is not null && !s_ConOutHandle.IsInvalid )
			{
				IntPtr consoleHandle = s_ConOutHandle.DangerousGetHandle();
				if( !outRedirected )
				{
					SetStdHandle( StdOutputHandle, consoleHandle );
					if( GetConsoleMode( consoleHandle, out _ ) )
						s_StdOutConsole = consoleHandle;
				}

				if( !errRedirected )
				{
					SetStdHandle( StdErrorHandle, consoleHandle );
					if( GetConsoleMode( consoleHandle, out _ ) )
						s_StdErrConsole = consoleHandle;
				}
			}
		}

		Encoding pipeEncoding = outRedirected || errRedirected ? ResolvePipeEncoding() : new UTF8Encoding( false );

		if( outRedirected )
		{
			// Keep the process's stdout slot pointing at the redirected target too (Console.Out and child processes).
			SetStdHandle( StdOutputHandle, outHandle );
			s_OutTextWriter = CreateRedirectedWriter( outHandle, pipeEncoding );
		}
		else if( s_OutTextWriter is null )
		{
			s_OutTextWriter = CreateRedirectedWriter( GetStdHandle( StdOutputHandle ), new UTF8Encoding( false ) );
		}

		if( errRedirected )
		{
			SetStdHandle( StdErrorHandle, errHandle );
			s_ErrTextWriter = CreateRedirectedWriter( errHandle, pipeEncoding );
		}
		else if( s_ErrTextWriter is null )
		{
			s_ErrTextWriter = CreateRedirectedWriter( GetStdHandle( StdErrorHandle ), new UTF8Encoding( false ) );
		}

		BindTextWriters();
	}

	private static uint GetHandleFileType( IntPtr handle )
	{
		return handle != IntPtr.Zero && handle != new IntPtr( -1 ) ? GetFileType( handle ) : 0;
	}

	private static IntPtr DuplicateStandardHandle( IntPtr handle, IntPtr fallback )
	{
		if( handle == IntPtr.Zero || handle == new IntPtr( -1 ) )
			return IntPtr.Zero;

		if( DuplicateHandle( GetCurrentProcess(), handle, GetCurrentProcess(), out IntPtr duplicate, 0, false, DuplicateSameAccess ) && duplicate != IntPtr.Zero )
			return duplicate;

		return fallback;
	}

	private static void BindTextWriters()
	{
		try
		{
			if( s_OutTextWriter is not null )
				Console.SetOut( s_OutTextWriter );
			if( s_ErrTextWriter is not null )
				Console.SetError( s_ErrTextWriter );
		}
		catch( Exception e ) when( e is IOException or ObjectDisposedException )
		{
		}
	}

	public static void WriteLine( string line, LogLevel level )
	{
		bool isError = level is LogLevel.Critical or LogLevel.Error or LogLevel.Warning or LogLevel.Failed;

		lock( s_Lock )
		{
			try
			{
				if( OperatingSystem.IsWindows() )
				{
					IntPtr consoleHandle = isError ? s_StdErrConsole : s_StdOutConsole;
					if( consoleHandle != IntPtr.Zero )
					{
						WriteToConsole( consoleHandle, line, LogLevelColors.GetConsoleColor( level ) );
						return;
					}
				}

				TextWriter? writer = isError ? s_ErrTextWriter : s_OutTextWriter;
				if( writer is not null )
				{
					writer.WriteLine( line );
					return;
				}

				if( isError )
					Console.Error.WriteLine( line );
				else
					Console.Out.WriteLine( line );
			}
			catch( Exception e ) when( e is IOException or ObjectDisposedException )
			{
			}
		}
	}

	public static void Flush()
	{
		lock( s_Lock )
		{
			try { s_OutTextWriter?.Flush(); } catch( Exception e ) when( e is IOException or ObjectDisposedException ) { }
			try { s_ErrTextWriter?.Flush(); } catch( Exception e ) when( e is IOException or ObjectDisposedException ) { }
			try { Console.Out.Flush(); } catch( Exception e ) when( e is IOException or ObjectDisposedException ) { }
			try { Console.Error.Flush(); } catch( Exception e ) when( e is IOException or ObjectDisposedException ) { }
		}
	}

	private static void WriteToConsole( IntPtr handle, string line, ConsoleColor color )
	{
		string text = line + "\r\n";
		bool restoreAttributes = false;
		ushort savedAttributes = 0;

		try
		{
			if( GetConsoleScreenBufferInfo( handle, out ConsoleScreenBufferInfo info ) )
			{
				savedAttributes = info.wAttributes;
				// Preserve background attribute bits; ConsoleColor values match Win32 foreground bits 0..3.
				ushort attributes = (ushort)( ( savedAttributes & 0xFFF0 ) | ( (int)color & 0x0F ) );
				restoreAttributes = SetConsoleTextAttribute( handle, attributes );
			}

			uint offset = 0;
			uint total = (uint)text.Length;

			while( offset < total )
			{
				if( !WriteConsoleW( handle, text.Substring( (int)offset ), total - offset, out uint written, IntPtr.Zero ) || written == 0 )
					break;

				offset += written;
			}
		}
		finally
		{
			if( restoreAttributes )
			{
				try { SetConsoleTextAttribute( handle, savedAttributes ); } catch( Exception ) { }
			}
		}
	}

	private static TextWriter? CreateRedirectedWriter( IntPtr handle, Encoding pipeEncoding )
	{
		if( handle == IntPtr.Zero || handle == new IntPtr( -1 ) )
			return null;

		uint fileType = GetFileType( handle );
		if( fileType != FileTypePipe && fileType != FileTypeDisk )
			return null;

		try
		{
			// ownsHandle: false so GC/finalization never closes the process's standard handle.
			var safeHandle = new SafeFileHandle( handle, ownsHandle: false );
			var stream = new FileStream( safeHandle, FileAccess.Write, bufferSize: 4096, isAsync: false );
			Encoding encoding = fileType == FileTypeDisk ? new UTF8Encoding( false ) : pipeEncoding;
			StreamWriter writer = new StreamWriter( stream, encoding, bufferSize: 4096 ) { AutoFlush = true };
			return TextWriter.Synchronized( writer );
		}
		catch( Exception e ) when( e is IOException or UnauthorizedAccessException or ArgumentException )
		{
			return null;
		}
	}

	private static Encoding ResolvePipeEncoding()
	{
		int cp = TryGetShellConsoleCodePage();

		if( cp == 0 || cp == Utf8CodePage )
			return new UTF8Encoding( false );

		try
		{
			Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
			return Encoding.GetEncoding( cp, new BestFitEncoderFallback(), DecoderFallback.ReplacementFallback );
		}
		catch( Exception e ) when( e is NotSupportedException or ArgumentException )
		{
			return new UTF8Encoding( false );
		}
	}

	private static int TryGetShellConsoleCodePage()
	{
		try
		{
			if( GetConsoleWindow() != IntPtr.Zero )
				return (int)GetConsoleOutputCP();

			int parentPid = GetParentProcessId();
			if( parentPid <= 0 )
				return 0;

			string? parentName;
			using( Process? parent = Process.GetProcessById( parentPid ) )
			{
				parentName = parent?.ProcessName.ToLowerInvariant();
			}

			// PowerShell and cmd decode native pipe output with the console output code page.
			// Other parents (python, bash, IDE runners) expect UTF-8 on pipes.
			if( parentName is not ( "powershell" or "pwsh" or "cmd" ) )
				return 0;

			// Temporarily attach to the shell's existing console only to read its output code page.
			// No window is created and FreeConsole restores our console-less state.
			if( AttachConsole( parentPid ) )
			{
				try
				{
					return (int)GetConsoleOutputCP();
				}
				finally
				{
					FreeConsole();
				}
			}
		}
		catch( Exception )
		{
		}

		return 0;
	}

	private static int GetParentProcessId()
	{
		try
		{
			using Process current = Process.GetCurrentProcess();
			var info = new ProcessBasicInformation();
			int status = NtQueryInformationProcess(
				current.Handle,
				0,
				ref info,
				Marshal.SizeOf<ProcessBasicInformation>(),
				out _
			);

			if( status != 0 )
				return 0;

			return info.InheritedFromUniqueProcessId.ToInt32();
		}
		catch( Exception )
		{
			return 0;
		}
	}

	/// <summary>
	/// When a code page cannot represent a character (e.g. Turkish 'ı' or 'İ' in CP850)
	/// /// Strip diacritics instead of emitting '?'. Characters the code page supports are never sent to this fallback.
	/// </summary>
	private sealed class BestFitEncoderFallback : EncoderFallback
	{
		public override int MaxCharCount => 1;
		public override EncoderFallbackBuffer CreateFallbackBuffer() => new Buffer();

		private sealed class Buffer : EncoderFallbackBuffer
		{
			private string? m_Replacement;
			private int m_Position;

			public override bool Fallback( char charUnknown, int index )
			{
				m_Replacement = BestFitChar( charUnknown ).ToString();
				m_Position = 0;
				return true;
			}

			public override bool Fallback( char charUnknownHigh, char charUnknownLow, int index )
			{
				m_Replacement = "?";
				m_Position = 0;
				return true;
			}

			public override char GetNextChar()
			{
				if( m_Replacement is null || m_Position >= m_Replacement.Length )
					return '\0';

				return m_Replacement[ m_Position++ ];
			}

			public override bool MovePrevious()
			{
				if( m_Position <= 0 )
					return false;

				m_Position--;
				return true;
			}

			public override int Remaining => ( m_Replacement?.Length ?? 0 ) - m_Position;

			public override void Reset()
			{
				m_Replacement = null;
				m_Position = 0;
			}

			private static char BestFitChar( char c )
			{
				// Non-decomposing Latin letters that have an obvious ASCII base.
				switch( c )
				{
					case 'ı': return 'i';
					case 'İ': return 'I';
					case 'ø': case 'Ø': return c == 'ø' ? 'o' : 'O';
					case 'ł': case 'Ł': return c == 'ł' ? 'l' : 'L';
					case 'đ': case 'Đ': return c == 'đ' ? 'd' : 'D';
				}

				string decomposed = c.ToString().Normalize( NormalizationForm.FormD );
				foreach( char d in decomposed )
				{
					if( d is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' )
						return d;
				}

				return '?';
			}
		}
	}

	[StructLayout( LayoutKind.Sequential )]
	private struct Coord
	{
		public short X;
		public short Y;
	}

	[StructLayout( LayoutKind.Sequential )]
	private struct SmallRect
	{
		public short Left;
		public short Top;
		public short Right;
		public short Bottom;
	}

	[StructLayout( LayoutKind.Sequential )]
	private struct ConsoleScreenBufferInfo
	{
		public Coord dwSize;
		public Coord dwCursorPosition;
		public ushort wAttributes;
		public SmallRect srWindow;
		public Coord dwMaximumWindowSize;
	}

	[StructLayout( LayoutKind.Sequential )]
	private struct ProcessBasicInformation
	{
		public IntPtr Reserved1;
		public IntPtr PebBaseAddress;
		public IntPtr Reserved2_0;
		public IntPtr Reserved2_1;
		public IntPtr UniqueProcessId;
		public IntPtr InheritedFromUniqueProcessId;
	}

	[DllImport( "kernel32.dll", SetLastError = true )]
	[return: MarshalAs( UnmanagedType.Bool )]
	private static extern bool AttachConsole( int dwProcessId );

	[DllImport( "kernel32.dll", SetLastError = true )]
	[return: MarshalAs( UnmanagedType.Bool )]
	private static extern bool FreeConsole();

	[DllImport( "kernel32.dll", SetLastError = true )]
	[return: MarshalAs( UnmanagedType.Bool )]
	private static extern bool AllocConsole();

	[DllImport( "kernel32.dll", SetLastError = true )]
	private static extern IntPtr GetStdHandle( int nStdHandle );

	[DllImport( "kernel32.dll" )]
	private static extern IntPtr GetCurrentProcess();

	[DllImport( "kernel32.dll", SetLastError = true )]
	[return: MarshalAs( UnmanagedType.Bool )]
	private static extern bool DuplicateHandle(
		IntPtr hSourceProcessHandle,
		IntPtr hSourceHandle,
		IntPtr hTargetProcessHandle,
		out IntPtr lpTargetHandle,
		uint dwDesiredAccess,
		[MarshalAs( UnmanagedType.Bool )] bool bInheritHandle,
		uint dwOptions
	);

	[DllImport( "kernel32.dll", SetLastError = true )]
	[return: MarshalAs( UnmanagedType.Bool )]
	private static extern bool SetStdHandle( int nStdHandle, IntPtr hHandle );

	[DllImport( "kernel32.dll", SetLastError = true )]
	private static extern uint GetFileType( IntPtr hFile );

	[DllImport( "kernel32.dll", SetLastError = true )]
	[return: MarshalAs( UnmanagedType.Bool )]
	private static extern bool GetConsoleMode( IntPtr hConsoleHandle, out uint lpMode );

	[DllImport( "kernel32.dll" )]
	private static extern IntPtr GetConsoleWindow();

	[DllImport( "kernel32.dll" )]
	private static extern uint GetConsoleOutputCP();

	[DllImport( "kernel32.dll", SetLastError = true )]
	[return: MarshalAs( UnmanagedType.Bool )]
	private static extern bool GetConsoleScreenBufferInfo( IntPtr hConsoleOutput, out ConsoleScreenBufferInfo lpConsoleScreenBufferInfo );

	[DllImport( "kernel32.dll", SetLastError = true )]
	[return: MarshalAs( UnmanagedType.Bool )]
	private static extern bool SetConsoleTextAttribute( IntPtr hConsoleOutput, ushort wAttributes );

	[DllImport( "kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true )]
	[return: MarshalAs( UnmanagedType.Bool )]
	private static extern bool WriteConsoleW(
		IntPtr hConsoleOutput,
		string lpBuffer,
		uint nNumberOfCharsToWrite,
		out uint lpNumberOfCharsWritten,
		IntPtr lpReserved
	);

	[DllImport( "ntdll.dll" )]
	private static extern int NtQueryInformationProcess(
		IntPtr processHandle,
		int processInformationClass,
		ref ProcessBasicInformation processInformation,
		int processInformationLength,
		out int returnLength
	);

	[DllImport( "kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true )]
	private static extern SafeFileHandle CreateFile(
		string lpFileName,
		uint dwDesiredAccess,
		uint dwShareMode,
		IntPtr lpSecurityAttributes,
		uint dwCreationDisposition,
		uint dwFlagsAndAttributes,
		IntPtr hTemplateFile
	);
}
