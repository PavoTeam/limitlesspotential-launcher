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

namespace Launcher.UI;

internal sealed class DirectoryBrowser
{
	private const int PathBufferSize = 1024;

	private readonly LauncherApp m_App;
	private readonly List<string> m_Entries = new List<string>();

	private bool m_Requested;
	private bool m_Visible;
	private string m_Path = string.Empty;
	private string? m_Error;

	public DirectoryBrowser( LauncherApp app )
	{
		m_App = app;
	}

	public void Open()
	{
		m_Requested = true;
	}

	public void Draw()
	{
		Sentences t = m_App.Sentences;
		if( m_Requested )
		{
			m_Requested = false;
			m_Visible = true;

			string startDirectory = m_App.HalfLifeDirectory ?? string.Empty;

			if( string.IsNullOrWhiteSpace( startDirectory ) || !Directory.Exists( startDirectory ) )
			{
				startDirectory = Environment.GetFolderPath( Environment.SpecialFolder.UserProfile );
			}

			SetBrowserDirectory( startDirectory );
			ImGui.OpenPopup( Title( t ) );
		}

		if( !m_Visible )
		{
			return;
		}

		ImGui.SetNextWindowSize( new Vector2( 640, 480 ), ImGuiCond.Appearing );

		if( !ImGui.BeginPopupModal( Title( t ), ref m_Visible, ImGuiWindowFlags.NoSavedSettings ) )
		{
			return;
		}

		ImGui.SelectableText( t.Get( "dir.current", "Current folder (type a path and press Enter):" ) );
		ImGui.SetNextItemWidth( -1 );

		string browserPath = m_Path;

		if( ImGui.InputText( "##directoryBrowserPath", ref browserPath, PathBufferSize, ImGuiInputTextFlags.EnterReturnsTrue ) )
		{
			SetBrowserDirectory( browserPath );
		}

		ImGui.Spacing();

		string? navigateTo = null;

		ImGui.BeginChild( "##directoryBrowserEntries", new Vector2( 0, -80 ), true );

		DirectoryInfo? parent = Directory.GetParent( m_Path );

		if( parent is not null && ImGui.Selectable( ".." ) )
		{
			navigateTo = parent.FullName;
		}

		foreach( string directory in m_Entries )
		{
			string name = Path.GetFileName( directory );

			if( ImGui.Selectable( string.IsNullOrEmpty( name ) ? directory : name ) )
			{
				navigateTo = directory;
			}
		}

		ImGui.EndChild();

		if( navigateTo is not null )
		{
			SetBrowserDirectory( navigateTo );
		}

		if( m_Error is not null )
		{
			ImGui.SelectableTextColored( m_Error, Theme.ErrorColor );
		}

		if( ImGui.Button( t.Get( "path.up", "Up" ) ) )
		{
			DirectoryInfo? parentDirectory = Directory.GetParent( m_Path );

			if( parentDirectory is not null )
			{
				SetBrowserDirectory( parentDirectory.FullName );
			}
		}

		ImGui.SameLine();

		if( ImGui.Button( t.Get( "path.select_folder", "Select this folder" ) ) )
		{
			m_App.SetHalfLifeDirectory( m_Path );
			m_App.Log.Print( "dir.set", "Game directory set to {0}", m_App.HalfLifeDirectory );
			m_Visible = false;
			ImGui.CloseCurrentPopup();
		}

		ImGui.SameLine();

		if( ImGui.Button( t.Get( "path.cancel", "Cancel" ) ) )
		{
			m_App.Log.Print( "dir.cancelled", "Directory selection cancelled." );
			m_Visible = false;
			ImGui.CloseCurrentPopup();
		}

		ImGui.EndPopup();
	}

	private string Title( Sentences t ) => t.Get( "dir.title", "Select the Half-Life folder" );

	private void SetBrowserDirectory( string path )
	{
		Sentences t = m_App.Sentences;
		if( string.IsNullOrWhiteSpace( path ) )
		{
			m_Error = t.Get( "dir.enter_path", "Enter a directory path." );
			m_App.Log.Warning( m_Error );
			return;
		}

		string fullPath;

		try
		{
			fullPath = Path.GetFullPath( path );
		}
		catch( Exception error ) when( error is ArgumentException or NotSupportedException or PathTooLongException )
		{
			m_Error = error.Message;
			m_App.Log.Warning( "dir.invalid_path", "Invalid directory path: {0}", error.Message );
			return;
		}

		if( !Directory.Exists( fullPath ) )
		{
			m_Error = t.Get( "path.error.not_found_dir", "Directory not found: {0}", fullPath );
			m_App.Log.Warning( m_Error );
			return;
		}

		m_Path = fullPath;
		RefreshEntries();
	}

	private void RefreshEntries()
	{
		Sentences t = m_App.Sentences;
		m_Entries.Clear();
		m_Error = null;

		try
		{
			EnumerationOptions options = new EnumerationOptions
			{
				IgnoreInaccessible = true,
				RecurseSubdirectories = false,
				AttributesToSkip = 0
			};

			m_Entries.AddRange(
				Directory.EnumerateDirectories( m_Path, "*", options )
					.OrderBy( entry => Path.GetFileName( entry ), StringComparer.OrdinalIgnoreCase ) );
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or ArgumentException )
		{
			m_Error = error.Message;
			m_App.Log.Warning( "path.read_error", "Could not read {0}: {1}", m_Path, error.Message );
		}
	}
}
