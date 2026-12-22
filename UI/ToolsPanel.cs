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
	private readonly List<ToolRun> m_Runs = new();
	private int m_NextId;

	public ToolsPanel( LauncherApp app )
	{
		m_App = app;
	}

	public void Draw()
	{
		ImGui.SelectableText( "Tools" );

		IReadOnlyList<ITool> tools = ToolRegistry.All;
		if( tools.Count == 0 )
		{
			ImGui.TextDisabled( "No tools available." );
			DrawRuns();
			return;
		}

		DrawToolMenu( tools );
		DrawRuns();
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
			ImGui.SetTooltip( tool.GetDescription() );
		}
	}

	private void StartTool( ITool tool )
	{
		CancellationTokenSource cts = new CancellationTokenSource();
		ToolRun run = new ToolRun( m_NextId++, tool, cts );
		m_Runs.Add( run );

		run.Task = Task.Run( async () =>
		{
			try
			{
				int code = await tool.Execute( m_App, Array.Empty<string>(), cts.Token ).ConfigureAwait( false );
				run.Complete( code, null );
			}
			catch( OperationCanceledException )
			{
				run.Complete( 130, "Cancelled." );
			}
			catch( Exception ex )
			{
				run.Complete( 1, ex.Message );
				m_App.Log.Add( $"[tool:{tool.GetName()}] {ex}", LogLevel.Error );
			}
		} );
	}

	private void DrawRuns()
	{
		for( int i = m_Runs.Count - 1; i >= 0; i-- )
		{
			ToolRun run = m_Runs[i];
			bool open = true;

			ImGui.SetNextWindowSize( new Vector2( 520, 0 ), ImGuiCond.Appearing );
			if( ImGui.Begin( $"Tool: {run.Tool.GetName()}##toolrun_{run.Id}", ref open, ImGuiWindowFlags.NoSavedSettings ) )
			{
				ImGui.TextDisabled( run.Tool.GetDescription() );
				ImGui.Separator();

				if( !run.IsCompleted )
				{
					ImGui.TextColored( Theme.WarningColor, "Running..." );
					ImGui.SameLine();
					if( ImGui.SmallButton( "Cancel##toolcancel_" + run.Id ) )
					{
						run.Cancel();
					}
				}
				else
				{
					Vector4 color = run.ExitCode == 0 ? Theme.SuccessColor : ( run.ExitCode == 130 ? Theme.WarningColor : Theme.ErrorColor );
					string status = run.ExitCode == 130 ? "Cancelled" : ( run.ExitCode == 0 ? "Completed" : "Failed" );
					ImGui.TextColored( color, $"{status} (exit code {run.ExitCode})" );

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

	private sealed class ToolRun
	{
		private readonly CancellationTokenSource m_Cts;

		public ToolRun( int id, ITool tool, CancellationTokenSource cts )
		{
			Id = id;
			Tool = tool;
			m_Cts = cts;
		}

		public int Id { get; }
		public ITool Tool { get; }
		public Task? Task { get; set; }
		public bool IsCompleted { get; private set; }
		public int ExitCode { get; private set; }
		public string? Message { get; private set; }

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
}
