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

using System.Reflection;
using Launcher.Models;

namespace Launcher.Tools;

internal static class ToolRegistry
{
	private static readonly Lazy<IReadOnlyList<ITool>> s_Tools = new( DiscoverTools );

	public static IReadOnlyList<ITool> All => s_Tools.Value;

	public static IEnumerable<ITool> CliTools => All.Where( t => !string.IsNullOrWhiteSpace( t.GetCLIName() ) );

	public static ITool? FindByCliName( string arg )
	{
		string name = ToolUtil.NormalizeCliName( arg );

		foreach( ITool tool in All )
		{
			string? cli = tool.GetCLIName();
			if( string.IsNullOrWhiteSpace( cli ) )
				continue;

			if( string.Equals( ToolUtil.NormalizeCliName( cli ), name, StringComparison.Ordinal ) )
				return tool;
		}

		return null;
	}

	private static IReadOnlyList<ITool> DiscoverTools()
	{
		List<ITool> tools = new List<ITool>();
		Type toolType = typeof( ITool );

		foreach( Type type in Assembly.GetExecutingAssembly().GetTypes() )
		{
			if( type.IsAbstract || type.IsInterface )
				continue;

			if( !toolType.IsAssignableFrom( type ) )
				continue;

			if( type.GetConstructor( Type.EmptyTypes ) is null )
				continue;

			try
			{
				if( Activator.CreateInstance( type ) is ITool tool )
				{
					tools.Add( tool );
				}
			}
			catch
			{
				// Ignore tools that fail to construct; they shouldn't break the launcher.
			}
		}

		tools.Sort( ( a, b ) => string.Compare( a.GetName(), b.GetName(), StringComparison.OrdinalIgnoreCase ) );
		return tools;
	}
}
