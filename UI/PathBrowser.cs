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

/// <summary>
/// Reusable ImGui browser for choosing a folder or a file.
/// </summary>
internal sealed class PathBrowser
{
	public enum Mode
	{
		Directory,
		File
	}

	private const int PathBufferSize = 1024;

	private readonly LauncherApp m_App;
	private readonly Func<string?> m_GetStartDirectory;
	private readonly string m_PopupId;
	private readonly List<string> m_Entries = new List<string>();

	private bool m_Requested;
	private bool m_Visible;
	private Mode m_Mode = Mode.Directory;
	private string? m_RequestedStartDirectory;
	private Action<string>? m_OnSelected;
	private string m_Path = string.Empty;
	private string? m_Error;

	public PathBrowser( LauncherApp app, Func<string?> getStartDirectory, string id )
	{
		m_App = app;
		m_GetStartDirectory = getStartDirectory;
		m_PopupId = "##pathBrowser_" + id;
	}

	public void Open( Mode mode = Mode.Directory, string? startDirectory = null, Action<string>? onSelected = null )
	{
		m_Mode = mode;
		m_RequestedStartDirectory = startDirectory;
		m_OnSelected = onSelected;
		m_Requested = true;
	}

	public void Draw()
	{
		if( m_Requested )
		{
			m_Requested = false;
			m_Visible = true;

			string startDirectory = m_RequestedStartDirectory ?? m_GetStartDirectory() ?? string.Empty;
			m_RequestedStartDirectory = null;

			if( m_Mode == Mode.File && File.Exists( startDirectory ) )
			{
				startDirectory = Path.GetDirectoryName( startDirectory ) ?? string.Empty;
			}

			startDirectory = FindExistingDirectory( startDirectory );

			if( string.IsNullOrWhiteSpace( startDirectory ) )
			{
				startDirectory = Environment.GetFolderPath( Environment.SpecialFolder.UserProfile );
			}

			SetBrowserDirectory( startDirectory );
			ImGui.OpenPopup( Title() + m_PopupId );
		}

		if( !m_Visible )
		{
			return;
		}

		ImGui.SetNextWindowSize( new Vector2( 640, 480 ), ImGuiCond.Appearing );

		if( !ImGui.BeginPopupModal( Title() + m_PopupId, ref m_Visible, ImGuiWindowFlags.NoSavedSettings ) )
		{
			return;
		}

		ImGui.SelectableText( Sentences.Get( "path.current" ) );
		ImGui.SetNextItemWidth( -1 );

		string browserPath = m_Path;

		if( ImGui.InputText( "##pathBrowserPath", ref browserPath, PathBufferSize, ImGuiInputTextFlags.EnterReturnsTrue ) )
		{
			SetBrowserDirectory( browserPath );
		}

		ImGui.Spacing();

		string? navigateTo = null;
		string? selectFile = null;

		ImGui.BeginChild( "##pathBrowserEntries", new Vector2( 0, -80 ), true );

		DirectoryInfo? parent = Directory.GetParent( m_Path );

		if( parent is not null && ImGui.Selectable( ".." ) )
		{
			navigateTo = parent.FullName;
		}

		foreach( string entry in m_Entries )
		{
			string name = Path.GetFileName( entry );

			if( ImGui.Selectable( string.IsNullOrEmpty( name ) ? entry : name ) )
			{
				if( Directory.Exists( entry ) )
				{
					navigateTo = entry;
				}
				else
				{
					selectFile = entry;
				}
			}
		}

		ImGui.EndChild();

		if( navigateTo is not null )
		{
			SetBrowserDirectory( navigateTo );
		}
		else if( selectFile is not null )
		{
			m_Path = selectFile;
			m_Error = null;
		}

		if( m_Error is not null )
		{
			ImGui.SelectableTextColored( m_Error, Theme.ErrorColor );
		}

		if( ImGui.Button( Sentences.Get( "path.up" ) ) )
		{
			DirectoryInfo? parentDirectory = Directory.GetParent( m_Path );

			if( parentDirectory is not null )
			{
				SetBrowserDirectory( parentDirectory.FullName );
			}
		}

		ImGui.SameLine();

		string selectLabel = Sentences.Get( m_Mode == Mode.File ? "path.select_file" : "path.select_folder" );

		if( ImGui.Button( selectLabel ) )
		{
			bool valid = m_Mode == Mode.File ? File.Exists( m_Path ) : Directory.Exists( m_Path );

			if( !valid )
			{
				m_Error = Sentences.Get( m_Mode == Mode.File ? "path.error.not_found_file" : "Directory not found: {0}", m_Path );
				m_App.Log.Warning( m_Error );
			}
			else
			{
				m_OnSelected?.Invoke( m_Path );
				m_Visible = false;
				ImGui.CloseCurrentPopup();
			}
		}

		ImGui.SameLine();

		if( ImGui.Button( Sentences.Get( "path.cancel" ) ) )
		{
			m_App.Log.Print( "path.cancelled" );
			m_Visible = false;
			ImGui.CloseCurrentPopup();
		}

		ImGui.EndPopup();
	}

	private string Title() => Sentences.Get( m_Mode == Mode.File ? "path.title_file" : "path.title_folder" );

	private static string FindExistingDirectory( string path )
	{
		string? current = path;

		while( !string.IsNullOrWhiteSpace( current ) )
		{
			if( Directory.Exists( current ) )
			{
				return current;
			}

			try
			{
				DirectoryInfo? parent = Directory.GetParent( current );

				if( parent is null || string.Equals( parent.FullName, current, StringComparison.OrdinalIgnoreCase ) )
				{
					break;
				}

				current = parent.FullName;
			}
			catch( Exception error ) when( error is ArgumentException or NotSupportedException or PathTooLongException )
			{
				break;
			}
		}

		return string.Empty;
	}

	private void SetBrowserDirectory( string path )
	{
		if( string.IsNullOrWhiteSpace( path ) )
		{
			m_Error = Sentences.Get( "path.error.enter" );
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
			m_Error = Sentences.Get( "path.invalid", error.Message );
			m_App.Log.Warning( m_Error );
			return;
		}

		if( m_Mode == Mode.File && File.Exists( fullPath ) )
		{
			m_Path = fullPath;
			m_Error = null;
			RefreshEntries();
			return;
		}

		if( !Directory.Exists( fullPath ) )
		{
			m_Error = Sentences.Get( "path.error.not_found_dir", fullPath );
			m_App.Log.Warning( m_Error );
			return;
		}

		m_Path = fullPath;
		RefreshEntries();
	}

	private void RefreshEntries()
	{
		m_Entries.Clear();
		m_Error = null;

		EnumerationOptions options = new EnumerationOptions
		{
			IgnoreInaccessible = true,
			RecurseSubdirectories = false,
			AttributesToSkip = 0
		};

		try
		{
			m_Entries.AddRange(
				Directory.EnumerateDirectories( m_Path, "*", options )
					.OrderBy( entry => Path.GetFileName( entry ), StringComparer.OrdinalIgnoreCase ) );

			if( m_Mode == Mode.File )
			{
				m_Entries.AddRange(
					Directory.EnumerateFiles( m_Path, "*", options )
						.OrderBy( entry => Path.GetFileName( entry ), StringComparer.OrdinalIgnoreCase ) );
			}
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or ArgumentException )
		{
			m_Error = Sentences.Get( "path.read_error", m_Path, error.Message );
			m_App.Log.Warning( m_Error );
		}
	}
}
