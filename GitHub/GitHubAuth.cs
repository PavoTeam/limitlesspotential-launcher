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
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Launcher.Diagnostics;

namespace Launcher.GitHub;

internal enum GitHubAuthState
{
	SignedOut,
	WaitingForUser,
	Completing,
	SignedIn
}

internal sealed class GitHubAuth : IDisposable
{
	private const string DeviceCodeEndpoint = "https://github.com/login/device/code";
	private const string TokenEndpoint = "https://github.com/login/oauth/access_token";
	private const string DeviceFlowGrantType = "urn:ietf:params:oauth:grant-type:device_code";

	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	private readonly HttpClient m_Http;
	private readonly GitHubTokenStore m_TokenStore;
	private readonly Sentences? m_Sentences;
	private readonly ConcurrentQueue<(string? Key, string Message, LogLevel Level, object?[]? Args)> m_Messages = new();

	private readonly object m_Lock = new();

	private CancellationTokenSource? m_LoginCancellation;
	private GitHubAuthState m_State;
	private GitHubUser? m_User;
	private string? m_Status;
	private string? m_Error;
	private string? m_DeviceCode;
	private string? m_UserCode;
	private string? m_VerificationUri;
	private bool m_RestoreStarted;
	private bool m_Disposed;

	public GitHubAuth( GitHubTokenStore tokenStore, Sentences? sentences = null )
	{
		m_TokenStore = tokenStore;
		m_Sentences = sentences;
		m_Http = new HttpClient
		{
			Timeout = TimeSpan.FromSeconds( 30 )
		};

		m_Http.DefaultRequestHeaders.UserAgent.ParseAdd( $"LimitlessPotentialLauncher/{g_ProjectInfo.Version}" );
		m_Http.DefaultRequestHeaders.Accept.ParseAdd( "application/json" );

		Api = new GitHubApiClient();
	}

	public GitHubApiClient Api { get; }

	public bool IsSignedIn
	{
		get
		{
			lock( m_Lock )
			{
				return m_State == GitHubAuthState.SignedIn;
			}
		}
	}

	public bool IsBusy
	{
		get
		{
			lock( m_Lock )
			{
				return m_State is GitHubAuthState.WaitingForUser or GitHubAuthState.Completing;
			}
		}
	}

	public string? Login
	{
		get
		{
			lock( m_Lock )
			{
				return m_User?.Login;
			}
		}
	}

	public string? DisplayName
	{
		get
		{
			lock( m_Lock )
			{
				return string.IsNullOrWhiteSpace( m_User?.Name ) ? m_User?.Login : m_User.Name;
			}
		}
	}

	public string? Status
	{
		get
		{
			lock( m_Lock )
			{
				return m_Status;
			}
		}
	}

	public string? DeviceCode
	{
		get
		{
			lock( m_Lock )
			{
				return m_DeviceCode;
			}
		}
	}

	public string? UserCode
	{
		get
		{
			lock( m_Lock )
			{
				return m_UserCode;
			}
		}
	}

	public string? VerificationUri
	{
		get
		{
			lock( m_Lock )
			{
				return m_VerificationUri;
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

	public void RestoreSession()
	{
		lock( m_Lock )
		{
			if( m_RestoreStarted )
			{
				return;
			}

			m_RestoreStarted = true;
		}

		_ = Task.Run( RestoreSessionAsync );
	}

	public void BeginSignIn()
	{
		CancellationTokenSource cancellation;
		CancellationTokenSource? previousCancellation;

		lock( m_Lock )
		{
			if( m_State == GitHubAuthState.SignedIn || m_State is GitHubAuthState.WaitingForUser or GitHubAuthState.Completing )
			{
				return;
			}

			previousCancellation = m_LoginCancellation;
			cancellation = new CancellationTokenSource();
			m_LoginCancellation = cancellation;
			m_State = GitHubAuthState.WaitingForUser;
			m_Status = T( "auth.requesting_code", "Requesting a GitHub device code..." );
			m_Error = null;
			m_DeviceCode = null;
			m_UserCode = null;
			m_VerificationUri = null;
		}

		previousCancellation?.Cancel();
		_ = Task.Run( () => SignInAsync( cancellation ) );
	}

	public void CancelSignIn()
	{
		CancellationTokenSource? cancellation;

		lock( m_Lock )
		{
			cancellation = m_LoginCancellation;

			if( m_State is not (GitHubAuthState.WaitingForUser or GitHubAuthState.Completing) )
			{
				return;
			}

			m_State = GitHubAuthState.SignedOut;
			m_Status = null;
			m_Error = null;
			m_DeviceCode = null;
			m_UserCode = null;
			m_VerificationUri = null;
		}

		Api.SetToken( null );
		cancellation?.Cancel();
		Enqueue( "auth.signin_cancelled", "GitHub sign-in cancelled.", LogLevel.Warning );
	}

	public void SignOut()
	{
		CancellationTokenSource? cancellation;

		lock( m_Lock )
		{
			cancellation = m_LoginCancellation;
			m_LoginCancellation = null;
			m_State = GitHubAuthState.SignedOut;
			m_User = null;
			m_Status = null;
			m_Error = null;
			m_DeviceCode = null;
			m_UserCode = null;
			m_VerificationUri = null;
		}

		cancellation?.Cancel();
		Api.SetToken( null );
		m_TokenStore.Delete();
		Enqueue( "auth.signed_out", "Signed out of GitHub.", LogLevel.Info );
	}

	public void Dispose()
	{
		if( m_Disposed )
		{
			return;
		}

		m_Disposed = true;

		CancellationTokenSource? cancellation;

		lock( m_Lock )
		{
			cancellation = m_LoginCancellation;
			m_LoginCancellation = null;
		}

		cancellation?.Cancel();
		Api.Dispose();
		m_Http.Dispose();
	}

	private async Task RestoreSessionAsync()
	{
		string? token = m_TokenStore.Load();

		if( string.IsNullOrWhiteSpace( token ) )
		{
			return;
		}

		using GitHubApiClient api = new GitHubApiClient();
		api.SetToken( token );

		try
		{
			GitHubUser user = await api.GetCurrentUserAsync( CancellationToken.None );

			lock( m_Lock )
			{
				if( m_State != GitHubAuthState.SignedOut )
				{
					return;
				}

				Api.SetToken( token );
				m_State = GitHubAuthState.SignedIn;
				m_User = user;
				m_Status = T( "auth.signed_in_as", "Signed in as {0}.", user.Login );
				m_Error = null;
			}

			Enqueue( "auth.session_restored", "GitHub session restored as {0}.", LogLevel.Success, user.Login );
		}
		catch( GitHubApiException error ) when( error.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden )
		{
			m_TokenStore.Delete();
			Enqueue( "auth.session_expired", "The saved GitHub session expired. Log in again.", LogLevel.Warning );
		}
		catch( Exception error ) when( error is HttpRequestException or TaskCanceledException or JsonException or IOException )
		{
			Enqueue( "auth.session_verify_failed", "Could not verify the saved GitHub session. Check your connection.", LogLevel.Warning );
		}
	}

	private async Task SignInAsync( CancellationTokenSource cancellation )
	{
		CancellationToken cancellationToken = cancellation.Token;

		try
		{
			DeviceCodeResponse deviceCode = await RequestDeviceCodeAsync( cancellationToken );
			DateTimeOffset expiresAt = DateTimeOffset.UtcNow.AddSeconds( deviceCode.ExpiresIn );
			int intervalSeconds = Math.Max( deviceCode.Interval, 5 );

			lock( m_Lock )
			{
				m_DeviceCode = deviceCode.DeviceCode;
				m_UserCode = deviceCode.UserCode;
				m_VerificationUri = deviceCode.VerificationUri;
				m_Status = T( "github.waiting", "Waiting for GitHub authorization..." );
			}

			Enqueue( "auth.signin_instructions", "To sign in, open {0} and enter the code {1}.", LogLevel.Info, deviceCode.VerificationUri, deviceCode.UserCode );

			while( true )
			{
				cancellationToken.ThrowIfCancellationRequested();

				TimeSpan remaining = expiresAt - DateTimeOffset.UtcNow;

				if( remaining <= TimeSpan.Zero )
				{
					Fail( T( "auth.code_expired", "The GitHub device code expired. Try again." ) );
					return;
				}

				TimeSpan delay = TimeSpan.FromSeconds( intervalSeconds );

				if( delay > remaining )
				{
					delay = remaining;
				}

				await Task.Delay( delay, cancellationToken );

				TokenResponse token = await RequestTokenAsync( deviceCode.DeviceCode!, cancellationToken );

				if( !string.IsNullOrEmpty( token.Error ) )
				{
					switch( token.Error )
					{
						case "authorization_pending":
							continue;

						case "slow_down":
							intervalSeconds += 5;
							continue;

						case "access_denied":
							Fail( T( "auth.denied", "GitHub sign-in was denied." ) );
							return;

						case "expired_token":
							Fail( T( "auth.code_expired", "The GitHub device code expired. Try again." ) );
							return;

						case "device_flow_disabled":
							Fail( T( "auth.device_flow_disabled", "Device Flow is disabled for this GitHub OAuth App." ) );
							return;

						case "incorrect_client_credentials":
							Fail( T( "auth.invalid_client_id", "The configured GitHub OAuth Client ID is invalid." ) );
							return;

						default:
							Fail( token.ErrorDescription ?? token.Error );
							return;
					}
				}

				if( string.IsNullOrWhiteSpace( token.AccessToken ) )
				{
					Fail( T( "auth.no_token", "GitHub did not return an access token." ) );
					return;
				}

				lock( m_Lock )
				{
					m_State = GitHubAuthState.Completing;
					m_Status = T( "auth.finishing", "Finishing GitHub sign-in..." );
				}

				Api.SetToken( token.AccessToken );

				GitHubUser user = await Api.GetCurrentUserAsync( cancellationToken );

				try
				{
					m_TokenStore.Save( token.AccessToken );
				}
				catch( Exception error ) when( error is IOException or UnauthorizedAccessException or CryptographicException )
				{
					Enqueue( "auth.token_save_failed", "Signed in, but the token could not be saved: {0}", LogLevel.Warning, error.Message );
				}

				lock( m_Lock )
				{
					m_State = GitHubAuthState.SignedIn;
					m_User = user;
					m_Status = T( "auth.signed_in_as", "Signed in as {0}.", user.Login );
					m_Error = null;
					m_DeviceCode = null;
					m_UserCode = null;
					m_VerificationUri = null;
				}

				Enqueue( "auth.signed_in", "Signed in to GitHub as {0}.", LogLevel.Success, user.Login );
				return;
			}
		}
		catch( OperationCanceledException ) when( cancellation.IsCancellationRequested )
		{
			Api.SetToken( null );

			lock( m_Lock )
			{
				m_State = GitHubAuthState.SignedOut;
				m_Status = null;
				m_DeviceCode = null;
				m_UserCode = null;
				m_VerificationUri = null;
			}
		}
		catch( OperationCanceledException )
		{
			Fail( T( "auth.timed_out", "GitHub sign-in timed out. Try again." ) );
		}
		catch( Exception error ) when( error is HttpRequestException or JsonException or GitHubApiException or IOException )
		{
			Fail( error.Message );
		}
		finally
		{
			lock( m_Lock )
			{
				if( ReferenceEquals( m_LoginCancellation, cancellation ) )
				{
					m_LoginCancellation = null;
				}
			}

			cancellation.Dispose();
		}
	}

	private async Task<DeviceCodeResponse> RequestDeviceCodeAsync( CancellationToken cancellationToken )
	{
		using FormUrlEncodedContent content = new FormUrlEncodedContent(
			new Dictionary<string, string>
			{
				["client_id"] = "Ov23liDYZ6dpEyqB1uSi",
				["scope"] = "repo"
			}
		);

		using HttpResponseMessage response = await m_Http.PostAsync( DeviceCodeEndpoint, content, cancellationToken );
		string body = await response.Content.ReadAsStringAsync( cancellationToken );

		if( !response.IsSuccessStatusCode )
		{
			throw new HttpRequestException( T( "github.device_code_request_failed", "GitHub device code request failed ({0} {1}): {2}", (int)response.StatusCode, response.ReasonPhrase, body ) );
		}

		DeviceCodeResponse? result = JsonSerializer.Deserialize<DeviceCodeResponse>( body, JsonOptions );

		if( result is null || string.IsNullOrWhiteSpace( result.DeviceCode ) || string.IsNullOrWhiteSpace( result.UserCode ) )
		{
			throw new JsonException( "GitHub returned an invalid device code response." );
		}

		return result;
	}

	private async Task<TokenResponse> RequestTokenAsync( string deviceCode, CancellationToken cancellationToken )
	{
		using FormUrlEncodedContent content = new FormUrlEncodedContent(
			new Dictionary<string, string>
			{
				[ "client_id" ] = "Ov23liDYZ6dpEyqB1uSi",
				[ "device_code" ] = deviceCode,
				[ "grant_type" ] = DeviceFlowGrantType
			}
		);

		using HttpResponseMessage response = await m_Http.PostAsync( TokenEndpoint, content, cancellationToken );
		string body = await response.Content.ReadAsStringAsync( cancellationToken );

		if( !response.IsSuccessStatusCode )
		{
			throw new HttpRequestException( T( "github.token_request_failed", "GitHub token request failed ({0} {1}): {2}", (int)response.StatusCode, response.ReasonPhrase, body ) );
		}

		TokenResponse? result = JsonSerializer.Deserialize<TokenResponse>( body, JsonOptions );

		return result ?? throw new JsonException( "GitHub returned an invalid token response." );
	}

	private void Fail( string message )
	{
		Api.SetToken( null );

		lock( m_Lock )
		{
			m_State = GitHubAuthState.SignedOut;
			m_Status = null;
			m_Error = message;
			m_DeviceCode = null;
			m_UserCode = null;
			m_VerificationUri = null;
		}

		Enqueue( message, LogLevel.Error );
	}

	private void Enqueue( string message, LogLevel level )
	{
		m_Messages.Enqueue( (null, message, level, null) );
	}

	private void Enqueue( string key, string fallback, LogLevel level, params object?[]? args )
	{
		m_Messages.Enqueue( (key, fallback, level, args) );
	}

	private string T( string key, string fallback, params object?[]? args )
	{
		return m_Sentences?.Get( key, fallback, args ) ?? Sentences.FormatFallback( fallback, args );
	}

	private sealed class DeviceCodeResponse
	{
		public DeviceCodeResponse()
		{
		}

		[JsonPropertyName( "device_code" )]
		public string? DeviceCode { get; set; }

		[JsonPropertyName( "user_code" )]
		public string? UserCode { get; set; }

		[JsonPropertyName( "verification_uri" )]
		public string? VerificationUri { get; set; }

		[JsonPropertyName( "expires_in" )]
		public int ExpiresIn { get; set; }

		[JsonPropertyName( "interval" )]
		public int Interval { get; set; }
	}

	private sealed class TokenResponse
	{
		public TokenResponse()
		{
		}

		[JsonPropertyName( "access_token" )]
		public string? AccessToken { get; set; }

		[JsonPropertyName( "token_type" )]
		public string? TokenType { get; set; }

		[JsonPropertyName( "scope" )]
		public string? Scope { get; set; }

		[JsonPropertyName( "error" )]
		public string? Error { get; set; }

		[JsonPropertyName( "error_description" )]
		public string? ErrorDescription { get; set; }
	}
}
