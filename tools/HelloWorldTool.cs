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

namespace Launcher.Tools;

internal sealed class HelloWorldTool : ITool
{
	public string? GetCLIName() => "helloworld";

	public string GetName() => "Hello World";

	public string GetDescription() => "Test tool. Prints a greeting and echoes arguments.";

	public string[]? GetLabel() => null;

	public async Task<int> Execute( LauncherApp app, string[] args, CancellationToken cancellationToken )
	{
		string who = args.Length > 0 ? string.Join( " ", args ) : "world";

		app.Log.Add( $"[helloworld] Hello, {who}!" );
		Console.WriteLine( $"Hello, {who}!" );

		for( int i = 0; i < args.Length; i++ )
		{
			cancellationToken.ThrowIfCancellationRequested();
			string line = $"  arg[{i}] = {args[i]}";
			app.Log.Add( "[helloworld] " + line );
			Console.WriteLine( line );
		}

		await Task.Delay( 150, cancellationToken ).ConfigureAwait( false );

		app.Log.Add( "[helloworld] Done." );
		return 0;
	}
}
