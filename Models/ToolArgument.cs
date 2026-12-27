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

using System.Globalization;

using Launcher.Diagnostics;

namespace Launcher.Models;

internal enum ToolArgumentType
{
	Bool,
	Int,
	Float,
	String,
	Path
}

internal enum ToolPathKind
{
	Directory,
	File
}

/// <summary>
/// One CLI parameter / UI option of an <see cref="ITool"/>.
/// UI renders the matching control from <see cref="Type"/> (bool -> checkbox, int -> InputInt, etc.).
/// </summary>
internal sealed class ToolArgument
{
	public ToolArgument(
		string name,
		ToolArgumentType type,
		object? defaultValue = null,
		string? description = null,
		string? label = null,
		ToolPathKind pathKind = ToolPathKind.Directory,
		bool pathMustExist = false )
	{
		if( string.IsNullOrWhiteSpace( name ) )
			throw new ArgumentException( "Argument name cannot be empty.", nameof( name ) );

		Name = name.Trim().TrimStart( '-' );
		Type = type;
		DefaultValue = defaultValue is null ? DefaultFor( type ) : Coerce( type, defaultValue );
		Description = description ?? string.Empty;
		Label = string.IsNullOrWhiteSpace( label ) ? Name : label!;
		PathKind = pathKind;
		PathMustExist = pathMustExist;
	}

	/// <summary>CLI flag name (without leading dashes), e.g. "repeat" for --repeat.</summary>
	public string Name { get; }

	/// <summary>Label shown next to the UI control.</summary>
	public string Label { get; }

	public ToolArgumentType Type { get; }

	/// <summary>Typed default value: bool, int, float or string.</summary>
	public object DefaultValue { get; }

	/// <summary>Description shown in CLI help and as UI tooltip on hover.</summary>
	public string Description { get; }

	/// <summary>For Path arguments: whether the browser picks folders or files.</summary>
	public ToolPathKind PathKind { get; }

	/// <summary>
	/// For Path arguments: if true, the UI highlights the field when the path is missing.
	/// Leave false when the tool is expected to create the path itself.
	/// </summary>
	public bool PathMustExist { get; }

	public string TypeName => Type switch
	{
		ToolArgumentType.Bool => "bool",
		ToolArgumentType.Int => "int",
		ToolArgumentType.Float => "float",
		ToolArgumentType.String => "string",
		ToolArgumentType.Path => PathKind == ToolPathKind.File ? "file" : "dir",
		_ => Type.ToString().ToLowerInvariant()
	};

	public string FormatDefault() => FormatValue( DefaultValue );

	public static object DefaultFor( ToolArgumentType type ) => type switch
	{
		ToolArgumentType.Bool => false,
		ToolArgumentType.Int => 0,
		ToolArgumentType.Float => 0f,
		ToolArgumentType.String => string.Empty,
		ToolArgumentType.Path => string.Empty,
		_ => throw new ArgumentOutOfRangeException( nameof( type ) )
	};

	public static object Coerce( ToolArgumentType type, object value )
	{
		switch( type )
		{
			case ToolArgumentType.Bool:
				return value is bool b ? b : throw new ArgumentException( Sentences.FormatFallback( "Default for '{0}' must be a bool.", value ), nameof( value ) );

			case ToolArgumentType.Int:
				return Convert.ToInt32( value, CultureInfo.InvariantCulture );

			case ToolArgumentType.Float:
				return Convert.ToSingle( value, CultureInfo.InvariantCulture );

			case ToolArgumentType.String:
			case ToolArgumentType.Path:
				return Convert.ToString( value, CultureInfo.InvariantCulture ) ?? string.Empty;

			default:
				throw new ArgumentOutOfRangeException( nameof( type ) );
		}
	}

	public bool TryParse( string text, out object value )
	{
		switch( Type )
		{
			case ToolArgumentType.Bool:
				{
				if( bool.TryParse( text, out bool b ) )
				{
					value = b;
					return true;
				}
				break;
			}
			case ToolArgumentType.Int:
			{
				if( int.TryParse( text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i ) )
				{
					value = i;
					return true;
				}
				break;
			}
			case ToolArgumentType.Float:
			{
				if( float.TryParse( text, NumberStyles.Float, CultureInfo.InvariantCulture, out float f ) )
				{
					value = f;
					return true;
				}
				break;
			}
			case ToolArgumentType.String:
			case ToolArgumentType.Path:
			{
				value = text;
				return true;
			}
		}

		value = DefaultValue;
		return false;
	}

	public static string FormatValue( object value ) => value switch
	{
		bool b => b ? "true" : "false",
		int i => i.ToString( CultureInfo.InvariantCulture ),
		float f => f.ToString( "R", CultureInfo.InvariantCulture ),
		string s => s,
		_ => Convert.ToString( value, CultureInfo.InvariantCulture ) ?? string.Empty
	};
}

/// <summary>
/// Parses and serializes tool arguments in the canonical format shared by CLI and UI:
/// --name=value (also accepts --name value and bare --name for bool true).
/// </summary>
internal static class ToolArgumentParser
{
	public static bool TryParse( IReadOnlyList<ToolArgument> definitions, IReadOnlyList<string> args, out Dictionary<string, object> values, out string? error )
	{
		values = new Dictionary<string, object>( StringComparer.OrdinalIgnoreCase );
		error = null;

		foreach( ToolArgument definition in definitions )
		{
			values[definition.Name] = definition.DefaultValue;
		}

		for( int i = 0; i < args.Count; i++ )
		{
			string raw = args[i];
			if( !raw.StartsWith( "--", StringComparison.Ordinal ) )
			{
				error = Sentences.FormatFallback( "Unexpected argument: {0}", raw );
				return false;
			}

			string body = raw[2..];
			string token;
			string? inlineValue = null;
			int equals = body.IndexOf( '=' );

			if( equals >= 0 )
			{
				token = body[..equals];
				inlineValue = body[( equals + 1 )..];
			}
			else
			{
				token = body;
			}

			ToolArgument? definition = null;
			foreach( ToolArgument candidate in definitions )
			{
				if( string.Equals( candidate.Name, token, StringComparison.OrdinalIgnoreCase ) )
				{
					definition = candidate;
					break;
				}
			}

			if( definition is null )
			{
				error = Sentences.FormatFallback( "Unknown option: --{0}", token );
				return false;
			}

			string text;

			if( inlineValue is not null )
			{
				text = inlineValue;
			}
			else if( definition.Type == ToolArgumentType.Bool )
			{
				text = i + 1 < args.Count && bool.TryParse( args[i + 1], out _ ) ? args[++i] : "true";
			}
			else if( i + 1 < args.Count )
			{
				text = args[++i];
			}
			else
			{
				error = Sentences.FormatFallback( "Missing value for --{0} ({1}).", definition.Name, definition.TypeName );
				return false;
			}

			if( !definition.TryParse( text, out object parsed ) )
			{
				error = Sentences.FormatFallback( "Invalid value '{0}' for --{1}: expected {2}.", text, definition.Name, definition.TypeName );
				return false;
			}

			values[definition.Name] = parsed;
		}

		return true;
	}

	public static string[] Serialize( IReadOnlyList<ToolArgument> definitions, IReadOnlyDictionary<string, object> values )
	{
		string[] serialized = new string[definitions.Count];

		for( int i = 0; i < definitions.Count; i++ )
		{
			ToolArgument definition = definitions[i];
			object value = values.TryGetValue( definition.Name, out object? found ) ? found : definition.DefaultValue;
			serialized[i] = $"--{definition.Name}={ToolArgument.FormatValue( value )}";
		}

		return serialized;
	}

	public static string Describe( ToolArgument definition, Sentences? sentences = null )
	{
		string defaults = sentences?.Get( "toolarg.default", "default: {0}", definition.FormatDefault() )
			?? Sentences.FormatFallback( "default: {0}", definition.FormatDefault() );
		string required = definition.Type == ToolArgumentType.Path && definition.PathMustExist
			? sentences?.Get( "toolarg.must_exist", ", must exist" ) ?? ", must exist"
			: string.Empty;
		string option = sentences?.Get( "toolarg.option", "--{0} <{1}> ({2}{3})", definition.Name, definition.TypeName, defaults, required )
			?? $"--{definition.Name} <{definition.TypeName}> ({defaults}{required})";

		if( string.IsNullOrWhiteSpace( definition.Description ) )
		{
			return option;
		}

		string description = sentences?.Translate( definition.Description ) ?? definition.Description;
		return sentences?.Get( "toolarg.description", "{0} - {1}", option, description )
			?? $"{option} - {description}";
	}
}
