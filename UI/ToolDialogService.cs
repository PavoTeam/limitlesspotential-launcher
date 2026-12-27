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
using Launcher.Diagnostics;
using Launcher.Models;

namespace Launcher.UI;

/// <summary>
/// Renders confirmation prompts requested by tools on background threads without
/// blocking the ImGui frame: each tool awaits its own TaskCompletionSource.
/// </summary>
internal sealed class ToolDialogService : IToolDialogs
{
	private const string PopupId = "##toolConfirmCreateDirectory";

	private readonly object m_Lock = new();
	private readonly Queue<Request> m_Requests = new();
	private readonly Func<Sentences> m_GetSentences;
	private bool m_PopupOpen;

	public ToolDialogService( Func<Sentences> getSentences )
	{
		m_GetSentences = getSentences;
	}

	public Task<bool> ConfirmCreateDirectoryAsync( string path, CancellationToken cancellationToken )
	{
		Request request = new Request( path );

		lock( m_Lock )
		{
			m_Requests.Enqueue( request );
		}

		if( cancellationToken.CanBeCanceled )
		{
			request.Registration = cancellationToken.Register( () => request.Cancel() );
		}

		return request.Completion.Task;
	}

	public void Draw()
	{
		Request? current;

		bool droppedOpenPopup = false;

		lock( m_Lock )
		{
			while( m_Requests.Count > 0 && m_Requests.Peek().Completion.Task.IsCompleted )
			{
				m_Requests.Dequeue();

				if( m_PopupOpen )
				{
					droppedOpenPopup = true;
					m_PopupOpen = false;
				}
			}

			m_Requests.TryPeek( out current );
		}

		if( droppedOpenPopup )
		{
			ImGui.CloseCurrentPopup();
		}

		if( current is null )
		{
			return;
		}

		if( !m_PopupOpen )
		{
			ImGui.OpenPopup( PopupId );
			m_PopupOpen = true;
		}

		ImGui.SetNextWindowSize( new Vector2( 460, 0 ), ImGuiCond.Appearing );

		if( !ImGui.BeginPopupModal( PopupId, ref m_PopupOpen, ImGuiWindowFlags.NoSavedSettings ) )
		{
			return;
		}

		Sentences t = m_GetSentences();
		ImGui.TextWrapped( t.Get( "dialog.dir_missing", "The directory does not exist:" ) );
		ImGui.TextWrapped( current.Path );
		ImGui.Spacing();
		ImGui.TextWrapped( t.Get( "dialog.create_dir", "Create it?" ) );
		ImGui.Separator();

		bool answered = false;

		if( ImGui.Button( t.Get( "dialog.yes_create", "Yes, create" ) + "##toolConfirmYes" ) )
		{
			current.Complete( true );
			answered = true;
		}

		ImGui.SameLine();

		if( ImGui.Button( t.Get( "dialog.no_cancel", "No, cancel" ) + "##toolConfirmNo" ) )
		{
			current.Complete( false );
			answered = true;
		}

		ImGui.EndPopup();

		if( answered )
		{
			lock( m_Lock )
			{
				if( m_Requests.Count > 0 && m_Requests.Peek() == current )
				{
					m_Requests.Dequeue();
				}

				m_PopupOpen = false;
			}

			ImGui.CloseCurrentPopup();
		}
	}

	public void CancelAll()
	{
		lock( m_Lock )
		{
			foreach( Request request in m_Requests )
			{
				request.Cancel();
			}

			m_Requests.Clear();
			m_PopupOpen = false;
		}
	}

	private sealed class Request
	{
		public Request( string path )
		{
			Path = path;
		}

		public string Path { get; }
		public TaskCompletionSource<bool> Completion { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
		public CancellationTokenRegistration Registration;

		public void Complete( bool value )
		{
			Registration.Dispose();
			Completion.TrySetResult( value );
		}

		public void Cancel()
		{
			Registration.Dispose();
			Completion.TrySetCanceled();
		}
	}
}
