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
using Launcher.Diagnostics;

namespace Launcher;

/// <summary>
/// JSON files in trans/ loaded at startup / language change.
/// </summary>
internal static class Sentences
{
	public const string DefaultLanguage = "en";

	private static readonly object m_Lock = new();
	public static LauncherLog? m_Log;
	private static readonly Dictionary<string, string> m_Sentences = InitSentences();
	private static Dictionary<string, string> InitSentences() {
		SetLanguage(DefaultLanguage);
		return new( StringComparer.Ordinal );
	}

	private static readonly List<string> m_Languages = new();

	public static string Language { get; private set; } = DefaultLanguage;

	public static IReadOnlyList<string> AvailableLanguages
	{
		get
		{
			lock( m_Lock )
			{
				return m_Languages.ToArray();
			}
		}
	}

	public static string Get( string key, params object?[]? args )
	{
		string text;

		lock( m_Lock )
		{
			text = m_Sentences.TryGetValue( key, out string? value ) && !string.IsNullOrEmpty( value ) ? value : key;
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

	public static void SetLanguage( string? language )
	{
		if( string.IsNullOrWhiteSpace( language ) )
			language = DefaultLanguage;

		string code = NormalizeLanguage( language );

		string dir = Path.Join( AppContext.BaseDirectory, "trans" );
		string path = Path.Join( dir, code + ".json" );

		lock( m_Lock )
		{
			try
			{
				m_Languages.Clear();

				foreach( string file in Directory.EnumerateFiles( dir, "*.json", SearchOption.TopDirectoryOnly ).OrderBy( p => p, StringComparer.OrdinalIgnoreCase ) )
				{
					string available_codes = NormalizeLanguage( Path.GetFileNameWithoutExtension( file ) );
					m_Languages.Add( available_codes );
				}

				if( m_Languages.Count == 0 )
				{
					m_Log?.Critical( $"No languages could be found at {dir}" );
					return;
				}

				JObject root = JObject.Parse( File.ReadAllText( path, System.Text.Encoding.UTF8 ) );
				Dictionary<string, string> values = new( StringComparer.Ordinal );

				foreach( JProperty property in root.Properties() )
				{
					if( property.Value.Type == JTokenType.String )
					{
						string? sentence = property.Value.Value<string>();

						if( !string.IsNullOrWhiteSpace( sentence ) )
						{
							m_Sentences[property.Name] = sentence;
							continue;
						}
					}

					m_Log?.Warning( "log.lang_key_not_string", property.Name, Path.GetFileName( path ) );
				}

				Language = code;
			}
			catch( Exception error )
			{
				m_Log?.Warning( $"Failed to load language file \"{path}\"\n{error.Message}" );
			}
		}

		m_Log?.Info( "log.language_set", Get( $"lang_{Language}" ) );
	}

	private static string NormalizeLanguage( string? language )
	{
		if( string.IsNullOrWhiteSpace( language ) )
			return DefaultLanguage;

		string value = language.Trim().Replace( '_', '-' ).ToLowerInvariant();

		if( value.Length == 0 )
			return DefaultLanguage;

		return value;
	}
}
