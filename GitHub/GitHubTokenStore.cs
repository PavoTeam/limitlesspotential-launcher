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

using System.Security.Cryptography;
using System.Text;

namespace Launcher.GitHub;

internal sealed class GitHubTokenStore
{
	private const string FolderName = "LimitlessPotentialLauncher";
	private const string FileName = "github-token.bin";

	private static readonly byte[] Entropy = Encoding.UTF8.GetBytes( "LimitlessPotentialLauncher.GitHubToken.v1" );

	private readonly string m_Path;

	public GitHubTokenStore()
	{
		string directory = Path.Join(
			Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData ),
			FolderName
		);

		m_Path = Path.Join( directory, FileName );
	}

	public string? Load()
	{
		try
		{
			if( !File.Exists( m_Path ) )
			{
				return null;
			}

			byte[] data = File.ReadAllBytes( m_Path );

			if( OperatingSystem.IsWindows() )
			{
				data = ProtectedData.Unprotect( data, Entropy, DataProtectionScope.CurrentUser );
			}

			string token = Encoding.UTF8.GetString( data ).Trim();

			return token.Length == 0 ? null : token;
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or CryptographicException or PlatformNotSupportedException )
		{
			return null;
		}
	}

	public void Save( string token )
	{
		string? directory = Path.GetDirectoryName( m_Path );

		if( directory is not null )
		{
			Directory.CreateDirectory( directory );
		}

		byte[] data = Encoding.UTF8.GetBytes( token );

		if( OperatingSystem.IsWindows() )
		{
			data = ProtectedData.Protect( data, Entropy, DataProtectionScope.CurrentUser );
		}

		File.WriteAllBytes( m_Path, data );

		if( !OperatingSystem.IsWindows() )
		{
			try
			{
				File.SetUnixFileMode( m_Path, UnixFileMode.UserRead | UnixFileMode.UserWrite );
			}
			catch( PlatformNotSupportedException )
			{
			}
		}
	}

	public void Delete()
	{
		try
		{
			if( File.Exists( m_Path ) )
			{
				File.Delete( m_Path );
			}
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException )
		{
		}
	}
}
