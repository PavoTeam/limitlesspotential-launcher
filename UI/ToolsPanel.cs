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
using Launcher.Tools;

namespace Launcher.UI;

internal sealed class ToolsPanel
{
	private readonly LauncherApp m_App;
	private readonly ToolDialogService m_Dialogs;
	private readonly PathBrowser m_PathBrowser;
	private readonly List<ToolRun> m_Runs = new();
	private int m_NextId;

	public ToolsPanel( LauncherApp app, ToolDialogService dialogs )
	{
		m_App = app;
		m_Dialogs = dialogs;
		m_PathBrowser = new PathBrowser( app, () => app.HalfLifeDirectory, "tools" );
	}

	public void Draw()
	{
		ImGui.SelectableText( Sentences.Get( "tools.title" ) );

		IReadOnlyList<ITool> tools = ToolRegistry.All;
		if( tools.Count == 0 )
		{
			ImGui.TextDisabled( Sentences.Get( "tools.none" ) );
			DrawRuns();
			m_PathBrowser.Draw();
			m_Dialogs.Draw();
			return;
		}

		DrawToolMenu( tools );
		DrawRuns();
		m_PathBrowser.Draw();
		m_Dialogs.Draw();
	}

	private void DrawToolMenu( IReadOnlyList<ITool> tools )
	{
		Dictionary<string, List<ITool>> groups = new( StringComparer.OrdinalIgnoreCase );
		List<ITool> root = new();

		foreach( ITool tool in tools )
		{
			string[]? labels = tool.GetLabel();
			if( labels is null || labels.Length == 0 )
			{
				root.Add( tool );
				continue;
			}

			string head = labels[0];
			if( !groups.TryGetValue( head, out List<ITool>? list ) )
			{
				list = new List<ITool>();
				groups[head] = list;
			}
			list.Add( tool );
		}

		foreach( KeyValuePair<string, List<ITool>> group in groups.OrderBy( g => g.Key, StringComparer.OrdinalIgnoreCase ) )
		{
			if( ImGui.TreeNodeEx( group.Key + "##toolgroup_" + group.Key ) )
			{
				DrawGroupedTools( group.Value, 1, group.Key );
				ImGui.TreePop();
			}
		}

		foreach( ITool tool in root )
		{
			DrawToolButton( tool );
		}
	}

	private void DrawGroupedTools( List<ITool> tools, int depth, string path )
	{
		Dictionary<string, List<ITool>> groups = new( StringComparer.OrdinalIgnoreCase );
		List<ITool> leaf = new();

		foreach( ITool tool in tools )
		{
			string[] labels = tool.GetLabel() ?? Array.Empty<string>();
			if( labels.Length <= depth )
			{
				leaf.Add( tool );
				continue;
			}

			string head = labels[depth];
			if( !groups.TryGetValue( head, out List<ITool>? list ) )
			{
				list = new List<ITool>();
				groups[head] = list;
			}
			list.Add( tool );
		}

		foreach( KeyValuePair<string, List<ITool>> group in groups.OrderBy( g => g.Key, StringComparer.OrdinalIgnoreCase ) )
		{
			string id = path + "/" + group.Key;
			if( ImGui.TreeNodeEx( group.Key + "##toolgroup_" + id ) )
			{
				DrawGroupedTools( group.Value, depth + 1, id );
				ImGui.TreePop();
			}
		}

		foreach( ITool tool in leaf )
		{
			DrawToolButton( tool );
		}
	}

	private void DrawToolButton( ITool tool )
	{
		if( ImGui.Button( tool.GetName() + "##tool_" + tool.GetName() + "_" + ( tool.GetCLIName() ?? string.Empty ) ) )
		{
			StartTool( tool );
		}

		if( !string.IsNullOrWhiteSpace( tool.GetDescription() ) && ImGui.IsItemHovered() )
		{
			ImGui.SetTooltip( Sentences.Get( tool.GetDescription() ) );
		}
	}

	public void StartTool( ITool tool )
	{
		ToolArgument[]? arguments = tool.GetArguments();
		ToolRun run = new ToolRun( m_NextId++, tool, arguments );
		m_Runs.Add( run );

		// Tools without options start immediately; tools with options wait for "Run".
		if( arguments is null )
		{
			BeginExecution( run );
		}
	}

	private void BeginExecution( ToolRun run )
	{
		if( run.Started )
			return;

		run.Started = true;
		string[] serialized = run.SerializeArgs();

		run.Task = Task.Run( async () =>
		{
			try
			{
				int code = await run.Tool.Execute( m_App, serialized, run.Cts.Token ).ConfigureAwait( false );
				run.Complete( code, null );
			}
			catch( OperationCanceledException )
			{
				run.Complete( 130, Sentences.Get( "tools.cancelled_status" ) );
			}
			catch( Exception ex )
			{
				run.Complete( 1, ex.Message );
				m_App.Log.Error( "tools.error", run.Tool.GetName(), ex );
			}
		} );
	}

	private void DrawRuns()
	{
		for( int i = m_Runs.Count - 1; i >= 0; i-- )
		{
			ToolRun run = m_Runs[i];
			bool open = true;

			ImGui.SetNextWindowSize( new Vector2( 480, 0 ), ImGuiCond.Appearing );
			if( ImGui.Begin( Sentences.Get( "tools.window_title", run.Tool.GetName() ) + $"##toolrun_{run.Id}", ref open, ImGuiWindowFlags.NoSavedSettings ) )
			{
				ImGui.TextDisabled( Sentences.Get( run.Tool.GetDescription() ) );
				ImGui.Separator();

				if( !run.Started )
				{
					DrawOptions( run );

					if( ImGui.Button( Sentences.Get( "tools.run" ) + "##toolrun_" + run.Id ) )
					{
						BeginExecution( run );
					}
					ImGui.SameLine();
					if( ImGui.Button( Sentences.Get( "tools.close" ) + "##toolrun_" + run.Id ) )
					{
						open = false;
					}
				}
				else if( !run.IsCompleted )
				{
					ImGui.TextColored( Theme.WarningColor, Sentences.Get( "tools.running" ) );
					ImGui.SameLine();
					if( ImGui.SmallButton( Sentences.Get( "tools.cancel" ) + "##toolcancel_" + run.Id ) )
					{
						run.Cancel();
					}
				}
				else
				{
					Vector4 color = run.ExitCode == 0 ? Theme.SuccessColor : ( run.ExitCode == 130 ? Theme.WarningColor : Theme.ErrorColor );
					string status = run.ExitCode == 130
						? Sentences.Get( "tools.status_cancelled" )
						: ( run.ExitCode == 0
							? Sentences.Get( "tools.status_completed" )
							: Sentences.Get( "tools.status_failed" ) );
					ImGui.TextColored( color, Sentences.Get( "tools.status_line", status, run.ExitCode ) );

					if( !string.IsNullOrWhiteSpace( run.Message ) )
					{
						ImGui.TextWrapped( run.Message );
					}
				}
			}
			ImGui.End();

			// Closing the window stops the running tool and removes it.
			if( !open )
			{
				run.Cancel();
				m_Runs.RemoveAt( i );
			}
		}
	}

	private void DrawOptions( ToolRun run )
	{
		if( run.Options is null )
			return;

		foreach( ToolOptionState option in run.Options )
		{
			ToolArgument argument = option.Argument;
			string id = "##toolopt_" + run.Id + "_" + argument.Name;
			string tooltip = string.IsNullOrWhiteSpace( argument.Description )
				? Sentences.Get( "tools.arg_default",  argument.Name, argument.TypeName, argument.FormatDefault() )
				: Sentences.Get( "tools.arg_desc_default", argument.Description, argument.Name, argument.TypeName, argument.FormatDefault() );

			switch( argument.Type )
			{
				case ToolArgumentType.Bool:
				{
					ImGui.Checkbox( argument.Label + id, ref option.BoolValue );
					break;
				}
				case ToolArgumentType.Int:
				{
					ImGui.InputInt( argument.Label + id, ref option.IntValue );
					break;
				}
				case ToolArgumentType.Float:
				{
					ImGui.InputFloat( argument.Label + id, ref option.FloatValue );
					break;
				}
				case ToolArgumentType.String:
				{
					ImGui.InputText( argument.Label + id, ref option.TextValue, 1024 );
					break;
				}
				case ToolArgumentType.Path:
				{
					string fullPath = Launcher.Tools.ToolUtil.ResolvePath( option.TextValue );
					bool missing = argument.PathMustExist && !string.IsNullOrWhiteSpace( fullPath )
						&& ( argument.PathKind == ToolPathKind.File ? !File.Exists( fullPath ) : !Directory.Exists( fullPath ) );

					if( missing )
					{
						ImGui.PushStyleColor( ImGuiCol.FrameBg, Theme.InvalidFrameColor );
						ImGui.PushStyleColor( ImGuiCol.FrameBgHovered, Theme.InvalidFrameHoveredColor );
						ImGui.PushStyleColor( ImGuiCol.FrameBgActive, Theme.InvalidFrameActiveColor );
					}

					ImGui.SetNextItemWidth( -120f );
					ImGui.InputText( argument.Label + id, ref option.TextValue, 1024 );

					if( missing )
					{
						ImGui.PopStyleColor( 3 );
					}

					if( ImGui.IsItemHovered() )
					{
						ImGui.SetTooltip( tooltip );
					}

					ImGui.SameLine();

					if( ImGui.SmallButton( Sentences.Get( "tools.browse" ) + id ) )
					{
						PathBrowser.Mode mode = argument.PathKind == ToolPathKind.File
							? PathBrowser.Mode.File
							: PathBrowser.Mode.Directory;
						m_PathBrowser.Open( mode, option.TextValue, value => option.TextValue = value );
					}

					if( missing )
					{
						ImGui.SelectableTextColored( Sentences.Get( "tools.path_missing", option.TextValue ), Theme.WarningColor );
					}

					continue;
				}
			}

			if( ImGui.IsItemHovered() )
			{
				ImGui.SetTooltip( tooltip );
			}
		}

		ImGui.Separator();
	}

	private sealed class ToolRun
	{
		private readonly CancellationTokenSource m_Cts = new CancellationTokenSource();

		public ToolRun( int id, ITool tool, ToolArgument[]? arguments )
		{
			Id = id;
			Tool = tool;
			Arguments = arguments;

			if( arguments is not null )
			{
				Options = new ToolOptionState[arguments.Length];
				for( int i = 0; i < arguments.Length; i++ )
				{
					Options[i] = new ToolOptionState( arguments[i] );
				}
			}
		}

		public int Id { get; }
		public ITool Tool { get; }
		public ToolArgument[]? Arguments { get; }
		public ToolOptionState[]? Options { get; }
		public bool Started { get; set; }
		public Task? Task { get; set; }
		public bool IsCompleted { get; private set; }
		public int ExitCode { get; private set; }
		public string? Message { get; private set; }
		public CancellationTokenSource Cts => m_Cts;

		public string[] SerializeArgs()
		{
			if( Arguments is null || Options is null )
				return Array.Empty<string>();

			Dictionary<string, object> values = new Dictionary<string, object>( StringComparer.OrdinalIgnoreCase );

			for( int i = 0; i < Arguments.Length; i++ )
			{
				values[Arguments[i].Name] = Options[i].Value;
			}

			return ToolArgumentParser.Serialize( Arguments, values );
		}

		public void Complete( int exitCode, string? message )
		{
			ExitCode = exitCode;
			Message = message;
			IsCompleted = true;
		}

		public void Cancel()
		{
			if( IsCompleted )
				return;

			try { m_Cts.Cancel(); } catch { }
		}
	}

	private sealed class ToolOptionState
	{
		public ToolOptionState( ToolArgument argument )
		{
			Argument = argument;
			BoolValue = argument.DefaultValue is bool b && b;
			IntValue = argument.DefaultValue is int i ? i : 0;
			FloatValue = argument.DefaultValue is float f ? f : 0f;
			TextValue = ToolArgument.FormatValue( argument.DefaultValue );
		}

		public ToolArgument Argument { get; }
		public bool BoolValue;
		public int IntValue;
		public float FloatValue;
		public string TextValue;

		public object Value => Argument.Type switch
		{
			ToolArgumentType.Bool => BoolValue,
			ToolArgumentType.Int => IntValue,
			ToolArgumentType.Float => FloatValue,
			ToolArgumentType.String => TextValue,
			ToolArgumentType.Path => TextValue,
			_ => Argument.DefaultValue
		};
	}
}
