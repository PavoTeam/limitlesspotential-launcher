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

using System.ComponentModel;
using System.Diagnostics;
using Launcher.Diagnostics;

namespace Launcher.UI;

internal static class UrlLauncher
{
	public static void Open( LauncherApp app, string url )
	{
		if( !Uri.TryCreate( url, UriKind.Absolute, out Uri? uri ) || uri.Scheme != Uri.UriSchemeHttps )
		{
			app.Log.Warning( "url.refuse_non_https", "Refusing to open a non-HTTPS URL: {0}", url );
			return;
		}

		try
		{
			Process.Start(
				new ProcessStartInfo
				{
					FileName = uri.AbsoluteUri,
					UseShellExecute = true
				}
			);
		}
		catch( Exception error ) when( error is Win32Exception or InvalidOperationException or IOException )
		{
			app.Log.Error( "url.browser_failed", "Could not open the browser: {0}", error.Message );
		}
	}
}
