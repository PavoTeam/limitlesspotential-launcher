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

namespace Launcher.Models;

/// <summary>
/// Registry of Save/Restore providers executed when the launcher window minimizes (Save)
/// and when it is restored/maximized (Restore).
/// </summary>
internal static class SaveRestore
{
	private static readonly object m_Lock = new();

	private static readonly List<(Func<Task> OnSave, Func<Task> OnRestore)> m_Providers = new List<(Func<Task> OnSave, Func<Task> OnRestore)>();

	private static Logger.Logger m_Logger = Logger.GlobalLogger.FirstOrDefault( "SaveRestore" );

	/// <summary>
	/// Register synchronous Save and Restore callbacks.
	/// </summary>
	public static void Register( Action onSave, Action onRestore )
	{
		if( onSave is null || onRestore is null )
			return;

		RegisterAsync( () =>
		{
			onSave();
			return Task.CompletedTask;
		}, () =>
		{
			onRestore();
			return Task.CompletedTask;
		} );
	}

	/// <summary>
	/// Register asynchronous Save and Restore callbacks.
	/// </summary>
	public static void Register( Func<Task> onSave, Func<Task> onRestore )
	{
		RegisterAsync( onSave, onRestore );
	}

	private static void RegisterAsync( Func<Task> onSave, Func<Task> onRestore )
	{
		if( onSave is null || onRestore is null )
			return;

		lock( m_Lock )
		{
			m_Providers.Add( ( onSave, onRestore ) );
		}
	}

	/// <summary>
	/// Runs all registered Save callbacks. Failures are isolated so remaining providers still run.
	/// </summary>
	public static void Save()
	{
		(Func<Task> OnSave, Func<Task> OnRestore)[] providers;

		lock( m_Lock )
		{
			providers = m_Providers.ToArray();
		}

		foreach( (Func<Task> OnSave, Func<Task> OnRestore) provider in providers )
		{
			try
			{
				Task.Run( provider.OnSave ).GetAwaiter().GetResult();
			}
			catch( Exception error )
			{
				m_Logger.Error.Log( "Save callback failed: {0}", error.Message );
			}
		}
	}

	/// <summary>
	/// Runs all registered Restore callbacks in reverse registration order (LIFO).
	/// Failures are isolated so remaining providers still run.
	/// </summary>
	public static void Restore()
	{
		(Func<Task> OnSave, Func<Task> OnRestore)[] providers;

		lock( m_Lock )
		{
			providers = m_Providers.ToArray();
		}

		for( int i = providers.Length - 1; i >= 0; i-- )
		{
			try
			{
				Task.Run( providers[ i ].OnRestore ).GetAwaiter().GetResult();
			}
			catch( Exception error )
			{
				m_Logger.Error.Log( "Restore callback failed: {0}", error.Message );
			}
		}
	}
}
