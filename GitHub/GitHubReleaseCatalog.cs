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

namespace Launcher.GitHub;

/// <summary>
/// Aggregates public release repositories and the internal SDK repository.
/// Public repositories are read anonymously.
/// The internal repository is only shown after a successful authenticated request.
/// so a user without read access never sees cached internal releases.
/// </summary>
internal sealed class GitHubReleaseCatalog
{
	private readonly GitHubAuth m_Auth;
	private static Sentences? s_Sentences;
	private readonly GitHubReleaseCache m_Cache = new();
	private readonly ConcurrentQueue<(string? Key, string Message, LogLevel Level, object?[]? Args)> m_Messages = new();
	private readonly object m_Lock = new();

	private readonly List<SourceState> m_States = new();

	private CancellationTokenSource? m_Cancellation;
	private ReleaseEntry[] m_Releases = Array.Empty<ReleaseEntry>();
	private bool m_Loading;
	private bool m_Loaded;
	private bool m_FromCache;
	private bool m_RefreshPending;
	private string? m_Error;
	private DateTimeOffset? m_LastChecked;
	private bool m_InternalVerified;
	private bool m_InternalAccessDenied;

	public GitHubReleaseCatalog( GitHubAuth auth, Sentences? sentences = null )
	{
		m_Auth = auth;
		s_Sentences = sentences;

		foreach( ReleaseRepository repository in ReleaseCatalogOptions.Repositories )
		{
			m_States.Add( new SourceState( repository ) );
		}

		LoadCache();
	}

	public IReadOnlyList<ReleaseEntry> Releases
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

	public bool InternalVerified
	{
		get
		{
			lock( m_Lock )
			{
				return m_InternalVerified;
			}
		}
	}

	public bool InternalAccessDenied
	{
		get
		{
			lock( m_Lock )
			{
				return m_InternalAccessDenied;
			}
		}
	}

	public IReadOnlyList<ReleaseRepositoryStatus> GetRepositoryStatuses()
	{
		lock( m_Lock )
		{
			return m_States
				.Select( state => new ReleaseRepositoryStatus(
					state.Repository,
					state.Releases,
					state.Loading,
					state.Loaded,
					state.FromCache,
					state.AccessDenied,
					state.Error,
					state.LastChecked )
				)
			.ToArray();
		}
	}

	public IReadOnlyList<ReleaseEntry> GetReleases( string packageName )
	{
		lock( m_Lock )
		{
			return m_Releases
				.Where( entry => string.Equals( entry.PackageName, packageName, StringComparison.OrdinalIgnoreCase ) )
				.OrderByDescending( entry => entry.Version, VersionComparer.Instance )
				.ThenBy( entry => entry.IsInternal )
			.ToArray();
		}
	}

	public void LoadCache()
	{
		IReadOnlyDictionary<string, GitHubReleaseCacheEntry> entries = m_Cache.LoadAll();

		lock( m_Lock )
		{
			foreach( SourceState state in m_States )
			{
				if( !entries.TryGetValue( state.Repository.FullName, out GitHubReleaseCacheEntry? entry ) )
					continue;

				state.Cached = entry;

				// Internal data is only displayed after a successful authenticated request in the current session.
				if( state.Repository.IsInternal )
					continue;

				state.Releases = BuildEntries( state.Repository, entry.Releases );
				state.Loaded = true;
				state.FromCache = true;
				state.LastChecked = entry.CheckedAt;
			}

			RecomputeLocked();
		}
	}

	public void Refresh()
	{
		CancellationTokenSource cancellation;
		CancellationTokenSource? previousCancellation;
		SourceState[] selected;

		lock( m_Lock )
		{
			if( m_Loading )
			{
				m_RefreshPending = true;
				return;
			}

			bool signedIn = m_Auth.IsSignedIn;

			foreach( SourceState state in m_States )
			{
				if( state.Repository.IsInternal && !signedIn )
				{
					ResetInternalLocked( state );
				}
			}

			selected = m_States
				.Where( state => !state.Repository.IsInternal || signedIn )
				.ToArray();

			if( selected.Length == 0 )
			{
				RecomputeLocked();
				return;
			}

			previousCancellation = m_Cancellation;
			cancellation = new CancellationTokenSource();
			m_Cancellation = cancellation;

			foreach( SourceState state in selected )
			{
				state.Loading = true;
				state.Error = null;
			}

			RecomputeLocked();
		}

		previousCancellation?.Cancel();
		_ = Task.Run( () => LoadAsync( selected, cancellation ) );
	}

	public void ClearInternal()
	{
		lock( m_Lock )
		{
			foreach( SourceState state in m_States )
			{
				if( state.Repository.IsInternal )
				{
					ResetInternalLocked( state );
				}
			}

			m_InternalVerified = false;
			m_InternalAccessDenied = false;
			RecomputeLocked();
		}
	}

	public void Clear()
	{
		CancellationTokenSource? cancellation;

		lock( m_Lock )
		{
			cancellation = m_Cancellation;
			m_Cancellation = null;
			m_RefreshPending = false;

			foreach( SourceState state in m_States )
			{
				state.Cached = null;
				state.Releases = Array.Empty<ReleaseEntry>();
				state.Loading = false;
				state.Loaded = false;
				state.FromCache = false;
				state.AccessDenied = false;
				state.Error = null;
				state.LastChecked = null;
			}

			m_InternalVerified = false;
			m_InternalAccessDenied = false;
			RecomputeLocked();
		}

		cancellation?.Cancel();
	}

	public void DrainMessages( LauncherLog log )
	{
		while( m_Messages.TryDequeue( out (string? Key, string Message, LogLevel Level, object?[]? Args) message ) )
		{
			if( message.Key is not null )
			{
				log.AddLocalized( message.Key, message.Message, message.Level, message.Args );
			}
			else
			{
				log.Add( message.Message, message.Level );
			}
		}
	}

	private async Task LoadAsync( SourceState[] selected, CancellationTokenSource cancellation )
	{
		SourceLoadResult[] results = await Task.WhenAll( selected.Select( state => LoadSourceAsync( state, cancellation.Token ) ) );
		Dictionary<string, GitHubReleaseCacheEntry>? cacheSnapshot = null;

		lock( m_Lock )
		{
			if( !ReferenceEquals( m_Cancellation, cancellation ) )
			{
				return;
			}

			foreach( SourceLoadResult result in results )
			{
				SourceState state = result.State;
				state.Loading = false;

				// Signing out while the internal repository is loading must not leave its releases visible for the next session.
				if( state.Repository.IsInternal && !m_Auth.IsSignedIn )
				{
					ResetInternalLocked( state );
					continue;
				}

				if( result.Error is not null )
				{
					state.Error = result.Error;

					if( result.AccessDenied && state.Repository.IsInternal )
					{
						state.AccessDenied = true;
						state.Releases = Array.Empty<ReleaseEntry>();
						state.Loaded = false;
						m_InternalAccessDenied = true;
						m_InternalVerified = true;
					}

					continue;
				}

				state.Releases = result.Releases;
				state.Loaded = true;
				state.FromCache = result.FromCache;
				state.AccessDenied = false;
				state.Error = null;
				state.LastChecked = result.CheckedAt;
				state.Cached = new GitHubReleaseCacheEntry(
					result.CheckedAt,
					result.ETag,
					result.LastModified,
					result.RawReleases
				);

				if( state.Repository.IsInternal )
				{
					m_InternalVerified = true;
					m_InternalAccessDenied = false;
				}
			}

			RecomputeLocked();
			cacheSnapshot = m_States
				.Where( state => state.Cached is not null )
				.ToDictionary(
					state => state.Repository.FullName,
					state => state.Cached!,
					StringComparer.OrdinalIgnoreCase
				);
		}

		if( cacheSnapshot is not null && cacheSnapshot.Count > 0 )
		{
			m_Cache.SaveAll( cacheSnapshot );
		}

		foreach( SourceLoadResult result in results )
		{
			if( result.Error is { } error )
			{
				Enqueue( error, result.AccessDenied ? LogLevel.Warning : LogLevel.Error );
			}
			else
			{
				string mode = s_Sentences?.Get( result.FromCache ? "releases.cached_mode" : "releases.fetched_mode", result.FromCache ? "not modified; using cached" : "fetched" ) ?? ( result.FromCache ? "not modified; using cached" : "fetched" );
				Enqueue( "releases.fetched", "{0} {1} release(s) from {2}.", LogLevel.Success, mode, result.Releases.Length, result.State.Repository.FullName );
			}
		}

		bool rerun = false;

		lock( m_Lock )
		{
			if( ReferenceEquals( m_Cancellation, cancellation ) )
			{
				m_Cancellation = null;
			}

			rerun = m_RefreshPending;
			m_RefreshPending = false;
		}

		cancellation.Dispose();

		if( rerun )
		{
			Refresh();
		}
	}

	private async Task<SourceLoadResult> LoadSourceAsync( SourceState state, CancellationToken cancellationToken )
	{
		GitHubReleaseCacheEntry? cached = state.Cached;

		try
		{
			GitHubReleaseResponse response = await m_Auth.Api.GetReleasesAsync(
				state.Repository.Owner,
				state.Repository.Name,
				cached?.ETag,
				cached?.LastModified,
				state.Repository.IsInternal,
				cancellationToken
			);

			DateTimeOffset checkedAt = DateTimeOffset.Now;

			if( response.NotModified )
			{
				if( cached is null )
				{
					return SourceLoadResult.Failure( state, ( s_Sentences?.Get( "releases.no_cached_list", "{0} returned not modified but no cached release list exists.", state.Repository.FullName ) ) ?? $"{state.Repository.FullName} returned not modified but no cached release list exists.", false );
				}

				return SourceLoadResult.Success(
					state,
					BuildEntries(state.Repository, cached.Releases),
					cached.Releases,
					true,
					checkedAt,
					response.ETag ?? cached.ETag,
					response.LastModified ?? cached.LastModified
				);
			}

			return SourceLoadResult.Success(
				state,
				BuildEntries( state.Repository, response.Releases ),
				response.Releases,
				false,
				checkedAt,
				response.ETag,
				response.LastModified
			);
		}
		catch( OperationCanceledException ) when( cancellationToken.IsCancellationRequested )
		{
			return SourceLoadResult.Failure( state, "The release request was cancelled.", false );
		}
		catch( OperationCanceledException )
		{
			return SourceLoadResult.Failure( state, "The release request timed out. Try again.", false );
		}
		catch( GitHubApiException error )
		{
			bool accessDenied = error.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden;

			if( state.Repository.IsInternal && accessDenied )
			{
				return SourceLoadResult.Failure( state, ( s_Sentences?.Get( "releases.internal_no_access", "This account cannot read internal releases from {0}.", state.Repository.FullName ) ) ?? $"This account cannot read internal releases from {state.Repository.FullName}.", true );
			}

			return SourceLoadResult.Failure( state, DescribeError( state.Repository, error ), accessDenied );
		}
		catch( Exception error ) when( error is HttpRequestException or JsonException or IOException )
		{
			return SourceLoadResult.Failure( state, error.Message, false );
		}
	}

	private static ReleaseEntry[] BuildEntries( ReleaseRepository repository, IEnumerable<GitHubRelease> releases )
	{
		List<ReleaseEntry> entries = new();

		foreach( GitHubRelease release in releases )
		{
			if( release.Draft )
				continue;

			if( !ReleaseCatalogOptions.TryParseTag( repository, release.TagName, out string packageName, out int[] version ) )
				continue;

			entries.Add( new ReleaseEntry( repository, packageName, version, release ) );
		}

		return entries
			.OrderBy( entry => entry.PackageName, StringComparer.OrdinalIgnoreCase )
			.ThenByDescending( entry => entry.Version, VersionComparer.Instance )
			.ThenByDescending( entry => entry.Release.PublishedAt )
		.ToArray();
	}

	private void ResetInternalLocked( SourceState state )
	{
		state.Releases = Array.Empty<ReleaseEntry>();
		state.Loading = false;
		state.Loaded = false;
		state.FromCache = false;
		state.AccessDenied = false;
		state.Error = null;
		state.LastChecked = null;
	}

	private void RecomputeLocked()
	{
		List<ReleaseEntry> releases = new();
		bool signedIn = m_Auth.IsSignedIn;

		foreach( SourceState state in m_States )
		{
			if( !state.Loaded || ( state.Repository.IsInternal && !signedIn ) )
				continue;

			releases.AddRange( state.Releases );
		}

		m_Releases = releases
			.OrderBy( entry => entry.PackageName, StringComparer.OrdinalIgnoreCase )
			.ThenByDescending( entry => entry.Version, VersionComparer.Instance )
			.ThenBy( entry => entry.IsInternal )
		.ToArray();

		m_Loading = m_States.Any( state => state.Loading );
		m_Loaded = m_States.Any( state => !state.Repository.IsInternal && state.Loaded );
		m_FromCache = m_States.Any( state => state.Loaded && state.FromCache );
		m_Error = m_States
			.Select( state => state.Error )
		.FirstOrDefault( error => !string.IsNullOrWhiteSpace( error ) );

		m_LastChecked = m_States
			.Where( state => state.LastChecked is not null )
			.Select( state => state.LastChecked )
		.Max();
	}

	private static string DescribeError( ReleaseRepository repository, GitHubApiException error )
	{
		return error.StatusCode switch
		{
			HttpStatusCode.Unauthorized => "The GitHub session expired. Log in again.",
			HttpStatusCode.Forbidden => s_Sentences?.Get( "releases.http_forbidden", "GitHub denied access to {0}.", repository.FullName ) ?? $"GitHub denied access to {repository.FullName}.",
			HttpStatusCode.NotFound => s_Sentences?.Get( "releases.http_not_found", "Could not access {0}. It may not exist or this account may not have read access.", repository.FullName ) ?? $"Could not access {repository.FullName}. It may not exist or this account may not have read access.",
			_ => error.Message
		};
	}

	private void Enqueue( string message, LogLevel level )
	{
		m_Messages.Enqueue( (null, message, level, null) );
	}

	private void Enqueue( string key, string fallback, LogLevel level, params object?[]? args )
	{
		m_Messages.Enqueue( (key, fallback, level, args) );
	}

	private sealed class SourceState
	{
		public SourceState( ReleaseRepository repository )
		{
			Repository = repository;
		}

		public ReleaseRepository Repository { get; }

		public GitHubReleaseCacheEntry? Cached { get; set; }

		public ReleaseEntry[] Releases { get; set; } = Array.Empty<ReleaseEntry>();

		public bool Loading { get; set; }

		public bool Loaded { get; set; }

		public bool FromCache { get; set; }

		public bool AccessDenied { get; set; }

		public string? Error { get; set; }

		public DateTimeOffset? LastChecked { get; set; }
	}

	private sealed class SourceLoadResult
	{
		private SourceLoadResult( SourceState state, ReleaseEntry[] releases, GitHubRelease[] rawReleases, bool fromCache, DateTimeOffset checkedAt, string? etag, string? lastModified, string? error, bool accessDenied )
		{
			State = state;
			Releases = releases;
			RawReleases = rawReleases;
			FromCache = fromCache;
			CheckedAt = checkedAt;
			ETag = etag;
			LastModified = lastModified;
			Error = error;
			AccessDenied = accessDenied;
		}

		public SourceState State { get; }

		public ReleaseEntry[] Releases { get; }

		public GitHubRelease[] RawReleases { get; }

		public bool FromCache { get; }

		public DateTimeOffset CheckedAt { get; }

		public string? ETag { get; }

		public string? LastModified { get; }

		public string? Error { get; }

		public bool AccessDenied { get; }

		public static SourceLoadResult Success( SourceState state, ReleaseEntry[] releases, GitHubRelease[] rawReleases, bool fromCache, DateTimeOffset checkedAt, string? etag, string? lastModified )
		{
			return new SourceLoadResult( state, releases, rawReleases, fromCache, checkedAt, etag, lastModified, null, false );
		}

		public static SourceLoadResult Failure( SourceState state, string error, bool accessDenied )
		{
				return new SourceLoadResult( state, Array.Empty<ReleaseEntry>(), Array.Empty<GitHubRelease>(), false, DateTimeOffset.Now, null, null, error, accessDenied );
		}
	}
}

internal sealed class VersionComparer : IComparer<int[]>
{
	public static readonly VersionComparer Instance = new();

	public int Compare( int[]? left, int[]? right )
	{
		if( ReferenceEquals( left, right ) )
		{
			return 0;
		}

		if( left is null )
		{
			return -1;
		}

		if( right is null )
		{
			return 1;
		}

		int length = Math.Max( left.Length, right.Length );

		for( int index = 0; index < length; index++ )
		{
			int leftPart = index < left.Length ? left[index] : 0;
			int rightPart = index < right.Length ? right[index] : 0;

			if( leftPart != rightPart )
			{
				return leftPart.CompareTo( rightPart );
			}
		}

		return 0;
	}
}
