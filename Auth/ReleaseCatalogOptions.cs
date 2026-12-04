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

using Launcher.Models;

namespace Launcher.Auth;

/// <summary>
/// Release repositories known to the launcher.
///
/// Public repositories can be read without a GitHub account. They are mirrors
/// of releases that were validated in the internal repository. The internal
/// repository is only queried after the user signs in, and is hidden when the
/// account cannot read it.
/// </summary>
internal static class ReleaseCatalogOptions
{
	public const string GamePackage = "game";
	public const string LauncherPackage = "launcher";
	public const string EditorPackage = "editor";
	public const string UtilsPackage = "utils";
	public const string UnifiedPackage = "unified";

	public static readonly ReleaseRepository Game = new ReleaseRepository(
		"PavoTeam",
		"limitlesspotential",
		ReleaseChannel.Public,
		GamePackage
	);

	public static readonly ReleaseRepository Launcher = new ReleaseRepository(
		"PavoTeam",
		"limitlesspotential-launcher",
		ReleaseChannel.Public,
		LauncherPackage
	);

	public static readonly ReleaseRepository Editor = new ReleaseRepository(
		"PavoTeam",
		"limitlesspotential-editor",
		ReleaseChannel.Public,
		EditorPackage
		);

	public static readonly ReleaseRepository Utils = new ReleaseRepository(
		"PavoTeam",
		"limitlesspotential-utils",
		ReleaseChannel.Public,
		UtilsPackage
		);

	public static readonly ReleaseRepository Unified = new ReleaseRepository(
		"PavoTeam",
		"Unified-SDK-Tools",
		ReleaseChannel.Public,
		UnifiedPackage
	);

	public static readonly ReleaseRepository Internal = new ReleaseRepository(
		"PavoTeam",
		"limitlesspotential-sdk",
		ReleaseChannel.Internal,
		GamePackage,
		LauncherPackage,
		EditorPackage,
		UtilsPackage,
		UnifiedPackage
	);

	public static readonly ReleaseRepository[] Repositories =
	{
		Game,
		Launcher,
		Editor,
		Utils,
		Unified,
		Internal
	};

	public static readonly string[] InstallablePackages =
	{
		GamePackage,
		LauncherPackage
	};

	public static readonly string[] KnownPackages =
	{
		GamePackage,
		LauncherPackage,
		EditorPackage,
		UtilsPackage,
		UnifiedPackage
	};

	public static bool IsInstallable( string packageName )
	{
		return InstallablePackages.Any( package => string.Equals( package, packageName, StringComparison.OrdinalIgnoreCase ) );
	}

	public static bool IsLauncher( string packageName )
	{
		return string.Equals( packageName, LauncherPackage, StringComparison.OrdinalIgnoreCase );
	}

	public static string? Description( string packageName )
	{
		return packageName.ToLowerInvariant() switch
		{
			GamePackage => "Game server and client libraries.",
			LauncherPackage => "Launcher; ImGui interface for user-friendly introduction to our CLI tooling and game version control.",
			EditorPackage => "HammerTime level editor.",
			UtilsPackage => "Shared utilities and semantic version helpers.",
			UnifiedPackage => "Unified SDK command line tools.",
			_ => null
		};
	}

	public static bool TryParseTag( ReleaseRepository repository, string? tagName, out string packageName, out int[] version )
	{
		packageName = string.Empty;
		version = Array.Empty<int>();

		if( string.IsNullOrWhiteSpace( tagName ) )
			return false;

		foreach( string package in repository.Packages )
		{
			string prefix = $"{package}-";

			if( tagName.StartsWith( prefix, StringComparison.OrdinalIgnoreCase )
			&& Packages.PackageVersion.TryParse( tagName[prefix.Length..], out version ) )
			{
				packageName = package;
				return true;
			}
		}

		// Some public repositories tag the package directly as v1.2.3.
		if( repository.Packages.Length == 1 && tagName.StartsWith( 'v' )
		&& Packages.PackageVersion.TryParse( tagName[1..], out version ) )
		{
			packageName = repository.Packages[0];
			return true;
		}

		return false;
	}
}
