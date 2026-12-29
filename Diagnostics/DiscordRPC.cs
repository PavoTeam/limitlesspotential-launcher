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

extern alias DiscordRpcLib;
using Rpc = DiscordRpcLib::DiscordRPC;

namespace Launcher.Diagnostics;

/// <summary>
/// Discord related utilities.
/// /// In here instead of DiscordRPC in case i introduce chat game bridge later or other API types.
/// </summary>
internal static class Discord
{
	public static Logger.Logger m_Logger = Logger.GlobalLogger.FirstOrDefault( "Discord" );
}

/// <summary>
/// Thread-safe Discord Rich Presence wrapper shared through <see cref="LauncherApp.DiscordPresence"/>.
/// </summary>
internal sealed class DiscordRPC : IDisposable
{
	private readonly LauncherApp m_App;

	private const string AppId = "1353428491248341074";
	private const string EnabledCacheKey = "Discord.RPC";

	private readonly object m_Lock = new();

	private readonly Rpc.Button m_DownloadButton;

	private readonly Rpc.Button m_DiscordButton;

	private readonly Rpc.DiscordRpcClient m_Client;
	private readonly CancellationTokenSource m_Cts = new CancellationTokenSource();
	private readonly Task m_Loop;

	private Rpc.RichPresence m_Presence;
	private bool m_Disposed;
	private bool m_Enabled;

    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void ModuleInitializer()
    {
        Sentences.Register( () => new Dictionary<string, string>
        {
			[ "discord.rpc_connected" ] = "Connected to Discord RPC.",
			[ "discord.rpc_disconnected" ] = "Disconnected from Discord RPC.",
			[ "discord.rpc_connect_failed" ] = "Could not connect Discord Rich Presence: {0}",
			[ "discord.button_download" ] = "Download",
        } );
    }

	public DiscordRPC( LauncherApp app )
	{
		m_App = app;
		m_DownloadButton = new Rpc.Button
		{
			Label = Sentences.Get( "discord.button_download" ),
			Url = "https://github.com/PavoTeam/limitlesspotential-launcher/releases"
		};
		m_DiscordButton = new Rpc.Button
		{
			Label = "Discord",
			Url = "https://discord.gg/2ErNUQh6fE"
		};
		m_Enabled = m_App.Cache.Get( EnabledCacheKey, true );

		if( m_Enabled )
		{
			Discord.m_Logger.Info?.Log( "discord.rpc_connected" );
		}

		m_Presence = new Rpc.RichPresence
		{
			Timestamps = Rpc.Timestamps.Now,
			Buttons = new[] { m_DownloadButton, m_DiscordButton }
		};

		m_Client = new Rpc.DiscordRpcClient( AppId );

		try
		{
			m_Client.Initialize();
		}
		catch( Exception e )
		{
			Discord.m_Logger.Error.Log( "discord.rpc_connect_failed", e.Message );
		}

		m_Loop = Task.Run( () => UpdateLoopAsync( m_Cts.Token ) );
	}

	public bool IsEnabled
	{
		get
		{
			lock( m_Lock )
			{
				return m_Enabled;
			}
		}
	}

	public void Enable()
	{
		lock( m_Lock )
		{
			if( m_Enabled )
			{
				return;
			}

			m_Enabled = true;
			m_App.Cache.Set( EnabledCacheKey, true );
			m_App.Cache.Save();
			PushPresenceLocked();
		}

		Discord.m_Logger.Info?.Log( "discord.rpc_connected" );
	}

	public void Disable()
	{
		lock( m_Lock )
		{
			if( !m_Enabled )
			{
				return;
			}

			m_Enabled = false;
			m_App.Cache.Set( EnabledCacheKey, false );
			m_App.Cache.Save();

			try
			{
				if( m_Client.IsInitialized )
				{
					m_Client.ClearPresence();
				}
			}
			catch
			{
			}
		}

		Discord.m_Logger.Info?.Log( "discord.rpc_disconnected" );
	}

	public void Toggle()
	{
		if( IsEnabled )
		{
			Disable();
		}
		else
		{
			Enable();
		}
	}

	/// <summary>
	/// Pass null to restore the default "Download" button.
	/// </summary>
	public void SetButton1( Rpc.Button? button )
	{
		lock( m_Lock )
		{
			EnsureButtonsLocked();
			m_Presence.Buttons[0] = button ?? m_DownloadButton;
			PushPresenceLocked();
		}
	}

	public void SetButton1( string label, string url ) =>
		SetButton1( new Rpc.Button { Label = label, Url = url } );

	/// <summary>
	/// Pass null to restore the default "Discord" button.
	/// </summary>
	public void SetButton2( Rpc.Button? button )
	{
		lock( m_Lock )
		{
			EnsureButtonsLocked();
			m_Presence.Buttons[1] = button ?? m_DiscordButton;
			PushPresenceLocked();
		}
	}

	public void SetButton2( string label, string url ) =>
		SetButton2( new Rpc.Button { Label = label, Url = url } );

	/// <summary>
	/// Adjusts any presence field (state, details, timestamps, assets, buttons...) under the RPC lock.
	/// </summary>
	public void WithPresence( Action<Rpc.RichPresence> mutate )
	{
		ArgumentNullException.ThrowIfNull( mutate );

		lock( m_Lock )
		{
			EnsureButtonsLocked();
			mutate( m_Presence );
			PushPresenceLocked();
		}
	}

	public void SetState( string? state ) => WithPresence( presence => presence.State = state );

	public void SetDetails( string? details ) => WithPresence( presence => presence.Details = details );

	private void EnsureButtonsLocked()
	{
		if( m_Presence.Buttons is null || m_Presence.Buttons.Length < 2 )
		{
			m_Presence.Buttons = new[] { m_DownloadButton, m_DiscordButton };
		}
	}

	private void PushPresenceLocked()
	{
		if( !m_Enabled || m_Disposed || !m_Client.IsInitialized )
		{
			return;
		}

		try
		{
			m_Client.SetPresence( m_Presence );
		}
		catch
		{
		}
	}

	private async Task UpdateLoopAsync( CancellationToken cancellationToken )
	{
		while( !cancellationToken.IsCancellationRequested )
		{
			try
			{
				lock( m_Lock )
				{
					if( !m_Disposed )
					{
						EnsureButtonsLocked();
						UpdateButtonsLocked( m_DownloadButton, 0 );
						UpdateButtonsLocked( m_DiscordButton, 1 );
						PushPresenceLocked();
					}
				}
			}
			catch
			{
			}

			try
			{
				await Task.Delay( TimeSpan.FromSeconds( 5 ), cancellationToken ).ConfigureAwait( false );
			}
			catch( OperationCanceledException )
			{
				break;
			}
		}
	}

	private void UpdateButtonsLocked( Rpc.Button expected, int index )
	{
		Rpc.Button current = m_Presence.Buttons[index];

		if( string.IsNullOrWhiteSpace( current.Label ) || string.IsNullOrWhiteSpace( current.Url ) )
		{
			m_Presence.Buttons[index] = expected;
		}
	}

	public void Dispose()
	{
		lock( m_Lock )
		{
			if( m_Disposed )
			{
				return;
			}

			m_Disposed = true;
		}

		m_Cts.Cancel();

		try
		{
			// Wait so we don't dispose the client while a presence is being sent.
			m_Loop.Wait( TimeSpan.FromSeconds( 2 ) );
		}
		catch
		{
		}

		lock( m_Lock )
		{
			try
			{
				if( m_Enabled && m_Client.IsInitialized )
				{
					m_Client.ClearPresence();
				}

				m_Client.Dispose();
			}
			catch
			{
			}
		}

		m_Cts.Dispose();
	}
}
