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

using ImGuiNET;
using Launcher.Auth;

namespace Launcher.UI;

internal sealed class GitHubLoginPanel
{
	private const string DeviceLoginUrl = "https://github.com/login/device";

	private readonly LauncherApp m_App;

	private string? m_LastUserCode;

	public GitHubLoginPanel( LauncherApp app )
	{
		m_App = app;
	}

	public void Draw()
	{
		GitHubAuth auth = m_App.GitHub;

		if( auth.IsSignedIn )
		{
			DrawSignedIn( auth );
		}
		else if( auth.IsBusy )
		{
			DrawSigningIn( auth );
		}
		else
		{
			DrawSignedOut( auth );
		}
	}

	private void DrawSignedIn( GitHubAuth auth )
	{
		string login = auth.Login ?? "unknown";
		string? displayName = auth.DisplayName;

		string label = string.IsNullOrWhiteSpace( displayName ) ? login : $"{displayName} ({login})";

		ImGui.TextUnformatted( "GitHub" );
		ImGui.SameLine();
		TextUtil.SelectableTextColored( $"Signed in as {label}.", Theme.SuccessColor );
		ImGui.SameLine();

		if( ImGui.Button( "Open profile##github" ) )
		{
			UrlLauncher.Open( m_App, $"https://github.com/{Uri.EscapeDataString( login )}" );
		}

		ImGui.SameLine();

		if( ImGui.Button( "Sign out##github" ) )
		{
			auth.SignOut();
			m_App.GitHubReleases.ClearInternal();
			m_App.Packages.Clear();
		}

		ImGui.TextDisabled( "Authenticated GitHub API requests (including private repositories) are available." );
	}

	private void DrawSigningIn( GitHubAuth auth )
	{
		string? userCode = auth.UserCode;
		string? verificationUri = auth.VerificationUri;

		if( userCode is not null && !string.Equals( userCode, m_LastUserCode, StringComparison.Ordinal ) )
		{
			m_LastUserCode = userCode;

			ImGui.SetClipboardText( userCode );
			UrlLauncher.Open( m_App, verificationUri ?? DeviceLoginUrl );
			m_App.Log.Add( "GitHub device code copied to the clipboard and opened in the browser." );
		}

		ImGui.TextUnformatted( "GitHub" );
		ImGui.SameLine();
		TextUtil.SelectableText( auth.Status ?? "Waiting for GitHub authorization..." );

		if( userCode is not null )
		{
			TextUtil.SelectableText( "Paste this code on GitHub (already copied):" );
			ImGui.SameLine();
			TextUtil.SelectableTextColored( userCode, Theme.WarningColor );
			ImGui.SameLine();

			if( ImGui.Button( "Copy code##github" ) )
			{
				ImGui.SetClipboardText( userCode );
				m_App.Log.Add( "GitHub device code copied to the clipboard." );
			}

			ImGui.SameLine();

			if( ImGui.Button( "Open GitHub##github" ) )
			{
				UrlLauncher.Open( m_App, verificationUri ?? DeviceLoginUrl );
			}
		}

		if( verificationUri is not null )
		{
			ImGui.TextDisabled( verificationUri );
		}

		if( ImGui.Button( "Cancel##github" ) )
		{
			auth.CancelSignIn();
		}
	}

	private void DrawSignedOut( GitHubAuth auth )
	{
		TextUtil.SelectableText( "GitHub" );
		ImGui.SameLine();

		if( ImGui.Button( "Log in with GitHub##github" ) )
		{
			auth.BeginSignIn();
		}

		if( auth.Error is not null )
		{
			TextUtil.SelectableTextColored( auth.Error, Theme.ErrorColor );
		}
	}
}
