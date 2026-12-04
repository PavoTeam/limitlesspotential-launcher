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
/// Persists the last successful release list of every repository together with the ETag needed for conditional requests.
/// This keeps the launcher usable offline and lets a refresh return "not modified" without downloading the whole release list again.
/// </summary>
internal sealed class GitHubReleaseCache
{
	private const int CurrentVersion = 2;
	private const string FolderName = "LimitlessPotentialLauncher";
	private const string FileName = "github-releases.bin";

	private static readonly byte[] Entropy = Encoding.UTF8.GetBytes( "LimitlessPotentialLauncher.GitHubReleases.v2" );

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

	public IReadOnlyDictionary<string, GitHubReleaseCacheEntry> LoadAll()
	{
		try
		{
			if( !File.Exists( m_Path ) )
			{
				return new Dictionary<string, GitHubReleaseCacheEntry>( StringComparer.OrdinalIgnoreCase );
			}

			byte[] data = File.ReadAllBytes( m_Path );

			if( OperatingSystem.IsWindows() )
			{
				data = ProtectedData.Unprotect( data, Entropy, DataProtectionScope.CurrentUser );
			}

			CacheFile? file = JsonSerializer.Deserialize<CacheFile>( data, JsonOptions );

			if( file is null || file.Version != CurrentVersion || file.Sources is null )
			{
				return new Dictionary<string, GitHubReleaseCacheEntry>( StringComparer.OrdinalIgnoreCase );
			}

			Dictionary<string, GitHubReleaseCacheEntry> entries = new( StringComparer.OrdinalIgnoreCase );

			foreach( ( string repository, CacheSource source ) in file.Sources )
			{
				if( string.IsNullOrWhiteSpace( repository ) || source is null )
					continue;

				entries[repository] = new GitHubReleaseCacheEntry( source.CheckedAt, source.ETag, source.LastModified, source.Releases ?? Array.Empty<GitHubRelease>() );
			}

			return entries;
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or PlatformNotSupportedException )
		{
			return new Dictionary<string, GitHubReleaseCacheEntry>( StringComparer.OrdinalIgnoreCase );
		}
	}

	public void SaveAll( IReadOnlyDictionary<string, GitHubReleaseCacheEntry> entries )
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
				Sources = new Dictionary<string, CacheSource>( StringComparer.OrdinalIgnoreCase )
			};

			foreach( ( string repository, GitHubReleaseCacheEntry entry ) in entries )
			{
				file.Sources[repository] = new CacheSource
				{
					CheckedAt = entry.CheckedAt,
					ETag = entry.ETag,
					LastModified = entry.LastModified,
					Releases = entry.Releases
				};
			}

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

		[JsonPropertyName( "sources" )]
		public Dictionary<string, CacheSource>? Sources { get; set; }
	}

	private sealed class CacheSource
	{
		[JsonPropertyName( "checked_at" )]
		public DateTimeOffset CheckedAt { get; set; }

		[JsonPropertyName( "etag" )]
		public string? ETag { get; set; }

		[JsonPropertyName( "last_modified" )]
		public string? LastModified { get; set; }

		[JsonPropertyName( "releases" )]
		public GitHubRelease[]? Releases { get; set; }
	}
}

internal sealed class GitHubReleaseCacheEntry
{
	public GitHubReleaseCacheEntry( DateTimeOffset checkedAt, string? etag, string? lastModified, GitHubRelease[] releases )
	{
		CheckedAt = checkedAt;
		ETag = etag;
		LastModified = lastModified;
		Releases = releases;
	}

	public DateTimeOffset CheckedAt { get; }

	public string? ETag { get; }

	public string? LastModified { get; }

	public GitHubRelease[] Releases { get; }
}
