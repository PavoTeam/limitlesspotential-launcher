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

using Launcher.Diagnostics;
using Launcher.GitHub;
using Launcher.Models;

namespace Launcher.Packages;

internal sealed class PackageStatus
{
	private readonly Sentences? m_Sentences;

	public PackageStatus( string name, string? description, int[]? installedVersion, IEnumerable<ReleaseEntry> releases, Sentences? sentences = null )
	{
		m_Sentences = sentences;
		Name = name;
		Description = description;
		InstalledVersion = installedVersion;
		Releases = releases
			.OrderByDescending( entry => entry.Version, VersionComparer.Instance )
			.ThenBy( entry => entry.IsInternal )
		.ToArray();

		LatestEntry = Releases.FirstOrDefault( entry => !entry.IsPrerelease ) ?? Releases.FirstOrDefault();
	}

	public string Name { get; }

	public string? Description { get; }

	public int[]? InstalledVersion { get; }

	public IReadOnlyList<ReleaseEntry> Releases { get; }

	public ReleaseEntry? LatestEntry { get; }

	public int[]? LatestVersion => LatestEntry?.Version;

	public GitHubRelease? LatestRelease => LatestEntry?.Release;

	public bool IsInstalled => InstalledVersion is not null;

	public bool IsLauncher => string.Equals( Name, "launcher", StringComparison.OrdinalIgnoreCase );

	public bool IsUpdateAvailable => LatestVersion is not null && ( InstalledVersion is null || PackageVersion.Compare( LatestVersion, InstalledVersion ) > 0 );

	public string InstalledText => InstalledVersion is not null
		? PackageVersion.Format( InstalledVersion )
		: m_Sentences?.Get( "pkg.status.not_installed", "not installed" ) ?? "not installed";

	public string LatestText => LatestVersion is not null
		? PackageVersion.Format( LatestVersion )
		: m_Sentences?.Get( "pkg.status.unknown", "unknown" ) ?? "unknown";
}

internal static class PackageVersion
{
	public static string Format( int[] version )
	{
		return string.Join( '.', version );
	}

	public static int Compare( int[] left, int[] right )
	{
		int length = Math.Max( left.Length, right.Length );

		for( int index = 0; index < length; index++ )
		{
			int leftPart = index < left.Length ? left[index] : 0;
			int rightPart = index < right.Length ? right[index] : 0;

			if( leftPart != rightPart )
			{
				return leftPart.CompareTo( rightPart );
			}
		}

		return 0;
	}

	public static bool TryParse( string text, out int[] version )
	{
		version = Array.Empty<int>();

		string[] parts = text.Split( '.' );

		if( parts.Length != 3 )
		{
			return false;
		}

		int[] parsed = new int[3];

		for( int index = 0; index < parts.Length; index++ )
		{
			if( !int.TryParse( parts[index], out parsed[index] ) || parsed[index] < 0 )
			{
				return false;
			}
		}

		version = parsed;
		return true;
	}
}
