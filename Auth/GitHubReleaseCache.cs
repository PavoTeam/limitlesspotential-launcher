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
using System.Text.Json;
using System.Text.Json.Serialization;
using Launcher.Models;

namespace Launcher.Auth;

/// <summary>
/// Persists the last successful release list so the launcher can show it
/// immediately on the next start and only refresh on demand.
/// </summary>
internal sealed class GitHubReleaseCache
{
	private const int CurrentVersion = 1;
	private const string FolderName = "LimitlessPotentialLauncher";
	private const string FileName = "github-releases.bin";

	private static readonly byte[] Entropy =
		Encoding.UTF8.GetBytes( "LimitlessPotentialLauncher.GitHubReleases.v1" );

	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	private readonly string m_Path;

	public GitHubReleaseCache()
	{
		string directory = Path.Join(
			Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData ),
			FolderName );

		m_Path = Path.Join( directory, FileName );
	}

	public GitHubReleaseCacheEntry? Load( string repository )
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

			CacheFile? file = JsonSerializer.Deserialize<CacheFile>( data, JsonOptions );

			if( file is null ||
				file.Version != CurrentVersion ||
				!string.Equals( file.Repository, repository, StringComparison.OrdinalIgnoreCase ) )
			{
				return null;
			}

			return new GitHubReleaseCacheEntry( file.CheckedAt, file.Releases ?? Array.Empty<GitHubRelease>() );
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or PlatformNotSupportedException )
		{
			return null;
		}
	}

	public void Save( string repository, DateTimeOffset checkedAt, GitHubRelease[] releases )
	{
		try
		{
			string? directory = Path.GetDirectoryName( m_Path );

			if( directory is not null )
			{
				Directory.CreateDirectory( directory );
			}

			CacheFile file = new CacheFile
			{
				Version = CurrentVersion,
				Repository = repository,
				CheckedAt = checkedAt,
				Releases = releases
			};

			byte[] data = JsonSerializer.SerializeToUtf8Bytes( file, JsonOptions );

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
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or CryptographicException or PlatformNotSupportedException )
		{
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

	private sealed class CacheFile
	{
		[JsonPropertyName( "version" )]
		public int Version { get; set; }

		[JsonPropertyName( "repository" )]
		public string? Repository { get; set; }

		[JsonPropertyName( "checked_at" )]
		public DateTimeOffset CheckedAt { get; set; }

		[JsonPropertyName( "releases" )]
		public GitHubRelease[]? Releases { get; set; }
	}
}

internal sealed class GitHubReleaseCacheEntry
{
	public GitHubReleaseCacheEntry( DateTimeOffset checkedAt, GitHubRelease[] releases )
	{
		CheckedAt = checkedAt;
		Releases = releases;
	}

	public DateTimeOffset CheckedAt { get; }

	public GitHubRelease[] Releases { get; }
}
