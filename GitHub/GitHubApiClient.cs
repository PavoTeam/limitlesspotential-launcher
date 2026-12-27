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

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

using Launcher.Diagnostics;

namespace Launcher.GitHub;

internal sealed class GitHubApiClient : IDisposable
{
	private const string ApiBaseUrl = "https://api.github.com";

	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	private readonly HttpClient m_Http;
	private string? m_Token;

	public GitHubApiClient()
	{
		m_Http = new HttpClient
		{
			Timeout = TimeSpan.FromSeconds( 30 )
		};

		m_Http.DefaultRequestHeaders.UserAgent.ParseAdd( $"LimitlessPotentialLauncher/{g_ProjectInfo.Version}" );
		m_Http.DefaultRequestHeaders.Accept.ParseAdd( "application/vnd.github+json" );
		m_Http.DefaultRequestHeaders.Add( "X-GitHub-Api-Version", "2022-11-28" );
	}

	public bool IsAuthenticated => !string.IsNullOrEmpty( Volatile.Read( ref m_Token ) );

	public void SetToken( string? token )
	{
		Volatile.Write( ref m_Token, token );
	}

	public Task<GitHubUser> GetCurrentUserAsync( CancellationToken cancellationToken )
	{
		return GetAsync<GitHubUser>( "user", cancellationToken );
	}

	public Task<GitHubRepository> GetRepositoryAsync( string owner, string name, CancellationToken cancellationToken )
	{
		return GetAsync<GitHubRepository>(
			$"repos/{Uri.EscapeDataString( owner )}/{Uri.EscapeDataString( name )}",
			cancellationToken
		);
	}

	public Task<GitHubRepository[]> GetPrivateRepositoriesAsync( CancellationToken cancellationToken )
	{
		return GetAsync<GitHubRepository[]>(
			"user/repos?visibility=private&affiliation=owner,collaborator,organization_member&per_page=100",
			cancellationToken
		);
	}

	public async Task<GitHubReleaseResponse> GetReleasesAsync( string owner, string name, string? etag, string? lastModified, bool authenticate, CancellationToken cancellationToken )
	{
		using HttpRequestMessage request = CreateRequest(
			HttpMethod.Get,
			$"repos/{Uri.EscapeDataString( owner )}/{Uri.EscapeDataString( name )}/releases?per_page=100",
			authenticate
		);

		if( !string.IsNullOrWhiteSpace( etag ) )
		{
			request.Headers.TryAddWithoutValidation( "If-None-Match", etag );
		}

		if( !string.IsNullOrWhiteSpace( lastModified ) )
		{
			request.Headers.TryAddWithoutValidation( "If-Modified-Since", lastModified );
		}

		using HttpResponseMessage response = await m_Http.SendAsync(
			request,
			HttpCompletionOption.ResponseHeadersRead,
			cancellationToken
		);

		string? responseETag = response.Headers.ETag?.ToString();
		string? responseLastModified = response.Content.Headers.LastModified?.ToString( "R" );

		if( response.StatusCode == HttpStatusCode.NotModified )
		{
			return new GitHubReleaseResponse( true, Array.Empty<GitHubRelease>(), responseETag ?? etag, responseLastModified ?? lastModified );
		}

		await EnsureSuccessAsync( response, cancellationToken );

		await using Stream stream = await response.Content.ReadAsStreamAsync( cancellationToken );
		GitHubRelease[]? releases = await JsonSerializer.DeserializeAsync<GitHubRelease[]>( stream, JsonOptions, cancellationToken );

		return new GitHubReleaseResponse( false, releases ?? throw new GitHubApiException( response.StatusCode, "GitHub returned an empty release list." ), responseETag, responseLastModified );
	}

	public Task<GitHubTag[]> GetTagsAsync( string owner, string name, CancellationToken cancellationToken )
	{
		return GetAsync<GitHubTag[]>(
			$"repos/{Uri.EscapeDataString( owner )}/{Uri.EscapeDataString( name )}/tags?per_page=100",
			cancellationToken
		);
	}

	public async Task<string> GetFileTextAsync( string owner, string name, string path, CancellationToken cancellationToken )
	{
		string encodedPath = string.Join( "/", path.Split( '/', StringSplitOptions.RemoveEmptyEntries ).Select( Uri.EscapeDataString ) );

		using HttpRequestMessage request = CreateRequest(
			HttpMethod.Get,
			$"repos/{Uri.EscapeDataString( owner )}/{Uri.EscapeDataString( name )}/contents/{encodedPath}"
		);

		request.Headers.Accept.Clear();
		request.Headers.Accept.ParseAdd( "application/vnd.github.raw" );

		using HttpResponseMessage response = await m_Http.SendAsync(
			request,
			HttpCompletionOption.ResponseHeadersRead,
			cancellationToken
		);

		await EnsureSuccessAsync( response, cancellationToken );
		return await response.Content.ReadAsStringAsync( cancellationToken );
	}

	public async Task<T> GetAsync<T>( string path, CancellationToken cancellationToken )
	{
		using HttpRequestMessage request = CreateRequest( HttpMethod.Get, path );
		using HttpResponseMessage response = await m_Http.SendAsync(
			request,
			HttpCompletionOption.ResponseHeadersRead,
			cancellationToken
		);

		await EnsureSuccessAsync( response, cancellationToken );

		await using Stream stream = await response.Content.ReadAsStreamAsync( cancellationToken );
		T? result = await JsonSerializer.DeserializeAsync<T>( stream, JsonOptions, cancellationToken );

		return result ?? throw new GitHubApiException(
			response.StatusCode,
			"GitHub returned an empty response body."
		);
	}

	public async Task DownloadAsync( string url, Stream destination, bool authenticate, CancellationToken cancellationToken )
	{
		using HttpRequestMessage request = CreateRequest( HttpMethod.Get, url, authenticate );
		request.Headers.Accept.Clear();
		request.Headers.Accept.ParseAdd( "application/octet-stream" );

		using HttpResponseMessage response = await m_Http.SendAsync(
			request,
			HttpCompletionOption.ResponseHeadersRead,
			cancellationToken
		);

		await EnsureSuccessAsync( response, cancellationToken );
		await response.Content.CopyToAsync( destination, cancellationToken );
	}

	public void Dispose()
	{
		m_Http.Dispose();
	}

	private HttpRequestMessage CreateRequest( HttpMethod method, string path, bool authenticate = true )
	{
		string url;

		if( path.StartsWith( "https://", StringComparison.OrdinalIgnoreCase ) )
		{
			if( !IsGitHubUrl( path ) )
			{
				throw new ArgumentException( "Only GitHub HTTPS URLs are allowed.", nameof( path ) );
			}

			url = path;
		}
		else
		{
			url = $"{ApiBaseUrl}/{path.TrimStart( '/' )}";
		}

		HttpRequestMessage request = new HttpRequestMessage( method, url );
		string? token = authenticate ? Volatile.Read( ref m_Token ) : null;

		if( !string.IsNullOrEmpty( token ) )
		{
			request.Headers.Authorization = new AuthenticationHeaderValue( "Bearer", token );
		}

		return request;
	}

	private static bool IsGitHubUrl( string url )
	{
		if( !Uri.TryCreate( url, UriKind.Absolute, out Uri? uri ) || uri.Scheme != Uri.UriSchemeHttps )
		{
			return false;
		}

		return ( uri.Host.Equals( "github.com", StringComparison.OrdinalIgnoreCase ) ||
			uri.Host.Equals( "api.github.com", StringComparison.OrdinalIgnoreCase ) ||
			uri.Host.Equals( "objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase ) ||
			uri.Host.EndsWith( ".githubusercontent.com", StringComparison.OrdinalIgnoreCase )
		);
	}

	private static async Task EnsureSuccessAsync( HttpResponseMessage response, CancellationToken cancellationToken )
	{
		if( response.IsSuccessStatusCode )
		{
			return;
		}

		string body = await response.Content.ReadAsStringAsync( cancellationToken );
		string details = body.Length == 0 ? string.Empty : $" {body.Trim()}";

		throw new GitHubApiException( response.StatusCode,
			Sentences.FormatFallback( "GitHub API returned {0} ({1}).{2}", (int)response.StatusCode, response.ReasonPhrase, details )
		);
	}
}

internal sealed class GitHubReleaseResponse
{
	public GitHubReleaseResponse( bool notModified, GitHubRelease[] releases, string? etag, string? lastModified )
	{
		NotModified = notModified;
		Releases = releases;
		ETag = etag;
		LastModified = lastModified;
	}

	public bool NotModified { get; }

	public GitHubRelease[] Releases { get; }

	public string? ETag { get; }

	public string? LastModified { get; }
}

internal sealed class GitHubApiException : Exception
{
	public GitHubApiException( HttpStatusCode statusCode, string message ) : base( message )
	{
		StatusCode = statusCode;
	}

	public HttpStatusCode StatusCode { get; }
}
