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

using System.Text;
using Launcher.Diagnostics;
using Launcher.Models;

namespace Launcher.Tools;

internal sealed class HelloWorldTool : ITool
{
	private static readonly ToolArgument[] s_Arguments =
	{
		new ToolArgument(
			"name",
			ToolArgumentType.String,
			"world",
			"Who to greet (string)." ),
		new ToolArgument(
			"repeat",
			ToolArgumentType.Int,
			1,
			"How many times to print the greeting (int)." ),
		new ToolArgument(
			"delay",
			ToolArgumentType.Float,
			0.15f,
			"Seconds between greetings (float)." ),
		new ToolArgument(
			"upper",
			ToolArgumentType.Bool,
			false,
			"Print the greeting in uppercase (bool -> checkbox)." ),
		new ToolArgument(
			"exclaim",
			ToolArgumentType.Bool,
			true,
			"Add an exclamation mark at the end (bool -> checkbox)." ),
		new ToolArgument(
			"input",
			ToolArgumentType.Path,
			"",
			"Optional file to read before writing output (file picker).",
			pathKind: ToolPathKind.File,
			pathMustExist: true ),
		new ToolArgument(
			"output-dir",
			ToolArgumentType.Path,
			"helloworld",
			"Directory where output.txt will be written (folder picker).",
			pathKind: ToolPathKind.Directory )
	};

	public string? GetCLIName() => "helloworld";

	public string GetName() => "Hello World";

	public string GetDescription() => "Test tool with typed options and path pickers."; // localized via Sentences.Translate in CLI/UI

	public string[]? GetLabel() => null;

	public ToolArgument[]? GetArguments() => s_Arguments;

	public async Task<int> Execute( LauncherApp app, string[] args, CancellationToken cancellationToken )
	{
		if( !ToolArgumentParser.TryParse( s_Arguments, args, out Dictionary<string, object> values, out string? error ) )
		{
			app.Log.Error( "hello.error", "[helloworld] {0}", error );
			return 2;
		}

		string name = (string)values["name"];
		int repeat = (int)values["repeat"];
		float delay = (float)values["delay"];
		bool upper = (bool)values["upper"];
		bool exclaim = (bool)values["exclaim"];
		string input = (string)values["input"];
		string outputDir = (string)values["output-dir"];

		if( repeat < 0 )
		{
			app.Log.Error( "hello.repeat_invalid", "[helloworld] --repeat must be >= 0." );
			return 2;
		}

		if( delay < 0 )
		{
			app.Log.Error( "hello.delay_invalid", "[helloworld] --delay must be >= 0." );
			return 2;
		}

		if( !string.IsNullOrWhiteSpace( input ) && !ToolUtil.RequireFile( app, input ) )
		{
			return 1;
		}

		if( !await ToolUtil.EnsureDirectoryAsync( app, outputDir, cancellationToken ).ConfigureAwait( false ) )
		{
			return 1;
		}

		string suffix = exclaim ? "!" : string.Empty;
		string greeting = app.Sentences.Get( "hello.greeting", "Hello, {0}{1}", name, suffix );

		if( upper )
		{
			greeting = greeting.ToUpperInvariant();
		}

		List<string> lines = new List<string>();

		for( int i = 0; i < repeat; i++ )
		{
			cancellationToken.ThrowIfCancellationRequested();
			string line = $"[helloworld] {greeting}";
			app.Log.Print( line );
			lines.Add( line );

			if( delay > 0 && i + 1 < repeat )
			{
				await Task.Delay( TimeSpan.FromSeconds( delay ), cancellationToken ).ConfigureAwait( false );
			}
		}

		string outputFile = Path.Combine( ToolUtil.ResolvePath( outputDir ), "output.txt" );

		try
		{
			await File.WriteAllLinesAsync( outputFile, lines, new UTF8Encoding( false ), cancellationToken ).ConfigureAwait( false );
			app.Log.Info( "hello.wrote", "[helloworld] Wrote {0} line(s) to {1}", lines.Count, outputFile );
		}
		catch( Exception writeError ) when( writeError is IOException or UnauthorizedAccessException )
		{
			app.Log.Error( "hello.write_failed", "[helloworld] Could not write '{0}': {1}", outputFile, writeError.Message );
			return 1;
		}

		// Example: tool settings stored as an object in Cache.Json["helloworld"].
		HelloWorldConfig config = app.Cache.GetObject( "helloworld", new HelloWorldConfig() );
		config.Name = name;
		config.Upper = upper;
		config.Exclaim = exclaim;
		app.Cache.SetObject( "helloworld", config );

		app.Log.Success( "hello.done", "[helloworld] Done ({0} greeting(s), delay={1}s, upper={2}, exclaim={3}).", repeat, delay.ToString( "R", System.Globalization.CultureInfo.InvariantCulture ), upper, exclaim );
		return 0;
	}

	private sealed class HelloWorldConfig
	{
		public string Name { get; set; } = "world";
		public bool Upper { get; set; }
		public bool Exclaim { get; set; } = true;
	}
}
