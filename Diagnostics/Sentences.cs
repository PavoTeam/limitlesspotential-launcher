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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Launcher.Diagnostics;

/// <summary>
/// JSON files in trans/ loaded at startup / language change.
/// </summary>
internal sealed class Sentences
{
	public const string DefaultLanguage = "en";

	private readonly object m_Lock = new();
	private readonly LauncherLog? m_Log;
	private readonly Dictionary<string, string> m_Strings = new( StringComparer.Ordinal );
	private readonly Dictionary<string, string> m_EnglishToKey = new( StringComparer.Ordinal );
	private readonly List<LanguageInfo> m_Languages = new();

	public Sentences( LauncherLog? log = null )
	{
		m_Log = log;
		ReloadLanguages();
	}

	public string Language { get; private set; } = DefaultLanguage;

	public IReadOnlyList<LanguageInfo> AvailableLanguages
	{
		get
		{
			lock( m_Lock )
			{
				return m_Languages.ToArray();
			}
		}
	}

	public static string FormatFallback( string fallback, params object?[]? args )
	{
		if( args is null || args.Length == 0 )
		{
			return fallback;
		}

		try
		{
			return string.Format( System.Globalization.CultureInfo.CurrentCulture, fallback, args );
		}
		catch( FormatException )
		{
			return fallback;
		}
	}

	public string Get( string key, string fallback, params object?[]? args )
	{
		string text;
		lock( m_Lock )
		{
			text = m_Strings.TryGetValue( key, out string? value ) && !string.IsNullOrEmpty( value )
				? value
				: fallback;
		}

		if( args is null || args.Length == 0 )
		{
			return text;
		}

		try
		{
			return string.Format( System.Globalization.CultureInfo.CurrentCulture, text, args );
		}
		catch( FormatException )
		{
			return text;
		}
	}

	/// <summary>
	/// Translates a canonical English message by looking up its key in en.json.
	/// Used for messages emitted by background subsystems that only know English text.
	/// Returns the input unchanged when no exact match exists.
	/// </summary>
	public string Translate( string english )
	{
		if( string.IsNullOrEmpty( english ) || string.Equals( Language, DefaultLanguage, StringComparison.OrdinalIgnoreCase ) )
		{
			return english;
		}

		lock( m_Lock )
		{
			return m_EnglishToKey.TryGetValue( english, out string? key )
				? Get( key, english )
				: english;
		}
	}

	public void SetLanguage( string? language )
	{
		string code = NormalizeLanguage( language );

		lock( m_Lock )
		{
			Language = code;
			m_Strings.Clear();
			m_EnglishToKey.Clear();

			Dictionary<string, string> english = LoadFile( Path.Combine( TransDirectory, "en.json" ), required: false );
			Dictionary<string, string> selected = (
				string.Equals( code, "en", StringComparison.OrdinalIgnoreCase )
				? english
				: LoadFile( Path.Combine( TransDirectory, code + ".json" ), required: false )
			);

			foreach( KeyValuePair<string, string> pair in english )
			{
				m_Strings[pair.Key] = pair.Value;
				if( !string.IsNullOrEmpty( pair.Value ) && !pair.Key.StartsWith( "lang_", StringComparison.Ordinal ) )
				{
					m_EnglishToKey.TryAdd( pair.Value, pair.Key );
				}
			}

			foreach( KeyValuePair<string, string> pair in selected )
			{
				m_Strings[pair.Key] = pair.Value;
			}

			if( !string.Equals( code, "en", StringComparison.OrdinalIgnoreCase ) && english.Count > 0 )
			{
				ReportMissingKeys( code, english, selected );
			}
		}

		m_Log?.Info( "log.language_set", "Language set to '{0}'.", Language );
	}

	public void ReloadLanguages()
	{
		lock( m_Lock )
		{
			m_Languages.Clear();

			string dir = TransDirectory;
			if( !Directory.Exists( dir ) )
			{
				m_Languages.Add( new LanguageInfo( "en", "English", "English" ) );
				return;
			}

			foreach( string file in Directory.EnumerateFiles( dir, "*.json", SearchOption.TopDirectoryOnly ).OrderBy( p => p, StringComparer.OrdinalIgnoreCase ) )
			{
				string code = NormalizeLanguage( Path.GetFileNameWithoutExtension( file ) );
				Dictionary<string, string> values = LoadFile( file, required: false );

				string nativeName = values.TryGetValue( $"lang_{code}", out string? native ) && !string.IsNullOrWhiteSpace( native )
					? native
					: code;

				string englishName = code == "en"
					? nativeName
					: ReadEnglishName( code, nativeName );

				m_Languages.Add( new LanguageInfo( code, nativeName, englishName ) );
			}

			if( m_Languages.Count == 0 )
			{
				m_Languages.Add( new LanguageInfo( "en", "English", "English" ) );
			}
		}
	}

	public string DisplayName( LanguageInfo language )
	{
		// Show the language name in the currently active language (e.g. "Spanish" when UI is English,
		// "Español" when UI is Spanish), using the lang_<code> key from the loaded translation.
		return Get( $"lang_{language.Code}", language.NativeName );
	}

	private static string ReadEnglishName( string code, string fallback )
	{
		try
		{
			string enPath = Path.Combine( TransDirectory, "en.json" );
			if( !File.Exists( enPath ) )
			{
				return fallback;
			}

			JObject root = JObject.Parse( File.ReadAllText( enPath ) );
			string? value = root.Value<string>( $"lang_{code}" );
			return string.IsNullOrWhiteSpace( value ) ? fallback : value;
		}
		catch
		{
			return fallback;
		}
	}

	private void ReportMissingKeys( string code, Dictionary<string, string> english, Dictionary<string, string> selected )
	{
		List<string> missing = english.Keys
			.Where( key => !selected.ContainsKey( key ) )
			.OrderBy( key => key, StringComparer.Ordinal )
			.Take( 20 )
			.ToList();

		if( missing.Count > 0 )
		{
			m_Log?.Warning( "log.lang_missing_keys", "Language '{0}' is missing {1} key(s) (showing up to 20): {2}", code, missing.Count, string.Join( ", ", missing ) );
		}

		List<string> unknown = selected.Keys
			.Where( key => !english.ContainsKey( key ) && !key.StartsWith( "lang_", StringComparison.Ordinal ) && !string.Equals( key, "lang", StringComparison.Ordinal ) )
			.OrderBy( key => key, StringComparer.Ordinal )
			.Take( 20 )
			.ToList();

		if( unknown.Count > 0 )
		{
			m_Log?.Warning( "log.lang_unknown_keys", "Language '{0}' has {1} unknown key(s): {2}", code, unknown.Count, string.Join( ", ", unknown ) );
		}
	}

	private Dictionary<string, string> LoadFile( string path, bool required )
	{
		try
		{
			if( !File.Exists( path ) )
			{
				if( required )
				{
					m_Log?.Warning( "log.lang_file_not_found", "Language file not found: {0}", path );
				}

				return new Dictionary<string, string>( StringComparer.Ordinal );
			}

			JObject root = JObject.Parse( File.ReadAllText( path, System.Text.Encoding.UTF8 ) );
			Dictionary<string, string> values = new( StringComparer.Ordinal );

			foreach( JProperty property in root.Properties() )
			{
				if( property.Value.Type == JTokenType.String )
				{
					values[property.Name] = property.Value.Value<string>() ?? string.Empty;
				}
				else
				{
					m_Log?.Warning( "log.lang_key_not_string", "Language key '{0}' in '{1}' must be a string.", property.Name, Path.GetFileName( path ) );
				}
			}

			return values;
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or JsonException )
		{
			m_Log?.Warning( "log.lang_load_failed", "Could not load language file '{0}': {1}", path, error.Message );
			return new Dictionary<string, string>( StringComparer.Ordinal );
		}
	}

	private static string NormalizeLanguage( string? language )
	{
		if( string.IsNullOrWhiteSpace( language ) )
		{
			return DefaultLanguage;
		}

		string value = language.Trim().Replace( '_', '-' ).ToLowerInvariant();
		return value.Length == 0 ? DefaultLanguage : value;
	}

	private static string TransDirectory => Path.Combine( AppContext.BaseDirectory, "trans" );
}

internal sealed record LanguageInfo( string Code, string NativeName, string EnglishName );
