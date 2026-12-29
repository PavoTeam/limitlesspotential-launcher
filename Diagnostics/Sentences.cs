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

namespace Launcher;

public delegate Task<Dictionary<string, string>> LocalizationProvider();

/// <summary>
/// JSON files in trans/ loaded at startup / language change.
/// </summary>
internal static class Sentences
{
	public const string DefaultLanguage = "english";

	public static Logger.Logger m_Logger = Logger.GlobalLogger.FirstOrDefault( "Language" );

	private static readonly object m_Lock = new();

	// Single in-memory dictionary: reset to English defaults and updated in place on language change.
	private static readonly Dictionary<string, string> m_Sentences = new Dictionary<string, string>( StringComparer.Ordinal );

	// Static reverse lookup (English sentence -> key) so English text descriptions also translate.
	private static readonly Dictionary<string, string> m_EnglishToKey;

	private static readonly List<LocalizationProvider> m_Providers = new List<LocalizationProvider>();

	/// <summary>
	/// Register an async function to push back localizations.
	/// </summary>
	public static void Register( LocalizationProvider provider )
	{
		if( provider is null )
			return;

		lock( m_Lock )
		{
			m_Providers.Add( provider );
		}
	}

	/// <summary>
	/// Register an async function to push back localizations.
	/// </summary>
	public static void Register( Func<Dictionary<string, string>> provider )
	{
		if( provider is null )
			return;

		Register( () => Task.FromResult( provider() ) );
	}

	private static readonly List<string> m_Languages = new List<string>();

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

	static Sentences()
	{
		m_EnglishToKey = BuildEnglishToKey( CreateDefaults() );

		WriteDefaultLanguageFile();

		lock( m_Lock )
		{
			ResetToDefaults();
			RefreshLanguages();
		}
	}

	public static string Get( string key, params ReadOnlySpan<object?> args )
	{
		if( string.IsNullOrEmpty( key ) )
			return string.Empty;

		string text;

		lock( m_Lock )
		{
			if( !m_Sentences.TryGetValue( key, out string? value ) || string.IsNullOrEmpty( value ) )
			{
				// Allow passing an English sentence (tool descriptions, etc.) or a missing key as fallback.
				if( m_EnglishToKey.TryGetValue( key, out string? mappedKey ) )
				{
					value = m_Sentences.TryGetValue( mappedKey, out string? mappedValue ) ? mappedValue : key;
				}
				else
				{
					value = key;
				}
			}

			text = value ?? key;
		}

		if( args.Length == 0 )
			return text;

		try
		{
			return string.Format( System.Globalization.CultureInfo.CurrentCulture, text, args );
		}
		catch( FormatException )
		{
			m_Logger.Error.Log( "language.fail_format", Language, key );
			return text;
		}
	}

	public static void SetLanguage( string? language )
	{
		string code = NormalizeLanguage( language );
		string dir = Path.Join( AppContext.BaseDirectory, "trans" );
		string path = Path.Join( dir, code + ".json" );

		List<string>? missingKeys = null;
		List<string>? invalidKeys = null;
		string? missingFile = null;
		Exception? loadError = null;
		bool loaded = false;

		lock( m_Lock )
		{
			// Always start from clean English defaults so switching languages never leaves stale translations.
			ResetToDefaults();
			RefreshLanguages();

			if( code == DefaultLanguage )
			{
				Language = DefaultLanguage;
				loaded = true;
			}
			else if( !File.Exists( path ) )
			{
				Language = DefaultLanguage;
				missingFile = path;
			}
			else
			{
				try
				{
					JObject root = JObject.Parse( File.ReadAllText( path, System.Text.Encoding.UTF8 ) );
					string[] defaultKeys = m_Sentences.Keys.ToArray();
					missingKeys = new List<string>();
					invalidKeys = new List<string>();

					foreach( string key in defaultKeys )
					{
						if( root[ key ] is not { Type: JTokenType.String } token || string.IsNullOrWhiteSpace( token.Value<string>() ) )
						{
							if( root[ key ] is null )
								missingKeys.Add( key );
							else
								invalidKeys.Add( key );
						}
					}

					foreach( JProperty property in root.Properties() )
					{
						string? sentence = property.Value.Type == JTokenType.String ? property.Value.Value<string>() : null;

						if( !string.IsNullOrWhiteSpace( sentence ) )
						{
							m_Sentences[ property.Name ] = sentence;
						}
					}

					Language = code;
					loaded = true;
				}
				catch( Exception error )
				{
					ResetToDefaults();
					Language = DefaultLanguage;
					loadError = error;
				}
			}
		}

		if( missingFile is not null )
		{
			m_Logger.Error.Log( "language.file_not_found", missingFile );
		}

		if( loadError is not null )
		{
			m_Logger.Error.Log( "language.file_fail_load", path, loadError.Message );
		}

		if( missingKeys is not null )
		{
			foreach( string key in missingKeys )
			{
				m_Logger.Error.Log( "language.key_not_found", Language, key, Path.GetFileName( path ) );
			}
		}

		if( invalidKeys is not null )
		{
			foreach( string key in invalidKeys )
				m_Logger.Error.Log( "language.key_not_string", Language, key, Path.GetFileName( path ) );
		}

		if( loaded )
		{
			m_Logger.Print( "language.set", Language );
		}
	}

	private static void ResetToDefaults()
	{
		m_Sentences.Clear();

		foreach( KeyValuePair<string, string> property in CreateDefaults() )
		{
			m_Sentences[ property.Key ] = property.Value;
		}
	}

	// Must be called while holding m_Lock.
	private static void RefreshLanguages()
	{
		m_Languages.Clear();

		string dir = Path.Join( AppContext.BaseDirectory, "trans" );

		if( Directory.Exists( dir ) )
		{
			foreach( string file in Directory.EnumerateFiles( dir, "*.json", SearchOption.TopDirectoryOnly ).OrderBy( p => p, StringComparer.OrdinalIgnoreCase ) )
			{
				string code = NormalizeLanguage( Path.GetFileNameWithoutExtension( file ) );

				if( !m_Languages.Contains( code ) )
				{
					m_Languages.Add( code );
				}
			}
		}

		m_Languages.Remove( DefaultLanguage );
		m_Languages.Insert( 0, DefaultLanguage );
	}

	private static string NormalizeLanguage( string? language )
	{
		if( string.IsNullOrWhiteSpace( language ) )
			return DefaultLanguage;

		string value = language.Trim().Replace( '_', '-' ).ToLowerInvariant();

		// Support legacy short codes stored in older settings.json files.
		if( value == "en" || value.StartsWith( "en-", StringComparison.Ordinal ) )
			return DefaultLanguage;

		if( value == "es" || value.StartsWith( "es-", StringComparison.Ordinal ) )
			return "spanish";

		if( value == "pt" || value.StartsWith( "pt-", StringComparison.Ordinal ) )
			return "portuguese";

		if( value == "tr" || value.StartsWith( "tr-", StringComparison.Ordinal ) )
			return "turkish";

		return value.Length == 0 ? DefaultLanguage : value;
	}

	private static Dictionary<string, string> BuildEnglishToKey( Dictionary<string, string> defaults )
	{
		Dictionary<string, string> map = new Dictionary<string, string>( StringComparer.Ordinal );

		foreach( KeyValuePair<string, string> kv in defaults )
		{
			map.TryAdd( kv.Value, kv.Key );
		}

		return map;
	}

	private static void WriteDefaultLanguageFile()
	{
		string path = Path.Join( AppContext.BaseDirectory, "trans", DefaultLanguage + ".json" );

		try
		{
			string? directory = Path.GetDirectoryName( path );

			if( !string.IsNullOrEmpty( directory ) )
				Directory.CreateDirectory( directory );

			File.WriteAllText( path,
				JsonConvert.SerializeObject( CreateDefaults(), Formatting.Indented ),
				new System.Text.UTF8Encoding( encoderShouldEmitUTF8Identifier: false )
			);
		}
		catch( Exception error ) when( error is IOException or UnauthorizedAccessException )
		{
			m_Logger.Warning?.Log( $"Failed to write default language file \"{path}\"\n{error.Message}" );
		}
	}

	// Pre-defined translations embeeded
	private static Dictionary<string, string> CreateDefaults()
	{
		Dictionary<string, string> defaults = new Dictionary<string, string>( StringComparer.Ordinal )
		{
			[ "language" ] = "English",
			[ "menu.game" ] = "Game",
			[ "menu.tools" ] = "Tools",
			[ "menu.settings" ] = "Settings",
			[ "menu.launch_half_life" ] = "Launch Half-Life",
			[ "menu.exit" ] = "Exit",
			[ "menu.game_path" ] = "Game Path",
			[ "menu.github" ] = "Github",
			[ "menu.config" ] = "Config",
			[ "menu.language" ] = "Language",
			[ "menu.no_tools" ] = "No tools available",
			[ "github.login" ] = "Log in",
			[ "github.logout" ] = "Log out from @{0}",
			[ "github.show_device_code" ] = "Show device code...",
			[ "github.cancel_sign_in" ] = "Cancel sign in...",
			[ "settings.title" ] = "Settings",
			[ "settings.discord_rpc" ] = "Discord RPC",
			[ "settings.discord_rpc.tooltip" ] = "Toggle Discord Rich Presence.",
			[ "settings.tab.general" ] = "General",
			[ "settings.tab.logging" ] = "Logging",
			[ "settings.tab.discord" ] = "Discord",
			[ "settings.logging.description" ] = "Choose which log levels appear in the console. Print messages are always shown.",
			[ "settings.logging.enable_all" ] = "Enable all",
			[ "settings.general.settings_file" ] = "Settings file: {0}",
			[ "settings.general.game_directory" ] = "Game directory: {0}",
			[ "settings.general.game_directory.not_set" ] = "(not set)",
			[ "settings.general.autosave" ] = "Changes to settings.json are saved automatically.",
			[ "loglevel.trace" ] = "Trace",
			[ "loglevel.trace.description" ] = "Fine-grained tracing details.",
			[ "loglevel.debug" ] = "Debug",
			[ "loglevel.debug.description" ] = "Diagnostic messages for debugging.",
			[ "loglevel.info" ] = "Info",
			[ "loglevel.info.description" ] = "Informational messages.",
			[ "loglevel.success" ] = "Success",
			[ "loglevel.success.description" ] = "Successful operation confirmations.",
			[ "loglevel.warning" ] = "Warning",
			[ "loglevel.warning.description" ] = "Recoverable issues and warnings.",
			[ "loglevel.error" ] = "Error",
			[ "loglevel.error.description" ] = "Errors that stopped an operation.",
			[ "loglevel.critical" ] = "Critical",
			[ "loglevel.critical.description" ] = "Severe failures.",
			[ "console.title" ] = "Console",
			[ "console.clear" ] = "Clear",
			[ "console.copy_all" ] = "Copy all",
			[ "console.auto_scroll" ] = "Auto-scroll",
			[ "path.current" ] = "Current path (type a path and press Enter):",
			[ "path.up" ] = "Up",
			[ "path.select_file" ] = "Select this file",
			[ "path.select_folder" ] = "Select this folder",
			[ "path.cancel" ] = "Cancel",
			[ "path.title_file" ] = "Select a file",
			[ "path.title_folder" ] = "Select a folder",
			[ "path.error.enter" ] = "Enter a path.",
			[ "path.error.not_found_dir" ] = "Directory not found: {0}",
			[ "path.error.not_found_file" ] = "File not found: {0}",
			[ "path.cancelled" ] = "Path selection cancelled.",
			[ "path.invalid" ] = "Invalid path: {0}",
			[ "path.read_error" ] = "Could not read {0}: {1}",
			[ "dialog.dir_missing" ] = "The directory does not exist:",
			[ "dialog.create_dir" ] = "Create it?",
			[ "dialog.yes_create" ] = "Yes, create",
			[ "dialog.no_cancel" ] = "No, cancel",
			[ "tools.title" ] = "Tools",
			[ "tools.none" ] = "No tools available",
			[ "tools.run" ] = "Run",
			[ "tools.close" ] = "Close",
			[ "tools.cancel" ] = "Cancel",
			[ "tools.running" ] = "Running...",
			[ "tools.completed" ] = "Completed (exit code {0})",
			[ "tools.failed" ] = "Failed (exit code {0})",
			[ "tools.cancelled" ] = "Cancelled (exit code {0})",
			[ "tools.no_options" ] = "This tool has no options.",
			[ "tools.arg.path" ] = "--{0} <{1}>",
			[ "tools.browse" ] = "Browse...",
			[ "packages.title" ] = "Packages",
			[ "packages.refresh" ] = "Refresh",
			[ "packages.check_updates" ] = "Check updates",
			[ "packages.game" ] = "Game: {0}",
			[ "packages.loading" ] = "Loading available package versions...",
			[ "packages.none" ] = "Packages are not available for this game yet.",
			[ "packages.no_versions" ] = "No versions are available for this package yet.",
			[ "packages.installed" ] = "Installed {0}",
			[ "packages.not_installed" ] = "Not installed",
			[ "packages.latest_available" ] = "Latest available {0}",
			[ "packages.no_release_selected" ] = "No release selected.",
			[ "packages.no_release_data" ] = "No release data available.",
			[ "packages.open_release" ] = "Open release",
			[ "packages.install" ] = "Install {0}",
			[ "packages.update" ] = "Update to {0}",
			[ "packages.reinstall" ] = "Reinstall {0}",
			[ "packages.busy" ] = "Working...",
			[ "packages.downloading" ] = "Downloading and installing...",
			[ "packages.close" ] = "Close",
			[ "packages.version" ] = "Version: {0}",
			[ "packages.installed_version" ] = "Installed version: {0}",
			[ "packages.latest_version" ] = "Latest available: {0}",
			[ "packages.available_versions" ] = "Available versions",
			[ "packages.no_versions_modal" ] = "No release versions are available for this package.",
			[ "packages.release_notes" ] = "Release notes",
			[ "packages.published" ] = "Published {0}",
			[ "packages.source.github" ] = "github",
			[ "packages.source.local" ] = "local",
			[ "packages.unknown_date" ] = "unknown date",
			[ "packages.prerelease" ] = " [prerelease]",
			[ "releases.title" ] = "Game versions",
			[ "releases.loading" ] = "Loading available releases...",
			[ "releases.none" ] = "No releases were found for this game.",
			[ "releases.no_description" ] = "No description was provided for this release.",
			[ "releases.install_hint" ] = "Select this version in Packages to install it.",
			[ "releases.installed" ] = "Installed",
			[ "releases.latest" ] = "Latest",
			[ "releases.internal" ] = "internal",
			[ "releases.loading_notes" ] = "Loading release notes...",
			[ "releases.no_notes" ] = "No release notes were provided.",
			[ "releases.failed_notes" ] = "Could not load release notes for this release.",
			[ "github.title" ] = "GitHub sign-in",
			[ "github.waiting" ] = "Waiting for GitHub authorization...",
			[ "github.not_signing_in" ] = "Not signing in.",
			[ "github.paste_code" ] = "Paste this code on GitHub (already copied):",
			[ "github.copy_code" ] = "Copy code",
			[ "github.open_github" ] = "Open GitHub",
			[ "github.close" ] = "Close",
			[ "window.suspending" ] = "Suspending launcher data and minimizing while game is running.",
			[ "window.suspend_failed" ] = "Could not suspend launcher data: {0}",
			[ "window.minimize_failed" ] = "Could not minimize launcher window: {0}",
			[ "window.restored" ] = "Game exited; restoring launcher window.",
			[ "window.restore_failed" ] = "Could not restore launcher window: {0}",
			[ "window.resume_failed" ] = "Could not resume launcher data: {0}",
			[ "app.github_login_required" ] = "You must be logged into GitHub to access internal packages/releases.",
			[ "app.github_login_required_hint" ] = "Use Settings > Github > Log in, or run: lp --github-login",

			// =================================================
			// Sentences class
			// =================================================
			[ "language.set" ] = "Language set to '{0}'.",
			[ "language.key_not_string" ] = "{0}: key name '{1}' is empty or not a string.",
			[ "language.key_not_found" ] = "{0}: key '{1}' missing from JSON.",
			[ "language.file_not_found" ] = "Language file not found: {0}",
			[ "language.fail_format" ] = "{0}: key name '{1}' has bad formating.",
			[ "language.file_fail_load" ] = "Failed to load language file '{0}'\n{1}",

			[ "log.invalid_path" ] = "Invalid path: {0}",
			[ "log.game_dir_not_found" ] = "Game directory not found: {0}",
			[ "log.launcher_cache_saved" ] = "Launcher cache saved to {0}",
			[ "log.launcher_cache_failed" ] = "Could not save launcher cache: {0}",
			[ "window.created" ] = "Window created ({0}x{1}).",
			[ "window.backend" ] = "Graphics backend: {0}.",
			[ "github.code_copied_opened" ] = "GitHub device code copied to the clipboard and opened in the browser.",
			[ "github.code_copied" ] = "GitHub device code copied to the clipboard.",
			[ "status.error_prefix" ] = "Error: {0}",
			[ "tools.cancelled_status" ] = "Cancelled.",
			[ "log.tool_error" ] = "[tool:{0}] {1}",
			[ "packages.source_manifest" ] = "Source: lp/manifest.json",
			[ "packages.source_default" ] = "Source: package.json / built-in catalog",
			[ "packages.check_releases" ] = "Check releases",
			[ "packages.loaded_status" ] = "{0} package(s)",
			[ "packages.installing" ] = "Installing {0}...",
			[ "packages.new_release" ] = "New release: {0}",
			[ "packages.up_to_date" ] = "Up to date.",
			[ "packages.no_releases_hint" ] = "No releases loaded. Use \"Check releases\".",
			[ "packages.update_available" ] = "Update available: {0}",
			[ "packages.not_installed_latest" ] = "Not installed; latest is {0}",
			[ "packages.versions_available" ] = "{0} version(s) available.",
			[ "packages.selected" ] = "Selected: {0} ({1})",
			[ "packages.release_line" ] = "Release: {0} - {1}",
			[ "packages.update_launcher_available" ] = "A new launcher release is available.",
			[ "packages.update_available_generic" ] = "An update is available.",
			[ "packages.install_restart" ] = "Install and restart",
			[ "packages.update_restart" ] = "Update and restart",
			[ "packages.install_selected" ] = "Install {0}",
			[ "packages.reinstall_selected" ] = "Reinstall {0}",
			[ "packages.restart_note" ] = "The launcher will close, replace its files, and reopen automatically.",
			[ "releases.catalog" ] = "Release catalog",
			[ "releases.check" ] = "Check",
			[ "releases.check_tooltip" ] = "Check all release repositories for new releases.",
			[ "releases.checking" ] = "Checking...",
			[ "releases.count" ] = "{0} release(s)",
			[ "releases.cached" ] = "cached",
			[ "releases.last_checked" ] = "last checked {0:HH:mm:ss}",
			[ "releases.not_checked" ] = "Releases have not been checked yet.",
			[ "releases.internal_title" ] = "Internal releases",
			[ "releases.sign_in_hint" ] = "- sign in to show them",
			[ "releases.no_access" ] = "- no read access",
			[ "releases.access_not_checked" ] = "- access not checked yet",
			[ "releases.access_granted" ] = "- read access granted",
			[ "releases.repo_internal" ] = "{0} - internal",
			[ "releases.repo_checking" ] = "  checking...",
			[ "releases.repo_no_access" ] = "  no read access",
			[ "releases.repo_no_releases" ] = "  no releases",
			[ "releases.repo_not_checked" ] = "  not checked",
			[ "releases.repo_count" ] = "  {0} release(s)",
			[ "releases.repo_error" ] = "  {0}",
			[ "releases.install_btn" ] = "Install",
			[ "releases.open_btn" ] = "Open",
			[ "releases.asset_unnamed" ] = "(unnamed asset)",
			[ "releases.asset_line" ] = "  - {0} ({1})",
			[ "packages.loading_status" ] = "Loading packages...",
			[ "packages.none_loaded" ] = "Packages have not been loaded yet.",
			[ "packages.no_objects" ] = "No package objects were found.",
			[ "packages.selected_package" ] = "Package: {0}",
			[ "log.startup" ] = "Launcher {0} starting on {1} ({2}).",
			[ "log.restart_update" ] = "Restarting the launcher to apply the update.",
			[ "log.hl_autodetected" ] = "Half-Life auto-detected: {0}",
			[ "log.steam_no_executable" ] = "Steam folder found but no Half-Life executable in: {0}",
			[ "log.hl_not_autodetected" ] = "Half-Life was not auto-detected. Select the game folder manually.",
			[ "log.no_executable_in" ] = "No {0} was found in: {1}",
			[ "log.cached_dir_invalid" ] = "Cached game directory is no longer valid: {0}",
			[ "log.invalid_cached_value" ] = "Invalid cached value for '{0}': {1}",
			[ "log.cache_save_failed" ] = "Could not save {0}: {1}",
			[ "log.cache_read_failed" ] = "Could not read {0} ({1}). Starting with a fresh cache.",
			[ "log.cache_create_failed" ] = "Could not create {0}: {1}",
			[ "log.opening_dir_browser" ] = "Opening the directory browser.",
			[ "tool.dir_empty" ] = "Directory path is empty.",
			[ "tool.dir_declined" ] = "Directory creation declined: {0}",
			[ "tool.dir_created" ] = "Created directory: {0}",
			[ "tool.dir_create_failed" ] = "Could not create directory '{0}': {1}",
			[ "tool.file_not_found" ] = "File not found: {0}",
			[ "hello.error" ] = "[helloworld] {0}",
			[ "hello.repeat_invalid" ] = "[helloworld] --repeat must be >= 0.",
			[ "hello.delay_invalid" ] = "[helloworld] --delay must be >= 0.",
			[ "hello.wrote" ] = "[helloworld] Wrote {0} line(s) to {1}",
			[ "hello.write_failed" ] = "[helloworld] Could not write '{0}': {1}",
			[ "hello.done" ] = "[helloworld] Done ({0} greeting(s), delay={1}s, upper={2}, exclaim={3}).",
			[ "game.select_dir_first" ] = "Select the Half-Life directory first.",
			[ "game.executable_missing" ] = "Could not find {0} in the selected directory.",
			[ "game.launching" ] = "Launching: {0}",
			[ "game.did_not_start" ] = "The game executable did not start.",
			[ "game.launched" ] = "Half-Life launched.",
			[ "game.launch_failed" ] = "Failed to launch Half-Life: {0}",
			[ "url.refuse_non_https" ] = "Refusing to open a non-HTTPS URL: {0}",
			[ "url.browser_failed" ] = "Could not open the browser: {0}",
			[ "dir.title" ] = "Select the Half-Life folder",
			[ "dir.current" ] = "Current folder (type a path and press Enter):",
			[ "dir.set" ] = "Game directory set to {0}",
			[ "dir.cancelled" ] = "Directory selection cancelled.",
			[ "dir.enter_path" ] = "Enter a directory path.",
			[ "dir.invalid_path" ] = "Invalid directory path: {0}",
			[ "tools.window_title" ] = "Tool: {0}",
			[ "tools.status_cancelled" ] = "Cancelled",
			[ "tools.status_completed" ] = "Completed",
			[ "tools.status_failed" ] = "Failed",
			[ "tools.status_line" ] = "{0} (exit code {1})",
			[ "tools.arg_default" ] = "--{0} <{1}> (default: {2})",
			[ "tools.arg_desc_default" ] = "{0}\n--{1} <{2}> (default: {3})",
			[ "tools.path_missing" ] = "Path does not exist: {0}",
			[ "tools.error" ] = "[tool:{0}] {1}",
			[ "auth.requesting_code" ] = "Requesting a GitHub device code...",
			[ "auth.signin_cancelled" ] = "GitHub sign-in cancelled.",
			[ "auth.signed_out" ] = "Signed out of GitHub.",
			[ "auth.session_restored" ] = "GitHub session restored as {0}.",
			[ "auth.session_expired" ] = "The saved GitHub session expired. Log in again.",
			[ "auth.session_verify_failed" ] = "Could not verify the saved GitHub session. Check your connection.",
			[ "auth.signin_instructions" ] = "To sign in, open {0} and enter the code {1}.",
			[ "auth.token_save_failed" ] = "Signed in, but the token could not be saved: {0}",
			[ "auth.signed_in" ] = "Signed in to GitHub as {0}.",
			[ "auth.signed_in_as" ] = "Signed in as {0}.",
			[ "auth.code_expired" ] = "The GitHub device code expired. Try again.",
			[ "auth.denied" ] = "GitHub sign-in was denied.",
			[ "auth.device_flow_disabled" ] = "Device Flow is disabled for this GitHub OAuth App.",
			[ "auth.invalid_client_id" ] = "The configured GitHub OAuth Client ID is invalid.",
			[ "auth.no_token" ] = "GitHub did not return an access token.",
			[ "auth.finishing" ] = "Finishing GitHub sign-in...",
			[ "auth.timed_out" ] = "GitHub sign-in timed out. Try again.",
			[ "releases.fetched" ] = "{0}: {1} release(s) from {2}.",
			[ "pkg.manifest_updated" ] = "Updated {0} with the installed package versions.",
			[ "pkg.manifest_update_failed" ] = "Could not update {0}: {1}",
			[ "pkg.definitions_loaded" ] = "Loaded {0} package definition(s) from {1}.",
			[ "pkg.manifest_read_failed" ] = "Could not read {0} from {1}; using the built-in package list. {2}",
			[ "pkg.read_failed" ] = "Could not read {0}: {1}",
			[ "pkg.assets_installed" ] = "Installed assets.zip alongside game binaries (includes base assets like liblist.gam).",
			[ "pkg.assets_install_failed" ] = "Could not install assets.zip: {0}",
			[ "pkg.assets_missing" ] = "No assets.zip found in this release; skipping assets install.",
			[ "pkg.temp_remove_failed" ] = "Could not remove the temporary folder {0}: {1}",
			[ "pkg.files_installed_manifest_failed" ] = "Installed the package files, but could not update {0}: {1}",
			[ "pkg.list_timeout" ] = "The package list request timed out. Try again.",
			[ "pkg.launcher_downloaded" ] = "Downloaded launcher {0}. Restarting to apply the update.",
			[ "pkg.installed" ] = "Installed {0} {1} in {2}.",
			[ "pkg.install_cancelled" ] = "Package installation was cancelled.",
			[ "pkg.install_failed" ] = "Could not install {0}: {1}",
			[ "pkg.install_failed_generic" ] = "Installation failed.",
			[ "pkg.done" ] = "Done.",
			[ "cli.title" ] = "Limitless Potential Launcher",
			[ "cli.usage" ] = "Usage:",
			[ "cli.help.gui" ] = "  LPLauncher                       Launch the GUI",
			[ "cli.help.help" ] = "  LPLauncher help                  Show this help",
			[ "cli.help.version" ] = "  LPLauncher version               Print launcher version",
			[ "cli.help.detect" ] = "  LPLauncher detect [path]         Detect Half-Life installation",
			[ "cli.help.packages" ] = "  LPLauncher packages [--game dir] List packages and installed versions",
			[ "cli.help.releases" ] = "  LPLauncher releases [--refresh]  List known releases",
			[ "cli.help.install_usage" ] = "  LPLauncher install <name> [--version X.Y.Z] [--game dir]",
			[ "cli.help.install" ] = "                                   Install/update a package",
			[ "cli.tools" ] = "Tools:",
			[ "cli.tool_line" ] = "  LPLauncher {0,-24} {1}",
			[ "cli.tool_help_hint" ] = "  Run 'LPLauncher --<tool> --help' to list a tool's options.",
			[ "cli.notes" ] = "Notes:",
			[ "cli.note.gui" ] = "  - Running with no arguments opens the ImGui launcher.",
			[ "cli.note.install" ] = "  - 'install' downloads from the same release catalog used by the GUI.",
			[ "cli.note.tools" ] = "  - Tools can also be invoked as: LPLauncher <toolname> [args]",
			[ "cli.tool_title" ] = "Tool: {0} ({1})",
			[ "cli.options" ] = "Options:",
			[ "cli.unknown_command" ] = "Unknown command: {0}",
			[ "cli.tool_parse_error" ] = "[tool:{0}] {1}",
			[ "cli.tool_help_available" ] = "Use 'LPLauncher {0} --help' for available options.",
			[ "cli.tool_no_args" ] = "[tool:{0}] This tool takes no arguments: {1}",
			[ "cli.cancelled" ] = "Cancelled.",
			[ "cli.hl_not_detected" ] = "Half-Life was not detected.",
			[ "cli.package_status" ] = "{0} {1}\tinstalled={2}\tlatest={3}",
			[ "cli.no_releases" ] = "No releases loaded.",
			[ "cli.release_line" ] = "{0}\t{1}\t{2}\t{3}",
			[ "cli.channel.internal" ] = "internal",
			[ "cli.channel.public" ] = "standard",
			[ "cli.missing_package_name" ] = "Missing package name.",
			[ "cli.install_usage" ] = "Usage: LPLauncher install <name> [--version X.Y.Z] [--game dir]",
			[ "cli.unknown_package" ] = "Unknown package: {0}",
			[ "cli.invalid_version" ] = "Invalid version: {0}",
			[ "cli.no_release_for" ] = "No release found for {0}.",
			[ "cli.installing" ] = "Installing {0} {1} ({2})...",
			[ "pkg.select_game_dir" ] = "Select the Half-Life folder before installing a package.",
			[ "pkg.builtin_catalog" ] = "the built-in release catalog",
			[ "pkg.no_installer" ] = "Release {0} has no installer for this platform.",
			[ "pkg.unsupported_archive" ] = "The release asset {0} is not a supported archive.",
			[ "pkg.no_launcher_exe" ] = "The release asset does not contain a launcher executable.",
			[ "pkg.json_invalid_object" ] = "{0}: \"{1}\" must be a JSON object.",
			[ "pkg.no_objects" ] = "{0} does not define any package objects.",
			[ "pkg.invalid_version_array" ] = "{0}: {1}.version must be a [major, minor, patch] array.",
			[ "pkg.invalid_version_numbers" ] = "{0}: {1}.version must contain only numbers.",
			[ "pkg.invalid_version_negative" ] = "{0}: {1}.version must not contain negative numbers.",
			[ "pkg.invalid_json" ] = "{0} is not valid JSON: {1}",
			[ "pkg.access_denied" ] = "GitHub denied access to {0}. Check the organization's OAuth App access restrictions.",
			[ "pkg.manifest_unreadable" ] = "Could not read {0} from {1}.",
			[ "pkg.status.not_installed" ] = "not installed",
			[ "pkg.status.unknown" ] = "unknown",
			[ "releases.fetched_mode" ] = "fetched",
			[ "releases.cached_mode" ] = "not modified; using cached",
			[ "releases.no_cached_list" ] = "{0} returned not modified but no cached release list exists.",
			[ "releases.internal_no_access" ] = "This account cannot read internal releases from {0}.",
			[ "releases.http_forbidden" ] = "GitHub denied access to {0}.",
			[ "releases.http_not_found" ] = "Could not access {0}. It may not exist or this account may not have read access.",
			[ "github.api_error" ] = "GitHub API returned {0} ({1}).{2}",
			[ "github.device_code_request_failed" ] = "GitHub device code request failed ({0} {1}): {2}",
			[ "github.token_request_failed" ] = "GitHub token request failed ({0} {1}): {2}",
			[ "cache.must_be_object" ] = "{0} must contain a JSON object.",
			[ "packages.no_releases_hint2" ] = "No releases loaded. Use \"Check releases\".",
			[ "packages.no_release_info_modal" ] = "No release information has been fetched yet. Use \"Check releases\".",
			[ "packages.channel_internal" ] = "  [internal]",
			[ "packages.channel_internal_short" ] = " [internal]",
			[ "packages.prerelease2" ] = " [pre-release]",
			[ "packages.release_detail" ] = "Release: {0} · {1}",
			[ "desc.game" ] = "Game server and client libraries.",
			[ "desc.launcher" ] = "Launcher; ImGui interface for user-friendly introduction to our CLI tooling and game version control.",
			[ "desc.editor" ] = "HammerTime level editor.",
			[ "desc.unified" ] = "Unified SDK command line tools.",
			[ "hello.description" ] = "Test tool with typed options and path pickers.",
			[ "hello.arg.name" ] = "Who to greet (string).",
			[ "hello.arg.repeat" ] = "How many times to print the greeting (int).",
			[ "hello.arg.delay" ] = "Seconds between greetings (float).",
			[ "hello.arg.upper" ] = "Print the greeting in uppercase (bool -> checkbox).",
			[ "hello.arg.exclaim" ] = "Add an exclamation mark at the end (bool -> checkbox).",
			[ "hello.arg.input" ] = "Optional file to read before writing output (file picker).",
			[ "hello.arg.output_dir" ] = "Directory where output.txt will be written (folder picker).",
			[ "hello.greeting" ] = "Hello, {0}{1}",
			[ "toolarg.default" ] = "default: {0}",
			[ "toolarg.must_exist" ] = ", must exist",
			[ "toolarg.option" ] = "--{0} <{1}> ({2}{3})",
			[ "toolarg.description" ] = "{0} - {1}",
			[ "toolarg.unexpected" ] = "Unexpected argument: {0}",
			[ "toolarg.unknown_option" ] = "Unknown option: --{0}",
			[ "toolarg.missing_value" ] = "Missing value for --{0} ({1}).",
			[ "toolarg.invalid_value" ] = "Invalid value '{0}' for --{1}: expected {2}.",
			[ "toolarg.invalid_default_bool" ] = "Default for '{0}' must be a bool.",
			[ "updater.no_source_dir" ] = "The downloaded launcher folder does not exist.",
			[ "updater.no_exe" ] = "The launcher cannot locate its own executable.",
			[ "updater.not_published" ] = "The launcher is not running from a published build, so it cannot update itself.",
			[ "updater.prepare_failed" ] = "Could not prepare the launcher update helper.",
			[ "updater.start_helper_failed" ] = "Could not start the launcher update helper.",
			[ "updater.inspect_failed" ] = "Could not inspect {0}: {1}",
			[ "updater.invalid_args" ] = "The update helper received invalid arguments.",
			[ "updater.waiting_exit" ] = "Waiting for launcher process {0} to exit.",
			[ "updater.did_not_exit" ] = "Launcher process {0} did not exit in time.",
			[ "updater.copying" ] = "Copying {0} to {1}.",
			[ "updater.no_updated_exe" ] = "The updated launcher does not contain an executable.",
			[ "updater.updated" ] = "The launcher was updated and restarted.",
			[ "updater.apply_failed" ] = "Could not apply the launcher update: {0}",
			[ "updater.restoring" ] = "Restoring the previous launcher from {0}.",
			[ "updater.restore_failed" ] = "Could not restore the previous launcher: {0}",
			[ "updater.restart_failed" ] = "Could not restart the previous launcher: {0}",
			[ "updater.start_updated_failed" ] = "Could not start the updated launcher.",
			[ "updater.not_writable" ] = "The launcher folder {0} is not writable. Move the launcher to a folder you can modify and try again.",
			[ "updater.probe_remove_failed" ] = "Could not remove the update probe {0}: {1}",
			[ "updater.helper_dir_failed" ] = "Could not create the helper folder {0}: {1}",
			[ "updater.mark_exec_failed" ] = "Could not mark {0} as executable: {1}",
			[ "updater.copy_perms_failed" ] = "Could not copy permissions from {0} to {1}: {2}",
			[ "updater.remove_dir_failed" ] = "Could not remove {0}: {1}",
			[ "github.unknown_user" ] = "unknown"
		};

		LocalizationProvider[] providers;

		lock( m_Lock )
		{
			providers = m_Providers.ToArray();
		}

		if( providers.Length > 0 )
		{
			Dictionary<string, string>[] results = Task.Run( async () =>
			{
				Task<Dictionary<string, string>>[] tasks = new Task<Dictionary<string, string>>[ providers.Length ];

				for( int i = 0; i < providers.Length; i++ )
				{
					tasks[ i ] = providers[ i ]();
				}

				return await Task.WhenAll( tasks ).ConfigureAwait( false );
			} ).GetAwaiter().GetResult();

			foreach( Dictionary<string, string> dict in results )
			{
				if( dict is null )
					continue;

				foreach( KeyValuePair<string, string> kv in dict )
				{
					defaults[ kv.Key ] = kv.Value;
				}
			}
		}

		return defaults;
	}
}
