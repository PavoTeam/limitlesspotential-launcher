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

namespace Launcher.Models;

internal enum ReleaseChannel
{
	Public,
	Internal
}

/// <summary>
/// A repository that publishes package releases.
/// Public repositories are read anonymously.
/// The internal repository is only read while signed in with an account that can access it.
/// </summary>
internal sealed class ReleaseRepository
{
	public ReleaseRepository( string owner, string name, ReleaseChannel channel, params string[] packages )
	{
		Owner = owner;
		Name = name;
		Channel = channel;
		Packages = packages;
	}

	public string Owner { get; }

	public string Name { get; }

	public ReleaseChannel Channel { get; }

	public string[] Packages { get; }

	public bool IsInternal => Channel == ReleaseChannel.Internal;

	public string FullName => $"{Owner}/{Name}";

	public string HtmlUrl => $"https://github.com/{FullName}";

	public bool ContainsPackage( string packageName )
	{
		return Packages.Any( package => string.Equals( package, packageName, StringComparison.OrdinalIgnoreCase ) );
	}
}

/// <summary>
/// One installable release found in a public or internal release repository.
/// </summary>
internal sealed class ReleaseEntry
{
	public ReleaseEntry( ReleaseRepository repository, string packageName, int[] version, GitHubRelease release )
	{
		Repository = repository;
		PackageName = packageName;
		Version = version;
		Release = release;
	}

	public ReleaseRepository Repository { get; }

	public string PackageName { get; }

	public int[] Version { get; }

	public GitHubRelease Release { get; }

	public ReleaseChannel Channel => Repository.Channel;

	public bool IsInternal => Channel == ReleaseChannel.Internal;

	public string VersionText => string.Join( '.', Version );

	public string TagText => Release.TagName ?? $"{PackageName}-{VersionText}";

	public string ChannelText => IsInternal ? "internal" : "public";

	public bool IsPrerelease => Release.Prerelease;
}

/// <summary>
/// Immutable view of one release repository for the UI.
/// </summary>
internal sealed class ReleaseRepositoryStatus
{
	public ReleaseRepositoryStatus(
		ReleaseRepository repository,
		IReadOnlyList<ReleaseEntry> releases,
		bool isLoading,
		bool loaded,
		bool fromCache,
		bool accessDenied,
		string? error,
		DateTimeOffset? lastChecked )
	{
		Repository = repository;
		Releases = releases;
		IsLoading = isLoading;
		Loaded = loaded;
		FromCache = fromCache;
		AccessDenied = accessDenied;
		Error = error;
		LastChecked = lastChecked;
	}

	public ReleaseRepository Repository { get; }

	public IReadOnlyList<ReleaseEntry> Releases { get; }

	public bool IsLoading { get; }

	public bool Loaded { get; }

	public bool FromCache { get; }

	public bool AccessDenied { get; }

	public string? Error { get; }

	public DateTimeOffset? LastChecked { get; }
}
