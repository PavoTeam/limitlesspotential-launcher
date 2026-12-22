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

using System.Collections.Concurrent;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using Launcher.GitHub;
using Launcher.Diagnostics;
using Launcher.Models;
using Launcher.Updates;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Launcher.Packages;

internal sealed class PackageCatalog : ISuspensible
{
	private const string PackageManifestPath = "src/package.json";
	private const string InstalledManifestPath = "lp/manifest.json";
	private const string LauncherPackageName = "launcher";

	private readonly GitHubAuth m_Auth;
	private readonly GitHubReleaseCatalog m_Releases;
	private readonly ConcurrentQueue<(string Message, LogLevel Level)> m_Messages = new();
	private readonly object m_Lock = new();

	private CancellationTokenSource? m_Cancellation;
	private CancellationTokenSource? m_InstallCancellation;
	private List<PackageDefinition> m_Definitions = new();
	private Dictionary<string, int[]> m_Installed = new( StringComparer.OrdinalIgnoreCase );
	private JObject? m_Manifest;
	private string? m_GameDirectory;
	private bool m_ManifestExists;
	private bool m_Loading;
	private bool m_Loaded;
	private bool m_Installing;
	private bool m_RestartRequested;
	private string? m_InstallingPackage;
	private string? m_InstallMessage;
	private bool m_InstallFailed;
	private string? m_Error;

	public PackageCatalog( GitHubAuth auth, GitHubReleaseCatalog releases )
	{
		m_Auth = auth;
		m_Releases = releases;
	}

	public bool IsLoading
	{
		get
		{
			lock( m_Lock )
			{
				return m_Loading;
			}
		}
	}

	public bool Loaded
	{
		get
		{
			lock( m_Lock )
			{
				return m_Loaded;
			}
		}
	}

	public string? Error
	{
		get
		{
			lock( m_Lock )
			{
				return m_Error;
			}
		}
	}

	public bool HasManifest
	{
		get
		{
			lock( m_Lock )
			{
				return m_ManifestExists;
			}
		}
	}

	public bool IsInstalling
	{
		get
		{
			lock( m_Lock )
			{
				return m_Installing;
			}
		}
	}

	public bool RestartRequested
	{
		get
		{
			lock( m_Lock )
			{
				return m_RestartRequested;
			}
		}
	}

	public string? InstallingPackage
	{
		get
		{
			lock( m_Lock )
			{
				return m_InstallingPackage;
			}
		}
	}

	public string? InstallMessage
	{
		get
		{
			lock( m_Lock )
			{
				return m_InstallMessage;
			}
		}
	}

	public bool InstallFailed
	{
		get
		{
			lock( m_Lock )
			{
				return m_InstallFailed;
			}
		}
	}

	public void DrainMessages( LauncherLog log )
	{
		while( m_Messages.TryDequeue( out (string Message, LogLevel Level) message ) )
		{
			log.Add( message.Message, message.Level );
		}
	}

	public void SetGameDirectory( string? directory )
	{
		bool changed;
		CancellationTokenSource? previousCancellation;

		lock( m_Lock )
		{
			changed = !string.Equals( m_GameDirectory, directory, StringComparison.OrdinalIgnoreCase );

			if( !changed )
			{
				return;
			}

			m_GameDirectory = directory;
			previousCancellation = m_Cancellation;
			m_Cancellation = null;
			m_Definitions = new List<PackageDefinition>();
			m_Installed = new Dictionary<string, int[]>( StringComparer.OrdinalIgnoreCase );
			m_Manifest = null;
			m_ManifestExists = false;
			m_Loading = false;
			m_Loaded = false;
			m_Error = null;
			m_RestartRequested = false;
		}

		previousCancellation?.Cancel();
		EnsureLoaded();
	}

	public void EnsureLoaded()
	{
		CancellationTokenSource cancellation;

		lock( m_Lock )
		{
			if( m_Loaded || m_Loading || m_Error is not null )
			{
				return;
			}

			cancellation = new CancellationTokenSource();
			m_Cancellation = cancellation;
			m_Loading = true;
			m_Error = null;
		}

		_ = Task.Run( () => LoadAsync( cancellation ) );
	}

	public void Refresh()
	{
		CancellationTokenSource? previousCancellation;
		CancellationTokenSource cancellation;

		lock( m_Lock )
		{
			previousCancellation = m_Cancellation;
			cancellation = new CancellationTokenSource();
			m_Cancellation = cancellation;
			m_Loading = true;
			m_Loaded = false;
			m_Error = null;
		}

		previousCancellation?.Cancel();
		_ = Task.Run( () => LoadAsync( cancellation ) );
	}

	public void Clear()
	{
		CancellationTokenSource? loadCancellation;
		CancellationTokenSource? installCancellation;

		lock( m_Lock )
		{
			loadCancellation = m_Cancellation;
			installCancellation = m_InstallCancellation;
			m_Cancellation = null;
			m_InstallCancellation = null;
			m_Definitions = new List<PackageDefinition>();
			m_Installed = new Dictionary<string, int[]>( StringComparer.OrdinalIgnoreCase );
			m_Manifest = null;
			m_ManifestExists = false;
			m_Loading = false;
			m_Loaded = false;
			m_Installing = false;
			m_RestartRequested = false;
			m_InstallingPackage = null;
			m_InstallMessage = null;
			m_InstallFailed = false;
			m_Error = null;
		}

		loadCancellation?.Cancel();
		installCancellation?.Cancel();
	}

	public void SuspendForGame()
	{
		Clear();
	}

	public void ResumeAfterGame()
	{
		Refresh();
	}

	public IReadOnlyList<PackageStatus> GetStatuses()
	{
		List<PackageDefinition> definitions;
		Dictionary<string, int[]> installed;

		lock( m_Lock )
		{
			definitions = m_Definitions;
			installed = m_Installed;
		}

		List<PackageStatus> statuses = new List<PackageStatus>( definitions.Count );

		foreach( PackageDefinition definition in definitions )
		{
			int[]? installedVersion = GetLocalVersion( definition.Name );

			if( installedVersion is null )
			{
				installed.TryGetValue( definition.Name, out installedVersion );
			}

			IReadOnlyList<ReleaseEntry> releases = m_Releases.GetReleases( definition.Name );

			statuses.Add( new PackageStatus(
				definition.Name,
				definition.Description,
				installedVersion,
				releases )
			);
		}

		return statuses;
	}

	public void Install( PackageStatus status )
	{
		if( status.LatestEntry is not null )
		{
			InstallRelease( status.LatestEntry, status.Description );
		}
	}

	public void InstallRelease( ReleaseEntry entry, string? description = null )
	{
		CancellationTokenSource cancellation;
		string gameDirectory;

		lock( m_Lock )
		{
			if( m_Installing )
			{
				return;
			}

			bool isLauncher = IsLauncher( entry.PackageName );

			if( string.IsNullOrWhiteSpace( m_GameDirectory ) && !isLauncher )
			{
				m_InstallMessage = "Select the Half-Life folder before installing a package.";
				m_InstallFailed = true;
				return;
			}

			gameDirectory = m_GameDirectory ?? string.Empty;
			cancellation = new CancellationTokenSource();
			m_InstallCancellation = cancellation;
			m_Installing = true;
			m_InstallingPackage = entry.PackageName;
			m_InstallMessage = null;
			m_InstallFailed = false;
		}

		_ = Task.Run( () => InstallAsync( entry, description, gameDirectory, cancellation ) );
	}

	private async Task LoadAsync( CancellationTokenSource cancellation )
	{
		try
		{
			string? gameDirectory;

			lock( m_Lock )
			{
				gameDirectory = m_GameDirectory;
			}

			JObject? manifest = TryReadInstalledManifest( gameDirectory );
			bool hasManifest = manifest is { Count: > 0 };

			JObject source;
			string sourceName;

			if( hasManifest )
			{
				source = CreateDefaultManifest();
				source.Merge( manifest!,
					new JsonMergeSettings
					{
						MergeArrayHandling = MergeArrayHandling.Replace
					}
				);
				sourceName = InstalledManifestPath;
			}
			else
			{
				(source, sourceName) = await ReadSourceManifestAsync( cancellation.Token );
			}

			JObject manifestRoot = hasManifest ? (JObject)manifest!.DeepClone() : (JObject)source.DeepClone();
			List<PackageDefinition> definitions = new List<PackageDefinition>( source.Count );
			Dictionary<string, int[]> installed = new Dictionary<string, int[]>( StringComparer.OrdinalIgnoreCase );

			foreach( JProperty property in source.Properties() )
			{
				if( property.Name == "$schema" )
					continue;

				if( property.Value is not JObject package )
					throw new JsonException( $"{sourceName}: \"{property.Name}\" must be a JSON object." );

				int[] version = ReadVersion( property.Name, package, sourceName );

				definitions.Add( new PackageDefinition( property.Name, package.Value<string>( "description" ), version ) );

				if( hasManifest && manifest!.ContainsKey( property.Name ) )
					installed[property.Name] = version;
			}

			if( definitions.Count == 0 )
			{
				throw new JsonException( $"{sourceName} does not define any package objects." );
			}

			bool manifestChanged = false;

			if( hasManifest )
			{
				if( !definitions.Any( definition => IsLauncher( definition.Name ) ) )
				{
					int[] launcherVersion = CurrentLauncherVersion();
					definitions.Add( new PackageDefinition( LauncherPackageName, null, launcherVersion ) );
					installed[LauncherPackageName] = launcherVersion;
					manifestChanged = true;
				}

				foreach( PackageDefinition definition in definitions )
				{
					int[]? localVersion = GetLocalVersion( definition.Name );

					if( localVersion is null )
					{
						continue;
					}

					if( !installed.TryGetValue( definition.Name, out int[]? recordedVersion )
					|| PackageVersion.Compare( localVersion, recordedVersion ) > 0 )
					{
						installed[definition.Name] = localVersion;
						manifestChanged = true;
					}
				}
			}

			lock( m_Lock )
			{
				if( !ReferenceEquals( m_Cancellation, cancellation ) )
				{
					return;
				}

				m_Definitions = definitions;
				m_Installed = installed;
				m_Manifest = hasManifest ? manifestRoot : null;
				m_ManifestExists = hasManifest;
				m_Loading = false;
				m_Loaded = true;
				m_Error = null;
			}

			if( manifestChanged && !string.IsNullOrWhiteSpace( gameDirectory ) )
			{
				try
				{
					WriteInstalledManifest( gameDirectory, manifestRoot, definitions, installed );
					Enqueue( $"Updated {InstalledManifestPath} with the installed package versions.", LogLevel.Success );
				}
				catch( Exception error ) when( error is IOException or UnauthorizedAccessException or NotSupportedException or JsonException )
				{
					Enqueue( $"Could not update {InstalledManifestPath}: {error.Message}", LogLevel.Warning );
				}
			}

			Enqueue( $"Loaded {definitions.Count} package definition(s) from {sourceName}.", LogLevel.Success );
		}
		catch( OperationCanceledException ) when( cancellation.IsCancellationRequested )
		{
			lock( m_Lock )
			{
				if( ReferenceEquals( m_Cancellation, cancellation ) )
				{
					m_Loading = false;
				}
			}
		}
		catch( OperationCanceledException )
		{
			SetError( cancellation, "The package list request timed out. Try again." );
		}
		catch( GitHubApiException error )
		{
			SetError( cancellation, DescribeError( error ) );
		}
		catch( Exception error ) when(
			error is HttpRequestException or JsonException or IOException or UnauthorizedAccessException )
		{
			SetError( cancellation, error.Message );
		}
		finally
		{
			lock( m_Lock )
			{
				if( ReferenceEquals( m_Cancellation, cancellation ) )
				{
					m_Cancellation = null;
				}
			}

			cancellation.Dispose();
		}
	}

	private async Task<(JObject Root, string Source)> ReadSourceManifestAsync( CancellationToken cancellationToken )
	{
		string? localPath = LocalPackageManifest.Find();

		if( localPath is not null )
		{
			string localJson = await File.ReadAllTextAsync( localPath, cancellationToken );
			JObject localRoot = ParseManifest( localJson, localPath );

			if( localRoot.Count > 0 )
				return (localRoot, localPath);
		}

		if( m_Auth.IsSignedIn )
		{
			try
			{
				string remoteJson = await m_Auth.Api.GetFileTextAsync(
					GitHubRepositoryOptions.Owner,
					GitHubRepositoryOptions.Name,
					PackageManifestPath,
					cancellationToken
				);

				string source = $"{GitHubRepositoryOptions.FullName}/{PackageManifestPath}";
				JObject remoteRoot = ParseManifest( remoteJson, source );

				if( remoteRoot.Count > 0 )
				{
					return (remoteRoot, source);
				}
			}
			catch( Exception error ) when( error is GitHubApiException or HttpRequestException or JsonException or IOException )
			{
				Enqueue( $"Could not read {PackageManifestPath} from {GitHubRepositoryOptions.FullName}; using the built-in package list. {error.Message}", LogLevel.Warning );
			}
		}

		return (CreateDefaultManifest(), "the built-in release catalog");
	}

	private static JObject CreateDefaultManifest()
	{
		JObject root = new JObject();

		foreach( string packageName in ReleaseCatalogOptions.InstallablePackages )
		{
			root[packageName] = new JObject
			{
				["description"] = ReleaseCatalogOptions.Description( packageName ),
				["version"] = new JArray( 0, 0, 0 )
			};
		}

		return root;
	}

	private JObject? TryReadInstalledManifest( string? gameDirectory )
	{
		if( string.IsNullOrWhiteSpace( gameDirectory ) )
		{
			return null;
		}

		string path = Path.Join( gameDirectory, "lp", "manifest.json" );

		try
		{
			if( !File.Exists( path ) )
			{
				return null;
			}

			JObject root = ParseManifest( File.ReadAllText( path ), path );
			return root.Count > 0 ? root : null;
		}
		catch( Exception error ) when(
			error is IOException or UnauthorizedAccessException or JsonException or NotSupportedException )
		{
			Enqueue( $"Could not read {path}: {error.Message}", LogLevel.Warning );
			return null;
		}
	}

	private static JObject ParseManifest( string json, string source )
	{
		try
		{
			return JObject.Parse( json );
		}
		catch( JsonReaderException error )
		{
			throw new JsonException( $"{source} is not valid JSON: {error.Message}", error );
		}
	}

	private static int[] ReadVersion( string packageName, JObject package, string source )
	{
		if( package["version"] is not JArray parts || parts.Count != 3 )
		{
			throw new JsonException( $"{source}: {packageName}.version must be a [major, minor, patch] array." );
		}

		int[] version = new int[parts.Count];

		for( int index = 0; index < parts.Count; index++ )
		{
			JToken part = parts[index];

			if( part.Type != JTokenType.Integer )
			{
				throw new JsonException( $"{source}: {packageName}.version must contain only numbers." );
			}

			int value = part.Value<int>();

			if( value < 0 )
			{
				throw new JsonException( $"{source}: {packageName}.version must not contain negative numbers." );
			}

			version[index] = value;
		}

		return version;
	}

	private async Task InstallAsync( ReleaseEntry entry, string? description, string gameDirectory, CancellationTokenSource cancellation )
	{
		string? tempDirectory = null;
		bool keepTempDirectory = false;

		try
		{
			GitHubRelease release = entry.Release;
			int[] version = entry.Version;
			string packageName = entry.PackageName;
			GitHubReleaseAsset? asset = SelectAsset( packageName, PackageVersion.Format( version ), release );

			if( asset?.Url is null )
			{
				throw new InvalidOperationException(
					$"Release {release.TagName ?? release.Name} has no installer for this platform." );
			}

			tempDirectory = Path.Join(
				Path.GetTempPath(),
				"LimitlessPotentialLauncher",
				Guid.NewGuid().ToString( "N" ) );

			Directory.CreateDirectory( tempDirectory );

			string archiveName = asset.Name ?? string.Empty;
			bool isZip = archiveName.EndsWith( ".zip", StringComparison.OrdinalIgnoreCase );
			bool isTarGz =
				archiveName.EndsWith( ".tar.gz", StringComparison.OrdinalIgnoreCase ) ||
				archiveName.EndsWith( ".tgz", StringComparison.OrdinalIgnoreCase );

			if( !isZip && !isTarGz )
			{
				throw new InvalidOperationException(
					$"The release asset {archiveName} is not a supported archive." );
			}

			string archivePath = Path.Join( tempDirectory, isZip ? "package.zip" : "package.tar.gz" );

			// Public mirrors are downloaded anonymously through their browser URL.
			// Internal releases need the authenticated API asset URL.
			string downloadUrl = entry.IsInternal ? asset.Url : asset.BrowserDownloadUrl ?? asset.Url;

			await using( FileStream destination = File.Create( archivePath ) )
			{
				await m_Auth.Api.DownloadAsync( downloadUrl, destination, entry.IsInternal, cancellation.Token );
			}

			string extractDirectory = Path.Join( tempDirectory, "extracted" );
			Directory.CreateDirectory( extractDirectory );

			if( isZip )
			{
				ZipFile.ExtractToDirectory( archivePath, extractDirectory, true );
			}
			else
			{
				await using FileStream archive = File.OpenRead( archivePath );
				await using GZipStream gzip = new GZipStream( archive, CompressionMode.Decompress );
				TarFile.ExtractToDirectory( gzip, extractDirectory, true );
			}

			if( IsLauncher( packageName ) )
			{
				string? launcherSource = LauncherUpdater.FindLauncherDirectory( extractDirectory );

				if( launcherSource is null )
				{
					throw new InvalidOperationException( "The release asset does not contain a launcher executable." );
				}

				LauncherUpdater.StartSelfUpdate( launcherSource, tempDirectory );
				keepTempDirectory = true;

				lock( m_Lock )
				{
					m_RestartRequested = true;
				}

				SetInstallResult( true, $"Downloaded launcher {PackageVersion.Format( version )}. Restarting to apply the update." );
				return;
			}

			string modDestination = Path.Join( gameDirectory, "lp" );
			Directory.CreateDirectory( modDestination );

			string? modSource = FindModDirectory( extractDirectory );

			if( modSource is not null )
			{
				CopyDirectory( modSource, modDestination );
			}
			else
			{
				CopyDirectory( extractDirectory, modDestination );
			}

			if( string.Equals( packageName, "game", StringComparison.OrdinalIgnoreCase ) )
			{
				GitHubReleaseAsset? assetsAsset = FindAssetsZipAsset( release );

				if (assetsAsset?.Url is not null)
				{
					try
					{
						string assetsDownloadUrl = entry.IsInternal ? assetsAsset.Url : assetsAsset.BrowserDownloadUrl ?? assetsAsset.Url;
						string assetsPath = Path.Join(tempDirectory!, "assets.zip");
						await using (FileStream assetsDest = File.Create(assetsPath))
						{
							await m_Auth.Api.DownloadAsync(assetsDownloadUrl, assetsDest, entry.IsInternal, cancellation.Token);
						}
						ZipFile.ExtractToDirectory(assetsPath, modDestination, true);
						Enqueue("Installed assets.zip alongside game binaries (includes base assets like liblist.gam).", LogLevel.Success);
					}
					catch (Exception assetsError) when (assetsError is not OperationCanceledException)
					{
						Enqueue($"Could not install assets.zip: {assetsError.Message}", LogLevel.Warning);
					}
				}
				else
				{
					Enqueue("No assets.zip found in this release; skipping assets install.", LogLevel.Warning);
				}
			}

			RecordInstallation( packageName, version, description );

			SetInstallResult( true, $"Installed {packageName} {PackageVersion.Format( version )} in {modDestination}." );
		}
		catch( OperationCanceledException ) when( cancellation.IsCancellationRequested )
		{
			SetInstallResult( false, "Package installation was cancelled." );
		}
		catch( Exception error ) when( error is not OperationCanceledException )
		{
			SetInstallResult( false, $"Could not install {entry.PackageName}: {error.Message}" );
		}
		finally
		{
			if( tempDirectory is not null && !keepTempDirectory )
			{
				try
				{
					if( Directory.Exists( tempDirectory ) )
					{
						Directory.Delete( tempDirectory, true );
					}
				}
				catch( Exception error ) when( error is IOException or UnauthorizedAccessException )
				{
					Enqueue( $"Could not remove the temporary folder {tempDirectory}: {error.Message}", LogLevel.Warning );
				}
			}

			lock( m_Lock )
			{
				if( ReferenceEquals( m_InstallCancellation, cancellation ) )
				{
					m_InstallCancellation = null;
				}
			}

			cancellation.Dispose();
		}
	}

	private void RecordInstallation( string packageName, int[] version, string? description )
	{
		List<PackageDefinition> definitions;
		Dictionary<string, int[]> installed;
		JObject? manifest;
		string? gameDirectory;

		lock( m_Lock )
		{
			definitions = new List<PackageDefinition>( m_Definitions );
			installed = new Dictionary<string, int[]>( m_Installed, StringComparer.OrdinalIgnoreCase )
			{
				[packageName] = version
			};

			int[] launcherVersion = CurrentLauncherVersion();

			if( !installed.TryGetValue( LauncherPackageName, out int[]? recordedVersion )
			|| PackageVersion.Compare( launcherVersion, recordedVersion ) > 0 )
			{
				installed[LauncherPackageName] = launcherVersion;
			}

			m_Installed = installed;
			m_ManifestExists = true;
			m_Manifest ??= new JObject();
			manifest = m_Manifest;
			gameDirectory = m_GameDirectory;
		}

		if( string.IsNullOrWhiteSpace( gameDirectory ) )
		{
			return;
		}

		try
		{
			WriteInstalledManifest( gameDirectory, manifest, definitions, installed, packageName, description );
		}
		catch( Exception error ) when(
			error is IOException or UnauthorizedAccessException or NotSupportedException or JsonException )
		{
			Enqueue( $"Installed the package files, but could not update {InstalledManifestPath}: {error.Message}",
				LogLevel.Warning );
		}
	}

	private static void WriteInstalledManifest(
		string gameDirectory,
		JObject? existing,
		IReadOnlyList<PackageDefinition> definitions,
		IReadOnlyDictionary<string, int[]> installed,
		string? updatedPackage = null,
		string? updatedDescription = null )
	{
		string modDirectory = Path.Join( gameDirectory, "lp" );
		Directory.CreateDirectory( modDirectory );

		JObject root = existing is null ? new JObject() : (JObject)existing.DeepClone();
		Dictionary<string, PackageDefinition> known = new( StringComparer.OrdinalIgnoreCase );

		foreach( PackageDefinition definition in definitions )
		{
			known[definition.Name] = definition;
		}

		foreach( ( string name, int[] version ) in installed )
		{
			JObject package = root[name] as JObject ?? new JObject();

			package["version"] = new JArray( version );

			string? description = string.Equals( name, updatedPackage, StringComparison.OrdinalIgnoreCase )
				? updatedDescription
				: null;

			if( string.IsNullOrWhiteSpace( description )
			&& known.TryGetValue( name, out PackageDefinition? definition ) )
			{
				description = definition.Description;
			}

			if( !string.IsNullOrWhiteSpace( description ) )
			{
				package["description"] = description;
			}

			root[name] = package;
		}

		File.WriteAllText( Path.Join( modDirectory, "manifest.json" ), root.ToString( Formatting.Indented ) );
	}

	private static int[] CurrentLauncherVersion()
	{
		return new[]
		{
			( int )g_ProjectInfo.Version.Major,
			( int )g_ProjectInfo.Version.Minor,
			( int )g_ProjectInfo.Version.Patch
		};
	}

	private static bool IsLauncher( string packageName )
	{
		return string.Equals( packageName, LauncherPackageName, StringComparison.OrdinalIgnoreCase );
	}

	/// <summary>
	/// Version of a package that is already present on this machine, independent of the
	/// manifest. The game will be detected here once it can update itself.
	/// </summary>
	private static int[]? GetLocalVersion( string packageName )
	{
		return IsLauncher( packageName ) ? CurrentLauncherVersion() : null;
	}

	private static GitHubReleaseAsset? SelectAsset( string packageName, string version, GitHubRelease release )
	{
		bool isLauncher = string.Equals( packageName, LauncherPackageName, StringComparison.OrdinalIgnoreCase );
		bool isGame = string.Equals( packageName, "game", StringComparison.OrdinalIgnoreCase );
		string extension = isLauncher || OperatingSystem.IsWindows() ? ".zip" : ".tar.gz";
		string platform = OperatingSystem.IsWindows() ? "win" : "linux";
		GitHubReleaseAsset? platformFallback = null;
		GitHubReleaseAsset? versionFallback = null;

		foreach( GitHubReleaseAsset asset in release.Assets )
		{
			if( string.IsNullOrWhiteSpace( asset.Name ) || string.IsNullOrWhiteSpace( asset.Url ) )
			{
				continue;
			}

			string name = asset.Name.ToLowerInvariant();

			if( !name.EndsWith( extension, StringComparison.Ordinal ) )
			{
				continue;
			}

			if( isGame )
			{
				// For game package, pick platform package asset (exclude assets.zip)
				if( name == "assets.zip" )
					continue;
			}

			bool platformMatches = name.Contains( platform, StringComparison.Ordinal );
			bool versionMatches = name.Contains( version, StringComparison.Ordinal );
			bool packageMatches = ( name.StartsWith( $"{packageName.ToLowerInvariant()}-", StringComparison.Ordinal )
				|| ( isLauncher && name.StartsWith( "lplauncher-", StringComparison.Ordinal ) )
			);

			if( platformMatches && versionMatches && packageMatches )
			{
				return asset;
			}

			if( platformMatches && versionMatches )
			{
				versionFallback ??= asset;
			}

			if( platformMatches )
			{
				platformFallback ??= asset;
			}
		}

		return versionFallback ?? platformFallback;
	}

	private static GitHubReleaseAsset? FindAssetsZipAsset( GitHubRelease release )
	{
		foreach( GitHubReleaseAsset asset in release.Assets )
		{
			if( string.IsNullOrWhiteSpace( asset.Name ) || string.IsNullOrWhiteSpace( asset.Url ) )
				continue;

			if( string.Equals( asset.Name, "assets.zip", StringComparison.OrdinalIgnoreCase ) )
				return asset;
		}

		return null;
	}

	private static string? FindModDirectory( string root )
	{
		foreach( string directory in Directory.EnumerateDirectories( root, "*", SearchOption.AllDirectories ) )
		{
			if( !string.Equals( Path.GetFileName( directory ), "lp", StringComparison.OrdinalIgnoreCase ) )
				continue;

			if( File.Exists( Path.Join( directory, "liblist.gam" ) )
			|| Directory.Exists( Path.Join( directory, "cl_dlls" ) )
			|| Directory.Exists( Path.Join( directory, "dlls" ) ) )
			{
				return directory;
			}
		}

		return null;
	}

	private static void CopyDirectory( string source, string destination )
	{
		Directory.CreateDirectory( destination );

		foreach( string file in Directory.EnumerateFiles( source, "*", SearchOption.AllDirectories ) )
		{
			string relative = Path.GetRelativePath( source, file );
			string target = Path.Join( destination, relative );
			string? targetDirectory = Path.GetDirectoryName( target );

			if( targetDirectory is not null )
			{
				Directory.CreateDirectory( targetDirectory );
			}

			File.Copy( file, target, true );
		}
	}

	private void SetInstallResult( bool success, string message )
	{
		lock( m_Lock )
		{
			m_Installing = false;
			m_InstallingPackage = null;
			m_InstallFailed = !success;
			m_InstallMessage = message;
		}

		Enqueue( message, success ? LogLevel.Success : LogLevel.Error );
	}

	private void SetError( CancellationTokenSource cancellation, string message )
	{
		bool applied;

		lock( m_Lock )
		{
			applied = ReferenceEquals( m_Cancellation, cancellation );

			if( applied )
			{
				m_Loading = false;
				m_Error = message;
			}
		}

		if( applied )
		{
			Enqueue( message, LogLevel.Error );
		}
	}

	private static string DescribeError( GitHubApiException error )
	{
		return error.StatusCode switch
		{
			HttpStatusCode.Unauthorized =>
				"The GitHub session expired. Log in again.",
			HttpStatusCode.Forbidden =>
				$"GitHub denied access to {GitHubRepositoryOptions.FullName}. Check the organization's OAuth App access restrictions.",
			HttpStatusCode.NotFound =>
				$"Could not read {PackageManifestPath} from {GitHubRepositoryOptions.FullName}.",
			_ => error.Message
		};
	}

	private void Enqueue( string message, LogLevel level )
	{
		m_Messages.Enqueue( (message, level) );
	}

	private sealed class PackageDefinition
	{
		public PackageDefinition( string name, string? description, int[] version )
		{
			Name = name;
			Description = description;
			Version = version;
		}

		public string Name { get; }

		public string? Description { get; }

		public int[] Version { get; }
	}

	private static class LocalPackageManifest
	{
		private const int MaxDepth = 10;

		public static string? Find()
		{
			string[] seeds =
			{
				AppContext.BaseDirectory,
				Directory.GetCurrentDirectory()
			};

			foreach( string seed in seeds )
			{
				string? directory = seed;

				for( int depth = 0; depth < MaxDepth && !string.IsNullOrEmpty( directory ); depth++ )
				{
					string direct = Path.Join( directory, "package.json" );

					if( File.Exists( direct ) )
					{
						return direct;
					}

					string source = Path.Join( directory, "src", "package.json" );

					if( File.Exists( source ) )
					{
						return source;
					}

					directory = Path.GetDirectoryName( directory.TrimEnd(
						Path.DirectorySeparatorChar,
						Path.AltDirectorySeparatorChar ) );
				}
			}

			return null;
		}
	}
}
