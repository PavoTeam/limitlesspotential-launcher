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

using System.Text;
using Launcher.Models;
using Launcher.Diagnostics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Launcher.Tools;

internal sealed class TransValidationTool : ITool
{
	private const string ReferenceLanguage = Sentences.DefaultLanguage;

	private Logger.Logger m_Logger = Logger.GlobalLogger.FirstOrDefault( "Translations" );

	private readonly ToolArgument[] s_Arguments =
	{
		new ToolArgument(
			"file",
			ToolArgumentType.Path,
			"",
			"JSON file in trans/ to validate (e.g. spanish.json, a name inside trans/ or a full path). Leave empty to validate all *.json files in trans/.",
			label: "JSON file",
			pathKind: ToolPathKind.File,
			pathMustExist: true
		)
	};

	public string? GetCLIName() => "validate-trans";

	public string GetName() => "Validate translations";

	public string GetDescription() => "Validate JSON files in trans/ for missing or extra keys against auto generated english.json.";

	public string[]? GetLabel() => [ "launcher" ];

	public ToolArgument[]? GetArguments() => s_Arguments;

	public async Task<int> Execute( LauncherApp app, string[] args, CancellationToken cancellationToken )
	{
		if( !ToolArgumentParser.TryParse( s_Arguments, args, out Dictionary<string, object> values, out string? error ) )
		{
			m_Logger.Error.Log( "{0}", error );
			return 2;
		}

		string fileArgument = values.TryGetValue( "file", out object? rawFile ) ? ToolArgument.FormatValue( rawFile! ) : string.Empty;
		string transDirectory = Path.Join( AppContext.BaseDirectory, "trans" );
		string defaultReference = Path.Join( transDirectory, ReferenceLanguage + ".json" );

		if( !Directory.Exists( transDirectory ) )
		{
			m_Logger.Error.Log( "trans directory not found: {0}", transDirectory );
			return 1;
		}

		List<string> files = new List<string>();
		bool validateAll = string.IsNullOrWhiteSpace( fileArgument );

		if( validateAll )
		{
			files.AddRange( Directory.EnumerateFiles( transDirectory, "*.json", SearchOption.TopDirectoryOnly )
				.OrderBy( p => IsReferenceFile( p ) ? 0 : 1 )
				.ThenBy( p => Path.GetFileName( p ), StringComparer.OrdinalIgnoreCase )
			);

			if( files.Count == 0 )
			{
				m_Logger.Error.Log( "No .json files found in {0}", transDirectory );
				return 1;
			}
		}
		else
		{
			string? resolved = ResolveTargetFile( fileArgument, transDirectory );

			if( resolved is null )
			{
				m_Logger.Error.Log( "File not found: {0} (looked in {1} and current launcher directory)", fileArgument, transDirectory );
				return 1;
			}

			files.Add( resolved );
		}

		string referenceSummary = validateAll ? Path.Join( transDirectory, ReferenceLanguage + ".json" )
			: ResolveReferenceFile( files[0], transDirectory, defaultReference );

		m_Logger.Info?.Log( "Validating {0} file(s) against {1}", files.Count, referenceSummary );

		int okCount = 0;
		int diffCount = 0;
		int errorCount = 0;

		// Cache reference key lists per file path so english.json is only read once.
		Dictionary<string, List<string>?> referenceCache = new Dictionary<string, List<string>?>( StringComparer.OrdinalIgnoreCase );

		foreach( string path in files )
		{
			cancellationToken.ThrowIfCancellationRequested();

			string displayPath = string.Equals( Path.GetDirectoryName( path ), transDirectory, StringComparison.OrdinalIgnoreCase ) ? Path.GetFileName( path ) : path;

			List<string>? keys = await ReadKeysOrLogAsync( app, path, cancellationToken ).ConfigureAwait( false );

			if( keys is null )
			{
				errorCount++;
				continue;
			}

			string referencePath = ResolveReferenceFile( path, transDirectory, defaultReference );
			bool isReference = string.Equals( Path.GetFullPath( path ), Path.GetFullPath( referencePath ), StringComparison.OrdinalIgnoreCase );

			if( isReference )
			{
				m_Logger.Info?.Log( "OK {0}: {1} key(s) (reference language).", displayPath, keys.Count );
				okCount++;
				continue;
			}

			if( !referenceCache.TryGetValue( referencePath, out List<string>? referenceKeys ) )
			{
				referenceKeys = await ReadKeysOrLogAsync( app, referencePath, cancellationToken ).ConfigureAwait( false );
				referenceCache[ referencePath ] = referenceKeys;
			}

			if( referenceKeys is null )
			{
				m_Logger.Error.Log( "Cannot validate {0} without a readable {1}.json reference.", displayPath, ReferenceLanguage );
				errorCount++;
				continue;
			}

			HashSet<string> keySet = new HashSet<string>( keys, StringComparer.Ordinal );
			HashSet<string> referenceSet = new HashSet<string>( referenceKeys, StringComparer.Ordinal );

			// Missing keys in reference (english) order, extra keys in file order.
			List<string> missing = referenceKeys.Where( k => !keySet.Contains( k ) ).ToList();
			List<string> extra = keys.Where( k => !referenceSet.Contains( k ) ).ToList();

			if( missing.Count == 0 && extra.Count == 0 )
			{
				m_Logger.Success.Log( "OK {0}: {1} key(s), no missing or extra keys.", displayPath, keys.Count );
				okCount++;
				continue;
			}

			diffCount++;

			m_Logger.Failed.Log( "MISMATCH {0}: {1} missing key(s), {2} extra key(s) (file={3}, {4}.json={5}).",
				displayPath, missing.Count, extra.Count, keys.Count, ReferenceLanguage, referenceKeys.Count
			);

			if( missing.Count > 0 )
			{
				LogKeys( app, "Missing", missing );
			}

			if( extra.Count > 0 )
			{
				LogKeys( app, "Extra", extra );
			}
		}

		m_Logger.Print( "Summary: {0} file(s) checked - {1} OK, {2} with missing/extra keys, {3} unreadable/invalid.",
			files.Count, okCount, diffCount, errorCount
		);

		return ( diffCount == 0 && errorCount == 0 ) ? 0 : 1;
	}

	private bool IsReferenceFile( string path ) => string.Equals( Path.GetFileNameWithoutExtension( path ), ReferenceLanguage, StringComparison.OrdinalIgnoreCase );

	private string ResolveReferenceFile( string targetPath, string transDirectory, string defaultReference )
	{
		string? targetDirectory = Path.GetDirectoryName( targetPath );

		if( targetDirectory is not null )
		{
			string siblingReference = Path.Join( targetDirectory, ReferenceLanguage + ".json" );

			if( File.Exists( siblingReference ) )
			{
				return siblingReference;
			}
		}

		return defaultReference;
	}

	private string? ResolveTargetFile( string fileArgument, string transDirectory )
	{
		string trimmed = fileArgument.Trim().Trim( '"' );

		List<string> candidates = new List<string>
		{
			ToolUtil.ResolvePath( trimmed ),
			Path.Join( transDirectory, trimmed )
		};

		if( !trimmed.EndsWith( ".json", StringComparison.OrdinalIgnoreCase ) )
		{
			candidates.Add( Path.Join( transDirectory, trimmed + ".json" ) );
		}

		foreach( string candidate in candidates )
		{
			try
			{
				if( File.Exists( candidate ) )
				{
					return Path.GetFullPath( candidate );
				}
			}
			catch( Exception error ) when( error is ArgumentException or NotSupportedException or PathTooLongException )
			{
				// Try the remaining candidate forms (e.g. plain file name inside trans/).
			}
		}

		return null;
	}

	private async Task<List<string>?> ReadKeysOrLogAsync( LauncherApp app, string path, CancellationToken cancellationToken )
	{
		try
		{
			string text = await File.ReadAllTextAsync( path, cancellationToken ).ConfigureAwait( false );

			if( JToken.Parse( text ) is not JObject root )
			{
				m_Logger.Error.Log( "{0} must contain a JSON object at the root.", path );
				return null;
			}

			return root.Properties().Select( p => p.Name ).ToList();
		}
		catch( Exception readError ) when( readError is JsonException or IOException or UnauthorizedAccessException or ArgumentException )
		{
			m_Logger.Error.Log( "Failed to read {0}: {1}", path, readError.Message );
			return null;
		}
	}

	private void LogKeys( LauncherApp app, string label, IReadOnlyList<string> keys )
	{
		// Chunk keys into short lines so they are readable without wrapping in the ImGui console
		// and never overflow AppLogger's bounded entry buffer with one entry per key.
		const int maxLineLength = 160;
		string prefix = "  " + label + ": ";
		StringBuilder line = new StringBuilder( prefix );

		foreach( string key in keys )
		{
			if( line.Length > prefix.Length && line.Length + 2 + key.Length > maxLineLength )
			{
				m_Logger.Print( line.ToString() );
				line = new StringBuilder( prefix );
			}

			if( line.Length > prefix.Length )
			{
				line.Append( ", " );
			}

			line.Append( key );
		}

		if( line.Length > prefix.Length )
		{
			m_Logger.Print( line.ToString() );
		}
	}
}
