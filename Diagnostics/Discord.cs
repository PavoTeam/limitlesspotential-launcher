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

using DiscordRPC;

namespace Launcher.Diagnostics;

internal sealed class Discord : IDisposable
{
	private const string AppId = "1353428491248341074";

	private static readonly Button DownloadButton = new Button
	{
		Label = "Download launcher",
		Url = "https://github.com/PavoTeam/limitlesspotential-launcher/releases"
	};

	private readonly DiscordRpcClient m_Client;
	private readonly CancellationTokenSource m_Cts = new CancellationTokenSource();
	private readonly Task m_Loop;
	private bool m_Disposed;

	public static RichPresence Presence { get; } = new RichPresence
	{
		Timestamps = Timestamps.Now
	};

	public Discord()
	{
		m_Client = new DiscordRpcClient( AppId );

		try
		{
			m_Client.Initialize();
		}
		catch
		{
		}

		m_Loop = Task.Run( () => UpdateLoopAsync( m_Cts.Token ) );
	}

	private async Task UpdateLoopAsync( CancellationToken cancellationToken )
	{
		while( !cancellationToken.IsCancellationRequested )
		{
			try
			{
				ApplyButtons();
				m_Client.SetPresence( Presence );
			}
			catch
			{
			}

			try
			{
				await Task.Delay( TimeSpan.FromSeconds( 10 ), cancellationToken ).ConfigureAwait( false );
			}
			catch( OperationCanceledException )
			{
				break;
			}
		}
	}

	private static void ApplyButtons()
	{
		// If a custom button was set in index 0 move the launcher download to the next index.
		// Otherwise have a single button for the launcher.
		Button? first = Presence.Buttons is { Length: > 0 } ? Presence.Buttons[0] : null;
		bool hasCustomFirst = first is not null && !IsDownloadButton( first );

		if( hasCustomFirst )
		{
			Button? second = Presence.Buttons!.Length > 1 ? Presence.Buttons[1] : null;

			if( !IsDownloadButton( second ) || Presence.Buttons.Length != 2 )
			{
				Presence.Buttons = new Button[] { first!, DownloadButton };
			}

			return;
		}

		if( Presence.Buttons is not { Length: 1 } || !IsDownloadButton( Presence.Buttons[0] ) )
		{
			Presence.Buttons = new Button[] { DownloadButton };
		}
	}

	private static bool IsDownloadButton( Button? button )
	{
		return ( button is not null && string.Equals( button.Label, DownloadButton.Label, StringComparison.Ordinal )
			&& string.Equals( button.Url, DownloadButton.Url, StringComparison.Ordinal ) );
	}

	public void Dispose()
	{
		if( m_Disposed )
		{
			return;
		}

		m_Disposed = true;
		m_Cts.Cancel();

		try
		{
			// wait so we dont dispose the client while is being sent.
			m_Loop.Wait( TimeSpan.FromSeconds( 2 ) );
		}
		catch
		{
		}

		try
		{
			m_Client.ClearPresence();
		}
		catch
		{
		}

		try
		{
			m_Client.Dispose();
		}
		catch
		{
		}

		m_Cts.Dispose();
	}
}
