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

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Launcher.Diagnostics;
using Launcher.Models;

namespace Launcher.Auth;

internal sealed class GitHubReleaseCatalog
{
	private readonly GitHubAuth m_Auth;
	private readonly GitHubReleaseCache m_Cache = new();
	private readonly ConcurrentQueue<(string Message, LogLevel Level)> m_Messages = new();
	private readonly object m_Lock = new();

	private CancellationTokenSource? m_Cancellation;
	private GitHubRelease[] m_Releases = Array.Empty<GitHubRelease>();
	private bool m_Loading;
	private bool m_Loaded;
	private bool m_FromCache;
	private string? m_Error;
	private DateTimeOffset? m_LastChecked;

	public GitHubReleaseCatalog( GitHubAuth auth )
	{
		m_Auth = auth;
		LoadCache();
	}

	public IReadOnlyList<GitHubRelease> Releases
	{
		get
		{
			lock( m_Lock )
			{
				return m_Releases;
			}
		}
	}

	public bool IsLoading
	{
		get
		{
			lock( m_Lock )
			{
				return m_Loading;
			}
		}
	}

	public bool Loaded
	{
		get
		{
			lock( m_Lock )
			{
				return m_Loaded;
			}
		}
	}

	public bool FromCache
	{
		get
		{
			lock( m_Lock )
			{
				return m_FromCache;
			}
		}
	}

	public string? Error
	{
		get
		{
			lock( m_Lock )
			{
				return m_Error;
			}
		}
	}

	public DateTimeOffset? LastChecked
	{
		get
		{
			lock( m_Lock )
			{
				return m_LastChecked;
			}
		}
	}

	public void LoadCache()
	{
		GitHubReleaseCacheEntry? entry = m_Cache.Load( GitHubRepositoryOptions.FullName );

		if( entry is null || entry.Releases.Length == 0 )
		{
			return;
		}

		GitHubRelease[] releases = ExcludeDrafts( entry.Releases );

		if( releases.Length == 0 )
		{
			return;
		}

		Array.Sort( releases, ( left, right ) => Nullable.Compare( right.PublishedAt, left.PublishedAt ) );

		lock( m_Lock )
		{
			if( m_Loaded || m_Loading )
			{
				return;
			}

			m_Releases = releases;
			m_Loaded = true;
			m_FromCache = true;
			m_LastChecked = entry.CheckedAt;
		}
	}

	public void Refresh()
	{
		if( !m_Auth.IsSignedIn )
		{
			SetUnsignedInError();
			return;
		}
		CancellationTokenSource cancellation;
		CancellationTokenSource? previousCancellation;

		lock( m_Lock )
		{
			if( m_Loading )
			{
				return;
			}

			previousCancellation = m_Cancellation;
			cancellation = new CancellationTokenSource();
			m_Cancellation = cancellation;
			m_Loading = true;
			m_Error = null;
		}

		previousCancellation?.Cancel();
		_ = Task.Run( () => LoadAsync( cancellation ) );
	}

	public void Clear()
	{
		CancellationTokenSource? cancellation;

		lock( m_Lock )
		{
			cancellation = m_Cancellation;
			m_Cancellation = null;
			m_Releases = Array.Empty<GitHubRelease>();
			m_Loading = false;
			m_Loaded = false;
			m_FromCache = false;
			m_Error = null;
			m_LastChecked = null;
		}

		cancellation?.Cancel();
	}

	public void DrainMessages( LauncherLog log )
	{
		while( m_Messages.TryDequeue( out (string Message, LogLevel Level) message ) )
		{
			log.Add( message.Message, message.Level );
		}
	}

	private async Task LoadAsync( CancellationTokenSource cancellation )
	{
		try
		{
			GitHubRelease[] releases = await m_Auth.Api.GetReleasesAsync(
				GitHubRepositoryOptions.Owner,
				GitHubRepositoryOptions.Name,
				cancellation.Token
			);

			releases = ExcludeDrafts( releases );
			Array.Sort( releases, ( left, right ) => Nullable.Compare( right.PublishedAt, left.PublishedAt ) );
			DateTimeOffset checkedAt = DateTimeOffset.Now;

			lock( m_Lock )
			{
				if( !ReferenceEquals( m_Cancellation, cancellation ) )
				{
					return;
				}

				m_Releases = releases;
				m_Loading = false;
				m_Loaded = true;
				m_FromCache = false;
				m_Error = null;
				m_LastChecked = checkedAt;
			}

			m_Cache.Save( GitHubRepositoryOptions.FullName, checkedAt, releases );

			Enqueue( $"Fetched {releases.Length} release(s) from {GitHubRepositoryOptions.FullName}.", LogLevel.Success );
		}
		catch( OperationCanceledException ) when( cancellation.IsCancellationRequested )
		{
			lock( m_Lock )
			{
				if( ReferenceEquals( m_Cancellation, cancellation ) )
				{
					m_Loading = false;
				}
			}
		}
		catch( OperationCanceledException )
		{
			SetError( cancellation, "The release request timed out. Try again." );
		}
		catch( GitHubApiException error )
		{
			SetError( cancellation, DescribeError( error ) );
		}
		catch( Exception error ) when( error is HttpRequestException or JsonException or IOException )
		{
			SetError( cancellation, error.Message );
		}
		finally
		{
			lock( m_Lock )
			{
				if( ReferenceEquals( m_Cancellation, cancellation ) )
				{
					m_Cancellation = null;
				}
			}

			cancellation.Dispose();
		}
	}

	private void SetError( CancellationTokenSource cancellation, string message )
	{
		bool applied;

		lock( m_Lock )
		{
			applied = ReferenceEquals( m_Cancellation, cancellation );

			if( applied )
			{
				m_Loading = false;
				m_Error = message;
			}
		}

		if( applied )
		{
			Enqueue( message, LogLevel.Error );
		}
	}

	private void SetUnsignedInError()
	{
		lock( m_Lock )
		{
			m_Error = "Log in with GitHub to fetch private releases.";
		}
	}

	private static string DescribeError( GitHubApiException error )
	{
		return error.StatusCode switch
		{
			HttpStatusCode.Unauthorized =>
				"The GitHub session expired. Log in again.",
			HttpStatusCode.Forbidden =>
				$"GitHub denied access to {GitHubRepositoryOptions.FullName}. Check the organization's OAuth App access restrictions.",
			HttpStatusCode.NotFound =>
				$"Could not access {GitHubRepositoryOptions.FullName}. Make sure your GitHub account has read access and that PavoTeam allows this OAuth App.",
			_ => error.Message
		};
	}

	private static GitHubRelease[] ExcludeDrafts( IEnumerable<GitHubRelease> releases )
	{
		return releases.Where( release => !release.Draft ).ToArray();
	}

	private void Enqueue( string message, LogLevel level )
	{
		m_Messages.Enqueue( (message, level) );
	}
}
