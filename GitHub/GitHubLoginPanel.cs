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
using ImGuiNET;
using Launcher.UI;

namespace Launcher.GitHub;

/// <summary>
/// Device-login popup opened from Settings &gt; Github. Sign in / log out actions
/// live in the options bar; this panel shows the authorization code and progress.
/// </summary>
internal sealed class GitHubLoginPanel
{
	private const string DeviceLoginUrl = "https://github.com/login/device";
	private const string PopupId = "Github login##githubLogin";

	private readonly LauncherApp m_App;

	private string? m_LastUserCode;
	private bool m_Requested;
	private bool m_Visible;
	private bool m_WasBusy;

	public GitHubLoginPanel( LauncherApp app )
	{
		m_App = app;
	}

	public void Open() => m_Requested = true;

	public void Draw()
	{
		GitHubAuth auth = m_App.GitHub;
		bool busy = auth.IsBusy;

		if( busy && !m_WasBusy )
		{
			m_Requested = true;
		}

		m_WasBusy = busy;

		string? userCode = auth.UserCode;
		string? verificationUri = auth.VerificationUri;

		if( userCode is not null && !string.Equals( userCode, m_LastUserCode, StringComparison.Ordinal ) )
		{
			m_LastUserCode = userCode;

			ImGui.SetClipboardText( userCode );
			UrlLauncher.Open( m_App, verificationUri ?? DeviceLoginUrl );
			m_App.Log.Print( "github.code_copied_opened", "GitHub device code copied to the clipboard and opened in the browser." );
		}
		else if( !busy && userCode is null )
		{
			m_LastUserCode = null;
		}

		if( m_Requested )
		{
			m_Requested = false;
			m_Visible = true;
			ImGui.OpenPopup( PopupId );
		}

		if( !m_Visible )
		{
			return;
		}

		ImGui.SetNextWindowSize( new Vector2( 460, 0 ), ImGuiCond.Appearing );

		if( !ImGui.BeginPopupModal( PopupId, ref m_Visible, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings ) )
		{
			return;
		}

		ImGui.TextUnformatted( auth.Status ?? ( busy ? m_App.Sentences.Get( "github.waiting", "Waiting for GitHub authorization..." ) : m_App.Sentences.Get( "github.not_signing_in", "Not signing in." ) ) );

		if( userCode is not null )
		{
			ImGui.Spacing();
			ImGui.SelectableText( m_App.Sentences.Get( "github.paste_code", "Paste this code on GitHub (already copied):" ) );
			ImGui.SameLine();
			ImGui.SelectableTextColored( userCode, Theme.WarningColor );
			ImGui.SameLine();

			if( ImGui.Button( m_App.Sentences.Get( "github.copy_code", "Copy code" ) + "##github" ) )
			{
				ImGui.SetClipboardText( userCode );
				m_App.Log.Print( "github.code_copied", "GitHub device code copied to the clipboard." );
			}

			ImGui.SameLine();

			if( ImGui.Button( m_App.Sentences.Get( "github.open_github", "Open GitHub" ) + "##github" ) )
			{
				UrlLauncher.Open( m_App, verificationUri ?? DeviceLoginUrl );
			}
		}

		if( verificationUri is not null )
		{
			ImGui.TextDisabled( verificationUri );
		}

		if( auth.Error is not null )
		{
			ImGui.SelectableTextColored( auth.Error, Theme.ErrorColor );
		}

		ImGui.Separator();

		if( ImGui.Button( m_App.Sentences.Get( "github.close", "Close" ) + "##github" ) )
		{
			if( busy )
			{
				auth.CancelSignIn();
			}

			m_Visible = false;
			ImGui.CloseCurrentPopup();
		}

		ImGui.EndPopup();
	}
}
