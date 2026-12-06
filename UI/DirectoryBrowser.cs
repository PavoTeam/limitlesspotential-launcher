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
	private const string Title = "Select the Half-Life folder";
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
			ImGui.OpenPopup( Title );
		}

		if( !m_Visible )
		{
			return;
		}

		ImGui.SetNextWindowSize( new Vector2( 640, 480 ), ImGuiCond.Appearing );

		if( !ImGui.BeginPopupModal( Title, ref m_Visible, ImGuiWindowFlags.NoSavedSettings ) )
		{
			return;
		}

		TextUtil.SelectableText( "Current folder (type a path and press Enter):" );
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
			TextUtil.SelectableTextColored( m_Error, Theme.ErrorColor );
		}

		if( ImGui.Button( "Up" ) )
		{
			DirectoryInfo? parentDirectory = Directory.GetParent( m_Path );

			if( parentDirectory is not null )
			{
				SetBrowserDirectory( parentDirectory.FullName );
			}
		}

		ImGui.SameLine();

		if( ImGui.Button( "Select this folder" ) )
		{
			m_App.HalfLifeDirectory = m_Path;
			m_App.Packages.SetGameDirectory( m_Path );
			m_App.Log.Add( $"Game directory set to {m_App.HalfLifeDirectory}" );
			m_Visible = false;
			ImGui.CloseCurrentPopup();
		}

		ImGui.SameLine();

		if( ImGui.Button( "Cancel" ) )
		{
			m_App.Log.Add( "Directory selection cancelled." );
			m_Visible = false;
			ImGui.CloseCurrentPopup();
		}

		ImGui.EndPopup();
	}

	private void SetBrowserDirectory( string path )
	{
		if( string.IsNullOrWhiteSpace( path ) )
		{
			m_Error = "Enter a directory path.";
			m_App.Log.Add( m_Error, LogLevel.Warning );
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
			m_App.Log.Add( $"Invalid directory path: {error.Message}", LogLevel.Warning );
			return;
		}

		if( !Directory.Exists( fullPath ) )
		{
			m_Error = $"Directory not found: {fullPath}";
			m_App.Log.Add( m_Error, LogLevel.Warning );
			return;
		}

		m_Path = fullPath;
		RefreshEntries();
	}

	private void RefreshEntries()
	{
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
			m_App.Log.Add( $"Could not read {m_Path}: {error.Message}", LogLevel.Warning );
		}
	}
}
