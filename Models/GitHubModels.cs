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

using System.Text.Json.Serialization;

namespace Launcher.Models;

internal sealed class GitHubUser
{
	[JsonPropertyName( "login" )]
	public string? Login { get; set; }

	[JsonPropertyName( "name" )]
	public string? Name { get; set; }

	[JsonPropertyName( "html_url" )]
	public string? HtmlUrl { get; set; }
}

internal sealed class GitHubRepository
{
	[JsonPropertyName( "full_name" )]
	public string? FullName { get; set; }

	[JsonPropertyName( "private" )]
	public bool Private { get; set; }

	[JsonPropertyName( "default_branch" )]
	public string? DefaultBranch { get; set; }

	[JsonPropertyName( "clone_url" )]
	public string? CloneUrl { get; set; }

	[JsonPropertyName( "ssh_url" )]
	public string? SshUrl { get; set; }

	[JsonPropertyName( "html_url" )]
	public string? HtmlUrl { get; set; }

	[JsonPropertyName( "description" )]
	public string? Description { get; set; }
}

internal sealed class GitHubRelease
{
	[JsonPropertyName( "tag_name" )]
	public string? TagName { get; set; }

	[JsonPropertyName( "name" )]
	public string? Name { get; set; }

	[JsonPropertyName( "html_url" )]
	public string? HtmlUrl { get; set; }

	[JsonPropertyName( "body" )]
	public string? Body { get; set; }

	[JsonPropertyName( "draft" )]
	public bool Draft { get; set; }

	[JsonPropertyName( "prerelease" )]
	public bool Prerelease { get; set; }

	[JsonPropertyName( "published_at" )]
	public DateTimeOffset? PublishedAt { get; set; }

	[JsonPropertyName( "assets" )]
	public List<GitHubReleaseAsset> Assets { get; set; } = new List<GitHubReleaseAsset>();
}

internal sealed class GitHubReleaseAsset
{
	[JsonPropertyName( "name" )]
	public string? Name { get; set; }

	[JsonPropertyName( "url" )]
	public string? Url { get; set; }

	[JsonPropertyName( "browser_download_url" )]
	public string? BrowserDownloadUrl { get; set; }

	[JsonPropertyName( "size" )]
	public long Size { get; set; }
}

internal sealed class GitHubTag
{
	[JsonPropertyName( "name" )]
	public string? Name { get; set; }
}
