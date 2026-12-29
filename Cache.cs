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
using Launcher.Game;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Launcher;

/// <summary>
/// User cache stored in settings.json next to the launcher executable.
/// Typed properties (such as <see cref="InstallationPath"/>) are deserialized on startup
/// and serialized on exit; <see cref="Json"/> is a free-form section for tools and panels.
/// </summary>
public sealed class Cache
{
	public const string SettingsFileName = "settings.json";
	private const string InstallationPathKey = "installationPath";
	private const string JsonKey = "json";
	private const string LoggingKey = "logging";
	private const string LanguageKey = "language";

	private readonly object m_Lock = new();
	private readonly JObject m_Root;
	private readonly JObject m_Json;
	private readonly LauncherLog? m_Log;

	/// <param name="filePath">Defaults to settings.json in the launcher directory.</param>
	public Cache( string? filePath = null ) : this( filePath, null )
	{
	}

	internal Cache( string? filePath, LauncherLog? log )
	{
		FilePath = filePath ?? Path.Combine( AppContext.BaseDirectory, SettingsFileName );
		m_Log = log;
		m_Root = ReadRoot( FilePath, m_Log );

		JToken? jsonToken = m_Root[JsonKey];

		if( jsonToken is JObject json )
		{
			m_Json = json;
		}
		else
		{
			m_Json = new JObject();
			m_Root[JsonKey] = m_Json;
		}

		// Only keep an installation path that still points to a valid game directory.
		string? storedPath = m_Root.Value<string>( InstallationPathKey );

		if( !string.IsNullOrWhiteSpace( storedPath ) && !IsValidInstallationPath( storedPath ) )
		{
			m_Log?.Warning( "log.cached_dir_invalid", storedPath );
			m_Root.Remove( InstallationPathKey );
		}

		AppDomain.CurrentDomain.ProcessExit += ( _, _ ) => Save();
	}

	/// <summary>Absolute path of settings.json.</summary>
	public string FilePath { get; }

	/// <summary>UI language code (e.g. "english", "spanish"). Stored in settings.json.</summary>
	public string Language
	{
		get
		{
			lock( m_Lock )
			{
				string? value = m_Root.Value<string>( LanguageKey );
				return string.IsNullOrWhiteSpace( value ) ? Sentences.DefaultLanguage : value.Trim().ToLowerInvariant();
			}
		}
		set
		{
			lock( m_Lock )
			{
				if( string.IsNullOrWhiteSpace( value ) )
				{
					m_Root.Remove( LanguageKey );
				}
				else
				{
					m_Root[LanguageKey] = value.Trim().ToLowerInvariant();
				}
			}
		}
	}

	/// <summary>
	/// Free-form JSON object where tools and other components can store their settings.
	/// Changes are persisted when <see cref="Save"/> is called on exit.
	/// </summary>
	public JObject Json => m_Json;

	/// <summary>
	/// Validated Half-Life directory. Assigning an invalid path is ignored;
	/// use <see cref="TrySetInstallationPath"/> to check the result.
	/// </summary>
	public string? InstallationPath
	{
		get
		{
			lock( m_Lock )
			{
				return ValidPathOrNull( m_Root.Value<string>( InstallationPathKey ) );
			}
		}
		set => TrySetInstallationPath( value );
	}

	public static bool IsValidInstallationPath( string? path ) => ValidPathOrNull( path ) is not null;

	/// <summary>
	/// Stores the game directory only if it contains a Half-Life executable.
	/// Empty/null clears the cached value.
	/// </summary>
	public bool TrySetInstallationPath( string? path )
	{
		string? valid = ValidPathOrNull( path );

		lock( m_Lock )
		{
			if( valid is null )
			{
				if( string.IsNullOrWhiteSpace( path ) )
				{
					m_Root.Remove( InstallationPathKey );
				}

				return false;
			}

			m_Root[InstallationPathKey] = valid;
			return true;
		}
	}

	/// <summary>
	/// Whether a log level is enabled in user settings. All levels are enabled by default.
	/// Plain Print messages are not levels and are always shown.
	/// </summary>
	internal bool IsLogLevelEnabled( string levelName )
	{
		lock( m_Lock )
		{
			if( m_Root[LoggingKey] is not JObject logging )
			{
				return true;
			}

			JToken? token = logging[levelName.ToLowerInvariant()];
			return token is null || token.Type != JTokenType.Boolean || token.Value<bool>();
		}
	}

	/// <summary>
	/// Stores the level state in settings.json and applies it immediately to Logger.GlobalLogger (all loggers).
	/// </summary>
	internal void SetLogLevelEnabled( string levelName, bool enabled )
	{
		lock( m_Lock )
		{
			if( m_Root[LoggingKey] is not JObject logging )
			{
				logging = new JObject();
				m_Root[LoggingKey] = logging;
			}

			logging[levelName.ToLowerInvariant()] = enabled;
		}

		Logger.GlobalLogger.SetAllLevels( levelName, enabled, setDefaultState: true );
	}

	/// <summary>
	/// Clears all stored level overrides from settings.json and re-enables every level on Logger.GlobalLogger.
	/// </summary>
	internal void ResetLogLevels()
	{
		lock( m_Lock )
		{
			m_Root.Remove( LoggingKey );
		}

		Logger.GlobalLogger.ResetAllLevels();
	}

	/// <summary>
	/// Applies the persisted logging dictionary to Logger.GlobalLogger (used once at startup).
	/// </summary>
	internal void ApplyLogLevels()
	{
		foreach( string levelName in AppLogger.ToggleableLevels )
		{
			Logger.GlobalLogger.SetAllLevels( levelName, IsLogLevelEnabled( levelName ), setDefaultState: true );
		}

		foreach( KeyValuePair<string, bool> kv in GetLogLevelStates() )
		{
			Logger.GlobalLogger.SetAllLevels( kv.Key, kv.Value, setDefaultState: true );
		}
	}

	/// <summary>Reads the "logging" section of settings.json as a simple levelName -> enabled dictionary.</summary>
	internal Dictionary<string, bool> GetLogLevelStates()
	{
		lock( m_Lock )
		{
			Dictionary<string, bool> states = new Dictionary<string, bool>( StringComparer.OrdinalIgnoreCase );

			if( m_Root[LoggingKey] is JObject logging )
			{
				foreach( KeyValuePair<string, JToken?> property in logging )
				{
					if( property.Value is { Type: JTokenType.Boolean } token )
					{
						states[property.Key] = token.Value<bool>();
					}
				}
			}

			return states;
		}
	}

	/// <summary>Reads a value from <see cref="Json"/> using a dot-separated key (e.g. "helloworld.name").</summary>
	public T? Get<T>( string key, T? defaultValue = default )
	{
		lock( m_Lock )
		{
			JToken? token = ResolveToken( key );

			if( token is null || token.Type == JTokenType.Null )
			{
				return defaultValue;
			}

			try
			{
				return token.ToObject<T>();
			}
			catch( Exception error ) when( error is JsonException or InvalidCastException or FormatException )
			{
				m_Log?.Warning( "log.invalid_cached_value", key, error.Message );
				return defaultValue;
			}
		}
	}

	/// <summary>Writes a value into <see cref="Json"/> using a dot-separated key.</summary>
	public void Set<T>( string key, T value )
	{
		lock( m_Lock )
		{
			EnsureParent( key, out string leaf )[leaf] = value is null ? JValue.CreateNull() : JToken.FromObject( value );
		}
	}

	/// <summary>Deserializes a settings object from <see cref="Json"/>, storing defaultValue if absent.</summary>
	public T GetObject<T>( string key, T defaultValue ) where T : class
	{
		T? value = Get<T>( key );

		if( value is not null )
		{
			return value;
		}

		Set( key, defaultValue );
		return defaultValue;
	}

	public bool TryGetObject<T>( string key, out T? value ) where T : class
	{
		value = Get<T>( key );
		return value is not null;
	}

	public void SetObject( string key, object value ) => Set( key, value );

	/// <summary>Gets or creates a dedicated child object for a tool or component.</summary>
	public JObject GetSection( string name )
	{
		if( string.IsNullOrWhiteSpace( name ) )
		{
			throw new ArgumentException( "Section name cannot be empty.", nameof( name ) );
		}

		lock( m_Lock )
		{
			if( m_Json[name] is JObject section )
			{
				return section;
			}

			section = new JObject();
			m_Json[name] = section;
			return section;
		}
	}

	public bool Exists( string key )
	{
		lock( m_Lock )
		{
			return ResolveToken( key ) is not null;
		}
	}

	public bool Remove( string key )
	{
		lock( m_Lock )
		{
			JObject parent = EnsureParent( key, out string leaf );

			if( !parent.Remove( leaf ) )
			{
				return false;
			}

			TrimEmptyParents( key );
			return true;
		}
	}

	/// <summary>Writes settings.json to disk.</summary>
	public void Save()
	{
		lock( m_Lock )
		{
			try
			{
				WriteFile( FilePath, m_Root );
			}
			catch( Exception error ) when( error is IOException or UnauthorizedAccessException )
			{
				m_Log?.Warning( "log.cache_save_failed", SettingsFileName, error.Message );
			}
		}
	}

	private JToken? ResolveToken( string key )
	{
		if( string.IsNullOrWhiteSpace( key ) )
		{
			return null;
		}

		JToken current = m_Json;

		foreach( string part in key.Split( '.' ) )
		{
			if( current is not JObject obj || !obj.TryGetValue( part, out JToken? next ) || next is null )
			{
				return null;
			}

			current = next;
		}

		return current;
	}

	private JObject EnsureParent( string key, out string leaf )
	{
		if( string.IsNullOrWhiteSpace( key ) )
		{
			throw new ArgumentException( "Key cannot be empty.", nameof( key ) );
		}

		string[] parts = key.Split( '.' );
		JObject current = m_Json;

		for( int i = 0; i < parts.Length - 1; i++ )
		{
			if( current[parts[i]] is not JObject child )
			{
				child = new JObject();
				current[parts[i]] = child;
			}

			current = child;
		}

		leaf = parts[^1];
		return current;
	}

	private void TrimEmptyParents( string key )
	{
		string[] parts = key.Split( '.' );
		JToken current = m_Json;

		for( int i = 0; i < parts.Length - 1; i++ )
		{
			if( current is not JObject obj || !obj.TryGetValue( parts[i], out JToken? child ) || child is not JObject childObj )
			{
				return;
			}

			if( childObj.Count > 0 )
			{
				return;
			}

			obj.Remove( parts[i] );
			current = obj;
		}
	}

	private static string? ValidPathOrNull( string? path )
	{
		if( string.IsNullOrWhiteSpace( path ) )
		{
			return null;
		}

		string fullPath;

		try
		{
			fullPath = Path.GetFullPath( path );
		}
		catch( Exception error ) when( error is ArgumentException or NotSupportedException or PathTooLongException )
		{
			return null;
		}

		return GameLocator.FindExecutable( fullPath ) is not null ? fullPath : null;
	}

	private static JObject ReadRoot( string filePath, LauncherLog? log )
	{
		try
		{
			if( !File.Exists( filePath ) )
			{
				JObject empty = new JObject();
				WriteFile( filePath, empty );
				return empty;
			}

			JToken token = JToken.Parse( File.ReadAllText( filePath ) );

			if( token is JObject root )
			{
				return root;
			}

			throw new JsonReaderException( Sentences.Get( "cache.must_be_object", SettingsFileName ) );
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException or JsonException )
		{
			log?.Warning( "log.cache_read_failed", SettingsFileName, error.Message );
			BackupCorruptFile( filePath );
			JObject fresh = new JObject();

			try
			{
				WriteFile( filePath, fresh );
			}
			catch( Exception writeError ) when( writeError is IOException or UnauthorizedAccessException )
			{
				log?.Warning( "log.cache_create_failed", SettingsFileName, writeError.Message );
			}

			return fresh;
		}
	}

	private static void BackupCorruptFile( string filePath )
	{
		try
		{
			string directory = Path.GetDirectoryName( filePath ) ?? AppContext.BaseDirectory;
			string stamp = DateTime.Now.ToString( "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture );
			string backup = Path.Combine( directory, $"settings_backup_{stamp}.json" );
			File.Copy( filePath, backup );
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException )
		{
			// Best effort: a bad settings.json should never prevent startup.
		}
	}

	private static void WriteFile( string filePath, JObject content )
	{
		string? directory = Path.GetDirectoryName( filePath );

		if( !string.IsNullOrEmpty( directory ) )
		{
			Directory.CreateDirectory( directory );
		}

		string tempPath = filePath + ".tmp";
		File.WriteAllText( tempPath, content.ToString( Formatting.Indented ) + Environment.NewLine );
		File.Move( tempPath, filePath, overwrite: true );
	}
}
